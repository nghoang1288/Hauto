using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Structure;

namespace Hauto.Services
{
    public enum ArenaLayout
    {
        Vertical,   // 3 rows: Top, Middle, Bottom (Standard 1600x900)
        Horizontal  // 3 columns: Left, Center, Right
    }

    public sealed record ArenaHeroSlotInfo(
        string Name,
        Rectangle Bounds,
        double MeanBrightness,
        double StdDev,
        bool IsEmpty
    );

    public sealed record ArenaOpponentCardInfo(
        int Index,                // 1-based index (1, 2, 3)
        string Name,             // "Top", "Middle", "Bottom" or "Left", "Center", "Right"
        Point TapPoint,          // Point to tap the card
        Rectangle Bounds,        // Overall card boundary
        int HeroCount,           // Non-empty hero count (0..4)
        double AverageBrightness,
        double AverageContrast,  // Average standard deviation across slots
        double ThreatScore,      // Lower threat = easier to defeat
        IReadOnlyList<ArenaHeroSlotInfo> Slots
    );

    public sealed record ArenaEvaluationResult(
        int BestIndex,
        Point TapPoint,
        Point ChallengePoint,
        IReadOnlyList<ArenaOpponentCardInfo> Opponents,
        string Reason
    );

    /// <summary>
    /// Service evaluating Arena opponents and selecting the optimal target
    /// based on team formation (fodder/derank defenses have priority).
    /// </summary>
    public static class ArenaOpponentService
    {
        public const double EmptySlotStdThreshold = 25.0;
        public const double EmptySlotBrightnessThreshold = 30.0;

        public static readonly Point DefaultChallengePoint = new(826, 836);
        public static readonly Point AlternativeChallengePoint = new(826, 836);
        public static readonly Point DefaultRefreshPoint = new(1114, 142);

        public static Point GetScaledRefreshPoint(int screenWidth, int screenHeight)
        {
            double scaleX = screenWidth / 1600.0;
            double scaleY = screenHeight / 900.0;
            int rx = (int)Math.Round(DefaultRefreshPoint.X * scaleX);
            int ry = (int)Math.Round(DefaultRefreshPoint.Y * scaleY);
            return new Point(rx, ry);
        }

        // Standard 1600x900 Vertical Layout (3 rows: Top, Middle, Bottom)
        public static readonly Point Row1TapPoint = new(800, 310);
        public static readonly Point Row2TapPoint = new(800, 485);
        public static readonly Point Row3TapPoint = new(800, 665);

        // Standard 1600x900 Horizontal Layout (3 columns: Left, Center, Right)
        public static readonly Point Card1TapPoint = new(335, 475);
        public static readonly Point Card2TapPoint = new(800, 475);
        public static readonly Point Card3TapPoint = new(1265, 475);

        /// <summary>
        /// Check whether the screen is currently in the Arena lobby.
        /// </summary>
        public static bool IsArenaLobby(Mat? screenMat)
        {
            if (screenMat == null || screenMat.IsEmpty)
            {
                return false;
            }

            if (screenMat.Width < 1280 || screenMat.Height < 720)
            {
                return false;
            }

            try
            {
                // Measure the central card region where opponents are displayed
                int sampleX = (int)(screenMat.Width * 0.35);
                int sampleY = (int)(screenMat.Height * 0.20);
                int sampleW = (int)(screenMat.Width * 0.45);
                int sampleH = (int)(screenMat.Height * 0.60);

                sampleX = Math.Max(0, Math.Min(screenMat.Width - 50, sampleX));
                sampleY = Math.Max(0, Math.Min(screenMat.Height - 50, sampleY));
                sampleW = Math.Min(sampleW, screenMat.Width - sampleX);
                sampleH = Math.Min(sampleH, screenMat.Height - sampleY);

                if (sampleW <= 0 || sampleH <= 0) return false;

                using var sampleRoi = new Mat(screenMat, new Rectangle(sampleX, sampleY, sampleW, sampleH));
                MCvScalar mean = new();
                MCvScalar std = new();
                CvInvoke.MeanStdDev(sampleRoi, ref mean, ref std);

                // If loading screen or black transition, mean is < 20 and stddev is < 15.
                // In Arena Lobby, mean is typically 50-100 and stddev is 40-75.
                return mean.V0 >= 25.0 && std.V0 >= 18.0;
            }
            catch
            {
                return false;
            }
        }

