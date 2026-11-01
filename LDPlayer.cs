
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Structure;

namespace Auto_LDPlayer
{
    public enum ImageMatchStatus
    {
        Found,
        NotFound,
        Busy,
        Error
    }

    internal class LDPlayer
    {
        private const int DefaultProcessTimeoutMilliseconds = 10000;

        public static string PathLd = @"D:\LDPlayer\LDPlayer9\ldconsole.exe";
        public static string Pathadb = @"D:\LDPlayer\LDPlayer9\adb.exe";

        //----------------------Tương Tác Tab Giả Lập--------------------------------//

        //Nhóm 1 - Thao Tác

        public static void Open(string param, string nameOrId)
        {
            ExecuteLd($"launch --{param} {nameOrId}");
        }

        public static void Open_App(string param, string nameOrId, string packageName)
        {
            ExecuteLd($"launchex --{param} {nameOrId} --packagename {packageName}");
        }

        public static void Close(string param, string nameOrId)
        {
            ExecuteLd($"quit --{param} {nameOrId}");
        }

        public static void CloseAll()
        {
            ExecuteLd("quitall");
        }

        public static void ReBoot(string param, string nameOrId)
        {
            ExecuteLd($"reboot --{param} {nameOrId}");
        }

        //Nhóm 2 - Tuỳ Chỉnh Thêm

        public static void Create(string name)
        {
            ExecuteLd("add --name " + name);
        }

        public static void Copy(string name, string fromNameOrId)
        {
            ExecuteLd($"copy --name {name} --from {fromNameOrId}");
        }

        public static void Delete(string param, string nameOrId)
        {
            ExecuteLd($"remove --{param} {nameOrId}");
        }

        public static void ReName(string param, string nameOrId, string titleNew)
        {
            ExecuteLd($"rename --{param} {nameOrId} --title {titleNew}");
        }

        //Nhóm 3 - Change Setting

        public static void InstallApp_File(string param, string nameOrId, string fileName)
        {
            ExecuteLd($@"installapp --{param} {nameOrId} --filename ""{fileName}""");
        }

        public static void InstallApp_Package(string param, string nameOrId, string packageName)
        {
            ExecuteLd($"installapp --{param} {nameOrId} --packagename {packageName}");
        }

        public static void UnInstallApp(string param, string nameOrId, string packageName)
        {
            ExecuteLd($"uninstallapp --{param} {nameOrId} --packagename {packageName}");
        }

        public static void RunApp(string param, string nameOrId, string packageName)
        {
            ExecuteLd($"runapp --{param} {nameOrId} --packagename {packageName}");
        }

        public static void KillApp(string param, string nameOrId, string packageName)
        {
            ExecuteLd($"killapp --{param} {nameOrId} --packagename {packageName}");
        }

        public static void Locate(string param, string nameOrId, string lng, string lat)
        {
            ExecuteLd($"locate --{param} {nameOrId} --LLI {lng},{lat}");
        }

        public static void Change_Property(string param, string nameOrId, string cmd)
        {
            ExecuteLd($"modify --{param} {nameOrId} {cmd}");
            //[--resolution ]
            //[--cpu < 1 | 2 | 3 | 4 >]
            //[--memory < 512 | 1024 | 2048 | 4096 | 8192 >]
            //[--manufacturer asus]
            //[--model ASUS_Z00DUO]
            //[--pnumber 13812345678]
            //[--imei ]
            //[--imsi ]    
            //[--simserial ]
            //[--androidid ]
            //[--mac ]
            //[--autorotate < 1 | 0 >]
            //[--lockwindow < 1 | 0 >]
        }

        public static void SetProp(string param, string nameOrId, string key, string value)
        {
            ExecuteLd($"setprop --{param} {nameOrId} --key {key} --value {value}");
        }

        public static string GetProp(string param, string nameOrId, string key)
        {
            return ExecuteLdForResult($"getprop --{param} {nameOrId} --key {key}");
        }

