using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AdvancedSharpAdbClient;
using Emgu.CV;
using Emgu.CV.Structure;
using Hauto.Core;
using Hauto.Model;
using Hauto.Workflow;
using Hauto.ViewModel;
using Auto_LDPlayer;

namespace Hauto.Services
{
    internal static class WorkflowExecutionEngine
    {
        internal static async Task<WorkflowSignal> ExecuteWorkflowStepsAsync(
            IReadOnlyList<WorkflowStep> steps,
            WorkflowRunContext context,
            Func<PauseTokenSource, CancellationToken, Task<bool>> waitForScanCycle)
        {
            foreach (var step in steps)
            {
                if (context.StopRequested)
                {
                    return WorkflowSignal.Stop;
                }

                if (context.CancellationToken.IsCancellationRequested)
                {
                    return WorkflowSignal.Stop;
                }

                await context.PauseToken.PauseIfRequestedAsync(context.CancellationToken);

                if (context.CancellationToken.IsCancellationRequested || context.StopRequested)
                {
                    return WorkflowSignal.Stop;
                }

                switch (step)
                {
                    case WorkflowCommandStep commandStep:
                        if (await ExecuteWorkflowCommandAsync(commandStep.Command, context, waitForScanCycle) && context.IsScanning)
                        {
                            context.ActionExecutedInScan = true;
                        }
                        if (context.StopRequested)
                        {
                            return WorkflowSignal.Stop;
                        }
                        break;

                    case WorkflowLoopStep loopStep:
                        int iteration = 0;
                        while (!context.CancellationToken.IsCancellationRequested)
                        {
                            await context.PauseToken.PauseIfRequestedAsync(context.CancellationToken);
                            if (context.CancellationToken.IsCancellationRequested) break;

                            if (loopStep.MaxIterations > 0 && iteration >= loopStep.MaxIterations)
                            {
                                break;
                            }
                            var signal = await ExecuteWorkflowStepsAsync(loopStep.Children, context, waitForScanCycle);
                            iteration++;
                            if (signal == WorkflowSignal.Break)
                            {
                                break;
                            }
                            if (signal == WorkflowSignal.Stop)
                            {
                                return WorkflowSignal.Stop;
                            }
                        }
                        if (context.CancellationToken.IsCancellationRequested)
                        {
                            return WorkflowSignal.Stop;
                        }
                        break;

                    case WorkflowScanStep scanStep:
                        if (!await waitForScanCycle(context.PauseToken, context.CancellationToken))
                        {
                            return WorkflowSignal.Stop;
                        }
                        using (var screenMat = context.CurrentScreenMat != null ? context.CurrentScreenMat.Clone() : await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken))
                        {
                            if (screenMat == null || screenMat.IsEmpty)
                            {
                                if (context.CancellationToken.IsCancellationRequested || !context.RecordCaptureResult(false))
                                {
                                    return WorkflowSignal.Stop;
                                }
                                await Task.Delay(1000, context.CancellationToken);
                                return WorkflowSignal.None;
                            }
                            context.RecordCaptureResult(true);
                            context.CurrentScreen = null;
                            context.CurrentScreenMat = screenMat;
                            context.IsScanning = true;
                            context.ActionExecutedInScan = false;
                            try
                            {
                                foreach (var child in scanStep.Children)
                                {
                                    var signal = await ExecuteWorkflowStepsAsync(new[] { child }, context, waitForScanCycle);
                                    if (signal == WorkflowSignal.ContinueLoop)
                                    {
                                        return WorkflowSignal.ContinueLoop;
                                    }
                                    if (signal == WorkflowSignal.Break || signal == WorkflowSignal.Stop)
                                    {
                                        return signal;
                                    }
                                    if (context.ActionExecutedInScan)
                                    {
                                        break;
                                    }
                                }
                            }
                            finally
                            {
                                context.CurrentScreen = null;
                                context.CurrentScreenMat = null;
                                context.IsScanning = false;
                                context.ActionExecutedInScan = false;
                            }
                        }
                        break;

                    case WorkflowIfStep ifStep:
                        if (await EvaluateWorkflowConditionAsync(ifStep.Condition, context))
                        {
                            var previousScanning = context.IsScanning;
                            context.IsScanning = false;
                            try
                            {
                                var signal = await ExecuteWorkflowStepsAsync(ifStep.Children, context, waitForScanCycle);
                                if (signal != WorkflowSignal.None)
                                {
                                    return signal;
                                }
                            }
                            finally
                            {
                                context.IsScanning = previousScanning;
                            }
                            if (previousScanning)
                            {
                                context.ActionExecutedInScan = true;
                            }
                        }
                        break;

                    case WorkflowBreakStep:
                        return WorkflowSignal.Break;

                    case WorkflowContinueStep:
                        return WorkflowSignal.ContinueLoop;
                }
            }
            return WorkflowSignal.None;
        }

        private static async Task<bool> ExecuteWorkflowCommandAsync(
            WorkflowCommand command,
            WorkflowRunContext context,
            Func<PauseTokenSource, CancellationToken, Task<bool>> waitForScanCycle)
        {
            string commandName = command.Name.ToLowerInvariant();
            return commandName switch
            {
                "click" or "click_image" => await ExecuteClickCommandAsync(command, context),
                "until_click" => await ExecuteUntilClickCommandAsync(command, context, waitForScanCycle),
                "tap" => await ExecuteTapCommandAsync(command, context),
                "wait" or "sleep" or "random_wait" or "rand_wait" => await ExecuteWaitCommandAsync(command, context),
                "status" => ExecuteStatusCommand(command, context),
                "log" or "print" => ExecuteLogCommand(command, context),
                "inc" or "count" => ExecuteIncrementCommand(command, context),
                "set_var" or "var" or "let" => ExecuteSetVarCommand(command, context),
                "swipe" => await ExecuteSwipeCommandAsync(command, context),
                "key" or "press_key" => await ExecuteKeyCommandAsync(command, context),
                "text" or "input" => await ExecuteTextCommandAsync(command, context),
                "restart_app" or "relaunch_app" => await ExecuteRestartAppCommandAsync(command, context),
                "mumu_macro" or "run_macro" or "play_macro" => await ExecuteMuMuMacroCommandAsync(command, context),
                "notify" or "telegram" or "discord" => await ExecuteNotifyCommandAsync(command, context),
                "arena_pick_opponent" or "pick_arena_opponent" => await ExecuteArenaPickOpponentCommandAsync(command, context),
                "arena_refresh" => await ExecuteArenaRefreshCommandAsync(command, context),
                "stop" or "exit" => ExecuteStopCommand(command, context),
                _ => throw new WorkflowParseException(command.LineNumber, $"Unsupported command '{command.Name}'.")
            };
        }

        private static bool ExecuteStopCommand(WorkflowCommand command, WorkflowRunContext context)
        {
            string msg = command.Arguments.Count > 0 && command.Arguments[0].Kind == WorkflowValueKind.String
                ? command.Arguments[0].AsString()
                : "Workflow stopped";
            context.Profile.Status = msg;
            context.StopReason = msg;
            context.StopRequested = true;
            AppLogger.LogWarn($"Workflow [{context.WorkflowName}] on [{context.Profile.Name}] stopped: {msg}");
            return false;
        }

