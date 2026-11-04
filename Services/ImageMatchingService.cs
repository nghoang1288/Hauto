using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Newtonsoft.Json;
using Hauto.Core;
using Hauto.Workflow;
using Auto_LDPlayer;

namespace Hauto.Services
{
    public readonly record struct ImageMatchOutcome(Auto_LDPlayer.ImageMatchStatus Status, Point Location);

    public sealed class ImageMatchingService : IDisposable
    {
        public const string ImageDirectoryName = "Images";
        public const int DefaultMetadataSearchPadding = 24;

        private readonly ConcurrentDictionary<string, Mat> _templateMats = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, Mat> _templateGrayMats = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, Rectangle?> _templateSearchRegions = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, Point> _lastFoundLocations = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new();
        private bool _disposed;

        public static ImageMatchingService Instance { get; } = new();

        static ImageMatchingService()
        {
            try
            {
                CvInvoke.NumThreads = 1;
            }
            catch
            {
            }
        }

        public Mat? GetTemplateMat(string fileName, string? workflowContext = null)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            string cacheKey = string.IsNullOrEmpty(workflowContext) ? fileName : $"{workflowContext}/{fileName}";

            lock (_lock)
            {
                if (_templateMats.TryGetValue(cacheKey, out var existingMat))
                {
                    return existingMat.Clone();
                }

                string? filePath = ResolveImagePath(fileName, workflowContext);
                if (filePath == null)
                {
                    return null;
                }

                try
                {
                    var mat = CvInvoke.Imread(filePath, ImreadModes.Color);
                    if (mat.IsEmpty)
                    {
                        mat.Dispose();
                        return null;
                    }

                    _templateMats[cacheKey] = mat;
                    return mat.Clone();
                }
                catch (Exception ex)
                {
                    AppLogger.LogError($"Imread failed for {filePath}", ex);
                    return null;
                }
            }
        }

        public Mat? GetTemplateMatDirect(string fileName, string? workflowContext = null)
        {
            return GetTemplateMat(fileName, workflowContext);
        }

        public Rectangle? GetTemplateSearchRegion(string fileName, string? workflowContext = null)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            string cacheKey = string.IsNullOrEmpty(workflowContext) ? fileName : $"{workflowContext}/{fileName}";

            if (_templateSearchRegions.TryGetValue(cacheKey, out var cachedRegion))
            {
                return cachedRegion;
            }

