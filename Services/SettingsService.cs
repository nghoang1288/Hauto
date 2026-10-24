using System;
using System.IO;
using Newtonsoft.Json;
using Hauto.Core;
using Hauto.Model;

namespace Hauto.Services
{
    public static class SettingsService
    {
        public const string SavedFileName = "Saved.txt";
        public const string WorkflowsDirectoryName = "Workflows";

        public const string DefaultSkipWorkflow = @"loop:
    scan:
        click(""skip"", region=(1076, 8, 1266, 77), then_tap=(644, 518), wait=2)
        click(""mainquest"", region=(960, 120, 999, 149), wait=5)
        click(""startmainquest"", region=(1190, 650, 1265, 704), wait=5)
        click(""arenaconfirm"", region=(1190, 650, 1265, 704), wait=2)
    wait(1)
    status(""Not found ..."")";

        public const string DefaultArenaWorkflow = @"loop:
    status(""Starting Arena..."")
    until_click(""arenaenemy"", region=(366, 77, 1184, 190), miss_tap=(642, 605), miss_wait=1, wait=2)
    tap(985, 618, wait=2)
    tap(1077, 683, wait=1)
    wait(10)
    until_click(""arenaconfirm"", region=auto, wait=2)";

        public static string ResolveSavedFilePath()
        {
            var baseDir = AppContext.BaseDirectory;
            var target = Path.Combine(baseDir, SavedFileName);
            if (File.Exists(target))
            {
                return target;
            }

            var currentDir = Path.Combine(Directory.GetCurrentDirectory(), SavedFileName);
            if (File.Exists(currentDir))
            {
                return currentDir;
            }

            return target;
        }

        public static SettingData LoadSavedData()
        {
            SettingData settingData;
            try
            {
                string path = ResolveSavedFilePath();
                if (File.Exists(path))
                {
                    string text = File.ReadAllText(path);
                    settingData = JsonConvert.DeserializeObject<SettingData>(text) ?? new SettingData();
                }
                else
                {
                    settingData = new SettingData();
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Error loading Saved.txt, using defaults", ex);
                settingData = new SettingData();
            }

            if (settingData.Interval <= 0)
            {
                settingData.Interval = 1.0;
            }

            EnsureDefaultWorkflowScripts(settingData);
            return settingData;
        }

        public static void SaveData(SettingData settingData)
        {
            try
            {
                EnsureDefaultWorkflowScripts(settingData);
                string json = JsonConvert.SerializeObject(settingData, Formatting.Indented);
                string path = ResolveSavedFilePath();
                File.WriteAllText(path, json);

                // Keep workspace root copy in sync if running from bin folder
                string currentDirTarget = Path.Combine(Directory.GetCurrentDirectory(), SavedFileName);
                if (!string.Equals(path, currentDirTarget, StringComparison.OrdinalIgnoreCase) && File.Exists(currentDirTarget))
                {
                    try { File.WriteAllText(currentDirTarget, json); } catch { }
                }

                WriteWorkflowFile("Skip", settingData.SkipWorkflow);
                WriteWorkflowFile("Arena", settingData.ArenaWorkflow);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Error saving Saved.txt", ex);
            }
        }

        public static string ResolveWorkflowsDirectory()
        {
            var baseDir = AppContext.BaseDirectory;
            var dir = Path.Combine(baseDir, WorkflowsDirectoryName);
            if (Directory.Exists(dir))
            {
                return dir;
            }

            var currentDir = Path.Combine(Directory.GetCurrentDirectory(), WorkflowsDirectoryName);
            if (Directory.Exists(currentDir))
            {
                return currentDir;
            }

            return dir;
        }

        public static string? TryReadWorkflowFile(string workflowName)
        {
            try
            {
                var dir = ResolveWorkflowsDirectory();
                var txtPath = Path.Combine(dir, $"{workflowName}.txt");
                if (File.Exists(txtPath))
                {
                    return File.ReadAllText(txtPath);
                }

                var wfPath = Path.Combine(dir, $"{workflowName}.workflow");
                if (File.Exists(wfPath))
                {
                    return File.ReadAllText(wfPath);
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"TryReadWorkflowFile failed for {workflowName}: {ex.Message}");
            }

            return null;
        }

        public static void WriteWorkflowFile(string workflowName, string content)
        {
            try
            {
                var dir = ResolveWorkflowsDirectory();
                Directory.CreateDirectory(dir);
                var txtPath = Path.Combine(dir, $"{workflowName}.txt");
                File.WriteAllText(txtPath, content ?? string.Empty);
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"WriteWorkflowFile failed for {workflowName}", ex);
            }
        }

        public static void EnsureDefaultWorkflowScripts(SettingData settingData)
        {
            try
            {
                var dir = ResolveWorkflowsDirectory();
                Directory.CreateDirectory(dir);

                var fileSkip = TryReadWorkflowFile("Skip");
                if (!string.IsNullOrWhiteSpace(fileSkip))
                {
                    settingData.SkipWorkflow = fileSkip;
                }
                else if (string.IsNullOrWhiteSpace(settingData.SkipWorkflow))
                {
                    settingData.SkipWorkflow = DefaultSkipWorkflow;
                }

                if (string.IsNullOrWhiteSpace(fileSkip))
                {
                    WriteWorkflowFile("Skip", settingData.SkipWorkflow);
                }

                var fileArena = TryReadWorkflowFile("Arena");
                if (!string.IsNullOrWhiteSpace(fileArena))
                {
                    settingData.ArenaWorkflow = fileArena;
                }
                else if (string.IsNullOrWhiteSpace(settingData.ArenaWorkflow))
                {
                    settingData.ArenaWorkflow = DefaultArenaWorkflow;
                }

                if (string.IsNullOrWhiteSpace(fileArena))
                {
                    WriteWorkflowFile("Arena", settingData.ArenaWorkflow);
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("EnsureDefaultWorkflowScripts error", ex);
            }
        }
    }
}
