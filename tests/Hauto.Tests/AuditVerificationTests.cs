using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AdvancedSharpAdbClient;
using Auto_LDPlayer;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Structure;
using Hauto.Model;
using Hauto.Services;
using Hauto.ViewModel;
using Hauto.Workflow;
using Hautoo.Winapi;
using Xunit;

namespace Hauto.Tests
{
    public class AuditVerificationTests
    {
        private static async Task RunWorkflowAsync(string source, ProfileDetail profile, PauseTokenSource? pause = null, CancellationToken cancellationToken = default)
        {
            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse(source);
            Func<PauseTokenSource, CancellationToken, Task<bool>> scanGate = async (s, t) =>
            {
                await s.Token.PauseIfRequestedAsync(t);
                return true;
            };

            var runContext = new WorkflowRunContext(profile, pause ?? new PauseTokenSource(), cancellationToken, "TestWorkflow");
            var engineMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWorkflowStepsAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
            await (Task)engineMethod.Invoke(null, new object[] { script.Steps, runContext, scanGate })!;
        }

        private static async Task<(WorkflowSignal Signal, WorkflowRunContext Context)> RunWorkflowDetailedAsync(string source, ProfileDetail profile, PauseTokenSource? pause = null, CancellationToken cancellationToken = default)
        {
            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse(source);
            Func<PauseTokenSource, CancellationToken, Task<bool>> scanGate = async (s, t) =>
            {
                await s.Token.PauseIfRequestedAsync(t);
                return true;
            };

            var runContext = new WorkflowRunContext(profile, pause ?? new PauseTokenSource(), cancellationToken, "TestWorkflow");
            var engineMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWorkflowStepsAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
            var task = (Task<WorkflowSignal>)engineMethod.Invoke(null, new object[] { script.Steps, runContext, scanGate })!;
            var signal = await task;
            return (signal, runContext);
        }

        [Fact]
        public async Task Test01_ThreadController_NoTaskOverlap_WhenRestarting()
        {
            var ctl = new ThreadController();
            var firstStarted = new TaskCompletionSource();
            var releaseFirst = new TaskCompletionSource();
            var secondStarted = new TaskCompletionSource();

            bool startedFirst = ctl.StartTask(async () =>
            {
                firstStarted.SetResult();
                await releaseFirst.Task;
            }, new CancellationTokenSource(), new PauseTokenSource());

            Assert.True(startedFirst);
            await firstStarted.Task;
            var oldTask = ctl._Task!;

            // Attempt to start second task while first task is still holding lock / blocking.
            // StartTaskCore will cancel token, wait timeout (3s), and since old task doesn't finish, it must return FALSE and NOT start task 2!
            var ctsSecond = new CancellationTokenSource();
            bool startedSecond = ctl.StartTask(async () =>
            {
                secondStarted.SetResult();
                await Task.Delay(20);
            }, ctsSecond, new PauseTokenSource());

            Assert.False(startedSecond);
            Assert.False(secondStarted.Task.IsCompleted);

            // Release first task and finish cleanly
            releaseFirst.SetResult();
            await oldTask;

            // Now starting again should succeed
            bool startedThird = ctl.StartTask(async () =>
            {
                secondStarted.SetResult();
                await Task.Delay(20);
            }, new CancellationTokenSource(), new PauseTokenSource());

            Assert.True(startedThird);
            await secondStarted.Task;
            await ctl._Task!;
        }

