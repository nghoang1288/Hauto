using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Hauto.Core;
using Hauto.Model;

namespace Hauto.Services
{
    public static class SettingsService
    {
        public const string SavedFileName = "Saved.txt";
        public const string WorkflowsDirectoryName = "Workflows";
        private const string SecretPrefix = "dpapi:";

        public const string DefaultSkipWorkflow = @"loop:
    scan:
        if exists(""skip2"", region=auto, percent=0.75):
            tap(1513, 52, wait=1)
            tap(1513, 52, wait=1)
            tap(928, 582, wait=1)
        if exists(""skiptutorial"", region=auto):
            tap(1460, 38, wait=1)
        if exists(""send"", region=auto):
            tap()
        if exists(""confirm"", region=auto):
            tap()
        if exists(""taptoclose"", region=full, percent=0.7):
            tap(wait=1) 
        if exists(""taptoretry"", region=full, percent=0.7):
            tap(wait=1) 
        if exists(""taptoclose2"", region=full, percent=0.7):
            tap(wait=1) 
        if exists(""rankup"", region=full, percent=0.7):
            tap(wait=1) 
        if exists(""viewstory"", region=auto):
            tap()
        if exists(""misssionclear"", region=auto):
            tap() 
        if exists(""donotshow"", region=auto):
            tap() 
        if exists(""reddot"", region=auto, percent=0.95):
            tap(wait=3) 
            click(""reddot"", region=(4,218,218,531), percent=0.65, wait=2)
            click(""free"", region=full, wait=3)
            tap(45, 35, wait=2)
            tap(45, 35, wait=2)
        if exists(""ready"", region=auto):
            tap(wait=1) 
        if exists(""selectteam"", region=auto):
            tap(wait=1) 
        if exists(""startquest"", region=auto):
            tap(wait=3) 
        if exists(""nextfloor"", region=auto):
            tap(wait=5) 
            tap(1438, 836, wait=3)
            tap(1438, 836, wait=3)
    wait(1)";

        public const string DefaultArenaWorkflow = @"loop:
    status(""Starting Arena..."")
    until_click(""arenaenemy"", region=(366, 77, 1184, 190), miss_tap=(642, 605), miss_wait=1, wait=2, timeout=30)
    tap(985, 618, wait=2)
    tap(1077, 683, wait=1)
    wait(10)
    until_click(""arenaconfirm"", region=auto, wait=2, timeout=30)";

        public static bool IsValidWorkflowName(string workflowName)
        {
            if (string.IsNullOrWhiteSpace(workflowName))
            {
                return false;
            }
            if (workflowName.Contains('/') || workflowName.Contains('\\') || workflowName.Contains(".."))
            {
                return false;
            }
            char[] invalidChars = Path.GetInvalidFileNameChars();
            if (workflowName.IndexOfAny(invalidChars) >= 0)
            {
                return false;
            }
            return true;
        }

        public static string ProtectSecret(string plainText)
        {
            if (string.IsNullOrEmpty(plainText) || plainText.StartsWith(SecretPrefix))
            {
                return plainText;
            }
            try
            {
                byte[] plainBytes = System.Text.Encoding.UTF8.GetBytes(plainText);
                byte[] encrypted = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
                return SecretPrefix + Convert.ToBase64String(encrypted);
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"ProtectSecret failed: {ex.Message}");
                return plainText;
            }
        }