        public static Point GetScaledChallengePoint(int screenWidth, int screenHeight)
        {
            double scaleX = screenWidth / 1600.0;
            double scaleY = screenHeight / 900.0;
            int cx = (int)Math.Round(DefaultChallengePoint.X * scaleX);
            int cy = (int)Math.Round(DefaultChallengePoint.Y * scaleY);
            return new Point(cx, cy);
        }

        /// <summary>
        /// Evaluates all 3 opponents on screen and selects the best target according to strategy.
        /// </summary>
        public static ArenaEvaluationResult EvaluateOpponents(
            Mat screenMat,
            string strategy = "weakest",
            string layout = "vertical",
            Point? challengeTap = null)
        {
            if (screenMat == null || screenMat.IsEmpty)
            {
                throw new ArgumentException("Screen Mat cannot be null or empty.", nameof(screenMat));
            }

            Point finalChallengeTap = challengeTap.HasValue && challengeTap.Value != Point.Empty
                ? challengeTap.Value
                : GetScaledChallengePoint(screenMat.Width, screenMat.Height);

            using var grayMat = new Mat();
            if (screenMat.NumberOfChannels > 1)
            {
                CvInvoke.CvtColor(screenMat, grayMat, ColorConversion.Bgr2Gray);
            }
            else
            {
                screenMat.CopyTo(grayMat);
            }

            bool isHorizontal = string.Equals(layout, "horizontal", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(layout, "column", StringComparison.OrdinalIgnoreCase);

            IReadOnlyList<ArenaOpponentCardInfo> opponents = isHorizontal
                ? EvaluateHorizontalOpponents(grayMat)
                : EvaluateVerticalOpponents(grayMat);

            return PickOpponent(opponents, strategy, finalChallengeTap);
        }

        /// <summary>
        /// Evaluates 3 vertical opponent rows (Top, Middle, Bottom).
        /// Standard 1600x900 resolution.
        /// </summary>
        public static IReadOnlyList<ArenaOpponentCardInfo> EvaluateVerticalOpponents(Mat grayMat)
        {
            var results = new List<ArenaOpponentCardInfo>();

            double scaleX = grayMat.Width / 1600.0;
            double scaleY = grayMat.Height / 900.0;

            // 3 opponent rows calibrated to standard 1600x900
            var rowConfigs = new[]
            {
                new { Index = 1, Name = "Top", Y1 = (int)(250 * scaleY), Y2 = (int)(370 * scaleY), Tap = new Point((int)(800 * scaleX), (int)(310 * scaleY)), Bounds = new Rectangle((int)(330 * scaleX), (int)(235 * scaleY), (int)(870 * scaleX), (int)(150 * scaleY)) },
                new { Index = 2, Name = "Middle", Y1 = (int)(430 * scaleY), Y2 = (int)(550 * scaleY), Tap = new Point((int)(800 * scaleX), (int)(485 * scaleY)), Bounds = new Rectangle((int)(330 * scaleX), (int)(410 * scaleY), (int)(870 * scaleX), (int)(150 * scaleY)) },
                new { Index = 3, Name = "Bottom", Y1 = (int)(605 * scaleY), Y2 = (int)(725 * scaleY), Tap = new Point((int)(800 * scaleX), (int)(665 * scaleY)), Bounds = new Rectangle((int)(330 * scaleX), (int)(590 * scaleY), (int)(870 * scaleX), (int)(150 * scaleY)) }
            };

            // 4 hero slots horizontally placed inside each row (Hero formation region in Epic Seven)
            var slotRanges = new[]
            {
                new { Name = "Slot 1", X1 = (int)(730 * scaleX), X2 = (int)(825 * scaleX) },
                new { Name = "Slot 2", X1 = (int)(830 * scaleX), X2 = (int)(925 * scaleX) },
                new { Name = "Slot 3", X1 = (int)(930 * scaleX), X2 = (int)(1025 * scaleX) },
                new { Name = "Slot 4", X1 = (int)(1030 * scaleX), X2 = (int)(1125 * scaleX) }
            };

            foreach (var cfg in rowConfigs)
            {
                var slots = new List<ArenaHeroSlotInfo>();
                int heroCount = 0;
                double totalBrightness = 0.0;
                double totalContrast = 0.0;

                foreach (var s in slotRanges)
                {
                    var rect = ClampRectangle(
                        new Rectangle(s.X1, cfg.Y1, s.X2 - s.X1, cfg.Y2 - cfg.Y1),
                        grayMat.Width, grayMat.Height);

                    using var slotRoi = new Mat(grayMat, rect);
                    MCvScalar mean = new();
                    MCvScalar std = new();
                    CvInvoke.MeanStdDev(slotRoi, ref mean, ref std);

                    double brightness = mean.V0;
                    double contrast = std.V0;
                    bool isEmpty = contrast < EmptySlotStdThreshold || brightness < EmptySlotBrightnessThreshold;

                    if (!isEmpty)
                    {
                        heroCount++;
                    }

                    totalBrightness += brightness;
                    totalContrast += contrast;

                    slots.Add(new ArenaHeroSlotInfo(s.Name, rect, brightness, contrast, isEmpty));
                }

                double avgBrightness = totalBrightness / slots.Count;
                double avgContrast = totalContrast / slots.Count;

                // Threat score formula:
                // HeroCount * 1000 ensures teams with fewer heroes (fodder defenses) are ALWAYS lowest score.
                // Brightness & contrast break ties by prioritizing less flashy/meta teams.
                double threatScore = (heroCount * 1000.0) + (avgBrightness * 0.5) + (avgContrast * 0.5);

                results.Add(new ArenaOpponentCardInfo(
                    cfg.Index,
                    cfg.Name,
                    cfg.Tap,
                    cfg.Bounds,
                    heroCount,
                    avgBrightness,
                    avgContrast,
                    threatScore,
                    slots
                ));
            }

            return results;
        }

        /// <summary>
        /// Evaluates 3 horizontal opponent cards (Left, Center, Right).
        /// Standard 1600x900 resolution.
        /// </summary>
        public static IReadOnlyList<ArenaOpponentCardInfo> EvaluateHorizontalOpponents(Mat grayMat)
        {
            var results = new List<ArenaOpponentCardInfo>();

            var cardConfigs = new[]
            {
                new { Index = 1, Name = "Left", Bounds = new Rectangle(110, 120, 450, 710), Tap = Card1TapPoint },
                new { Index = 2, Name = "Center", Bounds = new Rectangle(575, 120, 450, 710), Tap = Card2TapPoint },
                new { Index = 3, Name = "Right", Bounds = new Rectangle(1040, 120, 450, 710), Tap = Card3TapPoint }
            };

            foreach (var cfg in cardConfigs)
            {
                var slots = new List<ArenaHeroSlotInfo>();
                int heroCount = 0;
                double totalBrightness = 0.0;
                double totalContrast = 0.0;

                // Hero formation region inside card: Y=[140, 550] relative to card, width 450, height 410
                int heroX = cfg.Bounds.X;
                int heroY = cfg.Bounds.Y + 140;
                int heroW = cfg.Bounds.Width;
                int heroH = 410;

                int halfW = heroW / 2;
                int halfH = heroH / 2;

                var quadrants = new[]
                {
                    new { Name = "Q1_TL", Rect = new Rectangle(heroX, heroY, halfW, halfH) },
                    new { Name = "Q2_TR", Rect = new Rectangle(heroX + halfW, heroY, heroW - halfW, halfH) },
                    new { Name = "Q3_BL", Rect = new Rectangle(heroX, heroY + halfH, halfW, heroH - halfH) },
                    new { Name = "Q4_BR", Rect = new Rectangle(heroX + halfW, heroY + halfH, heroW - halfW, heroH - halfH) }
                };

                foreach (var q in quadrants)
                {
                    var rect = ClampRectangle(q.Rect, grayMat.Width, grayMat.Height);
                    using var slotRoi = new Mat(grayMat, rect);
                    MCvScalar mean = new();
                    MCvScalar std = new();
                    CvInvoke.MeanStdDev(slotRoi, ref mean, ref std);

                    double brightness = mean.V0;
                    double contrast = std.V0;
                    bool isEmpty = contrast < EmptySlotStdThreshold || brightness < EmptySlotBrightnessThreshold;

                    if (!isEmpty)
                    {
                        heroCount++;
                    }

                    totalBrightness += brightness;
                    totalContrast += contrast;

                    slots.Add(new ArenaHeroSlotInfo(q.Name, rect, brightness, contrast, isEmpty));
                }

                double avgBrightness = totalBrightness / slots.Count;
                double avgContrast = totalContrast / slots.Count;
                double threatScore = (heroCount * 1000.0) + (avgBrightness * 0.5) + (avgContrast * 0.5);

                results.Add(new ArenaOpponentCardInfo(
                    cfg.Index,
                    cfg.Name,
                    cfg.Tap,
                    cfg.Bounds,
                    heroCount,
                    avgBrightness,
                    avgContrast,
                    threatScore,
                    slots
                ));
            }

            return results;
        }

        private static ArenaEvaluationResult PickOpponent(
            IReadOnlyList<ArenaOpponentCardInfo> opponents,
            string strategy,
            Point challengePoint)
        {
            if (opponents.Count == 0)
            {
                throw new InvalidOperationException("No opponents evaluated.");
            }

            string cleanStrategy = (strategy ?? "weakest").Trim().ToLowerInvariant();

            // Direct index selection
            if (cleanStrategy is "1" or "top" or "left")
            {
                var card = opponents[0];
                return new ArenaEvaluationResult(card.Index, card.TapPoint, challengePoint, opponents, $"Direct pick {card.Name} (Index 1)");
            }
            if (cleanStrategy is "2" or "mid" or "middle" or "center")
            {
                var card = opponents.Count > 1 ? opponents[1] : opponents[0];
                return new ArenaEvaluationResult(card.Index, card.TapPoint, challengePoint, opponents, $"Direct pick {card.Name} (Index 2)");
            }
            if (cleanStrategy is "3" or "bot" or "bottom" or "right")
            {
                var card = opponents.Count > 2 ? opponents[2] : opponents[^1];
                return new ArenaEvaluationResult(card.Index, card.TapPoint, challengePoint, opponents, $"Direct pick {card.Name} (Index 3)");
            }

            // Default: "weakest"
            // 1. Prioritize minimum HeroCount (fodder/derank teams with 1-2 heroes always win):
            int minHeroes = opponents.Min(o => o.HeroCount);
            var candidates = opponents.Where(o => o.HeroCount == minHeroes).ToList();

            // 2. Find lowest threat score among candidates with minimum heroes:
            double minThreat = candidates.Min(o => o.ThreatScore);

            // 3. Anti-jitter / Hysteresis filter:
            // Candidates within 5.0 points of minThreat are considered tied (fluctuation from Live2D animations).
            // Stable tie-breaker: consistently pick lower Index (Top > Middle > Bottom).
            const double JitterTolerance = 5.0;
            var best = candidates
                .Where(c => c.ThreatScore <= minThreat + JitterTolerance)
                .OrderBy(c => c.Index)
                .First();

            string reason = best.HeroCount <= 2
                ? $"Fodder/Derank defense detected on {best.Name} ({best.HeroCount} hero(es), Threat: {best.ThreatScore:F1})"
                : $"Lowest threat score on {best.Name} ({best.HeroCount} heroes, Threat: {best.ThreatScore:F1})";

            return new ArenaEvaluationResult(best.Index, best.TapPoint, challengePoint, opponents, reason);
        }

        private static Rectangle ClampRectangle(Rectangle rect, int maxWidth, int maxHeight)
        {
            int x = Math.Max(0, Math.Min(rect.X, maxWidth - 1));
            int y = Math.Max(0, Math.Min(rect.Y, maxHeight - 1));
            int w = Math.Max(1, Math.Min(rect.Width, maxWidth - x));
            int h = Math.Max(1, Math.Min(rect.Height, maxHeight - y));
            return new Rectangle(x, y, w, h);
        }
    }
}