        public static string Adb(string param, string nameOrId, string cmd, int timeout = 10000, int retry = 1)
        {
            return ExecuteLdForResult($"adb --{param} \"{nameOrId}\" --command \"{cmd}\"", timeout,
                retry);
        }

        public static void DownCpu(string param, string nameOrId, string rate)
        {
            ExecuteLd($"downcpu --{param} {nameOrId} --rate {rate}");
        }

        public static void Backup(string param, string nameOrId, string filePath)
        {
            ExecuteLd($@"backup --{param} {nameOrId} --file ""{filePath}""");
        }

        public static void Restore(string param, string nameOrId, string filePath)
        {
            ExecuteLd($@"restore --{param} {nameOrId} --file ""{filePath}""");
        }

        public static void Action(string param, string nameOrId, string key, string value)
        {
            ExecuteLd($"action --{param} {nameOrId} --key {key} --value {value}");
        }

        public static void Scan(string param, string nameOrId, string filePath)
        {
            ExecuteLd($"scan --{param} {nameOrId} --file {filePath}");
        }

        public static void SortWnd()
        {
            ExecuteLd("sortWnd");
        }

        public static void ZoomIn(string param, string nameOrId)
        {
            ExecuteLd($"zoomIn --{param} {nameOrId}");
        }

        public static void ZoomOut(string param, string nameOrId)
        {
            ExecuteLd($"zoomOut --{param} {nameOrId}");
        }

        public static void Pull(string param, string nameOrId, string remoteFilePath, string localFilePath)
        {
            ExecuteLd($@"pull --{param} {nameOrId} --remote ""{remoteFilePath}"" --local ""{localFilePath}""");
        }

        public static void Push(string param, string nameOrId, string remoteFilePath, string localFilePath)
        {
            ExecuteLd($@"push --{param} {nameOrId} --remote ""{remoteFilePath}"" --local ""{localFilePath}""");
        }

        public static void BackupApp(string param, string nameOrId, string packageName, string filePath)
        {
            ExecuteLd($@"backupapp --{param} {nameOrId} --packagename {packageName} --file ""{filePath}""");
        }

        public static void RestoreApp(string param, string nameOrId, string packageName, string filePath)
        {
            ExecuteLd($@"restoreapp --{param} {nameOrId} --packagename {packageName} --file ""{filePath}""");
        }

        public static void GolabalConfig(string param, string nameOrId, string fps, string audio, string fastPlay,
            string cleanMode)
        {
            //  [--fps <0~60>] [--audio <1 | 0>] [--fastplay <1 | 0>] [--cleanmode <1 | 0>]
            ExecuteLd(
                $"globalsetting --{param} {nameOrId} --audio {audio} --fastplay {fastPlay} --cleanmode {cleanMode}");
        }

        public static List<string> GetDevices()
        {
            var arr = ExecuteLdForResult("list").Trim().Split('\n');
            for (var i = 0; i < arr.Length; i++)
            {
                if (arr[i] == "")
                    return new List<string>();
                arr[i] = arr[i].Trim();
            }

            //System.Windows.Forms.MessageBox.Show(string.Join("|", arr));
            return arr.ToList();
        }

        public static List<string> GetDevicesRunning()
        {
            var arr = ExecuteLdForResult("runninglist").Trim().Split('\n');
            for (var i = 0; i < arr.Length; i++)
            {
                if (arr[i] == "")
                    return new List<string>();
                arr[i] = arr[i].Trim();
            }

            //System.Windows.Forms.MessageBox.Show(string.Join("|", arr));
            return arr.ToList();
        }

        public static bool IsDeviceRunning(string param, string nameOrId)
        {
            var result = ExecuteLdForResult($"isrunning --{param} {nameOrId}").Trim();
            return result == "running";
        }

        public static List<LDevice> GetDevices2()
        {
            return ParseDevices(ExecuteLdForResult("list2"));
        }