        public static string UnprotectSecret(string cipherText)
        {
            if (string.IsNullOrEmpty(cipherText) || !cipherText.StartsWith(SecretPrefix))
            {
                return cipherText;
            }
            try
            {
                string base64 = cipherText[SecretPrefix.Length..];
                byte[] cipherBytes = Convert.FromBase64String(base64);
                byte[] decrypted = ProtectedData.Unprotect(cipherBytes, null, DataProtectionScope.CurrentUser);
                return System.Text.Encoding.UTF8.GetString(decrypted);
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"UnprotectSecret failed: {ex.Message}");
                return cipherText;
            }
        }

        public static bool SafeAtomicWriteText(string targetPath, string content, bool createBackup = true)
        {
            string? dir = Path.GetDirectoryName(targetPath);
            if (string.IsNullOrEmpty(dir)) return false;

            try
            {
                Directory.CreateDirectory(dir);
                string tempPath = Path.Combine(dir, $"{Path.GetFileName(targetPath)}.tmp.{Guid.NewGuid():N}");
                File.WriteAllText(tempPath, content ?? string.Empty, System.Text.Encoding.UTF8);

                if (File.Exists(targetPath))
                {
                    if (createBackup)
                    {
                        string backupPath = targetPath + ".bak";
                        try { File.Copy(targetPath, backupPath, overwrite: true); } catch { }
                    }
                    File.Move(tempPath, targetPath, overwrite: true);
                }
                else
                {
                    File.Move(tempPath, targetPath);
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"SafeAtomicWriteText failed for {targetPath}", ex);
                return false;
            }
        }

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

            settingData.TelegramBotToken = UnprotectSecret(settingData.TelegramBotToken);
            settingData.DiscordWebhookUrl = UnprotectSecret(settingData.DiscordWebhookUrl);

            if (settingData.Interval <= 0)
            {
                settingData.Interval = 1.0;
            }

            EnsureDefaultWorkflowScripts(settingData);
            return settingData;
        }

        public static bool SaveData(SettingData settingData)
        {
            try
            {
                EnsureDefaultWorkflowScripts(settingData);

                var clone = JsonConvert.DeserializeObject<SettingData>(JsonConvert.SerializeObject(settingData)) ?? settingData;
                clone.TelegramBotToken = ProtectSecret(clone.TelegramBotToken);
                clone.DiscordWebhookUrl = ProtectSecret(clone.DiscordWebhookUrl);

                string json = JsonConvert.SerializeObject(clone, Formatting.Indented);
                string path = ResolveSavedFilePath();
                bool ok = SafeAtomicWriteText(path, json);

                string currentDirTarget = Path.Combine(Directory.GetCurrentDirectory(), SavedFileName);
                if (!string.Equals(path, currentDirTarget, StringComparison.OrdinalIgnoreCase) && File.Exists(currentDirTarget))
                {
                    try { SafeAtomicWriteText(currentDirTarget, json, createBackup: false); } catch { }
                }

                WriteWorkflowFile("Skip", settingData.SkipWorkflow);
                WriteWorkflowFile("Arena", settingData.ArenaWorkflow);
                return ok;
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Error saving Saved.txt", ex);
                return false;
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
            if (!IsValidWorkflowName(workflowName))
            {
                return null;
            }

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

        public static bool WriteWorkflowFile(string workflowName, string content)
        {
            if (!IsValidWorkflowName(workflowName))
            {
                AppLogger.LogWarn($"Rejected invalid workflow name: '{workflowName}'");
                return false;
            }

            try
            {
                var dir = ResolveWorkflowsDirectory();
                var txtPath = Path.Combine(dir, $"{workflowName}.txt");
                var fullTarget = Path.GetFullPath(txtPath);
                var fullDir = Path.GetFullPath(dir);

                if (!fullTarget.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
                {
                    AppLogger.LogWarn($"Rejected workflow path escaping directory: '{fullTarget}'");
                    return false;
                }

                if (Directory.Exists(txtPath))
                {
                    AppLogger.LogError($"WriteWorkflowFile failed: target '{txtPath}' is an existing directory.");
                    return false;
                }

                return SafeAtomicWriteText(txtPath, content ?? string.Empty);
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"WriteWorkflowFile failed for {workflowName}", ex);
                return false;
            }
        }

        public static bool DeleteWorkflowFile(string workflowName)
        {
            if (!IsValidWorkflowName(workflowName))
            {
                return false;
            }

            try
            {
                var dir = ResolveWorkflowsDirectory();
                var txtPath = Path.Combine(dir, $"{workflowName}.txt");
                var wfPath = Path.Combine(dir, $"{workflowName}.workflow");
                bool deleted = false;
                if (File.Exists(txtPath))
                {
                    File.Delete(txtPath);
                    deleted = true;
                }
                if (File.Exists(wfPath))
                {
                    File.Delete(wfPath);
                    deleted = true;
                }
                return deleted;
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"DeleteWorkflowFile failed for {workflowName}", ex);
                return false;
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