        private static bool IsScreenValid(Mat? mat)
        {
            if (mat == null || mat.IsEmpty || mat.Width <= 0 || mat.Height <= 0)
            {
                return false;
            }
            try
            {
                var mean = CvInvoke.Mean(mat);
                double avg = mat.NumberOfChannels >= 3
                    ? (mean.V0 + mean.V1 + mean.V2) / 3.0
                    : mean.V0;
                return avg >= 20.0;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsBuyButtonActive(Mat mat, Point point)
        {
            if (mat == null || mat.IsEmpty) return false;
            try
            {
                int radiusX = 20;
                int radiusY = 15;
                int minX = Math.Max(0, point.X - radiusX);
                int maxX = Math.Min(mat.Width - 1, point.X + radiusX);
                int minY = Math.Max(0, point.Y - radiusY);
                int maxY = Math.Min(mat.Height - 1, point.Y + radiusY);

                if (maxX <= minX || maxY <= minY) return false;

                using var patch = new Mat(mat, new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1));
                using var img = patch.ToImage<Emgu.CV.Structure.Bgr, byte>();
                int greenCount = 0;
                for (int y = 0; y < img.Height; y++)
                {
                    for (int x = 0; x < img.Width; x++)
                    {
                        var pixel = img[y, x];
                        // An active Buy button in Epic Seven has bright vibrant green background (G >= 65, distinctly higher than R and B).
                        // A bought/disabled button ("0/1 Buy") is dark grey/brown and has 0 vibrant green pixels.
                        if (pixel.Green >= 65 && pixel.Green > pixel.Red + 12 && pixel.Green > pixel.Blue + 12)
                        {
                            greenCount++;
                            if (greenCount >= 15) return true;
                        }
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static Point ApplyHumanJitter(Point point, WorkflowCommand command, int defaultJitter = 4)
        {
            // Human-like tap jitter is ENABLED BY DEFAULT!

            // To disable: pass jitter=0 or random=False.

            // To adjust: pass jitter=N (e.g. jitter=8) or jitter_x=N, jitter_y=N.
            if (!GetBooleanKeyword(command, "random", true))
            {
                return point;
            }
            int jitterX = (int)Math.Round(GetNumberKeyword(command, "jitter_x", GetNumberKeyword(command, "jitter", defaultJitter)));
            int jitterY = (int)Math.Round(GetNumberKeyword(command, "jitter_y", GetNumberKeyword(command, "jitter", defaultJitter)));
            if (jitterX <= 0 && jitterY <= 0)
            {
                return point;
            }
            return new Point(
                point.X + Random.Shared.Next(-jitterX, jitterX + 1),
                point.Y + Random.Shared.Next(-jitterY, jitterY + 1));
        }

        private static readonly System.Text.RegularExpressions.Regex ValidPackageNameRegex =
            new(@"^[a-zA-Z][a-zA-Z0-9_]*(\.[a-zA-Z][a-zA-Z0-9_]*)+$", System.Text.RegularExpressions.RegexOptions.Compiled);

        public static async Task ExecuteAdbActionWithRetryAsync(
            WorkflowRunContext context,
            Func<IAdbClient, DeviceData, CancellationToken, Task> action,
            string actionName = "AdbAction",
            int maxRetries = 3)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (context.Profile.Client == null || context.Profile.Device == null)
            {
                return;
            }

            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                try
                {
                    await action(context.Profile.Client, context.Profile.Device, context.CancellationToken);
                    return;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex) when (ScreenCaptureService.IsAdbDisconnectedException(ex) && attempt < maxRetries)
                {
                    AppLogger.LogWarn($"[{context.Profile.Name}] {actionName} attempt {attempt} failed ({ex.Message}), attempting auto-reconnect and retry...");
                    await Task.Delay(150 * attempt, context.CancellationToken);
                    try
                    {
                        await ScreenCaptureService.TryAutoReconnectAsync(context.Profile, context.CancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch { }
                }
            }
        }

        private static async Task PerformHumanClickAsync(WorkflowRunContext context, Point point, WorkflowCommand command)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            if (context.Profile.Client == null || context.Profile.Device == null)
            {
                return;
            }

            // Natural human reflex delay is ENABLED BY DEFAULT (30ms - 80ms)!
            // To customize: min_delay=50, max_delay=120. To disable: human_delay=False.
            if (GetBooleanKeyword(command, "human_delay", true))
            {
                int minDelay = (int)Math.Round(GetNumberKeyword(command, "min_delay", 30));
                int maxDelay = (int)Math.Round(GetNumberKeyword(command, "max_delay", 80));
                if (maxDelay < minDelay) (minDelay, maxDelay) = (maxDelay, minDelay);
                int reflexDelay = Random.Shared.Next(minDelay, maxDelay + 1);
                if (reflexDelay > 0)
                {
                    await Task.Delay(reflexDelay, context.CancellationToken);
                }
            }

            context.CancellationToken.ThrowIfCancellationRequested();
            await ExecuteAdbActionWithRetryAsync(context, (client, dev, ct) => client.ClickAsync(dev, point, ct), $"Click({point.X},{point.Y})");
            context.InvalidateScreen();
        }

        private static async Task<bool> ExecuteClickCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            Mat? ownedMat = null;
            try
            {
                string imageName = GetStringArgument(command, 0, "image");
                string? templatePath = ImageMatchingService.ResolveImagePath(imageName, context.WorkflowName);
                if (string.IsNullOrEmpty(templatePath) || !System.IO.File.Exists(templatePath))
                {
                    context.Profile.Status = $"Click error: Template '{imageName}' not found";
                    return false;
                }

                var region = GetRegionArgument(command);
                double percent = GetNumberKeyword(command, "percent", 0.9);
                bool randomClick = GetBooleanKeyword(command, "random", true);
                Mat? currentMat = context.CurrentScreenMat;
                ImageMatchOutcome outcome;
                if (currentMat != null)
                {
                    outcome = ImageMatchingService.Instance.MatchLocation(currentMat, imageName, region, randomClick, percent, context.WorkflowName, context.Profile.Name, context.CurrentScreenGrayMat);
                }
                else
                {
                    ownedMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken);
                    if (ownedMat == null || ownedMat.IsEmpty)
                    {
                        return false;
                    }
                    currentMat = ownedMat;
                    outcome = ImageMatchingService.Instance.MatchLocation(currentMat, imageName, region, randomClick, percent, context.WorkflowName, context.Profile.Name);
                }

                    if (outcome.Status == ImageMatchStatus.Busy)
                    {
                        context.Profile.Status = $"Busy matching {imageName}";
                        return false;
                    }
                    if (outcome.Status == ImageMatchStatus.Error)
                    {
                        context.Profile.Status = $"Match error {imageName}";
                        return false;
                    }
                    if (outcome.Status != ImageMatchStatus.Found)
                    {
                        return false;
                    }
                    var location = outcome.Location;
                    if (TryGetPointKeyword(command, "offset", out var offsetPoint))
                    {
                        location = new Point(location.X + offsetPoint.X, location.Y + offsetPoint.Y);
                    }

                    int maxRetries = (int)Math.Round(GetNumberKeyword(command, "retry", 1));
                    bool stopOnFail = GetBooleanKeyword(command, "stop_on_fail", false);

                    // Pre-check: If buy button verification is enabled (via retry or stop_on_fail),
                    // check if the item is ALREADY purchased before clicking (e.g. Scrolled item from page 1).
                    if ((maxRetries > 1 || stopOnFail) && currentMat != null && !currentMat.IsEmpty && IsScreenValid(currentMat) && !IsBuyButtonActive(currentMat, location))
                    {
                        if (!context.HasCustomStatus)
                        {
                            context.Profile.Status = $"{imageName} đã mua trước đó, bỏ qua.";
                        }
                        AppLogger.LogInfo($"[{context.Profile.Name}] [{context.WorkflowName}] {imageName} tại ({location.X},{location.Y}) đã mua trước đó (nút không active), bỏ qua không mua lại.");
                        return true;
                    }

                int attempts = 0;
                bool purchaseSucceeded = false;

                while (attempts < maxRetries && !context.CancellationToken.IsCancellationRequested)
                {
                    attempts++;
                    var actualTap = TryGetPointKeyword(command, "tap", out var tapPoint) 
                        ? ApplyHumanJitter(tapPoint, command) 
                        : ApplyHumanJitter(location, command);
                    if (!context.HasCustomStatus)
                    {
                        context.Profile.Status = attempts == 1 
                            ? $"Found {imageName} -> Tap {actualTap.X},{actualTap.Y}"
                            : $"Retrying {imageName} ({attempts}/{maxRetries}) -> Tap {actualTap.X},{actualTap.Y}";
                    }

                    await PerformHumanClickAsync(context, actualTap, command);

                    if (TryGetPointKeyword(command, "then_tap", out var thenTap))
                    {
                        await DelayFromKeywordAsync(command, context, "then_wait", defaultSeconds: 0.8);
                        var jitteredThen = ApplyHumanJitter(thenTap, command);
                        if (!context.HasCustomStatus)
                        {
                            context.Profile.Status = $"Then tap {jitteredThen.X},{jitteredThen.Y}";
                        }
                        await PerformHumanClickAsync(context, jitteredThen, command);
                    }

                    if (context.IsScanning)
                    {
                        context.ActionExecutedInScan = true;
                    }

                    await DelayFromKeywordAsync(command, context, "wait", defaultSeconds: 1.5);

                    if (maxRetries > 1 || stopOnFail)
                    {
                        Mat? verifyMat = null;
                        for (int capAttempt = 0; capAttempt < 3; capAttempt++)
                        {
                            verifyMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken);
                            if (IsScreenValid(verifyMat))
                            {
                                break;
                            }
                            verifyMat?.Dispose();
                            verifyMat = null;
                            if (capAttempt < 2)
                            {
                                await Task.Delay(300, context.CancellationToken);
                            }
                        }

                        using (verifyMat)
                        {
                            if (verifyMat != null && IsScreenValid(verifyMat))
                            {
                                // Verify using base location (anchor of buy button) rather than jittered tap
                                bool buttonStillActive = IsBuyButtonActive(verifyMat, location);
                                if (!buttonStillActive)
                                {
                                    purchaseSucceeded = true;
                                    if (!context.HasCustomStatus)
                                    {
                                        context.Profile.Status = $"Purchased {imageName} successfully!";
                                    }
                                    break;
                                }
                                if (attempts < maxRetries)
                                {
                                    context.Profile.Status = $"Lag/Miss detected on {imageName}. Retrying in 1s ({attempts}/{maxRetries})...";
                                    await Task.Delay(1000, context.CancellationToken);
                                }
                            }
                            else
                            {
                                AppLogger.LogWarn($"[{context.Profile.Name}] [{context.WorkflowName}] Failed to capture valid screen for purchase verification (black screen or capture failure) on {imageName}.");
                                if (attempts < maxRetries)
                                {
                                    context.Profile.Status = $"Black screen/capture failed on {imageName}. Retrying in 1s ({attempts}/{maxRetries})...";
                                    await Task.Delay(1000, context.CancellationToken);
                                }
                            }
                        }
                    }
                    else
                    {
                        purchaseSucceeded = true;
                        break;
                    }
                }

                if (!purchaseSucceeded && stopOnFail)
                {
                    string stopMsg = $"[BẢO VỆ TÀI NGUYÊN] Mua '{imageName}' thất bại sau {maxRetries} lần thử (nghi mạng lag/kẹt)! Đã dừng workflow.";
                    context.Profile.Status = stopMsg;
                    context.StopReason = stopMsg;
                    context.StopRequested = true;
                    AppLogger.LogError($"Workflow [{context.WorkflowName}] on [{context.Profile.Name}] stopped: {stopMsg}");
                    return false;
                }

                if (purchaseSucceeded)
                {
                    string? incTarget = null;
                    if (command.Keywords.TryGetValue("inc", out var incVal) && incVal.Kind == WorkflowValueKind.String)
                    {
                        incTarget = incVal.AsString();
                    }
                    else if (command.Keywords.TryGetValue("count", out var countVal) && countVal.Kind == WorkflowValueKind.String)
                    {
                        incTarget = countVal.AsString();
                    }

                    if (!string.IsNullOrEmpty(incTarget))
                    {
                        double newTotal = context.IncrementVariable(incTarget, 1);
                        AppLogger.LogInfo($"[{context.Profile.Name}] [SecretShop] Mua thành công {imageName}! Tổng {incTarget} = {newTotal}");
                        if (!string.IsNullOrEmpty(context.LastStatusTemplate))
                        {
                            context.Profile.Status = context.InterpolateVariables(context.LastStatusTemplate);
                        }
                    }
                }

                return true;
            }
            catch (Emgu.CV.Util.CvException cvEx)
            {
                AppLogger.LogWarn($"OpenCV click command warning [{context.Profile.Name}]: {cvEx.Message}");
                return false;
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"Click command error [{context.Profile.Name}]: {ex.Message}");
                return false;
            }
            finally
            {
                ownedMat?.Dispose();
            }
        }