            lock (_lock)
            {
                if (_templateSearchRegions.TryGetValue(cacheKey, out cachedRegion))
                {
                    return cachedRegion;
                }

                var region = LoadTemplateSearchRegion(fileName, workflowContext);
                _templateSearchRegions[cacheKey] = region;
                return region;
            }
        }

        public void InvalidateTemplateCache(string? fileName = null)
        {
            lock (_lock)
            {
                if (string.IsNullOrWhiteSpace(fileName))
                {
                    foreach (var mat in _templateMats.Values)
                    {
                        mat.Dispose();
                    }
                    _templateMats.Clear();

                    foreach (var mat in _templateGrayMats.Values)
                    {
                        mat.Dispose();
                    }
                    _templateGrayMats.Clear();

                    _templateSearchRegions.Clear();
                    _lastFoundLocations.Clear();
                }
                else
                {
                    var matKeys = _templateMats.Keys.Where(k => k.Contains(fileName, StringComparison.OrdinalIgnoreCase)).ToList();
                    foreach (var k in matKeys)
                    {
                        if (_templateMats.TryRemove(k, out var mat))
                        {
                            mat.Dispose();
                        }
                    }

                    var grayKeys = _templateGrayMats.Keys.Where(k => k.Contains(fileName, StringComparison.OrdinalIgnoreCase)).ToList();
                    foreach (var k in grayKeys)
                    {
                        if (_templateGrayMats.TryRemove(k, out var mat))
                        {
                            mat.Dispose();
                        }
                    }

                    var regionKeys = _templateSearchRegions.Keys.Where(k => k.Contains(fileName, StringComparison.OrdinalIgnoreCase)).ToList();
                    foreach (var k in regionKeys)
                    {
                        _templateSearchRegions.TryRemove(k, out _);
                    }

                    var locKeys = _lastFoundLocations.Keys.Where(k => k.Contains(fileName, StringComparison.OrdinalIgnoreCase)).ToList();
                    foreach (var k in locKeys)
                    {
                        _lastFoundLocations.TryRemove(k, out _);
                    }
                }
            }
        }

        public Mat? GetTemplateGrayMat(string fileName, string? workflowContext = null)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            string cacheKey = string.IsNullOrEmpty(workflowContext) ? fileName : $"{workflowContext}/{fileName}";

            lock (_lock)
            {
                if (_templateGrayMats.TryGetValue(cacheKey, out var existingMat))
                {
                    return existingMat.Clone();
                }

                if (!_templateMats.TryGetValue(cacheKey, out var colorMat))
                {
                    string? filePath = ResolveImagePath(fileName, workflowContext);
                    if (filePath == null)
                    {
                        return null;
                    }
                    try
                    {
                        colorMat = CvInvoke.Imread(filePath, ImreadModes.Color);
                        if (colorMat.IsEmpty)
                        {
                            colorMat.Dispose();
                            return null;
                        }
                        _templateMats[cacheKey] = colorMat;
                    }
                    catch
                    {
                        return null;
                    }
                }

                var gray = new Mat();
                if (colorMat.NumberOfChannels == 4)
                {
                    CvInvoke.CvtColor(colorMat, gray, ColorConversion.Bgra2Gray);
                }
                else if (colorMat.NumberOfChannels == 3)
                {
                    CvInvoke.CvtColor(colorMat, gray, ColorConversion.Bgr2Gray);
                }
                else
                {
                    colorMat.CopyTo(gray);
                }

                _templateGrayMats[cacheKey] = gray;
                return gray.Clone();
            }
        }

        public Mat? GetTemplateGrayMatDirect(string fileName, string? workflowContext = null)
        {
            return GetTemplateGrayMat(fileName, workflowContext);
        }

        public Point GetLocation(Bitmap screen, string name, int x1 = 0, int y1 = 0, int x2 = 0, int y2 = 0, bool randomClick = true, double percent = 0.9)
        {
            Rectangle? explicitRegion = HasSearchRegion(x1, y1, x2, y2)
                ? Rectangle.FromLTRB(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2))
                : null;

            using var screenMat = LDPlayer.BitmapToBgrMat(screen);
            return GetLocation(screenMat, name, explicitRegion, explicitRegion == null, randomClick, percent);
        }

        public Point GetLocation(Bitmap screen, string name, WorkflowSearchRegion region, bool randomClick = true, double percent = 0.9, string? workflowContext = null)
        {
            using var screenMat = LDPlayer.BitmapToBgrMat(screen);
            return GetLocation(screenMat, name, region, randomClick, percent, workflowContext);
        }

        public Point GetLocation(Mat screenMat, string name, WorkflowSearchRegion region, bool randomClick = true, double percent = 0.9, string? workflowContext = null)
        {
            return MatchLocation(screenMat, name, region, randomClick, percent, workflowContext).Location;
        }

        public Point GetLocation(Mat screenMat, string name, Rectangle? searchRegion, bool useSavedRegion, bool randomClick, double percent, string? workflowContext = null)
        {
            return MatchLocation(screenMat, name, searchRegion, useSavedRegion, randomClick, percent, workflowContext).Location;
        }

        public ImageMatchOutcome MatchLocation(Mat screenMat, string name, (Rectangle searchRegion, bool useSavedRegion)? region, bool randomClick = true, double percent = 0.9, string? workflowContext = null, string? profileKey = null)
        {
            var searchRegion = region?.searchRegion;
            var useSavedRegion = region?.useSavedRegion ?? true;
            return MatchLocation(screenMat, name, searchRegion, useSavedRegion, randomClick, percent, workflowContext, profileKey);
        }

        public ImageMatchOutcome MatchLocation(Mat screenMat, string name, WorkflowSearchRegion region, bool randomClick = true, double percent = 0.9, string? workflowContext = null, string? profileKey = null, Mat? screenGrayMat = null)
        {
            return region.Kind switch
            {
                WorkflowSearchRegionKind.Auto => MatchLocation(screenMat, name, null, true, randomClick, percent, workflowContext, profileKey, screenGrayMat),
                WorkflowSearchRegionKind.Full => MatchLocation(screenMat, name, null, false, randomClick, percent, workflowContext, profileKey, screenGrayMat),
                WorkflowSearchRegionKind.Custom => MatchLocation(screenMat, name, region.Rectangle, false, randomClick, percent, workflowContext, profileKey, screenGrayMat),
                _ => new ImageMatchOutcome(ImageMatchStatus.Error, Point.Empty)
            };
        }

        public ImageMatchOutcome MatchLocation(Mat screenMat, string name, Rectangle? searchRegion, bool useSavedRegion, bool randomClick, double percent, string? workflowContext = null, string? profileKey = null, Mat? screenGrayMat = null)
        {
            if (screenMat == null || screenMat.IsEmpty)
            {
                return new ImageMatchOutcome(ImageMatchStatus.Error, Point.Empty);
            }

            using var templateMat = GetTemplateMat(name, workflowContext);
            if (templateMat == null)
            {
                return new ImageMatchOutcome(ImageMatchStatus.Error, Point.Empty);
            }

            using var templateGray = GetTemplateGrayMat(name, workflowContext);

            Point? imagePos = null;
            int offsetX = 0;
            int offsetY = 0;
            ImageMatchStatus matchStatus = ImageMatchStatus.NotFound;

            string baseKey = string.IsNullOrEmpty(workflowContext) ? name : $"{workflowContext}/{name}";
            string cacheKey = string.IsNullOrEmpty(profileKey) ? baseKey : $"{profileKey}::{baseKey}";

            if (searchRegion.HasValue)
            {
                // Explicit user-specified ROI
                var left = Math.Max(0, searchRegion.Value.Left);
                var top = Math.Max(0, searchRegion.Value.Top);
                var right = Math.Min(screenMat.Width, searchRegion.Value.Right);
                var bottom = Math.Min(screenMat.Height, searchRegion.Value.Bottom);

                if (right <= left || bottom <= top || (right - left) < templateMat.Width || (bottom - top) < templateMat.Height)
                {
                    return new ImageMatchOutcome(ImageMatchStatus.NotFound, Point.Empty);
                }

                var rect = Rectangle.FromLTRB(left, top, right, bottom);
                offsetX = rect.X;
                offsetY = rect.Y;

                // Zero-copy sub-matrix ROI
                using var roi = new Mat(screenMat, rect);
                imagePos = LDPlayer.FindOutPoint(roi, templateMat, percent, templateGray, out matchStatus);
            }
            else
            {
                // 1. Try saved metadata region first (if enabled)
                if (useSavedRegion)
                {
                    var metadataRegion = GetTemplateSearchRegion(name, workflowContext);
                    if (metadataRegion.HasValue)
                    {
                        var left = Math.Max(0, metadataRegion.Value.Left);
                        var top = Math.Max(0, metadataRegion.Value.Top);
                        var right = Math.Min(screenMat.Width, metadataRegion.Value.Right);
                        var bottom = Math.Min(screenMat.Height, metadataRegion.Value.Bottom);

                        if (right > left && bottom > top && (right - left) >= templateMat.Width && (bottom - top) >= templateMat.Height)
                        {
                            var metaRect = Rectangle.FromLTRB(left, top, right, bottom);
                            using var metaRoi = new Mat(screenMat, metaRect);
                            var metaPos = LDPlayer.FindOutPoint(metaRoi, templateMat, percent, templateGray, out var metaStatus);
                            if (metaPos.HasValue)
                            {
                                imagePos = metaPos;
                                offsetX = metaRect.X;
                                offsetY = metaRect.Y;
                                matchStatus = metaStatus;
                            }
                        }
                    }
                }

                // 2. High-performance Spatial Locality Cache: check tiny ROI around last found position (~1ms)
                if (!imagePos.HasValue && _lastFoundLocations.TryGetValue(cacheKey, out var lastPt) && lastPt != Point.Empty)
                {
                    int padX = Math.Max(50, templateMat.Width / 2);
                    int padY = Math.Max(50, templateMat.Height / 2);
                    int left = Math.Max(0, lastPt.X - (templateMat.Width / 2) - padX);
                    int top = Math.Max(0, lastPt.Y - (templateMat.Height / 2) - padY);
                    int right = Math.Min(screenMat.Width, lastPt.X + (templateMat.Width / 2) + padX);
                    int bottom = Math.Min(screenMat.Height, lastPt.Y + (templateMat.Height / 2) + padY);

                    if (right > left + templateMat.Width && bottom > top + templateMat.Height)
                    {
                        var quickRect = Rectangle.FromLTRB(left, top, right, bottom);
                        using var quickRoi = new Mat(screenMat, quickRect);
                        var quickPos = LDPlayer.FindOutPoint(quickRoi, templateMat, percent, templateGray, out var quickStatus);
                        if (quickPos.HasValue)
                        {
                            imagePos = quickPos;
                            offsetX = quickRect.X;
                            offsetY = quickRect.Y;
                            matchStatus = quickStatus;
                        }
                    }
                }

                // 3. Fallback to full screen scan
                if (!imagePos.HasValue)
                {
                    if (templateMat.Width > screenMat.Width || templateMat.Height > screenMat.Height)
                    {
                        return new ImageMatchOutcome(ImageMatchStatus.Error, Point.Empty);
                    }

                    imagePos = LDPlayer.FindOutPoint(screenMat, templateMat, percent, templateGray, out matchStatus, screenGrayMat);
                }
            }

            if (!imagePos.HasValue)
            {
                return new ImageMatchOutcome(matchStatus, Point.Empty);
            }

            int centerX = imagePos.Value.X + offsetX + (templateMat.Width / 2);
            int centerY = imagePos.Value.Y + offsetY + (templateMat.Height / 2);

            // Update spatial cache with true center position
            _lastFoundLocations[cacheKey] = new Point(centerX, centerY);

            if (randomClick)
            {
                // Natural human jitter: Stay comfortably inside the inner 60% of the button boundary
                // so it looks completely organic, never hitting the exact pixel, but 100% guaranteed inside button
                int maxJitterX = Math.Max(2, (int)(templateMat.Width * 0.25));
                int maxJitterY = Math.Max(2, (int)(templateMat.Height * 0.25));
                centerX += Random.Shared.Next(-maxJitterX, maxJitterX + 1);
                centerY += Random.Shared.Next(-maxJitterY, maxJitterY + 1);
            }

            return new ImageMatchOutcome(ImageMatchStatus.Found, new Point(centerX, centerY));
        }

        public static string? ResolveImagePath(string fileName, string? workflowContext = null)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            string clean = fileName.Trim().Replace('\\', '/');
            string fileNameWithExt = clean.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                ? clean
                : clean + ".png";

            string[] candidateRoots = {
                Path.Combine(AppContext.BaseDirectory, ImageDirectoryName),
                Path.Combine(Directory.GetCurrentDirectory(), ImageDirectoryName)
            };

            if (fileNameWithExt.Contains('/'))
            {
                string localRel = fileNameWithExt.Replace('/', Path.DirectorySeparatorChar);
                foreach (var root in candidateRoots)
                {
                    string full = Path.GetFullPath(Path.Combine(root, localRel));
                    if (File.Exists(full)) return full;
                }
            }

            string baseFileName = Path.GetFileName(fileNameWithExt);

            var searchFolders = new List<string>();
            if (!string.IsNullOrWhiteSpace(workflowContext))
            {
                searchFolders.Add(workflowContext.Trim());
            }
            searchFolders.Add("Common");
            searchFolders.Add(string.Empty);

            foreach (var folder in searchFolders)
            {
                foreach (var root in candidateRoots)
                {
                    string target = string.IsNullOrEmpty(folder)
                        ? Path.Combine(root, baseFileName)
                        : Path.Combine(root, folder, baseFileName);

                    if (File.Exists(target))
                    {
                        return Path.GetFullPath(target);
                    }
                }
            }

            foreach (var root in candidateRoots)
            {
                if (Directory.Exists(root))
                {
                    try
                    {
                        var found = Directory.GetFiles(root, baseFileName, SearchOption.AllDirectories).FirstOrDefault();
                        if (found != null)
                        {
                            return Path.GetFullPath(found);
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return null;
        }

        public static string? ResolveMetadataPath(string fileName, string? workflowContext = null)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            string clean = fileName.Trim().Replace('\\', '/');
            string baseFileName = Path.GetFileNameWithoutExtension(clean) + ".meta.json";

            string[] candidateRoots = {
                Path.Combine(AppContext.BaseDirectory, ImageDirectoryName),
                Path.Combine(Directory.GetCurrentDirectory(), ImageDirectoryName)
            };

            var searchFolders = new List<string>();
            if (!string.IsNullOrWhiteSpace(workflowContext))
            {
                searchFolders.Add(workflowContext.Trim());
            }
            searchFolders.Add("Common");
            searchFolders.Add(string.Empty);

            foreach (var folder in searchFolders)
            {
                foreach (var root in candidateRoots)
                {
                    string target = string.IsNullOrEmpty(folder)
                        ? Path.Combine(root, baseFileName)
                        : Path.Combine(root, folder, baseFileName);

                    if (File.Exists(target))
                    {
                        return Path.GetFullPath(target);
                    }
                }
            }

            foreach (var root in candidateRoots)
            {
                if (Directory.Exists(root))
                {
                    try
                    {
                        var found = Directory.GetFiles(root, baseFileName, SearchOption.AllDirectories).FirstOrDefault();
                        if (found != null)
                        {
                            return Path.GetFullPath(found);
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return null;
        }

        private static Rectangle? LoadTemplateSearchRegion(string fileName, string? workflowContext = null)
        {
            string? imagePath = ResolveImagePath(fileName, workflowContext);
            string? metaPath = null;

            if (imagePath != null)
            {
                var directMeta = Path.ChangeExtension(imagePath, ".meta.json");
                if (File.Exists(directMeta))
                {
                    metaPath = directMeta;
                }
            }

            if (metaPath == null)
            {
                metaPath = ResolveMetadataPath(fileName, workflowContext);
            }

            if (metaPath == null || !File.Exists(metaPath))
            {
                return null;
            }

            try
            {
                var metadata = JsonConvert.DeserializeObject<ImageTemplateMetadata>(File.ReadAllText(metaPath));
                var crop = metadata?.Crop;
                if (crop == null || !crop.IsValid)
                {
                    return null;
                }

                int padding = metadata?.SearchPadding > 0 ? metadata.SearchPadding : DefaultMetadataSearchPadding;
                int left = Math.Max(0, Math.Min(crop.X1, crop.X2) - padding);
                int top = Math.Max(0, Math.Min(crop.Y1, crop.Y2) - padding);
                int right = Math.Max(crop.X1, crop.X2) + padding + 1;
                int bottom = Math.Max(crop.Y1, crop.Y2) + padding + 1;

                return Rectangle.FromLTRB(left, top, right, bottom);
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"Failed to load meta search region for {fileName}: {ex.Message}");
                return null;
            }
        }

        private static bool HasSearchRegion(int x1, int y1, int x2, int y2)
        {
            return x1 != 0 || y1 != 0 || x2 != 0 || y2 != 0;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            InvalidateTemplateCache();
        }
    }
}