        public static List<LDevice> GetDevices2Running()
        {
            var runningDevices = new HashSet<string>(GetDevicesRunning(), StringComparer.OrdinalIgnoreCase);
            return ParseDevices(ExecuteLdForResult("list2"))
                .Where(device => device.name != null && runningDevices.Contains(device.name))
                .ToList();
        }

        private static List<LDevice> ParseDevices(string output)
        {
            var devices = new List<LDevice>();
            if (string.IsNullOrWhiteSpace(output))
            {
                return devices;
            }

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                if (TryParseDevice(line, out var device))
                {
                    devices.Add(device);
                }
            }

            return devices;
        }

        private static bool TryParseDevice(string line, out LDevice device)
        {
            device = new LDevice();

            try
            {
                var detail = line.Trim().Split(',');
                if (detail.Length < 7)
                {
                    return false;
                }

                device.index = int.Parse(detail[0]);
                device.name = detail[1];
                device.topHandle = new IntPtr(Convert.ToInt64(detail[2], 16));
                device.bindHandle = new IntPtr(Convert.ToInt64(detail[3], 16));
                device.androidState = int.Parse(detail[4]);
                device.dnplayerPID = int.Parse(detail[5]);
                device.vboxPID = int.Parse(detail[6]);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool ExecuteLd(string cmd)
        {
            return ExecuteProcess(PathLd, cmd);
        }

        public static bool ExecuteADB(string cmd)
        {
            return ExecuteProcess(Pathadb, cmd);
        }

        public static string ExecuteLdForResult(string cmdCommand, int timeout = 10000, int retry = 2)
        {
            return ExecuteProcessForResult(PathLd, cmdCommand, timeout, retry);
        }

        private static bool ExecuteProcess(string fileName, string arguments, int timeout = DefaultProcessTimeoutMilliseconds)
        {
            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
            {
                return false;
            }

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            try
            {
                process.Start();
                if (!process.WaitForExit(timeout))
                {
                    TryKill(process);
                    return false;
                }

                return process.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        private static string ExecuteProcessForResult(string fileName, string arguments, int timeout, int retry)
        {
            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
            {
                return string.Empty;
            }

            for (int attempt = 0; attempt <= retry; attempt++)
            {
                try
                {
                    using var process = new Process
                    {
                        StartInfo = new ProcessStartInfo
                        {
                            FileName = fileName,
                            Arguments = arguments,
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            WindowStyle = ProcessWindowStyle.Hidden,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true
                        }
                    };

                    process.Start();
                    var outputTask = process.StandardOutput.ReadToEndAsync();
                    var errorTask = process.StandardError.ReadToEndAsync();
                    var exitTask = process.WaitForExitAsync();

                    if (Task.WaitAny(new Task[] { exitTask }, timeout) == -1)
                    {
                        TryKill(process);
                        continue;
                    }

                    Task.WaitAll(new Task[] { outputTask, errorTask }, 1000);
                    return outputTask.GetAwaiter().GetResult();
                }
                catch
                {
                    if (attempt == retry)
                    {
                        break;
                    }
                }
            }

            return string.Empty;
        }

        private static void TryKill(Process process)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // ignored
            }
        }

        public static Point GetScreenResolution(string param, string nameOrId)
        {
            try
            {
                var str1 = Adb(param, nameOrId, "shell dumpsys display | grep \"mCurrentDisplayRect\"");
                if (!string.IsNullOrWhiteSpace(str1))
                {
                    var match = System.Text.RegularExpressions.Regex.Match(str1, @"\b(\d{3,4})\s*,\s*(\d{3,4})\b");
                    if (match.Success &&
                        int.TryParse(match.Groups[1].Value, out int w) &&
                        int.TryParse(match.Groups[2].Value, out int h) &&
                        w > 0 && h > 0)
                    {
                        return new Point(w, h);
                    }
                }
            }
            catch
            {
            }
            return new Point(1280, 720);
#if false
            var str2 = str1.Substring(str1.IndexOf("- ", StringComparison.Ordinal));
            var strArray = str2.Substring(str2.IndexOf(' '), str2.IndexOf(')') - str2.IndexOf(' ')).Split(',');
#endif
        }

        public static void TapByPercent(string param, string nameOrId, double x, double y)
        {
            var screenResolution = GetScreenResolution(param, nameOrId);
            var num1 = (int)(x * (screenResolution.X * 1.0 / 100.0));
            var num2 = (int)(y * (screenResolution.Y * 1.0 / 100.0));
            Tap(param, nameOrId, num1, num2);
        }

        public static void Tap(string param, string nameOrId, int x, int y, int jitter = 3)
        {
            if (jitter > 0)
            {
                x += Random.Shared.Next(-jitter, jitter + 1);
                y += Random.Shared.Next(-jitter, jitter + 1);
            }
            var cmdCommand = $"shell input tap {x} {y}";
            Adb(param, nameOrId, cmdCommand, 2000);
        }
        //public static void Tap(string param, string nameOrId, int x, int y, int count = 1)
        //{
        //    var cmdCommand = $"shell input tap {x} {y}";
        //    for (var index = 1; index < count; ++index)
        //        cmdCommand += (" && " + cmdCommand);
        //    Adb(param, nameOrId, cmdCommand, 200);
        //}

        public static void PressKey(string param, string nameOrId, LdAdbKeyEvent key)
        {
            Adb(param, nameOrId, $"shell input keyevent {key}", 200);
        }

        public static void SwipeByPercent(string param, string nameOrId, double x1, double y1, double x2, double y2,
            int duration = 100)
        {
            var screenResolution = GetScreenResolution(param, nameOrId);
            var num1 = (int)(x1 * (screenResolution.X * 1.0 / 100.0));
            var num2 = (int)(y1 * (screenResolution.Y * 1.0 / 100.0));
            var num3 = (int)(x2 * (screenResolution.X * 1.0 / 100.0));
            var num4 = (int)(y2 * (screenResolution.Y * 1.0 / 100.0));
            Swipe(param, nameOrId, num1, num2, num3, num4, duration);
        }

        public static void Swipe(string param, string nameOrId, int x1, int y1, int x2, int y2, int duration = 100)
        {
            Adb(param, nameOrId, $"shell input swipe {x1} {y1} {x2} {y2} {duration}", 200);
        }


        public static void InputText(string param, string nameOrId, string text)
        {
            Adb(param, nameOrId,
                $"shell input text \"{text.Replace(" ", "%s").Replace("&", "\\&").Replace("<", "\\<").Replace(">", "\\>").Replace("?", "\\?").Replace(":", "\\:").Replace("{", "\\{").Replace("}", "\\}").Replace("[", "\\[").Replace("]", "\\]").Replace("|", "\\|")}\""
            );
        }

        public static void LongPress(string param, string nameOrId, int x, int y, int duration = 100)
        {
            Swipe(param, nameOrId, x, y, x, y, duration);
        }

        public static Bitmap? ScreenShoot(string param, string nameOrId, bool isDeleteImageAfterCapture = true,
            string fileName = "screenShoot.png")
        {
            var str1 = param + "_" + nameOrId;


            var path = Path.GetFileNameWithoutExtension(fileName) + str1 + Path.GetExtension(fileName);
            if (File.Exists(path))
                try
                {
                    File.Delete(path);
                }
                catch (Exception)
                {
                    // ignored
                }

            var filename = Directory.GetCurrentDirectory() + "\\" + path;
            var str2 = $"\"{Directory.GetCurrentDirectory().Replace("\\\\", "\\")}\"";
            var cmdCommand1 = $"shell screencap -p \"/sdcard/{path}\"";
            var cmdCommand2 = $"pull /sdcard/{path} {str2}";
            Adb(param, nameOrId, cmdCommand1);
            Adb(param, nameOrId, cmdCommand2);
            Bitmap? bitmap = null;
            try
            {
                using (var original = new Bitmap(filename))
                {
                    bitmap = new Bitmap(original);
                }
            }
            catch
            {
                // ignored
            }

            if (!isDeleteImageAfterCapture) return bitmap;
            try
            {
                File.Delete(path);
            }
            catch
            {
                // ignored
            }

            try
            {
                Adb(param, nameOrId, $"shell \"rm /sdcard/{path}\"");
            }
            catch
            {
                // ignored
            }

            return bitmap;
        }
        public static string ScreenShootsave(string param, string nameOrId, string fileName = "screenShootsave.png")
        {
  
            if (File.Exists(fileName)) File.Delete(fileName);

            var str2 = $"\"{Directory.GetCurrentDirectory().Replace("\\\\", "\\")}\"";
            var cmdCommand1 = $"shell screencap -p \"/sdcard/{fileName}\"";
            var cmdCommand2 = $"pull /sdcard/{fileName} {str2}";
            Adb(param, nameOrId, cmdCommand1);
            Adb(param, nameOrId, cmdCommand2);
            try
            {
                Adb(param, nameOrId, $"shell \"rm /sdcard/{fileName}\"");
            }
            catch
            {
                return "fail";
            }

            return "ok";
        }
        public static Bitmap? ScreenShootADB(string DeviceID)
        {
            var process = new System.Diagnostics.Process();
            var start = new System.Diagnostics.ProcessStartInfo()
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                FileName = LDPlayer.Pathadb,
                Arguments = "-s " + DeviceID + " shell screencap -p"
            };
            process.StartInfo = start;
            process.Start();
            var stream = process.StandardOutput.BaseStream;
            List<byte> data = new List<byte>(1024);

            int read = 0;
            bool isCR = false;
            do
            {
                byte[] buf = new byte[1024];
                read = stream.Read(buf, 0, buf.Length);

                for (int i = 0; i < read; i++) //convert CRLF to LF 
                {
                    if (isCR && buf[i] == 0x0A)
                    {
                        isCR = false;
                        data.RemoveAt(data.Count - 1);
                        data.Add(buf[i]);
                        continue;
                    }
                    isCR = buf[i] == 0x0D;
                    data.Add(buf[i]);
                }
            }
            while (read > 0);

            if (data.Count == 0)
            {
                //Console.WriteLine("fail");
                return null;
            }

            return new Bitmap(new MemoryStream(data.ToArray()));
        }


        public static string ExecuteADB(string cmdCommand, int timeout = 10000, int retry = 2)
        {
            return ExecuteProcessForResult(Pathadb, cmdCommand, timeout, retry);
        }
        public static void PlanModeOn(string param, string nameOrId, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
                return;
            Adb(param, nameOrId, " settings put global airplane_mode_on 1");
            Adb(param, nameOrId, "am broadcast -a android.intent.action.AIRPLANE_MODE");
        }

        public static void PlanModeOff(string param, string nameOrId, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
                return;
            Adb(param, nameOrId, " settings put global airplane_mode_on 0");
            Adb(param, nameOrId, "am broadcast -a android.intent.action.AIRPLANE_MODE");
        }

        public static void Delay(double delayTime)
        {
            for (var num = 0.0; num < delayTime; num += 100.0)
                Thread.Sleep(TimeSpan.FromMilliseconds(100.0));
        }

        public static Point? FindImage(string param, string nameOrId, string imagePath, int count = 5)
        {
            var files = new DirectoryInfo(imagePath).GetFiles();
            do
            {
                Bitmap? mainBitmap = null;
                var num = 3;
                do
                {
                    try
                    {
                        mainBitmap = ScreenShoot(param, nameOrId);
                        break;
                    }
                    catch (Exception)
                    {
                        --num;
                        Delay(1000.0);
                    }
                } while (num > 0);

                if (mainBitmap == null)
                    return new Point?();
                using (mainBitmap)
                {
                    var image = new Point?();
                    foreach (var fileSystemInfo in files)
                    {
                        using var subBitmap = (Bitmap)Image.FromFile(fileSystemInfo.FullName);
                        image = FindOutPoint(mainBitmap, subBitmap);
                        if (image.HasValue)
                            break;
                    }

                    if (image.HasValue)
                        return image;
                }
                Delay(2000.0);
                --count;
            } while (count > 0);

            return new Point?();
        }

        public static bool FindImageAndClick(string param, string nameOrId, string imagePath, int count = 5)
        {
            var point = FindImage(param, nameOrId, imagePath, count);
            if (!point.HasValue) return false;
            Tap(param, nameOrId, point.Value.X, point.Value.Y);
            return true;
        }


        // Điều Hướng
        public static void Back(string param, string nameOrId)
        {
            PressKey(param, nameOrId, LdAdbKeyEvent.KEYCODE_BACK);
        }

        public static void Home(string param, string nameOrId)
        {
            PressKey(param, nameOrId, LdAdbKeyEvent.KEYCODE_HOME);
        }

        public static void Menu(string param, string nameOrId)
        {
            PressKey(param, nameOrId, LdAdbKeyEvent.KEYCODE_APP_SWITCH);
        }


        //IMG OpenCV
        public static bool Tap_Img(string param, string nameOrId, Bitmap imgFind)
        {
            using var bm = (Bitmap)imgFind.Clone();
            using var screen = ScreenShoot(param, nameOrId);
            if (screen == null) return false;
            var point = FindOutPoint(screen, bm);
            if (point == null) return false;
            Tap(param, nameOrId, point.Value.X, point.Value.Y);
            return true;

            //MessageBox.Show("Tìm không ra");
        }

        //Change Proxy
        public static void ChangeProxy(string param, string nameOrId, string ipProxy, string portProxy)
        {
            Adb(param, nameOrId, $"shell settings put global http_proxy {ipProxy}:{portProxy}");
        }

        public static void RemoveProxy(string param, string nameOrId)
        {
            Adb(param, nameOrId, "shell settings put global http_proxy :0");
        }
        public static Mat BitmapToBgrMat(Bitmap bitmap)
        {
            if (bitmap == null) return new Mat();
            using var raw = BitmapExtension.ToMat(bitmap);
            if (raw.NumberOfChannels == 3)
            {
                return raw.Clone();
            }

            var bgr = new Mat();
            if (raw.NumberOfChannels == 4)
            {
                CvInvoke.CvtColor(raw, bgr, ColorConversion.Bgra2Bgr);
            }
            else if (raw.NumberOfChannels == 1)
            {
                CvInvoke.CvtColor(raw, bgr, ColorConversion.Gray2Bgr);
            }
            else
            {
                raw.CopyTo(bgr);
            }
            return bgr;
        }

        private static readonly System.Threading.SemaphoreSlim _matchThrottle = new(2, 2);

        public static Mat EnsureGrayMat(Mat src)
        {
            if (src.NumberOfChannels == 1)
            {
                return src.Clone();
            }
            var gray = new Mat();
            if (src.NumberOfChannels == 4)
            {
                CvInvoke.CvtColor(src, gray, ColorConversion.Bgra2Gray);
            }
            else
            {
                CvInvoke.CvtColor(src, gray, ColorConversion.Bgr2Gray);
            }
            return gray;
        }

        public static Point? FindOutPoint(Mat screenMat, Mat templateMat, double percent = 0.95, Mat? templateGrayMat = null)
        {
            return FindOutPoint(screenMat, templateMat, percent, templateGrayMat, out _);
        }

        public static Point? FindOutPoint(Mat screenMat, Mat templateMat, double percent, Mat? templateGrayMat, out ImageMatchStatus status, Mat? screenGrayMat = null)
        {
            if (templateMat == null || screenMat == null)
            {
                status = ImageMatchStatus.Error;
                return null;
            }
            if (templateMat.Width > screenMat.Width || templateMat.Height > screenMat.Height)
            {
                status = ImageMatchStatus.Error;
                return null;
            }

            bool isLarge = (screenMat.Width * screenMat.Height) > 400000;
            bool lockTaken = false;

            try
            {
                if (isLarge)
                {
                    lockTaken = _matchThrottle.Wait(1500);
                    if (!lockTaken)
                    {
                        Hauto.Core.AppLogger.LogWarn("FindOutPoint: match throttle timeout (system overloaded). Skipping match.");
                        status = ImageMatchStatus.Busy;
                        return null;
                    }
                }

                using Mat result = new Mat();

                // Dành cho ảnh quét diện rộng hoặc full màn hình:
                // Sử dụng Grayscale + Kim tự tháp 2 giai đoạn (Pyramid Search)
                // Giảm 90% bộ nhớ và tăng tốc độ tìm kiếm 5x - 10x!
                if (isLarge)
                {
                    Mat screenGray = screenGrayMat ?? EnsureGrayMat(screenMat);
                    bool disposeScreenGray = (screenGrayMat == null);
                    Mat templateGray = templateGrayMat ?? EnsureGrayMat(templateMat);
                    bool disposeTemplateGray = (templateGrayMat == null);

                    try
                    {
                        bool ranPyramid = false;
                        // Giai đoạn 1: PyrDown 2x tìm ứng viên nhanh (khi template đủ lớn >= 24x24)
                        if (templateGray.Width >= 24 && templateGray.Height >= 24 &&
                            screenGray.Width >= 200 && screenGray.Height >= 200)
                        {
                            ranPyramid = true;
                            using var screenSmall = new Mat();
                            using var templateSmall = new Mat();
                            CvInvoke.PyrDown(screenGray, screenSmall);
                            CvInvoke.PyrDown(templateGray, templateSmall);

                            using var resultSmall = new Mat();
                            CvInvoke.MatchTemplate(screenSmall, templateSmall, resultSmall, TemplateMatchingType.CcoeffNormed);

                            double sMin = 0, sMax = 0;
                            Point sMinLoc = new(), sMaxLoc = new();
                            CvInvoke.MinMaxLoc(resultSmall, ref sMin, ref sMax, ref sMinLoc, ref sMaxLoc);

                            // Ngưỡng phát hiện ứng viên thu nhỏ (dung sai nhỏ do mất nét khi nén)
                            if (sMax >= (percent - 0.15))
                            {
                                int candX = sMaxLoc.X * 2;
                                int candY = sMaxLoc.Y * 2;
                                int pad = 25;

                                int roiX = Math.Max(0, candX - pad);
                                int roiY = Math.Max(0, candY - pad);
                                int roiW = Math.Min(screenGray.Width - roiX, templateGray.Width + (pad * 2));
                                int roiH = Math.Min(screenGray.Height - roiY, templateGray.Height + (pad * 2));

                                if (roiW >= templateGray.Width && roiH >= templateGray.Height)
                                {
                                    var roiRect = new Rectangle(roiX, roiY, roiW, roiH);
                                    using var localRoi = new Mat(screenGray, roiRect);
                                    using var localResult = new Mat();
                                    CvInvoke.MatchTemplate(localRoi, templateGray, localResult, TemplateMatchingType.CcoeffNormed);

                                    double lMin = 0, lMax = 0;
                                    Point lMinLoc = new(), lMaxLoc = new();
                                    CvInvoke.MinMaxLoc(localResult, ref lMin, ref lMax, ref lMinLoc, ref lMaxLoc);

                                    if (lMax >= percent)
                                    {
                                        status = ImageMatchStatus.Found;
                                        return new Point(roiX + lMaxLoc.X, roiY + lMaxLoc.Y);
                                    }
                                }
                            }
                        }

                        // Giai đoạn dự phòng: chỉ chạy quét toàn màn hình độ phân giải gốc nếu kim tự tháp không chạy được
                        // (template quá nhỏ < 24x24 hoặc ảnh nhỏ < 200x200).
                        if (!ranPyramid)
                        {
                            CvInvoke.MatchTemplate(screenGray, templateGray, result, TemplateMatchingType.CcoeffNormed);
                            double minVal = 0, maxVal = 0;
                            Point minLoc = new(), maxLoc = new();
                            CvInvoke.MinMaxLoc(result, ref minVal, ref maxVal, ref minLoc, ref maxLoc);
                            if (maxVal >= percent)
                            {
                                status = ImageMatchStatus.Found;
                                return maxLoc;
                            }
                        }

                        status = ImageMatchStatus.NotFound;
                        return null;
                    }
                    finally
                    {
                        if (disposeTemplateGray)
                        {
                            templateGray.Dispose();
                        }
                        if (disposeScreenGray)
                        {
                            screenGray.Dispose();
                        }
                    }
                }
                else
                {
                    CvInvoke.MatchTemplate(screenMat, templateMat, result, TemplateMatchingType.CcoeffNormed);
                    double minVal = 0, maxVal = 0;
                    Point minLoc = new(), maxLoc = new();
                    CvInvoke.MinMaxLoc(result, ref minVal, ref maxVal, ref minLoc, ref maxLoc);
                    if (maxVal >= percent)
                    {
                        status = ImageMatchStatus.Found;
                        return maxLoc;
                    }

                    status = ImageMatchStatus.NotFound;
                    return null;
                }
            }
            catch (Emgu.CV.Util.CvException cvEx)
            {
                Hauto.Core.AppLogger.LogWarn($"OpenCV MatchTemplate warning: {cvEx.Message}");
                status = ImageMatchStatus.Error;
                return null;
            }
            catch (Exception ex)
            {
                Hauto.Core.AppLogger.LogWarn($"FindOutPoint error: {ex.Message}");
                status = ImageMatchStatus.Error;
                return null;
            }
            finally
            {
                if (lockTaken)
                {
                    _matchThrottle.Release();
                }
            }
        }

        public static Point? FindOutPoint(Bitmap mainBitmap, Bitmap subBitmap, double percent = 0.95)
        {
            if (subBitmap == null || mainBitmap == null) return null;
            if (subBitmap.Width > mainBitmap.Width || subBitmap.Height > mainBitmap.Height) return null;

            using var mainMat = BitmapToBgrMat(mainBitmap);
            using var subMat = BitmapToBgrMat(subBitmap);
            return FindOutPoint(mainMat, subMat, percent);
        }

        public static Point? FindOutPoint2(Bitmap mainBitmap, Bitmap subBitmap, double percent = 0.9)
        {
            if (subBitmap == null || mainBitmap == null) return null;
            if (subBitmap.Width > mainBitmap.Width || subBitmap.Height > mainBitmap.Height) return null;

            using Image<Bgr, byte> image = mainBitmap.ToImage<Bgr, byte>();
            using Image<Bgr, byte> template = subBitmap.ToImage<Bgr, byte>();
            using Mat imgout = new Mat();
            CvInvoke.MatchTemplate(image, template, imgout, TemplateMatchingType.SqdiffNormed);
            double minVal = 0.0;
            double maxVal = 0.0;
            Point minLoc = new();
            Point maxLoc = new();
            CvInvoke.MinMaxLoc(imgout, ref minVal, ref maxVal, ref minLoc, ref maxLoc);
            if (minVal <= (1.0 - percent))
            {
                return minLoc;
            }
            return null;

        }
        public static string Adb2(string param, string nameOrId, string cmd, int timeout = 10000, int retry = 1)
        {
            return ExecuteLdForResult($"adb --{param} \"{nameOrId}\" --command \"{cmd}\"", timeout,
                retry);
        }

  
    }
}