        private static async Task<bool> ExecuteUntilClickCommandAsync(
            WorkflowCommand command,
            WorkflowRunContext context,
            Func<PauseTokenSource, CancellationToken, Task<bool>> waitForScanCycle)
        {
            // Invalidate any pre-existing screen cache to ensure live polling from device
            context.InvalidateScreen();

            string imageName = GetStringArgument(command, 0, "image");
            string? templatePath = ImageMatchingService.ResolveImagePath(imageName, context.WorkflowName);
            if (string.IsNullOrEmpty(templatePath) || !System.IO.File.Exists(templatePath))
            {
                context.Profile.Status = $"until_click error: Template '{imageName}' not found";
                return false;
            }

            var region = GetRegionArgument(command);
            double percent = GetNumberKeyword(command, "percent", 0.9);
            bool randomClick = GetBooleanKeyword(command, "random", true);
            double timeoutSeconds = GetNumberKeyword(command, "timeout", 0);
            DateTime startTime = DateTime.UtcNow;

            while (!context.CancellationToken.IsCancellationRequested)
            {
                if (timeoutSeconds > 0 && (DateTime.UtcNow - startTime).TotalSeconds >= timeoutSeconds)
                {
                    context.Profile.Status = $"until_click '{imageName}' timed out after {timeoutSeconds}s";
                    return false;
                }

                if (!await waitForScanCycle(context.PauseToken, context.CancellationToken))
                {
                    return false;
                }
                using var screenMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken);
                if (screenMat == null || screenMat.IsEmpty)
                {
                    if (context.CancellationToken.IsCancellationRequested || !context.RecordCaptureResult(false))
                    {
                        return false;
                    }
                    await Task.Delay(1000, context.CancellationToken);
                    continue;
                }
                context.RecordCaptureResult(true);
                var outcome = ImageMatchingService.Instance.MatchLocation(screenMat, imageName, region, randomClick, percent, context.WorkflowName, context.Profile.Name);
                if (outcome.Status == ImageMatchStatus.Found)
                {
                    var location = outcome.Location;
                    if (TryGetPointKeyword(command, "offset", out var offsetPoint))
                    {
                        location = new Point(location.X + offsetPoint.X, location.Y + offsetPoint.Y);
                    }
                    var actualTap = TryGetPointKeyword(command, "tap", out var tapPoint) ? ApplyHumanJitter(tapPoint, command) : location;
                    if (!context.HasCustomStatus)
                    {
                        context.Profile.Status = $"Found {imageName} -> Tap {actualTap.X},{actualTap.Y}";
                    }
                    await PerformHumanClickAsync(context, actualTap, command);
                    if (TryGetPointKeyword(command, "then_tap", out var thenTap))
                    {
                        await DelayFromKeywordAsync(command, context, "then_wait", defaultSeconds: 0.5);
                        var jitteredThen = ApplyHumanJitter(thenTap, command);
                        if (!context.HasCustomStatus)
                        {
                            context.Profile.Status = $"Then tap {jitteredThen.X},{jitteredThen.Y}";
                        }
                        await PerformHumanClickAsync(context, jitteredThen, command);
                    }
                    context.InvalidateScreen();
                    if (context.IsScanning)
                    {
                        context.ActionExecutedInScan = true;
                    }
                    await DelayFromKeywordAsync(command, context, "wait");
                    return true;
                }
                if (outcome.Status == ImageMatchStatus.Busy)
                {
                    if (!context.HasCustomStatus)
                    {
                        context.Profile.Status = $"Busy matching {imageName}";
                    }
                    await DelayFromKeywordAsync(command, context, "wait");
                    continue;
                }
                if (outcome.Status == ImageMatchStatus.Error)
                {
                    if (!context.HasCustomStatus)
                    {
                        context.Profile.Status = $"Match error {imageName}";
                    }
                    await DelayFromKeywordAsync(command, context, "wait");
                    continue;
                }
                if (TryGetPointKeyword(command, "miss_tap", out var missTap))
                {
                    var jitteredMiss = ApplyHumanJitter(missTap, command);
                    if (!context.HasCustomStatus)
                    {
                        context.Profile.Status = $"Searching {imageName} -> Miss tap {jitteredMiss.X},{jitteredMiss.Y}";
                    }
                    await PerformHumanClickAsync(context, jitteredMiss, command);
                    await DelayFromKeywordAsync(command, context, "miss_wait");
                }
                else
                {
                    if (!context.HasCustomStatus)
                    {
                        context.Profile.Status = $"Searching {imageName}...";
                    }
                    await DelayFromKeywordAsync(command, context, "wait");
                }
            }
            return false;
        }

        private static async Task<bool> ExecuteTapCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            Point point;
            if (command.Arguments.Count >= 2)
            {
                point = new Point(
                    (int)Math.Round(GetNumberArgument(command, 0, "x")),
                    (int)Math.Round(GetNumberArgument(command, 1, "y")));
            }
            else if (command.Arguments.Count == 1 && command.Arguments[0].TryAsPoint(out var parsedPoint))
            {
                point = parsedPoint;
            }
            else if (context.LastFoundPoint.HasValue)
            {
                point = context.LastFoundPoint.Value;
            }
            else
            {
                throw new WorkflowParseException(command.LineNumber, "tap() requires (x, y) coordinates or must follow a successful exists() condition.");
            }

            if (TryGetPointKeyword(command, "offset", out var tapOffset))
            {
                point = new Point(point.X + tapOffset.X, point.Y + tapOffset.Y);
            }

            // Human jitter applied by default (±4 px default, or custom jitter=N, or jitter=0 / random=False to disable)
            point = ApplyHumanJitter(point, command, defaultJitter: 4);
            if (!context.HasCustomStatus)
            {
                context.Profile.Status = $"Tap {point.X},{point.Y}";
            }
            await PerformHumanClickAsync(context, point, command);
            if (TryGetPointKeyword(command, "then_tap", out var thenTap))
            {
                await DelayFromKeywordAsync(command, context, "then_wait", defaultSeconds: 0.5);
                var jitteredThen = ApplyHumanJitter(thenTap, command);
                if (!context.HasCustomStatus)
                {
                    context.Profile.Status = $"Then tap {jitteredThen.X},{jitteredThen.Y}";
                }
                await PerformHumanClickAsync(context, jitteredThen, command);
            }
            if (context.IsScanning)
            {
                context.ActionExecutedInScan = true;
            }
            context.InvalidateScreen();
            await DelayFromKeywordAsync(command, context, "wait");
            return true;
        }

        private static async Task<bool> ExecuteSwipeCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            int x1, y1, x2, y2;
            if (command.Arguments.Count >= 4)
            {
                x1 = (int)Math.Round(GetNumberArgument(command, 0, "x1"));
                y1 = (int)Math.Round(GetNumberArgument(command, 1, "y1"));
                x2 = (int)Math.Round(GetNumberArgument(command, 2, "x2"));
                y2 = (int)Math.Round(GetNumberArgument(command, 3, "y2"));
            }
            else if (command.Arguments.Count == 2 && command.Arguments[0].TryAsPoint(out var p1) && command.Arguments[1].TryAsPoint(out var p2))
            {
                x1 = p1.X; y1 = p1.Y;
                x2 = p2.X; y2 = p2.Y;
            }
            else
            {
                throw new WorkflowParseException(command.LineNumber, "swipe() requires (x1, y1, x2, y2) or two points: swipe((x1,y1), (x2,y2)).");
            }
            if (GetBooleanKeyword(command, "random", true))
            {
                int jitter = (int)Math.Round(GetNumberKeyword(command, "jitter", 3));
                if (jitter > 0)
                {
                    x1 += Random.Shared.Next(-jitter, jitter + 1);
                    y1 += Random.Shared.Next(-jitter, jitter + 1);
                    x2 += Random.Shared.Next(-jitter, jitter + 1);
                    y2 += Random.Shared.Next(-jitter, jitter + 1);
                }
            }
            long speed = (long)Math.Round(GetNumberKeyword(command, "duration", GetNumberKeyword(command, "speed", 300)));
            if (!context.HasCustomStatus)
            {
                context.Profile.Status = $"Swipe ({x1},{y1}) -> ({x2},{y2})";
            }
            if (context.Profile.Client != null && context.Profile.Device != null)
            {
                if (GetBooleanKeyword(command, "human_delay", true))
                {
                    await DelayAsync(TimeSpan.FromMilliseconds(Random.Shared.Next(25, 60)), context.CancellationToken);
                }
                await ExecuteAdbActionWithRetryAsync(context, (client, dev, ct) => client.SwipeAsync(dev, x1, y1, x2, y2, speed, ct), $"Swipe(({x1},{y1})->({x2},{y2}))");
                context.InvalidateScreen();
            }
            if (context.IsScanning)
            {
                context.ActionExecutedInScan = true;
            }
            context.InvalidateScreen();
            await DelayFromKeywordAsync(command, context, "wait");
            return true;
        }

        private static async Task<bool> ExecuteKeyCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            if (command.Arguments.Count == 0)
            {
                throw new WorkflowParseException(command.LineNumber, "key() requires a key name or keycode, e.g. key(\"back\").");
            }
            string keyParam = command.Arguments[0].Kind == WorkflowValueKind.Number
                ? ((int)command.Arguments[0].AsNumber()).ToString(CultureInfo.InvariantCulture)
                : command.Arguments[0].AsString().Trim().ToLowerInvariant();
            string keyCode = keyParam switch
            {
                "back" => "4",
                "home" => "3",
                "app_switch" or "menu" or "recent" => "187",
                "enter" => "66",
                "del" or "backspace" => "67",
                "tab" => "61",
                "escape" => "111",
                "space" => "62",
                "volume_up" => "24",
                "volume_down" => "25",
                "power" => "26",
                _ => keyParam
            };
            context.Profile.Status = $"Key {keyParam} ({keyCode})";
            if (context.Profile.Client != null && context.Profile.Device != null)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                await ExecuteAdbActionWithRetryAsync(context, (client, dev, ct) => client.SendKeyEventAsync(dev, keyCode, ct), $"KeyEvent({keyCode})");
                context.InvalidateScreen();
            }
            if (context.IsScanning)
            {
                context.ActionExecutedInScan = true;
            }
            context.InvalidateScreen();
            await DelayFromKeywordAsync(command, context, "wait");
            return true;
        }

        private static async Task<bool> ExecuteTextCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            if (command.Arguments.Count == 0)
            {
                throw new WorkflowParseException(command.LineNumber, "text() requires a text string, e.g. text(\"my_password\").");
            }
            string textToSend = command.Arguments[0].AsString();
            bool isSecret = GetBooleanKeyword(command, "secret", false) || GetBooleanKeyword(command, "mask", false);
            context.Profile.Status = isSecret ? "Input text: [PROTECTED]" : $"Input text: {textToSend}";

            if (context.Profile.Client != null && context.Profile.Device != null)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                await ExecuteAdbActionWithRetryAsync(context, (client, dev, ct) => client.SendTextAsync(dev, textToSend, ct), $"SendText");
                context.InvalidateScreen();
            }
            if (context.IsScanning)
            {
                context.ActionExecutedInScan = true;
            }
            context.InvalidateScreen();
            await DelayFromKeywordAsync(command, context, "wait");
            return true;
        }

        private static async Task<bool> ExecuteRestartAppCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            if (command.Arguments.Count == 0)
            {
                throw new WorkflowParseException(command.LineNumber, "restart_app() requires a package name, e.g. restart_app(\"com.example.game\").");
            }
            string packageName = command.Arguments[0].AsString().Trim();
            if (!ValidPackageNameRegex.IsMatch(packageName))
            {
                throw new WorkflowParseException(command.LineNumber, $"Invalid Android package name format: '{packageName}'.");
            }
            context.Profile.Status = $"Restarting {packageName}...";
            if (context.Profile.Client != null && context.Profile.Device != null)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var receiver = new AdvancedSharpAdbClient.ConsoleOutputReceiver();
                    await ExecuteAdbActionWithRetryAsync(context, (client, dev, ct) => client.ExecuteRemoteCommandAsync($"am force-stop {packageName}", dev, receiver, ct), $"RestartApp.ForceStop({packageName})");
                    await Task.Delay(1000, context.CancellationToken);
                    await ExecuteAdbActionWithRetryAsync(context, (client, dev, ct) => client.ExecuteRemoteCommandAsync($"monkey -p {packageName} -c android.intent.category.LAUNCHER 1", dev, receiver, ct), $"RestartApp.Launch({packageName})");
                }
                catch (Exception ex)
                {
                    AppLogger.LogWarn($"restart_app error [{context.Profile.Name}]: {ex.Message}");
                }
                context.InvalidateScreen();
            }
            if (context.IsScanning)
            {
                context.ActionExecutedInScan = true;
            }
            await DelayFromKeywordAsync(command, context, "wait", defaultSeconds: 3);
            return true;
        }

        private static async Task<bool> ExecuteMuMuMacroCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            if (command.Arguments.Count == 0)
            {
                throw new WorkflowParseException(command.LineNumber, "mumu_macro() requires a macro name, e.g. mumu_macro(\"farm_gold\").");
            }
            string macroName = command.Arguments[0].AsString().Trim();
            double speed = GetNumberKeyword(command, "speed", 1.0);
            bool randomJitter = GetBooleanKeyword(command, "random", true);
            int jitter = (int)Math.Round(GetNumberKeyword(command, "jitter", 3));
            bool useNative = GetBooleanKeyword(command, "native", false);

            bool success;
            if (useNative && context.Profile.DeviceType == "MuMu Player")
            {
                context.Profile.Status = $"Running native MuMu macro: {macroName}...";
                success = MuMuMacroService.RunMuMuMacroNative(context.Profile.Index, macroName);
            }
            else
            {
                success = await MuMuMacroService.Instance.ReplayMacroAsync(
                    context.Profile,
                    macroName,
                    speed: speed,
                    humanJitter: randomJitter,
                    defaultJitter: jitter,
                    cancellationToken: context.CancellationToken);
            }

            context.InvalidateScreen();

            if (context.IsScanning)
            {
                context.ActionExecutedInScan = true;
            }
            await DelayFromKeywordAsync(command, context, "wait");
            return success;
        }

        private static async Task<bool> ExecuteNotifyCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            string message = GetStringArgument(command, 0, "message");
            AppLogger.LogInfo($"[{context.Profile.Name}] Notification: {message}");
            _ = Task.Run(() => NotificationService.Instance.NotifyAsync(message, context.Profile.Name));
            await DelayFromKeywordAsync(command, context, "wait");
            return true;
        }

        private static async Task<bool> ExecuteArenaPickOpponentCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            string strategy = (command.Arguments.Count > 0 &&
                (command.Arguments[0].Kind == WorkflowValueKind.String || command.Arguments[0].Kind == WorkflowValueKind.Identifier)
                ? (command.Arguments[0].Kind == WorkflowValueKind.String ? command.Arguments[0].AsString() : command.Arguments[0].Text)
                : GetStringKeyword(command, "strategy", "weakest")) ?? "weakest";

            string layout = GetStringKeyword(command, "layout", "vertical");

            Point? customChallengeTap = TryGetPointKeyword(command, "challenge_tap", out var challengePoint)
                ? challengePoint
                : null;

            bool autoChallenge = GetBooleanKeyword(command, "challenge", true);
            double selectWait = GetNumberKeyword(command, "select_wait", 0.8);
            double timeoutSeconds = GetNumberKeyword(command, "timeout", 15.0);

            context.Profile.Status = "Arena: Waiting for Arena lobby...";

            Mat? screenMat = null;
            var startTime = DateTime.UtcNow;

            while (true)
            {
                context.CancellationToken.ThrowIfCancellationRequested();

                if (context.CurrentScreenMat != null)
                {
                    screenMat = context.CurrentScreenMat.Clone();
                }
                else
                {
                    screenMat?.Dispose();
                    screenMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken);
                }

                if (screenMat != null && !screenMat.IsEmpty && ArenaOpponentService.IsArenaLobby(screenMat))
                {
                    break;
                }

                if ((DateTime.UtcNow - startTime).TotalSeconds >= timeoutSeconds)
                {
                    AppLogger.LogWarn($"[Arena] [{context.Profile.Name}] Timed out waiting for Arena lobby ({timeoutSeconds}s).");
                    break;
                }
                
                context.Profile.Status = "Arena: Waiting for Arena lobby...";
                if (TryGetPointKeyword(command, "miss_tap", out var missTap))
                {
                    var jitteredMiss = ApplyHumanJitter(missTap, command);
                    await PerformHumanClickAsync(context, jitteredMiss, command);
                    await DelayFromKeywordAsync(command, context, "miss_wait", defaultSeconds: 1.0);
                }
                else
                {
                    await Task.Delay(800, context.CancellationToken);
                }
            }

            try
            {
                if (screenMat == null || screenMat.IsEmpty || !ArenaOpponentService.IsArenaLobby(screenMat))
                {
                    string msg = $"Arena: Không tìm thấy sảnh Arena (quá thời gian chờ {timeoutSeconds:F0}s), dừng thao tác";
                    context.Profile.Status = msg;
                    AppLogger.LogWarn($"[Arena] [{context.Profile.Name}] {msg}");
                    return false;
                }

                bool refreshIfLost = GetBooleanKeyword(command, "refresh_if_lost", true);
                Point refreshTap = TryGetPointKeyword(command, "refresh_tap", out var customRefresh)
                    ? customRefresh
                    : ArenaOpponentService.GetScaledRefreshPoint(screenMat.Width, screenMat.Height);

                bool hasRetryButton = false;
                var retryOutcome = ImageMatchingService.Instance.MatchLocation(screenMat, "arenaretry", WorkflowSearchRegion.Auto, false, 0.75, context.WorkflowName, context.Profile.Name);
                if (retryOutcome.Status == ImageMatchStatus.Found)
                {
                    hasRetryButton = true;
                    context.ArenaNeedRefresh = true;
                    context.SetVariable("arena_lost", 1);
                }

                if (refreshIfLost && (context.ArenaNeedRefresh || context.GetVariable("arena_lost") > 0 || hasRetryButton))
                {
                    AppLogger.LogInfo($"[Arena] [{context.Profile.Name}] Phát hiện thua trận trước đó (cờ thua={context.ArenaNeedRefresh} hoặc nút Retry={hasRetryButton}) -> Tiến hành làm mới (Refresh) danh sách đối thủ tại ({refreshTap.X}, {refreshTap.Y}).");
                    context.Profile.Status = "Arena: Làm mới danh sách đối thủ...";

                    var jitteredRefresh = ApplyHumanJitter(refreshTap, command, defaultJitter: 4);
                    await PerformHumanClickAsync(context, jitteredRefresh, command);

                    await Task.Delay(1000, context.CancellationToken);

                    using (var confirmMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken))
                    {
                        if (confirmMat != null && !confirmMat.IsEmpty)
                        {
                            var confirmOutcome = ImageMatchingService.Instance.MatchLocation(confirmMat, "confirm", WorkflowSearchRegion.Auto, false, 0.75, context.WorkflowName, context.Profile.Name);
                            if (confirmOutcome.Status == ImageMatchStatus.Found)
                            {
                                AppLogger.LogInfo($"[Arena] [{context.Profile.Name}] Phát hiện popup xác nhận làm mới -> Nhấn Xác nhận tại ({confirmOutcome.Location.X}, {confirmOutcome.Location.Y}).");
                                var confirmTap = ApplyHumanJitter(confirmOutcome.Location, command, defaultJitter: 4);
                                await PerformHumanClickAsync(context, confirmTap, command);
                                await Task.Delay(1200, context.CancellationToken);
                            }
                        }
                    }

                    context.ArenaNeedRefresh = false;
                    context.SetVariable("arena_lost", 0);
                    context.InvalidateScreen();
                    screenMat.Dispose();
                    screenMat = null;

                    screenMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken);
                    if (screenMat == null || screenMat.IsEmpty)
                    {
                        string msg = "Arena: Chụp lại màn hình sau khi làm mới thất bại.";
                        context.Profile.Status = msg;
                        AppLogger.LogWarn($"[Arena] [{context.Profile.Name}] {msg}");
                        return false;
                    }
                }

                var evalResult = ArenaOpponentService.EvaluateOpponents(screenMat, strategy, layout, customChallengeTap);
                var picked = evalResult.Opponents[evalResult.BestIndex - 1];

                AppLogger.LogInfo($"[Arena] [{context.Profile.Name}] Opponents: Top({evalResult.Opponents[0].HeroCount}H, {evalResult.Opponents[0].ThreatScore:F0}), Mid({evalResult.Opponents[1].HeroCount}H, {evalResult.Opponents[1].ThreatScore:F0}), Bot({evalResult.Opponents[2].HeroCount}H, {evalResult.Opponents[2].ThreatScore:F0}) -> Picked Opponent {evalResult.BestIndex} ({picked.Name}, Heroes: {picked.HeroCount}, Threat: {picked.ThreatScore:F1}) -> Challenge");

                // 1. Tap selected card
                var cardTap = ApplyHumanJitter(evalResult.TapPoint, command, defaultJitter: 4);
                context.Profile.Status = $"Arena: Select Opponent {evalResult.BestIndex} -> Tap {cardTap.X},{cardTap.Y}";
                await PerformHumanClickAsync(context, cardTap, command);

                // 2. Wait for selection highlight
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(0.1, selectWait)), context.CancellationToken);

                // 2.1 Kiểm tra: Nếu sau khi chọn thẻ đối thủ, nút ở dưới lại là "Retry" (nghĩa là đã từng thua đối thủ này)
                if (refreshIfLost && context.CurrentScreenMat == null)
                {
                    using var cardCheckMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken);
                    if (cardCheckMat != null && !cardCheckMat.IsEmpty)
                    {
                        var cardRetry = ImageMatchingService.Instance.MatchLocation(cardCheckMat, "arenaretry", WorkflowSearchRegion.Auto, false, 0.75, context.WorkflowName, context.Profile.Name);
                        if (cardRetry.Status == ImageMatchStatus.Found)
                        {
                            AppLogger.LogWarn($"[Arena] [{context.Profile.Name}] Thẻ đối thủ vừa chọn ({picked.Name}) có nút Retry (đã thua trước đó) -> Hủy Challenge, tiến hành làm mới đối thủ ngay!");
                            context.Profile.Status = "Arena: Đối thủ cũ đã thua -> Làm mới đối thủ...";
                            var jitteredRefresh = ApplyHumanJitter(refreshTap, command, defaultJitter: 4);
                            await PerformHumanClickAsync(context, jitteredRefresh, command);
                            await Task.Delay(1000, context.CancellationToken);
                            using var confirmMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken);
                            if (confirmMat != null && !confirmMat.IsEmpty)
                            {
                                var confirmOutcome = ImageMatchingService.Instance.MatchLocation(confirmMat, "confirm", WorkflowSearchRegion.Auto, false, 0.75, context.WorkflowName, context.Profile.Name);
                                if (confirmOutcome.Status == ImageMatchStatus.Found)
                                {
                                    await PerformHumanClickAsync(context, confirmOutcome.Location, command);
                                    await Task.Delay(1200, context.CancellationToken);
                                }
                            }
                            context.ArenaNeedRefresh = false;
                            context.SetVariable("arena_lost", 0);
                            return true;
                        }
                    }
                }

                // 3. Tap Challenge button
                if (autoChallenge && evalResult.ChallengePoint != Point.Empty)
                {
                    var challengeTap = ApplyHumanJitter(evalResult.ChallengePoint, command, defaultJitter: 4);
                    context.Profile.Status = $"Arena: Tap Challenge {challengeTap.X},{challengeTap.Y}";
                    await PerformHumanClickAsync(context, challengeTap, command);

                    // Sau khi tap Challenge/Retry, nếu trong vòng 1-2 giây xuất hiện popup cancel (Victory Point Suspension)
                    // tự động click cancel để thoát popup, sau đó kích hoạt flow refresh đối thủ
                    if (context.CurrentScreenMat == null)
                    {
                        await Task.Delay(1000, context.CancellationToken);
                    }

                    using (var checkMat = context.CurrentScreenMat != null
                        ? context.CurrentScreenMat.Clone()
                        : await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken))
                    {
                        if (checkMat != null && !checkMat.IsEmpty)
                        {
                            var cancelOutcome = ImageMatchingService.Instance.MatchLocation(checkMat, "cancel", WorkflowSearchRegion.Auto, false, 0.75, context.WorkflowName, context.Profile.Name);
                            if (cancelOutcome.Status == ImageMatchStatus.Found)
                            {
                                AppLogger.LogWarn($"[Arena] [{context.Profile.Name}] Phát hiện popup cancel (Victory Point Suspension) sau khi tap Challenge -> Tự động click Cancel và kích hoạt Refresh đối thủ.");
                                context.ArenaNeedRefresh = true;
                                context.SetVariable("arena_lost", 1);

                                var cancelTap = ApplyHumanJitter(cancelOutcome.Location, command, defaultJitter: 4);
                                await PerformHumanClickAsync(context, cancelTap, command);
                                await Task.Delay(1000, context.CancellationToken);

                                refreshTap = TryGetPointKeyword(command, "refresh_tap", out var customRefreshPoint)
                                    ? customRefreshPoint
                                    : ArenaOpponentService.GetScaledRefreshPoint(checkMat.Width, checkMat.Height);

                                AppLogger.LogInfo($"[Arena] [{context.Profile.Name}] Tiến hành làm mới (Refresh) danh sách đối thủ tại ({refreshTap.X}, {refreshTap.Y}).");
                                context.Profile.Status = "Arena: Làm mới danh sách đối thủ...";

                                var jitteredRefresh = ApplyHumanJitter(refreshTap, command, defaultJitter: 4);
                                await PerformHumanClickAsync(context, jitteredRefresh, command);
                                await Task.Delay(1000, context.CancellationToken);

                                using (var confirmMat = context.CurrentScreenMat != null
                                    ? context.CurrentScreenMat.Clone()
                                    : await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken))
                                {
                                    if (confirmMat != null && !confirmMat.IsEmpty)
                                    {
                                        var confirmOutcome = ImageMatchingService.Instance.MatchLocation(confirmMat, "confirm", WorkflowSearchRegion.Auto, false, 0.75, context.WorkflowName, context.Profile.Name);
                                        if (confirmOutcome.Status == ImageMatchStatus.Found)
                                        {
                                            AppLogger.LogInfo($"[Arena] [{context.Profile.Name}] Phát hiện popup xác nhận làm mới -> Nhấn Xác nhận tại ({confirmOutcome.Location.X}, {confirmOutcome.Location.Y}).");
                                            var confirmTap = ApplyHumanJitter(confirmOutcome.Location, command, defaultJitter: 4);
                                            await PerformHumanClickAsync(context, confirmTap, command);
                                            await Task.Delay(1200, context.CancellationToken);
                                        }
                                    }
                                }

                                context.ArenaNeedRefresh = false;
                                context.SetVariable("arena_lost", 0);
                            }
                        }
                    }
                }

                context.InvalidateScreen();

                if (context.IsScanning)
                {
                    context.ActionExecutedInScan = true;
                }

                // 4. Wait for screen transition
                await DelayFromKeywordAsync(command, context, "wait", defaultSeconds: 2.0);
                return true;
            }
            finally
            {
                screenMat?.Dispose();
            }
        }

        private static async Task<bool> ExecuteArenaRefreshCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            Point refreshTap;
            if (TryGetPointKeyword(command, "refresh_tap", out var customRefresh))
            {
                refreshTap = customRefresh;
            }
            else if (TryGetPointKeyword(command, "tap", out var customTap))
            {
                refreshTap = customTap;
            }
            else
            {
                int w = context.CurrentScreenMat?.Width ?? 1600;
                int h = context.CurrentScreenMat?.Height ?? 900;
                refreshTap = ArenaOpponentService.GetScaledRefreshPoint(w, h);
            }

            AppLogger.LogInfo($"[Arena] [{context.Profile.Name}] Thực hiện làm mới (Refresh) danh sách đối thủ tại ({refreshTap.X}, {refreshTap.Y}).");
            context.Profile.Status = "Arena: Làm mới danh sách đối thủ...";

            var jitteredRefresh = ApplyHumanJitter(refreshTap, command, defaultJitter: 4);
            await PerformHumanClickAsync(context, jitteredRefresh, command);

            await Task.Delay(1000, context.CancellationToken);

            using (var confirmMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken))
            {
                if (confirmMat != null && !confirmMat.IsEmpty)
                {
                    var confirmOutcome = ImageMatchingService.Instance.MatchLocation(confirmMat, "confirm", WorkflowSearchRegion.Auto, false, 0.8, context.WorkflowName, context.Profile.Name);
                    if (confirmOutcome.Status == ImageMatchStatus.Found)
                    {
                        AppLogger.LogInfo($"[Arena] [{context.Profile.Name}] Phát hiện popup xác nhận làm mới -> Nhấn Xác nhận tại ({confirmOutcome.Location.X}, {confirmOutcome.Location.Y}).");
                        var confirmTap = ApplyHumanJitter(confirmOutcome.Location, command, defaultJitter: 4);
                        await PerformHumanClickAsync(context, confirmTap, command);
                        await Task.Delay(1500, context.CancellationToken);
                    }
                }
            }

            context.ArenaNeedRefresh = false;
            context.SetVariable("arena_lost", 0);
            context.InvalidateScreen();

            if (context.IsScanning)
            {
                context.ActionExecutedInScan = true;
            }

            await DelayFromKeywordAsync(command, context, "wait", defaultSeconds: 1.0);
            return true;
        }

        private static async Task<bool> ExecuteWaitCommandAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            double seconds;
            if (command.Arguments.Count >= 2)
            {
                double minSec = command.Arguments[0].AsNumber();
                double maxSec = command.Arguments[1].AsNumber();
                if (maxSec < minSec) (minSec, maxSec) = (maxSec, minSec);
                seconds = Math.Round(minSec + (Random.Shared.NextDouble() * (maxSec - minSec)), 2);
                if (!context.HasCustomStatus && seconds > 1.0)
                {
                    context.Profile.Status = $"Wait rand {seconds}s ({minSec}-{maxSec})";
                }
            }
            else
            {
                seconds = GetNumberArgument(command, 0, "seconds");
                if (!context.HasCustomStatus && seconds > 1.0)
                {
                    context.Profile.Status = $"Wait {seconds}s";
                }
            }
            return await DelayAsync(TimeSpan.FromSeconds(seconds), context.CancellationToken);
        }

        private static bool ExecuteStatusCommand(WorkflowCommand command, WorkflowRunContext context)
        {
            string status = GetStringArgument(command, 0, "status");
            context.HasCustomStatus = true;
            context.LastStatusTemplate = status;
            context.Profile.Status = context.InterpolateVariables(status);
            return true;
        }

        private static bool ExecuteLogCommand(WorkflowCommand command, WorkflowRunContext context)
        {
            string message = GetStringArgument(command, 0, "message");
            string interpolated = context.InterpolateVariables(message);
            AppLogger.LogInfo($"[{context.Profile.Name}] {interpolated}");
            if (!context.HasCustomStatus)
            {
                context.Profile.Status = interpolated;
            }
            return true;
        }

        private static bool ExecuteIncrementCommand(WorkflowCommand command, WorkflowRunContext context)
        {
            string varName = GetStringArgument(command, 0, "variable");
            double amount = GetNumberKeyword(command, "by", 1);
            if (command.Arguments.Count > 1 && command.Arguments[1].Kind == WorkflowValueKind.Number)
            {
                amount = command.Arguments[1].AsNumber();
            }
            context.IncrementVariable(varName, amount);
            if (!string.IsNullOrEmpty(context.LastStatusTemplate))
            {
                context.Profile.Status = context.InterpolateVariables(context.LastStatusTemplate);
            }
            return true;
        }

        private static bool ExecuteSetVarCommand(WorkflowCommand command, WorkflowRunContext context)
        {
            string varName = GetStringArgument(command, 0, "variable");
            double val = GetNumberArgument(command, 1, "value");
            context.SetVariable(varName, val);
            if (!string.IsNullOrEmpty(context.LastStatusTemplate))
            {
                context.Profile.Status = context.InterpolateVariables(context.LastStatusTemplate);
            }
            return true;
        }

        private enum ConditionMatchResult
        {
            Found,
            NotFound,
            Busy,
            Error
        }

        private static async Task<bool> EvaluateWorkflowConditionAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            bool isNotExists = string.Equals(command.Name, "not_exists", StringComparison.OrdinalIgnoreCase);
            bool isExists = string.Equals(command.Name, "exists", StringComparison.OrdinalIgnoreCase);
            if (!isExists && !isNotExists)
            {
                throw new WorkflowParseException(command.LineNumber, "Only exists(...) and not_exists(...) conditions are supported.");
            }

            var (result, loc) = await EvaluateConditionCoreAsync(command, context);
            if (result == ConditionMatchResult.Error || result == ConditionMatchResult.Busy)
            {
                return false;
            }

            if (result == ConditionMatchResult.Found)
            {
                context.LastFoundPoint = loc;
                return isExists;
            }
            else
            {
                return isNotExists;
            }
        }

        private static async Task<(ConditionMatchResult Result, Point Location)> EvaluateConditionCoreAsync(WorkflowCommand command, WorkflowRunContext context)
        {
            try
            {
                string imageName = GetStringArgument(command, 0, "image");
                var region = GetRegionArgument(command);
                double percent = GetNumberKeyword(command, "percent", 0.9);

                string? templatePath = ImageMatchingService.ResolveImagePath(imageName, context.WorkflowName);
                if (string.IsNullOrEmpty(templatePath) || !System.IO.File.Exists(templatePath))
                {
                    context.Profile.Status = $"Template '{imageName}' not found";
                    return (ConditionMatchResult.Error, Point.Empty);
                }

                ImageMatchOutcome outcome;
                if (context.CurrentScreenMat != null)
                {
                    outcome = ImageMatchingService.Instance.MatchLocation(context.CurrentScreenMat, imageName, region, false, percent, context.WorkflowName, context.Profile.Name, context.CurrentScreenGrayMat);
                }
                else
                {
                    using var ownedMat = await ScreenCaptureService.CaptureScreenMatAsync(context.Profile, context.CancellationToken);
                    if (ownedMat == null || ownedMat.IsEmpty)
                    {
                        context.Profile.Status = "Screen capture failed";
                        return (ConditionMatchResult.Error, Point.Empty);
                    }
                    outcome = ImageMatchingService.Instance.MatchLocation(ownedMat, imageName, region, false, percent, context.WorkflowName, context.Profile.Name);
                }

                if (outcome.Status == ImageMatchStatus.Busy)
                {
                    context.Profile.Status = $"Busy matching {imageName}";
                    return (ConditionMatchResult.Busy, Point.Empty);
                }
                if (outcome.Status == ImageMatchStatus.Error)
                {
                    context.Profile.Status = $"Match error {imageName}";
                    return (ConditionMatchResult.Error, Point.Empty);
                }
                if (outcome.Status == ImageMatchStatus.Found)
                {
                    if (imageName.Equals("taptoretry", StringComparison.OrdinalIgnoreCase) || imageName.Equals("defeat", StringComparison.OrdinalIgnoreCase))
                    {
                        context.ArenaNeedRefresh = true;
                        context.SetVariable("arena_lost", 1);
                        AppLogger.LogInfo($"[Arena] [{context.Profile.Name}] Phát hiện màn hình kết thúc thua ({imageName}) -> Đã đánh dấu ArenaNeedRefresh = true.");
                    }
                    else if (imageName.Equals("cancel", StringComparison.OrdinalIgnoreCase))
                    {
                        context.ArenaNeedRefresh = true;
                        context.SetVariable("arena_lost", 1);
                        AppLogger.LogInfo($"[Arena] [{context.Profile.Name}] Phát hiện popup cancel (Victory Point Suspension) -> Tự động bật cờ ArenaNeedRefresh.");
                    }

                    context.Profile.Status = $"Found {imageName} ({outcome.Location.X},{outcome.Location.Y})";
                    return (ConditionMatchResult.Found, outcome.Location);
                }

                return (ConditionMatchResult.NotFound, Point.Empty);
            }
            catch (Emgu.CV.Util.CvException cvEx)
            {
                AppLogger.LogWarn($"OpenCV condition check warning [{context.Profile.Name}]: {cvEx.Message}");
                context.Profile.Status = $"Condition check error: {cvEx.Message}";
                return (ConditionMatchResult.Error, Point.Empty);
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"Condition check error [{context.Profile.Name}]: {ex.Message}");
                context.Profile.Status = $"Condition check error: {ex.Message}";
                return (ConditionMatchResult.Error, Point.Empty);
            }
        }

        private static string GetStringArgument(WorkflowCommand command, int index, string name)
        {
            if (command.Arguments.Count <= index)
            {
                throw new WorkflowParseException(command.LineNumber, $"Command '{command.Name}' missing argument '{name}'.");
            }
            return command.Arguments[index].AsString();
        }

        private static double GetNumberArgument(WorkflowCommand command, int index, string name)
        {
            if (command.Arguments.Count <= index)
            {
                throw new WorkflowParseException(command.LineNumber, $"Command '{command.Name}' missing numeric argument '{name}'.");
            }
            return command.Arguments[index].AsNumber();
        }

        private static WorkflowSearchRegion GetRegionArgument(WorkflowCommand command)
        {
            if (!command.Keywords.TryGetValue("region", out var value))
            {
                return WorkflowSearchRegion.Auto;
            }
            if (value.TryAsRectangle(out var rect))
            {
                return WorkflowSearchRegion.Custom(rect);
            }
            if (value.Kind is WorkflowValueKind.String or WorkflowValueKind.Identifier)
            {
                string text = value.AsString().Trim().ToLowerInvariant();
                return text switch
                {
                    "auto" => WorkflowSearchRegion.Auto,
                    "full" => WorkflowSearchRegion.Full,
                    _ => throw new WorkflowParseException(command.LineNumber, $"Invalid region mode '{value.AsString()}'. Use auto, full, or (x1, y1, x2, y2).")
                };
            }
            throw new WorkflowParseException(command.LineNumber, "Region must be 'auto', 'full', or a tuple (x1, y1, x2, y2).");
        }

        private static bool TryGetPointKeyword(WorkflowCommand command, string keyword, out Point point)
        {
            if (command.Keywords.TryGetValue(keyword, out var value) && value.TryAsPoint(out point))
            {
                return true;
            }
            point = Point.Empty;
            return false;
        }

        private static double GetNumberKeyword(WorkflowCommand command, string keyword, double defaultValue)
        {
            if (command.Keywords.TryGetValue(keyword, out var value) && value.Kind == WorkflowValueKind.Number)
            {
                return value.AsNumber();
            }
            return defaultValue;
        }

        private static string GetStringKeyword(WorkflowCommand command, string keyword, string defaultValue)
        {
            if (command.Keywords.TryGetValue(keyword, out var value))
            {
                if (value.Kind == WorkflowValueKind.String)
                {
                    return value.AsString() ?? defaultValue;
                }
                if (value.Kind == WorkflowValueKind.Identifier)
                {
                    return value.Text ?? defaultValue;
                }
            }
            return defaultValue;
        }

        private static bool GetBooleanKeyword(WorkflowCommand command, string keyword, bool defaultValue)
        {
            if (command.Keywords.TryGetValue(keyword, out var value))
            {
                if (value.Kind == WorkflowValueKind.Identifier)
                {
                    if (string.Equals(value.Text, "true", StringComparison.OrdinalIgnoreCase)) return true;
                    if (string.Equals(value.Text, "false", StringComparison.OrdinalIgnoreCase)) return false;
                }
            }
            return defaultValue;
        }

        private static async Task DelayFromKeywordAsync(WorkflowCommand command, WorkflowRunContext context, string keyword, double defaultSeconds = 0)
        {
            double seconds = defaultSeconds;
            if (command.Keywords.TryGetValue(keyword, out var value) && value.Kind == WorkflowValueKind.Number)
            {
                seconds = value.AsNumber();
            }
            if (seconds > 0)
            {
                await DelayAsync(TimeSpan.FromSeconds(seconds), context.CancellationToken);
            }
        }

        private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(delay, cancellationToken);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }
    }
}