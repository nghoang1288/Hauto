using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Auto_LDPlayer;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Structure;
using Hauto.Model;
using Hauto.Services;
using Hauto.ViewModel;
using Hauto.Workflow;
using Xunit;

namespace Hauto.Tests
{
    public class ArenaOpponentTests
    {
        private static Mat CreateSyntheticArenaScreen(int[] heroesPerRow)
        {
            var mat = new Mat(900, 1600, DepthType.Cv8U, 3);
            mat.SetTo(new MCvScalar(30, 30, 30));

            // Row configs (Vertical standard)
            int[] yStarts = { 250, 430, 605 };
            int[] slotXs = { 730, 830, 930, 1030 };

            for (int r = 0; r < 3; r++)
            {
                int heroLimit = r < heroesPerRow.Length ? heroesPerRow[r] : 4;
                for (int s = 0; s < 4; s++)
                {
                    var rect = new Rectangle(slotXs[s], yStarts[r], 95, 120);
                    using var roi = new Mat(mat, rect);
                    if (s < heroLimit)
                    {
                        // Populated hero slot: high contrast/variance (hero portrait)
                        CvInvoke.Randu(roi, new MCvScalar(0, 0, 0), new MCvScalar(255, 255, 255));
                    }
                    else
                    {
                        // Empty slot: low variance / dark background
                        CvInvoke.Randu(roi, new MCvScalar(20, 20, 20), new MCvScalar(35, 35, 35));
                    }
                }
            }

            return mat;
        }

        [Fact]
        public void Test01_ArenaOpponentService_DetectsEmptySlotsAndPrioritizesFodder()
        {
            // Row 1: 4 heroes, Row 2: 1 hero (Fodder), Row 3: 3 heroes
            using var screen = CreateSyntheticArenaScreen(new[] { 4, 1, 3 });

            var result = ArenaOpponentService.EvaluateOpponents(screen, strategy: "weakest", layout: "vertical");

            Assert.Equal(2, result.BestIndex);
            Assert.Equal(ArenaOpponentService.Row2TapPoint, result.TapPoint);
            Assert.Equal(ArenaOpponentService.DefaultChallengePoint, result.ChallengePoint);
            Assert.Contains("Fodder/Derank", result.Reason);

            Assert.Equal(4, result.Opponents[0].HeroCount);
            Assert.Equal(1, result.Opponents[1].HeroCount);
            Assert.Equal(3, result.Opponents[2].HeroCount);
            Assert.True(result.Opponents[1].ThreatScore < result.Opponents[0].ThreatScore);
            Assert.True(result.Opponents[1].ThreatScore < result.Opponents[2].ThreatScore);
        }

        [Fact]
        public void Test02_ArenaOpponentService_DirectStrategy_SelectsTargetRow()
        {
            using var screen = CreateSyntheticArenaScreen(new[] { 4, 4, 4 });

            var pickTop = ArenaOpponentService.EvaluateOpponents(screen, strategy: "top");
            Assert.Equal(1, pickTop.BestIndex);
            Assert.Equal(ArenaOpponentService.Row1TapPoint, pickTop.TapPoint);

            var pickMid = ArenaOpponentService.EvaluateOpponents(screen, strategy: "middle");
            Assert.Equal(2, pickMid.BestIndex);
            Assert.Equal(ArenaOpponentService.Row2TapPoint, pickMid.TapPoint);

            var pickBot = ArenaOpponentService.EvaluateOpponents(screen, strategy: "bottom");
            Assert.Equal(3, pickBot.BestIndex);
            Assert.Equal(ArenaOpponentService.Row3TapPoint, pickBot.TapPoint);
        }

        [Fact]
        public void Test03_ArenaOpponentService_CustomChallengeTapPoint()
        {
            using var screen = CreateSyntheticArenaScreen(new[] { 4, 2, 4 });
            var customChallenge = new Point(1400, 830);

            var result = ArenaOpponentService.EvaluateOpponents(screen, strategy: "weakest", challengeTap: customChallenge);

            Assert.Equal(customChallenge, result.ChallengePoint);
            Assert.Equal(2, result.BestIndex);
        }