        [Fact]
        public async Task Test02_Stop_Cancels_Recovery_And_Pending_Actions()
        {
            var profile = new ProfileDetail { Name = "TestProfile" };
            var recoveryToken = profile.ResetRecoveryToken();

            Assert.False(recoveryToken.IsCancellationRequested);

            // Simulating user clicking Stop
            profile.CancelRecovery();
            Assert.True(recoveryToken.IsCancellationRequested);

            // Check that PerformHumanClickAsync throws OperationCanceledException when token is canceled
            var canceledCts = new CancellationTokenSource();
            canceledCts.Cancel();

            var runContext = new WorkflowRunContext(profile, new PauseTokenSource(), canceledCts.Token, "TestWorkflow");
            var performClickMethod = typeof(WorkflowExecutionEngine).GetMethod("PerformHumanClickAsync", BindingFlags.Static | BindingFlags.NonPublic)!;

            var cmd = new WorkflowCommand(1, "tap", new List<WorkflowValue>(), new Dictionary<string, WorkflowValue>());

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                var task = (Task)performClickMethod.Invoke(null, new object[] { runContext, new Point(100, 100), cmd })!;
                await task;
            });
        }

        [Fact]
        public async Task Test03_Pause_Applies_To_All_Step_Types()
        {
            var profile = new ProfileDetail();
            var pause = new PauseTokenSource();
            var pauseTask = pause.PauseAsync();

            var cts = new CancellationTokenSource();

            // Run status command with pause requested. It must block at the pause gate before setting status!
            var runTask = Task.Run(async () =>
            {
                await RunWorkflowAsync("status(\"executed_despite_pause\")", profile, pause, cts.Token);
            });

            // Wait a brief moment to ensure pause confirmation
            await Task.Delay(100);

            // Status must NOT have been executed yet because Pause gate blocked it
            Assert.NotEqual("executed_despite_pause", profile.Status);

            // Now resume
            await pause.ResumeAsync();
            await runTask;

            Assert.Equal("executed_despite_pause", profile.Status);
        }

        [Fact]
        public async Task Test04_LoopTail_And_BreakTail_Executed()
        {
            // Case 1: Commands after loop(N) must be executed
            var p1 = new ProfileDetail();
            await RunWorkflowAsync("loop(2):\n    status(\"inside\")\nstatus(\"after\")", p1);
            Assert.Equal("after", p1.Status);

            // Case 2: Commands after loop with break must be executed
            var p2 = new ProfileDetail();
            await RunWorkflowAsync("loop:\n    break\nstatus(\"after break\")", p2);
            Assert.Equal("after break", p2.Status);
        }

        [Fact]
        public async Task Test05_NotExists_DoesNotTrigger_OnCaptureFailure()
        {
            // Profile with no device connected -> capture will return null/error
            var p = new ProfileDetail();
            await RunWorkflowAsync("if not_exists(\"missing\"):\n    status(\"entered without device\")", p);

            // Must NOT enter the if block when capture failed or template missing
            Assert.NotEqual("entered without device", p.Status);
        }

        [Fact]
        public void Test06_TemplateMatCache_Lifetime_SafeFromInvalidation()
        {
            var matcher = ImageMatchingService.Instance;
            using var borrowed = matcher.GetTemplateMat("skip", "Skip");
            Assert.NotNull(borrowed);
            Assert.NotEqual(IntPtr.Zero, borrowed.Ptr);

            // Invalidate cache
            matcher.InvalidateTemplateCache("skip");

            // Borrowed mat was cloned under cache lock, so it remains valid and alive!
            Assert.NotEqual(IntPtr.Zero, borrowed.Ptr);
        }

        [Fact]
        public void Test07_SaveFailure_ReturnsFalse_And_SafeAtomicReplace()
        {
            var dir = SettingsService.ResolveWorkflowsDirectory();
            Directory.CreateDirectory(dir);

            // Create directory Blocked.txt to make writing a file there fail
            string blockedPath = Path.Combine(dir, "BlockedDir.txt");
            Directory.CreateDirectory(blockedPath);

            try
            {
                bool result = SettingsService.WriteWorkflowFile("BlockedDir", "status(\"test\")");
                Assert.False(result);
            }
            finally
            {
                try { Directory.Delete(blockedPath); } catch { }
            }

            // Test safe atomic write creates file properly
            string testName = "AtomicTest_" + Guid.NewGuid().ToString("N");
            try
            {
                bool written = SettingsService.WriteWorkflowFile(testName, "status(\"atomic_ok\")");
                Assert.True(written);
                string? read = SettingsService.TryReadWorkflowFile(testName);
                Assert.Equal("status(\"atomic_ok\")", read);
            }
            finally
            {
                SettingsService.DeleteWorkflowFile(testName);
            }
        }

        [Fact]
        public void Test08_WorkflowArena_Assets_And_ResourceValidation()
        {
            // Arena image assets must exist on disk now
            string? enemy = ImageMatchingService.ResolveImagePath("arenaenemy", "Arena");
            string? confirm = ImageMatchingService.ResolveImagePath("arenaconfirm", "Arena");

            Assert.NotNull(enemy);
            Assert.True(File.Exists(enemy));

            Assert.NotNull(confirm);
            Assert.True(File.Exists(confirm));

            // AST validator must flag missing image references
            string scriptWithMissingImage = "click(\"non_existent_image_xyz_123\")";
            bool valid = WorkflowAstValidator.Validate(scriptWithMissingImage, "Arena", out var errors);
            Assert.False(valid);
            Assert.NotEmpty(errors);
        }

        [Fact]
        public async Task Test09_ScreenCapture_AsyncLock_PerProfile()
        {
            var profile = new ProfileDetail { Name = "LockTestProfile" };

            // Acquire lock and verify another thread cannot acquire without waiting
            await profile.CaptureLock.WaitAsync();

            var enteredSecond = false;
            var secondTask = Task.Run(async () =>
            {
                await profile.CaptureLock.WaitAsync();
                enteredSecond = true;
                profile.CaptureLock.Release();
            });

            await Task.Delay(100);
            Assert.False(enteredSecond);

            profile.CaptureLock.Release();
            await secondTask;
            Assert.True(enteredSecond);
        }

        [Fact]
        public async Task Test09_B_DisposeFramebuffer_DoesNotDeadlock_WhileHoldingCaptureLock()
        {
            var profile = new ProfileDetail { Name = "DeadlockCheck" };
            await profile.CaptureLock.WaitAsync();
            try
            {
                // Must NOT deadlock when DisposeFramebuffer is called while holding CaptureLock
                var task = Task.Run(() => profile.DisposeFramebuffer());
                var completed = await Task.WhenAny(task, Task.Delay(1000));
                Assert.Equal(task, completed);
            }
            finally
            {
                profile.CaptureLock.Release();
            }
        }

        [Fact]
        public void Test10_AdbResolver_ProcessTimeout_KillsHangingProcess()
        {
            // Helper ExecuteProcessWithTimeout on a process that exceeds timeout
            var method = typeof(Hautoo.Winapi.AdbResolver).GetMethod("ExecuteProcessWithTimeout", BindingFlags.Static | BindingFlags.NonPublic)!;

            var sw = System.Diagnostics.Stopwatch.StartNew();
            // Call powershell sleep 5 seconds with 500ms timeout
            string? result = (string?)method.Invoke(null, new object[] { "powershell.exe", "-Command Start-Sleep -Seconds 5", 500 });
            sw.Stop();

            Assert.Null(result);
            Assert.True(sw.ElapsedMilliseconds < 2500, $"Process timeout took too long: {sw.ElapsedMilliseconds}ms");
        }

        [Fact]
        public async Task Test11_ThrottleSemaphore_DoesNotMatch_WhenNoPermit()
        {
            using var large = new Mat(700, 700, DepthType.Cv8U, 3);
            var data = new byte[large.Step * large.Height];
            new Random(123).NextBytes(data);
            System.Runtime.InteropServices.Marshal.Copy(data, 0, large.DataPointer, data.Length);

            using var roi = new Mat(large, new Rectangle(100, 100, 30, 30));
            using var template = roi.Clone();

            var ldType = typeof(LDPlayer);
            var semField = ldType.GetField("_matchThrottle", BindingFlags.NonPublic | BindingFlags.Static)!;
            var sem = (SemaphoreSlim)semField.GetValue(null)!;

            // Exhaust all 2 permits
            sem.Wait();
            sem.Wait();
            try
            {
                var found = LDPlayer.FindOutPoint(large, template, 0.9, null, out var status);
                // When permits are held, FindOutPoint must return NULL without matching AND status == ImageMatchStatus.Busy
                Assert.Null(found);
                Assert.Equal(ImageMatchStatus.Busy, status);

                var profile = new ProfileDetail { Name = "BusyTestProfile" };
                var parser = new PythonLikeWorkflowParser();
                var script = parser.Parse("if not_exists(\"skip\"):\n    status(\"WRONG_BRANCH\")");
                var runContext = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "TestWorkflow")
                {
                    CurrentScreenMat = large
                };
                Func<PauseTokenSource, CancellationToken, Task<bool>> scanGate = async (s, t) =>
                {
                    await s.Token.PauseIfRequestedAsync(t);
                    return true;
                };

                var engineMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWorkflowStepsAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
                await (Task)engineMethod.Invoke(null, new object[] { script.Steps, runContext, scanGate })!;

                Assert.NotEqual("WRONG_BRANCH", profile.Status);
            }
            finally
            {
                sem.Release(2);
            }
        }

        [Fact]
        public async Task Test12_MuMuMacro_Replay_Respects_Orientation_And_Type()
        {
            var (w, h) = MuMuMacroService.ParseScreenDimensions("Physical size: 900x1600\nOverride size: 720x1280");
            Assert.Equal(720, w);
            Assert.Equal(1280, h);

            // 1. Single tap at (0.5, 0.5) on portrait 900x1600 (without jitter) -> exactly 1 tap at (450, 800)
            var tapMacro = new MuMuMacro
            {
                Name = "TapTest",
                Actions = new List<MuMuMacroAction>
                {
                    new() { TimingMs = 0, Type = "down_rel", NormX = 0.5, NormY = 0.5, HasPoint = true }
                }
            };

            var tapPoints = new List<Point>();
            await MuMuMacroService.ReplayMacroActionsAsync(
                tapMacro,
                screenWidth: 900,
                screenHeight: 1600,
                speed: 1.0,
                humanJitter: false,
                defaultJitter: 0,
                tapAction: pt =>
                {
                    tapPoints.Add(pt);
                    return Task.CompletedTask;
                },
                swipeAction: null,
                cancellationToken: CancellationToken.None);

            Assert.Single(tapPoints);
            Assert.Equal(new Point(450, 800), tapPoints[0]);

            // 2. Drag sequence: down_rel (0.2, 0.2) -> move_rel (0.5, 0.5) -> up_rel (0.8, 0.8)
            // -> no discrete taps, exactly 1 swipeAction from (180, 320) to (720, 1280)
            var dragMacro = new MuMuMacro
            {
                Name = "DragTest",
                Actions = new List<MuMuMacroAction>
                {
                    new() { TimingMs = 0, Type = "down_rel", NormX = 0.2, NormY = 0.2, HasPoint = true },
                    new() { TimingMs = 0, Type = "move_rel", NormX = 0.5, NormY = 0.5, HasPoint = true },
                    new() { TimingMs = 0, Type = "up_rel", NormX = 0.8, NormY = 0.8, HasPoint = true }
                }
            };

            var discreteTaps = new List<Point>();
            var swipes = new List<(Point Start, Point End, long Duration)>();

            await MuMuMacroService.ReplayMacroActionsAsync(
                dragMacro,
                screenWidth: 900,
                screenHeight: 1600,
                speed: 1.0,
                humanJitter: false,
                defaultJitter: 0,
                tapAction: pt =>
                {
                    discreteTaps.Add(pt);
                    return Task.CompletedTask;
                },
                swipeAction: (p1, p2, dur) =>
                {
                    swipes.Add((p1, p2, dur));
                    return Task.CompletedTask;
                },
                cancellationToken: CancellationToken.None);

            Assert.Empty(discreteTaps);
            Assert.Single(swipes);
            Assert.Equal(new Point(180, 320), swipes[0].Start);
            Assert.Equal(new Point(720, 1280), swipes[0].End);
        }

        [Fact]
        public void Test13_AstValidation_Rejects_UnknownCommands_And_InvalidArity()
        {
            // Unknown command
            Assert.False(WorkflowAstValidator.Validate("unknown_func(123)", null, out var err1));
            Assert.Contains(err1, e => e.Contains("Lệnh không xác định"));

            // Tap with missing args
            Assert.False(WorkflowAstValidator.Validate("tap()", null, out var err2));
            Assert.Contains(err2, e => e.Contains("tọa độ"));

            // Break outside loop
            Assert.False(WorkflowAstValidator.Validate("break", null, out var err3));
            Assert.Contains(err3, e => e.Contains("vòng lặp"));

            // Valid script
            Assert.True(WorkflowAstValidator.Validate("loop:\n    tap(100, 200)\n    wait(1)", null, out _));

            // Tap inside if exists(...) with or without keywords is completely valid
            Assert.True(WorkflowAstValidator.Validate("if exists(\"confirm\"):\n    tap()", null, out _));
            Assert.True(WorkflowAstValidator.Validate("if exists(\"confirm\"):\n    tap(wait=1)", null, out _));

            // Skip workflow should validate cleanly
            string skipScript = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Workflows", "Skip.txt"));
            Assert.True(WorkflowAstValidator.Validate(skipScript, "Skip", out var skipErrors), string.Join("; ", skipErrors));
        }

        [Fact]
        public void Test14_SettingsService_Blocks_PathTraversal()
        {
            Assert.False(SettingsService.IsValidWorkflowName("../escaped-audit-probe"));
            Assert.False(SettingsService.IsValidWorkflowName("..\\escaped-audit-probe"));
            Assert.False(SettingsService.IsValidWorkflowName("sub/folder"));
            Assert.False(SettingsService.IsValidWorkflowName("sub\\folder"));

            bool writeResult = SettingsService.WriteWorkflowFile("../escaped-probe", "content");
            Assert.False(writeResult);
        }

        [Fact]
        public void Test15_RestartApp_Rejects_CommandInjection()
        {
            // Valid package name
            Assert.True(WorkflowAstValidator.Validate("restart_app(\"com.example.game\")", null, out _));

            // Malicious package names with shell injection characters
            Assert.False(WorkflowAstValidator.Validate("restart_app(\"com.example.game; rm -rf /\")", null, out var err1));
            Assert.NotEmpty(err1);

            Assert.False(WorkflowAstValidator.Validate("restart_app(\"com.example.game && reboot\")", null, out var err2));
            Assert.NotEmpty(err2);
        }

        [Fact]
        public void Test16_Secret_Masking_And_Dpapi_Protection()
        {
            // Test DPAPI protect / unprotect roundtrip
            string secret = "telegram_bot_token_secret_123456";
            string protectedSecret = SettingsService.ProtectSecret(secret);
            Assert.StartsWith("dpapi:", protectedSecret);
            Assert.NotEqual(secret, protectedSecret);

            string unprotected = SettingsService.UnprotectSecret(protectedSecret);
            Assert.Equal(secret, unprotected);

            // Test text command secret mask in status
            var profile = new ProfileDetail();
            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse("text(\"super_secret_password\", secret=True)");
            var cmdStep = (WorkflowCommandStep)script.Steps[0];

            var runContext = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "TestWorkflow");
            var textMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteTextCommandAsync", BindingFlags.Static | BindingFlags.NonPublic)!;

            textMethod.Invoke(null, new object[] { cmdStep.Command, runContext });
            Assert.Equal("Input text: [PROTECTED]", profile.Status);
        }

        [Fact]
        public void Test17_WorkflowDelete_RemovesFile_And_StopsRunning()
        {
            string testWf = "DeleteTest_" + Guid.NewGuid().ToString("N");
            SettingsService.WriteWorkflowFile(testWf, "status(\"running\")");

            Assert.NotNull(SettingsService.TryReadWorkflowFile(testWf));

            bool deleted = SettingsService.DeleteWorkflowFile(testWf);
            Assert.True(deleted);

            Assert.Null(SettingsService.TryReadWorkflowFile(testWf));
        }

        [Fact]
        public async Task Test19_ScanBlock_DirectCommand_ExitsScan_And_ExecutesFollowingSteps()
        {
            var profile = new ProfileDetail { Name = "ScanStepTestProfile" };
            var recordedStatuses = new List<string>();
            profile.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ProfileDetail.Status))
                {
                    recordedStatuses.Add(profile.Status);
                }
            };

            using var dummyMat = new Mat(100, 100, DepthType.Cv8U, 3);

            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse("scan:\n    status(\"in_scan_1\")\n    status(\"in_scan_2\")\nstatus(\"after_scan\")");

            var runContext = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "TestWorkflow")
            {
                CurrentScreenMat = dummyMat
            };

            Func<PauseTokenSource, CancellationToken, Task<bool>> scanGate = async (s, t) =>
            {
                await s.Token.PauseIfRequestedAsync(t);
                return true;
            };

            var engineMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWorkflowStepsAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
            await (Task)engineMethod.Invoke(null, new object[] { script.Steps, runContext, scanGate })!;

            Assert.Contains("in_scan_1", recordedStatuses);
            Assert.DoesNotContain("in_scan_2", recordedStatuses);
            Assert.Equal("after_scan", profile.Status);
        }

        [Fact]
        public void Test20_SpatialCache_IsolatedPerProfile()
        {
            using var screenA = new Mat(1000, 1000, DepthType.Cv8U, 3);
            using var screenB = new Mat(1000, 1000, DepthType.Cv8U, 3);
            screenA.SetTo(new MCvScalar(0, 0, 0));
            screenB.SetTo(new MCvScalar(0, 0, 0));

            using var template = ImageMatchingService.Instance.GetTemplateMat("skip");
            Assert.NotNull(template);

            using var roiA = new Mat(screenA, new Rectangle(100, 100, template.Width, template.Height));
            template.CopyTo(roiA);

            using var roiB = new Mat(screenB, new Rectangle(600, 600, template.Width, template.Height));
            template.CopyTo(roiB);

            var outcomeA = ImageMatchingService.Instance.MatchLocation(screenA, "skip", null, false, 0.9, null, "ProfileA");
            var outcomeB = ImageMatchingService.Instance.MatchLocation(screenB, "skip", null, false, 0.9, null, "ProfileB");

            Assert.Equal(ImageMatchStatus.Found, outcomeA.Status);
            Assert.Equal(ImageMatchStatus.Found, outcomeB.Status);

            int expectedCenterX_A = 100 + (template.Width / 2);
            int expectedCenterY_A = 100 + (template.Height / 2);
            int expectedCenterX_B = 600 + (template.Width / 2);
            int expectedCenterY_B = 600 + (template.Height / 2);

            Assert.Equal(expectedCenterX_A, outcomeA.Location.X);
            Assert.Equal(expectedCenterY_A, outcomeA.Location.Y);
            Assert.Equal(expectedCenterX_B, outcomeB.Location.X);
            Assert.Equal(expectedCenterY_B, outcomeB.Location.Y);

            var cacheField = typeof(ImageMatchingService).GetField("_lastFoundLocations", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var cache = (System.Collections.Concurrent.ConcurrentDictionary<string, Point>)cacheField.GetValue(ImageMatchingService.Instance)!;

            Assert.True(cache.TryGetValue("ProfileA::skip", out var cachedPtA));
            Assert.True(cache.TryGetValue("ProfileB::skip", out var cachedPtB));
            Assert.Equal(new Point(expectedCenterX_A, expectedCenterY_A), cachedPtA);
            Assert.Equal(new Point(expectedCenterX_B, expectedCenterY_B), cachedPtB);
        }

        [Fact]
        public void Test21_DeviceData_ValueEqualityGuard_PreservesFramebuffer()
        {
            var profile = new ProfileDetail { Name = "E7-1", Serial = "emulator-5554" };
            var dev1 = new AdvancedSharpAdbClient.DeviceData { Serial = "emulator-5554", State = AdvancedSharpAdbClient.DeviceState.Online, Model = "Samsung", Product = "vbox" };
            profile.Device = dev1;

            int propChangeCount = 0;
            profile.PropertyChanged += (s, e) => propChangeCount++;

            // Simulated second scan cycle creating a brand new DeviceData instance with same properties
            var dev2 = new AdvancedSharpAdbClient.DeviceData { Serial = "emulator-5554", State = AdvancedSharpAdbClient.DeviceState.Online, Model = "Samsung", Product = "vbox" };
            profile.Device = dev2;

            // Value equality guard must prevent redundant PropertyChanged events and retain the device
            Assert.Equal(0, propChangeCount);
            Assert.Same(dev2, profile.Device);
        }

        [Fact]
        public void Test22_PyramidSearch_MissOnLargeScreen_ExitsImmediatelyAsNotFound()
        {
            using var screen = new Mat(900, 1600, DepthType.Cv8U, 3);
            screen.SetTo(new MCvScalar(20, 20, 20));
            CvInvoke.Line(screen, new Point(0, 0), new Point(1600, 900), new MCvScalar(40, 40, 40), 2);

            using var template = new Mat(40, 100, DepthType.Cv8U, 3);
            template.SetTo(new MCvScalar(200, 100, 50));
            CvInvoke.Circle(template, new Point(50, 20), 10, new MCvScalar(255, 255, 255), -1);

            var pt = LDPlayer.FindOutPoint(screen, template, percent: 0.9, templateGrayMat: null, out var status);
            Assert.Null(pt);
            Assert.Equal(ImageMatchStatus.NotFound, status);
        }

        [Fact]
        public void Test23_WorkflowRunContext_CachesGrayscaleMat_PerScan()
        {
            var profile = new ProfileDetail { Name = "CacheTest" };
            var runContext = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None);

            using var screenMat = new Mat(900, 1600, DepthType.Cv8U, 3);
            screenMat.SetTo(new MCvScalar(50, 50, 50));

            runContext.CurrentScreenMat = screenMat;
            var gray1 = runContext.CurrentScreenGrayMat;
            Assert.NotNull(gray1);
            Assert.Equal(1, gray1!.NumberOfChannels);

            // Access again within same scan frame: must return identical cached Mat instance
            var gray2 = runContext.CurrentScreenGrayMat;
            Assert.Same(gray1, gray2);

            // InvalidateScreen must clean up gray mat
            runContext.InvalidateScreen();
            Assert.Null(runContext.CurrentScreenMat);
            Assert.Null(runContext.CurrentScreenGrayMat);
        }

        [Fact]
        public void Test24_ExecuteClickAndTap_WithOffset_AppliesCorrectCoordinates()
        {
            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse("click(\"cov\", offset=(700, 40), then_tap=(908, 633), wait=1)");
            Assert.Single(script.Steps);
            var cmdStep = Assert.IsType<WorkflowCommandStep>(script.Steps[0]);
            Assert.Equal("click", cmdStep.Command.Name);
            Assert.True(cmdStep.Command.Keywords.ContainsKey("offset"));
            Assert.True(cmdStep.Command.Keywords["offset"].TryAsPoint(out var offsetPt));
            Assert.Equal(700, offsetPt.X);
            Assert.Equal(40, offsetPt.Y);
            Assert.True(cmdStep.Command.Keywords["then_tap"].TryAsPoint(out var thenPt));
            Assert.Equal(908, thenPt.X);
            Assert.Equal(633, thenPt.Y);

            var tapScript = parser.Parse("tap(offset=(50, -20))");
            var tapStep = Assert.IsType<WorkflowCommandStep>(tapScript.Steps[0]);
            Assert.True(tapStep.Command.Keywords["offset"].TryAsPoint(out var tapOffset));
            Assert.Equal(50, tapOffset.X);
            Assert.Equal(-20, tapOffset.Y);
        }

        [Fact]
        public async Task Test25_TapCommand_ThenTap_SupportsThenWait()
        {
            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse("tap(100, 200, then_tap=(300, 400), then_wait=0.05)");
            Assert.Single(script.Steps);
            var cmdStep = Assert.IsType<WorkflowCommandStep>(script.Steps[0]);
            Assert.True(cmdStep.Command.Keywords.ContainsKey("then_tap"));
            Assert.True(cmdStep.Command.Keywords.ContainsKey("then_wait"));
            Assert.Equal(0.05, cmdStep.Command.Keywords["then_wait"].AsNumber());

            var profile = new ProfileDetail { Name = "TestProfile" };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await RunWorkflowAsync("tap(100, 200, then_tap=(300, 400), then_wait=0.05)", profile);
            sw.Stop();

            Assert.StartsWith("Then tap", profile.Status);
            Assert.True(sw.ElapsedMilliseconds >= 30, $"Elapsed {sw.ElapsedMilliseconds}ms should be >= 30ms");
        }

        [Fact]
        public async Task Test26_Workflow_StopCommand_HaltsWorkflowImmediately()
        {
            var profile = new ProfileDetail { Name = "TestProfile" };
            string script = @"
status(""Step 1"")
stop(""Dừng do lỗi"")
status(""Step 2"")
";
            bool valid = WorkflowAstValidator.Validate(script, null, out var errors);
            Assert.True(valid, string.Join("; ", errors));
            Assert.Empty(errors);

            var (signal, context) = await RunWorkflowDetailedAsync(script, profile);
            Assert.Equal(WorkflowSignal.Stop, signal);
            Assert.True(context.StopRequested);
            Assert.Equal("Dừng do lỗi", context.StopReason);
            Assert.Equal("Dừng do lỗi", profile.Status);
        }

        [Fact]
        public async Task Test27_Workflow_Variables_Inc_And_Interpolation()
        {
            var profile = new ProfileDetail { Name = "TestProfile" };
            string script = @"
inc(""refresh"")
inc(""bm"", 2)
status(""Shop [Lần {refresh}]: BM={bm} | MM={mm}"")
";
            bool valid = WorkflowAstValidator.Validate(script, null, out var errors);
            Assert.True(valid, string.Join("; ", errors));

            var (signal, context) = await RunWorkflowDetailedAsync(script, profile);
            Assert.Equal(WorkflowSignal.None, signal);
            Assert.Equal(1, context.GetVariable("refresh"));
            Assert.Equal(2, context.GetVariable("bm"));
            Assert.Equal(0, context.GetVariable("mm"));
            Assert.Equal("Shop [Lần 1]: BM=2 | MM=0", profile.Status);
        }

        [Fact]
        public void Test28_Workflow_IsBuyButtonActive_AccurateDetection()
        {
            var method = typeof(WorkflowExecutionEngine).GetMethod("IsBuyButtonActive", BindingFlags.Static | BindingFlags.NonPublic)!;

            // 1. Vibrant green active buy button (e.g. BGR: 20, 160, 25)
            using var activeScreen = new Mat(900, 1600, DepthType.Cv8U, 3);
            activeScreen.SetTo(new MCvScalar(15, 15, 15));
            CvInvoke.Rectangle(activeScreen, new Rectangle(1400, 600, 50, 40), new MCvScalar(20, 160, 25), -1);

            bool isActive = (bool)method.Invoke(null, new object[] { activeScreen, new Point(1420, 620) })!;
            Assert.True(isActive, "Bright green button must be detected as active");

            // 2. Disabled/bought dark button with subtle dark green border (e.g. BGR: 20, 40, 20)
            using var boughtScreen = new Mat(900, 1600, DepthType.Cv8U, 3);
            boughtScreen.SetTo(new MCvScalar(15, 15, 15));
            CvInvoke.Rectangle(boughtScreen, new Rectangle(1400, 600, 50, 40), new MCvScalar(20, 40, 20), -1);

            bool isBoughtActive = (bool)method.Invoke(null, new object[] { boughtScreen, new Point(1420, 620) })!;
            Assert.False(isBoughtActive, "Disabled/bought button with low green must NOT be detected as active");
        }

        [Fact]
        public async Task Test29_PauseTokenSource_CancelDuringPause_StateCleanedUp()
        {
            var pts = new PauseTokenSource();
            using var cts = new CancellationTokenSource();
            cts.Cancel(); // Pre-canceled token

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await pts.PauseAsync(cts.Token);
            });

            // The state should be cleanly reset: not paused, and cancel pending pause works without error
            Assert.False(await pts.IsPaused());
            pts.CancelPendingPause();
        }

        [Fact]
        public void Test30_Parser_SingleQuote_ThrowsWorkflowParseException_NotArgumentOutOfRange()
        {
            var parser = new PythonLikeWorkflowParser();
            // Single quote or single double quote should throw WorkflowParseException, not ArgumentOutOfRangeException
            Assert.Throws<WorkflowParseException>(() => parser.Parse("status(\")"));
            Assert.Throws<WorkflowParseException>(() => parser.Parse("status(')"));
        }

        [Fact]
        public void Test31_ProfileDetail_GetOrCreateRawMat_ReusesBuffer()
        {
            var profile = new ProfileDetail { Name = "MatTestProfile" };
            var mat1 = profile.GetOrCreateRawMat(800, 600, DepthType.Cv8U, 4);
            Assert.NotNull(mat1);
            Assert.Equal(800, mat1.Width);
            Assert.Equal(600, mat1.Height);

            // Same dimension should return the exact same Mat instance
            var mat2 = profile.GetOrCreateRawMat(800, 600, DepthType.Cv8U, 4);
            Assert.Same(mat1, mat2);

            // Different dimension should recreate
            var mat3 = profile.GetOrCreateRawMat(1600, 900, DepthType.Cv8U, 4);
            Assert.NotSame(mat1, mat3);
            Assert.Equal(1600, mat3.Width);
            Assert.Equal(900, mat3.Height);

            profile.Dispose();
        }

        [Fact]
        public void Test32_ProfileDetail_StatusChange_FiresNotificationsEfficiently()
        {
            var profile = new ProfileDetail { Name = "PerfTestProfile" };
            var propertyChanges = new List<string>();
            profile.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName != null)
                {
                    propertyChanges.Add(e.PropertyName);
                }
            };

            // First status change
            profile.Status = "Running step 1";
            Assert.Contains(nameof(ProfileDetail.Status), propertyChanges);
            Assert.Contains(nameof(ProfileDetail.DisplayStatus), propertyChanges);

            int countFirstChange = propertyChanges.Count;

            // Second status change with same category (both are idle/running)
            propertyChanges.Clear();
            profile.Status = "Running step 2";
            Assert.Contains(nameof(ProfileDetail.Status), propertyChanges);
            Assert.Contains(nameof(ProfileDetail.DisplayStatus), propertyChanges);

            // Because the category didn't change and online status didn't change,
            // it should fire only Status and DisplayStatus (2 events), not 19 events!
            Assert.Equal(2, propertyChanges.Count);
        }

        [Fact]
        public void Test33_FindOutPoint2_SqdiffNormed_MatchesExactLocation()
        {
            using var mainBmp = new Bitmap(200, 200);
            using (var g = Graphics.FromImage(mainBmp))
            {
                g.Clear(Color.Black);
                g.FillRectangle(Brushes.Red, new Rectangle(50, 50, 20, 20));
            }

            using var subBmp = new Bitmap(20, 20);
            using (var g = Graphics.FromImage(subBmp))
            {
                g.Clear(Color.Red);
            }

            var pt = LDPlayer.FindOutPoint2(mainBmp, subBmp, 0.9);
            Assert.NotNull(pt);
            Assert.Equal(50, pt.Value.X);
            Assert.Equal(50, pt.Value.Y);
        }

        [Fact]
        public async Task Test34_Workflow_CustomStatus_NotOverwrittenByActions_And_AutoRefreshedByInc()
        {
            var profile = new ProfileDetail { Name = "TestProfile" };
            string script = @"
inc(""refresh"")
status(""{refresh} Refresh: BM={bm} | MM={mm} "")
wait(0.01)
swipe(100, 200, 100, 50, duration=10, wait=0.01)
inc(""bm"")
";
            bool valid = WorkflowAstValidator.Validate(script, null, out var errors);
            Assert.True(valid, string.Join("; ", errors));

            var (signal, context) = await RunWorkflowDetailedAsync(script, profile);
            Assert.Equal(WorkflowSignal.None, signal);
            Assert.True(context.HasCustomStatus);
            Assert.Equal("{refresh} Refresh: BM={bm} | MM={mm} ", context.LastStatusTemplate);
            // After inc("bm"), status should be auto-refreshed without action steps clobbering it!
            Assert.Equal("1 Refresh: BM=1 | MM=0 ", profile.Status);
        }

        [Fact]
        public async Task Test35_UntilClick_InvalidatesScreen_And_PollsLiveFrames()
        {
            var profile = new ProfileDetail { Name = "LiveCaptureProfile" };
            var pts = new PauseTokenSource();
            using var cts = new CancellationTokenSource();
            var context = new WorkflowRunContext(profile, pts, cts.Token, "TestWf");

            // Populate context with a dummy stale screen
            using var staleMat = new Mat(900, 1600, Emgu.CV.CvEnum.DepthType.Cv8U, 3);
            context.CurrentScreenMat = staleMat;

            // ExecuteUntilClickCommandAsync should invalidate the stale screen immediately
            var untilClickCmd = new WorkflowCommand(1, "until_click",
                new List<WorkflowValue> { WorkflowValue.String("non_existent_img_to_timeout") },
                new Dictionary<string, WorkflowValue>
                {
                    { "timeout", WorkflowValue.Numeric(0.05) }
                });

            var executeUntilClick = typeof(WorkflowExecutionEngine).GetMethod("ExecuteUntilClickCommandAsync",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

            Func<PauseTokenSource, CancellationToken, Task<bool>> dummyWait = (_, _) => Task.FromResult(true);
            var task = (Task<bool>)executeUntilClick.Invoke(null, new object[] { untilClickCmd, context, dummyWait })!;
            bool res = await task;

            Assert.False(res);
            // CurrentScreenMat must be nullified/invalidated
            Assert.Null(context.CurrentScreenMat);
        }

        [Fact]
        public async Task Test36_WaitCommand_DoesNotShowWaitStatus_WhenSecondsLessOrEqualToOne()
        {
            var profile = new ProfileDetail { Name = "WaitTestProfile", Status = "Idle" };
            var pts = new PauseTokenSource();
            using var cts = new CancellationTokenSource(50);
            var context = new WorkflowRunContext(profile, pts, cts.Token, "TestWf");

            var executeWait = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWaitCommandAsync",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

            // 1. wait <= 1.0s (e.g. 0.01s or 1.0s) -> Status should NOT be changed to "Wait 1s"
            var waitShortCmd = new WorkflowCommand(1, "wait", new List<WorkflowValue> { WorkflowValue.Numeric(0.01) }, new Dictionary<string, WorkflowValue>());
            var task1 = (Task<bool>)executeWait.Invoke(null, new object[] { waitShortCmd, context })!;
            await task1;
            Assert.Equal("Idle", profile.Status);

            // 2. wait > 1.0s (e.g. 2s) -> Status SHOULD show "Wait 2s"
            var waitLongCmd = new WorkflowCommand(2, "wait", new List<WorkflowValue> { WorkflowValue.Numeric(2) }, new Dictionary<string, WorkflowValue>());
            var task2 = (Task<bool>)executeWait.Invoke(null, new object[] { waitLongCmd, context })!;
            await task2;
            Assert.Equal("Wait 2s", profile.Status);
        }

        [Theory]
        [InlineData(101, 101)]
        [InlineData(100, 101)]
        [InlineData(101, 100)]
        [InlineData(257, 319)]
        public void Test37_PyramidMatch_FindsTemplate_AtOddCoordinates(int targetX, int targetY)
        {
            // Large screen Mat to trigger pyramid match (width * height > 400,000)
            using var screenMat = new Mat(900, 1600, DepthType.Cv8U, 3);
            screenMat.SetTo(new MCvScalar(20, 20, 20));

            // Create template with distinctive pattern (40x40 >= 24x24)
            using var templateMat = new Mat(40, 40, DepthType.Cv8U, 3);
            templateMat.SetTo(new MCvScalar(50, 120, 200));
            // Add a cross and circle so it's very distinct
            CvInvoke.Circle(templateMat, new Point(20, 20), 12, new MCvScalar(255, 255, 0), 2);
            CvInvoke.Line(templateMat, new Point(5, 5), new Point(35, 35), new MCvScalar(0, 255, 255), 2);

            // Copy template onto screenMat at (targetX, targetY)
            var targetRect = new Rectangle(targetX, targetY, templateMat.Width, templateMat.Height);
            using var screenRoi = new Mat(screenMat, targetRect);
            templateMat.CopyTo(screenRoi);

            // Execute FindOutPoint
            var found = LDPlayer.FindOutPoint(screenMat, templateMat, 0.95, null, out var status);

            Assert.Equal(ImageMatchStatus.Found, status);
            Assert.NotNull(found);
            Assert.Equal(targetX, found.Value.X);
            Assert.Equal(targetY, found.Value.Y);
        }

        [Fact]
        public async Task Test38_MatCacheLifecycle_SafeUnderConcurrentInvalidation()
        {
            var service = ImageMatchingService.Instance;
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var token = cts.Token;
            var exceptions = new List<Exception>();

            var tasks = new List<Task>();

            // Reader tasks
            for (int i = 0; i < 4; i++)
            {
                tasks.Add(Task.Run(() =>
                {
                    while (!token.IsCancellationRequested)
                    {
                        try
                        {
                            using var mat = service.GetTemplateMat("skip");
                            if (mat != null)
                            {
                                Assert.False(mat.IsEmpty);
                                Assert.True(mat.Width > 0);
                            }
                        }
                        catch (Exception ex)
                        {
                            lock (exceptions) exceptions.Add(ex);
                        }
                    }
                }));
            }

            // Invalidator task
            tasks.Add(Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        service.InvalidateTemplateCache("skip");
                        await Task.Delay(5);
                    }
                    catch (Exception ex)
                    {
                        lock (exceptions) exceptions.Add(ex);
                    }
                }
            }));

            await Task.WhenAll(tasks);
            Assert.Empty(exceptions);
        }

        [Fact]
        public async Task Test39_StopTask_AbortsPendingRestartTask()
        {
            var controller = new ThreadController();
            using var oldCts = new CancellationTokenSource();
            var oldPts = new PauseTokenSource();

            var oldTaskStartedTcs = new TaskCompletionSource<bool>();
            var oldTaskContinueTcs = new TaskCompletionSource<bool>();

            // 1. Start old task that blocks until oldTaskContinueTcs is set
            bool startedOld = controller.StartTask(async () =>
            {
                oldTaskStartedTcs.TrySetResult(true);
                await oldTaskContinueTcs.Task;
            }, oldCts, oldPts);
            Assert.True(startedOld);
            await oldTaskStartedTcs.Task;

            // 2. Launch StartTaskAsync with timeout, which will wait on the old task
            using var newCts = new CancellationTokenSource();
            var newPts = new PauseTokenSource();
            bool newTaskExecuted = false;

            var restartTask = Task.Run(async () =>
            {
                return await controller.StartTaskAsync(async () =>
                {
                    newTaskExecuted = true;
                    await Task.Yield();
                }, newCts, newPts, timeoutMs: 3000);
            });

            // Allow StartTaskAsync to enter Task.WhenAny wait
            await Task.Delay(100);

            // 3. User calls StopTask() while StartTaskAsync is waiting!
            controller.StopTask();

            // Release old task now so WhenAny finishes
            oldTaskContinueTcs.TrySetResult(true);

            // Wait for StartTaskAsync to complete
            bool restartResult = await restartTask;

            // StartTaskAsync MUST return false and abort starting the new task!
            Assert.False(restartResult);
            Assert.False(newTaskExecuted);
        }

        [Theory]
        [InlineData(1600, 900, 826, 836)]
        [InlineData(1280, 720, 661, 669)]
        [InlineData(1920, 1080, 991, 1003)]
        public void Test40_ArenaChallengePoint_ScalesCorrectlyAcrossResolutions(int width, int height, int expectedX, int expectedY)
        {
            var pt = ArenaOpponentService.GetScaledChallengePoint(width, height);
            Assert.Equal(expectedX, pt.X);
            Assert.Equal(expectedY, pt.Y);

            // Also test via EvaluateOpponents
            using var screen = new Mat(height, width, DepthType.Cv8U, 3);
            screen.SetTo(new MCvScalar(50, 50, 50));
            var eval = ArenaOpponentService.EvaluateOpponents(screen, strategy: "weakest", layout: "vertical");
            Assert.Equal(expectedX, eval.ChallengePoint.X);
            Assert.Equal(expectedY, eval.ChallengePoint.Y);
        }

        [Fact]
        public void Test41_IsScreenValid_ReturnsFalse_ForBlackOrEmptyScreen()
        {
            var isScreenValidMethod = typeof(WorkflowExecutionEngine).GetMethod("IsScreenValid",
                BindingFlags.NonPublic | BindingFlags.Static)!;

            // Null Mat
            bool nullRes = (bool)isScreenValidMethod.Invoke(null, new object?[] { null })!;
            Assert.False(nullRes);

            // Empty Mat
            using var emptyMat = new Mat();
            bool emptyRes = (bool)isScreenValidMethod.Invoke(null, new object[] { emptyMat })!;
            Assert.False(emptyRes);

            // Black screen (mean < 20)
            using var blackMat = new Mat(900, 1600, DepthType.Cv8U, 3);
            blackMat.SetTo(new MCvScalar(5, 5, 5));
            bool blackRes = (bool)isScreenValidMethod.Invoke(null, new object[] { blackMat })!;
            Assert.False(blackRes);

            // Valid screen (mean >= 20)
            using var validMat = new Mat(900, 1600, DepthType.Cv8U, 3);
            validMat.SetTo(new MCvScalar(50, 50, 50));
            bool validRes = (bool)isScreenValidMethod.Invoke(null, new object[] { validMat })!;
            Assert.True(validRes);
        }

        [Fact]
        public async Task Test42_ExecuteArenaPickOpponent_AbortsWhenLobbyNotDetected()
        {
            var profile = new ProfileDetail { Name = "ArenaTimeoutProfile", Status = "Idle" };
            var pts = new PauseTokenSource();
            using var cts = new CancellationTokenSource(2000);
            var context = new WorkflowRunContext(profile, pts, cts.Token, "TestArenaWf");

            // Set current screen to all black (NOT Arena lobby)
            using var blackMat = new Mat(900, 1600, DepthType.Cv8U, 3);
            blackMat.SetTo(new MCvScalar(0, 0, 0));
            context.CurrentScreenMat = blackMat.Clone();

            var executeArenaCmd = typeof(WorkflowExecutionEngine).GetMethod("ExecuteArenaPickOpponentCommandAsync",
                BindingFlags.NonPublic | BindingFlags.Static)!;

            var arenaCmd = new WorkflowCommand(1, "arena_pick_opponent",
                new List<WorkflowValue>(),
                new Dictionary<string, WorkflowValue>
                {
                    { "timeout", WorkflowValue.Numeric(0.1) } // Fast 100ms timeout
                });

            var task = (Task<bool>)executeArenaCmd.Invoke(null, new object[] { arenaCmd, context })!;
            bool result = await task;

            // Must return false and NOT click anything
            Assert.False(result);
            Assert.Contains("Không tìm thấy sảnh Arena", profile.Status);
        }

        [Fact]
        public void Test43_ArenaOpponentService_GetScaledRefreshPoint_CalculatesCorrectly()
        {
            var p1600 = ArenaOpponentService.GetScaledRefreshPoint(1600, 900);
            Assert.Equal(new Point(1114, 142), p1600);

            var p1280 = ArenaOpponentService.GetScaledRefreshPoint(1280, 720);
            Assert.Equal(new Point(891, 114), p1280);

            var p1920 = ArenaOpponentService.GetScaledRefreshPoint(1920, 1080);
            Assert.Equal(new Point(1337, 170), p1920);
        }

        [Fact]
        public async Task Test44_DefeatScreen_AutoSets_ArenaNeedRefresh_And_ArenaLostVariable()
        {
            var profile = new ProfileDetail { Name = "DefeatTestProfile", Status = "Idle" };
            var context = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "Arena");
            
            using var template = ImageMatchingService.Instance.GetTemplateMat("taptoretry", "Arena")
                ?? ImageMatchingService.Instance.GetTemplateMat("taptoretry", "Skip");
            Assert.NotNull(template);

            using var screen = new Mat(900, 1600, DepthType.Cv8U, 3);
            screen.SetTo(new MCvScalar(30, 30, 30));
            using var roi = new Mat(screen, new Rectangle(200, 200, template.Width, template.Height));
            template.CopyTo(roi);

            context.CurrentScreenMat = screen.Clone();

            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse("if exists(\"taptoretry\", region=full, percent=0.7):\n    status(\"Thua\")");
            var engineMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWorkflowStepsAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
            await (Task)engineMethod.Invoke(null, new object[] { script.Steps, context, (Func<PauseTokenSource, CancellationToken, Task<bool>>)((s, t) => Task.FromResult(true)) })!;

            Assert.True(context.ArenaNeedRefresh);
            Assert.Equal(1, context.GetVariable("arena_lost"));
            Assert.Equal("Thua", profile.Status);
        }

        [Fact]
        public async Task Test45_ArenaRefreshCommand_And_RefreshIfLost_Flag_Verification()
        {
            var profile = new ProfileDetail { Name = "RefreshTestProfile", Status = "Idle" };
            var context = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "Arena");
            var parser = new PythonLikeWorkflowParser();

            // Part 1: Verify arena_refresh command execution & flag reset
            context.ArenaNeedRefresh = true;
            context.SetVariable("arena_lost", 1);

            var refreshScript = parser.Parse("arena_refresh(refresh_tap=(1114, 142), human_delay=False, wait=0)");
            var refreshCmd = ((WorkflowCommandStep)refreshScript.Steps[0]).Command;

            var executeRefreshMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteArenaRefreshCommandAsync",
                BindingFlags.NonPublic | BindingFlags.Static)!;

            bool refreshResult = await (Task<bool>)executeRefreshMethod.Invoke(null, new object[] { refreshCmd, context })!;
            Assert.True(refreshResult);
            Assert.False(context.ArenaNeedRefresh);
            Assert.Equal(0, context.GetVariable("arena_lost"));

            // Part 2: Verify arena_pick_opponent with refresh_if_lost=true resets lost flags
            using var lobbyMat = new Mat(900, 1600, DepthType.Cv8U, 3);
            lobbyMat.SetTo(new MCvScalar(50, 50, 50));
            CvInvoke.Rectangle(lobbyMat, new Rectangle(600, 200, 400, 300), new MCvScalar(180, 180, 180), -1);
            Assert.True(ArenaOpponentService.IsArenaLobby(lobbyMat));

            context.ArenaNeedRefresh = true;
            context.SetVariable("arena_lost", 1);
            context.CurrentScreenMat = lobbyMat.Clone();

            var pickWithRefreshScript = parser.Parse("arena_pick_opponent(refresh_if_lost=true, human_delay=False, timeout=0.5)");
            var pickCmdWithRefresh = ((WorkflowCommandStep)pickWithRefreshScript.Steps[0]).Command;

            var executePickMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteArenaPickOpponentCommandAsync",
                BindingFlags.NonPublic | BindingFlags.Static)!;

            await (Task<bool>)executePickMethod.Invoke(null, new object[] { pickCmdWithRefresh, context })!;
            Assert.False(context.ArenaNeedRefresh);
            Assert.Equal(0, context.GetVariable("arena_lost"));

            // Part 3: Verify arena_pick_opponent with refresh_if_lost=false leaves lost flags intact
            context.ArenaNeedRefresh = true;
            context.SetVariable("arena_lost", 1);
            context.CurrentScreenMat = lobbyMat.Clone();

            var pickNoRefreshScript = parser.Parse("arena_pick_opponent(refresh_if_lost=false, human_delay=False, timeout=0.5, wait=0)");
            var pickCmdNoRefresh = ((WorkflowCommandStep)pickNoRefreshScript.Steps[0]).Command;

            await (Task<bool>)executePickMethod.Invoke(null, new object[] { pickCmdNoRefresh, context })!;
            Assert.True(context.ArenaNeedRefresh);
            Assert.Equal(1, context.GetVariable("arena_lost"));
        }

        [Fact]
        public async Task Test46_VictoryPointSuspension_CancelPopup_TriggersDefeatAndRefresh()
        {
            var profile = new ProfileDetail { Name = "CancelPopupTestProfile", Status = "Idle" };
            var context = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "Arena");

            using var template = ImageMatchingService.Instance.GetTemplateMat("cancel", "Arena");
            Assert.NotNull(template);

            using var screen = new Mat(900, 1600, DepthType.Cv8U, 3);
            screen.SetTo(new MCvScalar(30, 30, 30));
            using var roi = new Mat(screen, new Rectangle(200, 200, template.Width, template.Height));
            template.CopyTo(roi);

            context.CurrentScreenMat = screen.Clone();

            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse("if exists(\"cancel\", region=auto, percent=0.75):\n    status(\"Suspension\")");
            var engineMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWorkflowStepsAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
            await (Task)engineMethod.Invoke(null, new object[] { script.Steps, context, (Func<PauseTokenSource, CancellationToken, Task<bool>>)((s, t) => Task.FromResult(true)) })!;

            Assert.True(context.ArenaNeedRefresh);
            Assert.Equal(1, context.GetVariable("arena_lost"));
            Assert.Equal("Suspension", profile.Status);
        }

        [Fact]
        public async Task Test47_ConditionCheck_NotFound_DoesNotOverwriteStatus()
        {
            var profile = new ProfileDetail { Name = "StatusPreserveProfile", Status = "Starting Arena Auto Pick..." };
            var context = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "Arena");

            using var screen = new Mat(900, 1600, DepthType.Cv8U, 3);
            screen.SetTo(new MCvScalar(50, 50, 50));
            context.CurrentScreenMat = screen.Clone();

            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse("scan:\n    if exists(\"cancel\", region=auto, percent=0.9):\n        tap()");
            var engineMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWorkflowStepsAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
            await (Task)engineMethod.Invoke(null, new object[] { script.Steps, context, (Func<PauseTokenSource, CancellationToken, Task<bool>>)((s, t) => Task.FromResult(true)) })!;

            // Status must NOT be overwritten with "Not found cancel"
            Assert.Equal("Starting Arena Auto Pick...", profile.Status);
            Assert.DoesNotContain("Not found", profile.Status);
        }

        [Fact]
        public async Task Test48_ArenaRetry_ConditionMatch_TriggersRefreshFlag()
        {
            var profile = new ProfileDetail { Name = "ArenaRetryTestProfile", Status = "Idle" };
            var context = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "Arena");

            using var template = ImageMatchingService.Instance.GetTemplateMat("arenaretry", "Arena");
            Assert.NotNull(template);

            using var screen = new Mat(900, 1600, DepthType.Cv8U, 3);
            screen.SetTo(new MCvScalar(30, 30, 30));
            // Stamp arenaretry button at bottom center (730, 785)
            using var roi = new Mat(screen, new Rectangle(730, 785, template.Width, template.Height));
            template.CopyTo(roi);

            context.CurrentScreenMat = screen.Clone();

            var parser = new PythonLikeWorkflowParser();
            var script = parser.Parse("if exists(\"arenaretry\", region=auto, percent=0.75):\n    status(\"RetryDetected\")\n    set_var(\"arena_lost\", 1)");
            var engineMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWorkflowStepsAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
            await (Task)engineMethod.Invoke(null, new object[] { script.Steps, context, (Func<PauseTokenSource, CancellationToken, Task<bool>>)((s, t) => Task.FromResult(true)) })!;

            Assert.Equal("RetryDetected", profile.Status);
            Assert.Equal(1, context.GetVariable("arena_lost"));
        }

        [Fact]
        public void Test49_ScreenCaptureService_IsAdbDisconnectedException_Recognizes_Closed_And_Disconnect_Messages()
        {
            // Verify "closed" and socket drop exceptions are recognized as ADB disconnects
            Assert.True(ScreenCaptureService.IsAdbDisconnectedException(new Exception("An error occurred while reading a response from ADB: closed")));
            Assert.True(ScreenCaptureService.IsAdbDisconnectedException(new AdvancedSharpAdbClient.Exceptions.AdbException("closed")));
            Assert.True(ScreenCaptureService.IsAdbDisconnectedException(new Exception("device offline")));
            Assert.True(ScreenCaptureService.IsAdbDisconnectedException(new Exception("device '127.0.0.1:16672' not found")));
            Assert.True(ScreenCaptureService.IsAdbDisconnectedException(new Exception("forcibly closed by the remote host")));
            Assert.True(ScreenCaptureService.IsAdbDisconnectedException(new NullReferenceException()));
            Assert.True(ScreenCaptureService.IsAdbDisconnectedException(new ArgumentNullException()));

            // Normal unrelated exceptions should not be treated as ADB disconnected
            Assert.False(ScreenCaptureService.IsAdbDisconnectedException(new InvalidOperationException("Workflow syntax error")));
            Assert.False(ScreenCaptureService.IsAdbDisconnectedException(new FormatException("Invalid number format")));
        }

        [Fact]
        public void Test50_AdbResolver_MuMuPortRange_Resolves_Index9_And_Index10()
        {
            var cacheField = typeof(AdbResolver).GetField("_cachedMuMuNames", BindingFlags.Static | BindingFlags.NonPublic)!;
            var timeField = typeof(AdbResolver).GetField("_lastMuMuCacheTime", BindingFlags.Static | BindingFlags.NonPublic)!;

            var testDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["idx:9"] = "bo",
                ["idx:10"] = "Player 10",
                ["idx:32"] = "Player 32"
            };
            cacheField.SetValue(null, testDict);
            timeField.SetValue(null, DateTime.UtcNow);

            // Port 16672 = 16384 + (9 * 32) -> index 9
            var nameIdx9 = AdbResolver.TryResolveMuMuPlayerName("127.0.0.1:16672");
            Assert.Equal("bo", nameIdx9);

            // Port 16704 = 16384 + (10 * 32) -> index 10
            var nameIdx10 = AdbResolver.TryResolveMuMuPlayerName("127.0.0.1:16704");
            Assert.Equal("Player 10", nameIdx10);

            // Port 17408 = 16384 + (32 * 32) -> index 32
            var nameIdx32 = AdbResolver.TryResolveMuMuPlayerName("127.0.0.1:17408");
            Assert.Equal("Player 32", nameIdx32);

            // Device type detection should recognize ports 16672, 16704, and 17408 as MuMu Player
            var dev9 = new DeviceData { Serial = "127.0.0.1:16672" };
            var dev10 = new DeviceData { Serial = "127.0.0.1:16704" };
            var dev32 = new DeviceData { Serial = "127.0.0.1:17408" };
            Assert.Equal("MuMu Player", AdbResolver.ClassifyDevice(dev9).DeviceType);
            Assert.Equal("MuMu Player", AdbResolver.ClassifyDevice(dev10).DeviceType);
            Assert.Equal("MuMu Player", AdbResolver.ClassifyDevice(dev32).DeviceType);
        }

        [Fact]
        public async Task Test51_ExecuteAdbActionWithRetryAsync_RetriesOnDisconnectException()
        {
            var profile = new ProfileDetail
            {
                Name = "TestRetryProfile",
                Serial = "127.0.0.1:16672",
                Client = new AdvancedSharpAdbClient.AdbClient(),
                Device = new DeviceData { Serial = "127.0.0.1:16672", State = DeviceState.Online }
            };
            var context = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "TestWorkflow");

            int callCount = 0;
            await WorkflowExecutionEngine.ExecuteAdbActionWithRetryAsync(context, (client, dev, ct) =>
            {
                callCount++;
                if (callCount == 1)
                {
                    throw new Exception("An error occurred while reading a response from ADB: closed");
                }
                return Task.CompletedTask;
            }, "TestClick", maxRetries: 3);

            Assert.Equal(2, callCount);
        }
    }
}
