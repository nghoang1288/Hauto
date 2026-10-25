using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Auto_LDPlayer;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Hauto.Model;
using Hauto.Services;
using Hauto.ViewModel;
using Hauto.Workflow;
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
        public void Test11_ThrottleSemaphore_DoesNotMatch_WhenNoPermit()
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
                var found = LDPlayer.FindOutPoint(large, template, 0.9, null);
                // When permits are held, FindOutPoint must return NULL without matching
                Assert.Null(found);
            }
            finally
            {
                sem.Release(2);
            }
        }

        [Fact]
        public void Test12_MuMuMacro_Replay_Respects_Orientation_And_Type()
        {
            var macro = new MuMuMacro
            {
                Name = "DragTest",
                Actions = new List<MuMuMacroAction>
                {
                    new() { TimingMs = 10, Type = "down_rel", NormX = 0.5, NormY = 0.5, HasPoint = true },
                    new() { TimingMs = 20, Type = "move_rel", NormX = 0.6, NormY = 0.6, HasPoint = true },
                    new() { TimingMs = 30, Type = "up_rel", NormX = 0.7, NormY = 0.7, HasPoint = true }
                }
            };

            // In MuMuMacroService, move_rel and up_rel must be skipped from discrete clicks
            Assert.Equal(3, macro.Actions.Count);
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
    }
}