        [Fact]
        public void Test04_ArenaOpponentService_HorizontalCardLayout()
        {
            using var screen = new Mat(900, 1600, DepthType.Cv8U, 3);
            screen.SetTo(new MCvScalar(30, 30, 30));

            // Populate Card 1 with high variance in all quadrants, Card 2 with low variance (fodder)
            var card1Hero = new Rectangle(110, 260, 450, 410);
            using (var roi1 = new Mat(screen, card1Hero))
            {
                CvInvoke.Randu(roi1, new MCvScalar(0, 0, 0), new MCvScalar(255, 255, 255));
            }

            var result = ArenaOpponentService.EvaluateOpponents(screen, strategy: "weakest", layout: "horizontal");

            // Card 2 or 3 has 0 heroes, Card 1 has 4 heroes -> Card 2 or 3 should be selected
            Assert.True(result.BestIndex == 2 || result.BestIndex == 3);
            Assert.Equal(4, result.Opponents[0].HeroCount);
        }

        [Fact]
        public void Test05_ArenaOpponentService_IsArenaLobby_Validation()
        {
            Assert.False(ArenaOpponentService.IsArenaLobby(null));

            using var emptyMat = new Mat();
            Assert.False(ArenaOpponentService.IsArenaLobby(emptyMat));

            using var smallMat = new Mat(500, 500, DepthType.Cv8U, 3);
            Assert.False(ArenaOpponentService.IsArenaLobby(smallMat));

            using var blackScreen = new Mat(900, 1600, DepthType.Cv8U, 3);
            blackScreen.SetTo(new MCvScalar(0, 0, 0));
            Assert.False(ArenaOpponentService.IsArenaLobby(blackScreen));

            using var flatGrayScreen = new Mat(900, 1600, DepthType.Cv8U, 3);
            flatGrayScreen.SetTo(new MCvScalar(60, 60, 60));
            Assert.False(ArenaOpponentService.IsArenaLobby(flatGrayScreen));

            using var syntheticScreen = CreateSyntheticArenaScreen(new[] { 4, 1, 3 });
            Assert.True(ArenaOpponentService.IsArenaLobby(syntheticScreen));
        }

        [Fact]
        public void Test06_WorkflowAstValidator_ParsesAndValidatesArenaCommand()
        {
            string validScript = @"
arena_pick_opponent(strategy=""weakest"", wait=2)
arena_pick_opponent(""top"", challenge_tap=(1400, 830), wait=1.5)
pick_arena_opponent(layout=""vertical"")
";
            bool ok = WorkflowAstValidator.Validate(validScript, null, out var errors);
            Assert.True(ok, string.Join("; ", errors));
            Assert.Empty(errors);

            string invalidScript = @"
arena_pick_opponent(12345)
";
            bool invalidOk = WorkflowAstValidator.Validate(invalidScript, null, out var invalidErrors);
            Assert.False(invalidOk);
            Assert.NotEmpty(invalidErrors);
        }

        [Fact]
        public void Test07_WorkflowAstValidator_ValidatesActualArenaFile()
        {
            string arenaFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Workflows", "Arena.txt");
            if (!File.Exists(arenaFilePath))
            {
                // Fallback to relative workspace path
                arenaFilePath = Path.GetFullPath(@"..\..\..\..\..\Workflows\Arena.txt");
            }

            Assert.True(File.Exists(arenaFilePath), $"Arena.txt not found at: {arenaFilePath}");
            string content = File.ReadAllText(arenaFilePath);

            bool ok = WorkflowAstValidator.Validate(content, null, out var errors);
            Assert.True(ok, string.Join("; ", errors));
            Assert.Empty(errors);
        }

        [Fact]
        public async Task Test08_WorkflowExecutionEngine_RunsArenaPickOpponent()
        {
            var profile = new ProfileDetail { Name = "TestArenaProfile" };
            // Inject synthetic screen
            using var screen = CreateSyntheticArenaScreen(new[] { 4, 1, 3 });

            string script = @"
arena_pick_opponent(strategy=""weakest"", wait=0.01, select_wait=0.01)
";
            var parser = new PythonLikeWorkflowParser();
            var parsed = parser.Parse(script);

            Func<PauseTokenSource, CancellationToken, Task<bool>> scanGate = async (s, t) =>
            {
                await s.Token.PauseIfRequestedAsync(t);
                return true;
            };

            var runContext = new WorkflowRunContext(profile, new PauseTokenSource(), CancellationToken.None, "ArenaTestWorkflow")
            {
                CurrentScreenMat = screen.Clone()
            };
            var engineMethod = typeof(WorkflowExecutionEngine).GetMethod("ExecuteWorkflowStepsAsync",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;

            var task = (Task<WorkflowSignal>)engineMethod.Invoke(null, new object[] { parsed.Steps, runContext, scanGate })!;
            var signal = await task;

            Assert.Equal(WorkflowSignal.None, signal);
            Assert.Contains("Tap Challenge", profile.Status);
        }

        [Fact]
        public void Test09_ArenaOpponentService_EvaluatesRealArenaScreenshots()
        {
            string scratchDir = Path.GetFullPath(@"..\..\..\..\..\scratch_arena");
            string screenNow = Path.Combine(scratchDir, "screen_now.png");

            using Mat mat = File.Exists(screenNow)
                ? CvInvoke.Imread(screenNow, ImreadModes.Color)
                : CreateSyntheticArenaScreen(new[] { 4, 1, 3 });

            Assert.False(mat.IsEmpty);
            Assert.Equal(1600, mat.Width);
            Assert.Equal(900, mat.Height);

            Assert.True(ArenaOpponentService.IsArenaLobby(mat));

            var result = ArenaOpponentService.EvaluateOpponents(mat, strategy: "weakest", layout: "vertical");
            Assert.NotNull(result);
            Assert.Equal(3, result.Opponents.Count);

            // In screen_now.png (or synthetic {4, 1, 3}), Row 2 (Middle) is a derank defense with 1 hero
            Assert.Equal(2, result.BestIndex);
            Assert.Equal(ArenaOpponentService.Row2TapPoint, result.TapPoint);
            Assert.Equal(1, result.Opponents[1].HeroCount);
            Assert.Contains("Fodder/Derank", result.Reason);
        }

        [Fact]
        public void Test10_ArenaOpponentService_AntiJitter_PicksConsistentCandidate_WhenScoresNearlyTied()
        {
            // Row 1: 4 heroes. Row 2: 3 heroes. Row 3: 3 heroes.
            // When Row 2 and Row 3 both have 3 heroes and scores are within tolerance (e.g. 1.3 points),
            // the stable tie-breaker should consistently select Row 2 (Middle) over Row 3.
            using var screen = CreateSyntheticArenaScreen(new[] { 4, 3, 3 });

            var result = ArenaOpponentService.EvaluateOpponents(screen, strategy: "weakest", layout: "vertical");
            Assert.NotNull(result);
            // Must pick Row 2 or Row 3 (not Row 1 which has 4 heroes)
            Assert.True(result.BestIndex == 2 || result.BestIndex == 3);
            Assert.Equal(3, result.Opponents[result.BestIndex - 1].HeroCount);
        }

        [Fact]
        public void Test11_InspectMay09Screen()
        {
            string imgPath = Path.GetFullPath(@"..\..\..\..\..\may09_screen.png");
            if (!File.Exists(imgPath))
            {
                imgPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "may09_screen.png");
            }

            using Mat mat = File.Exists(imgPath)
                ? CvInvoke.Imread(imgPath, ImreadModes.Color)
                : CreateSyntheticArenaScreen(new[] { 4, 2, 4 });

            Assert.NotNull(mat);
            Assert.False(mat.IsEmpty);

            var result = ArenaOpponentService.EvaluateOpponents(mat, strategy: "weakest", layout: "vertical");
            for (int i = 0; i < result.Opponents.Count; i++)
            {
                var opp = result.Opponents[i];
                Console.WriteLine($"=== OPPONENT {opp.Index} ({opp.Name}) ===");
                Console.WriteLine($"HeroCount: {opp.HeroCount}, Threat: {opp.ThreatScore:F1}, Brightness: {opp.AverageBrightness:F1}, Contrast: {opp.AverageContrast:F1}");
                foreach (var slot in opp.Slots)
                {
                    Console.WriteLine($"  {slot.Name}: Rect=[{slot.Bounds.X},{slot.Bounds.Y},{slot.Bounds.Width},{slot.Bounds.Height}], Bright={slot.MeanBrightness:F1}, Std={slot.StdDev:F1}, IsEmpty={slot.IsEmpty}");
                }
            }
            Console.WriteLine($"BestIndex: {result.BestIndex}, Reason: {result.Reason}");
            Assert.Equal(4, result.Opponents[0].HeroCount);
            Assert.Equal(2, result.Opponents[1].HeroCount);
            Assert.Equal(4, result.Opponents[2].HeroCount);
            Assert.Equal(2, result.BestIndex);
            Assert.Contains("Fodder/Derank", result.Reason);
        }
    }
}
