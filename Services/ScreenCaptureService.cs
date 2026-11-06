using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using AdvancedSharpAdbClient;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Hauto.Core;
using Hauto.Model;
using Hautoo.Winapi;
using Auto_LDPlayer;

namespace Hauto.Services
{
    public static class ScreenCaptureService
    {
        public static bool CanCaptureProfile(ProfileDetail profile)
        {
            return profile != null &&
                   profile.Client != null &&
                   profile.Device != null &&
                   profile.Device.State == DeviceState.Online;
        }

        public static async Task<Mat?> CaptureScreenMatAsync(ProfileDetail profile, CancellationToken cancellationToken)
        {
            if (profile == null)
            {
                return null;
            }

            await profile.CaptureLock.WaitAsync(cancellationToken);
            try
            {
                return await CaptureScreenMatCoreAsync(profile, cancellationToken);
            }
            finally
            {
                profile.CaptureLock.Release();
            }
        }

        private static async Task<Mat?> CaptureScreenMatCoreAsync(ProfileDetail profile, CancellationToken cancellationToken)
        {
            if (!CanCaptureProfile(profile))
            {
                if (!string.IsNullOrWhiteSpace(profile.Serial) && await TryAutoReconnectAsync(profile, cancellationToken))
                {
                    AppLogger.LogInfo($"Auto-reconnected profile {profile.Name} ({profile.Serial})");
                }

                if (!CanCaptureProfile(profile))
                {
                    profile.Status = "ADB not connected";
                    return null;
                }
            }

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return null;
                }

                try
                {
                    if (profile.Client == null || profile.Device == null)
                    {
                        await TryAutoReconnectAsync(profile, cancellationToken);
                        if (profile.Client == null || profile.Device == null)
                        {
                            return null;
                        }
                    }

                    bool isNewFb = false;
                    var fb = profile.Framebuffer;
                    if (fb == null || !string.Equals(fb.Device?.Serial, profile.Device?.Serial, StringComparison.OrdinalIgnoreCase))
                    {
                        profile.DisposeFramebuffer();
                        fb = profile.Client!.CreateRefreshableFramebuffer(profile.Device!);
                        profile.Framebuffer = fb;
                        isNewFb = true;
                    }

                    await fb.RefreshAsync(isNewFb, cancellationToken);
                    if (fb != null && fb.Data != null && fb.Data.Length > 0 && fb.Header.Width > 0 && fb.Header.Height > 0)
                    {
                        int w = (int)fb.Header.Width;
                        int h = (int)fb.Header.Height;
                        int bpp = (int)fb.Header.Bpp;
                        int channels = bpp == 32 ? 4 : (bpp == 24 ? 3 : 4);

                        var rawMat = profile.GetOrCreateRawMat(w, h, DepthType.Cv8U, channels);
                        int copyLen = Math.Min(fb.Data.Length, rawMat.Step * h);
                        Marshal.Copy(fb.Data, 0, rawMat.DataPointer, copyLen);

                        var bgrMat = new Mat();
                        try
                        {
                            if (channels == 4)
                            {
                                bool isRgba = fb.Header.Red.Offset == 0;
                                CvInvoke.CvtColor(rawMat, bgrMat, isRgba ? ColorConversion.Rgba2Bgr : ColorConversion.Bgra2Bgr);
                            }
                            else if (channels == 3)
                            {
                                bool isRgb = fb.Header.Red.Offset == 0;
                                if (isRgb)
                                {
                                    CvInvoke.CvtColor(rawMat, bgrMat, ColorConversion.Rgb2Bgr);
                                }
                                else
                                {
                                    rawMat.CopyTo(bgrMat);
                                }
                            }
                            else
                            {
                                rawMat.CopyTo(bgrMat);
                            }
                            return bgrMat;
                        }
                        catch
                        {
                            bgrMat.Dispose();
                            throw;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    AppLogger.LogWarn($"CaptureScreenMatAsync attempt {attempt} failed: {ex.Message}");
                    profile.DisposeFramebuffer();
                    if (IsAdbDisconnectedException(ex))
                    {
                        await TryAutoReconnectAsync(profile, cancellationToken);
                    }
                }
            }

            // Fallback: use GDI+ bitmap capture and convert
            using var fallbackBmp = await CaptureScreenCoreAsync(profile, cancellationToken);
            return fallbackBmp != null ? LDPlayer.BitmapToBgrMat(fallbackBmp) : null;
        }

        public static async Task<Bitmap?> CaptureScreenAsync(ProfileDetail profile, CancellationToken cancellationToken)
        {
            if (profile == null)
            {
                return null;
            }

            await profile.CaptureLock.WaitAsync(cancellationToken);
            try
            {
                return await CaptureScreenCoreAsync(profile, cancellationToken);
            }
            finally
            {
                profile.CaptureLock.Release();
            }
        }

        private static async Task<Bitmap?> CaptureScreenCoreAsync(ProfileDetail profile, CancellationToken cancellationToken)
        {
            if (!CanCaptureProfile(profile))
            {
                // Attempt auto-reconnect before failing immediately
                if (!string.IsNullOrWhiteSpace(profile.Serial))
                {
                    
                    if (await TryAutoReconnectAsync(profile, cancellationToken))
                    {
                        AppLogger.LogInfo($"Auto-reconnected profile {profile.Name} ({profile.Serial})");
                    }
                }

                if (!CanCaptureProfile(profile))
                {
                    profile.Status = "ADB not connected";
                    return null;
                }
            }

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return null;
                }

                try
                {
                    // Stage 1: Reusable Framebuffer capture (fastest in-memory capture)
                    try
                    {
                        bool isNewFb = false;
                        if (profile.Framebuffer == null || profile.Framebuffer.Device != profile.Device)
                        {
                            profile.DisposeFramebuffer();
                            profile.Framebuffer = profile.Client!.CreateRefreshableFramebuffer(profile.Device!);
                            isNewFb = true;
                        }

                        await profile.Framebuffer.RefreshAsync(isNewFb, cancellationToken);
                        return profile.Framebuffer?.ToImage();
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        AppLogger.LogWarn($"Framebuffer fast refresh failed on attempt {attempt}: {ex.Message}");

                        if (IsAdbDisconnectedException(ex))
                        {
                            
                            await TryAutoReconnectAsync(profile, cancellationToken);
                        }

                        // Stage 2: Reset header if stream was interrupted
                        try
                        {
                            if (profile.Framebuffer != null && profile.Device != null)
                            {
                                await profile.Framebuffer.RefreshAsync(true, cancellationToken);
                                return profile.Framebuffer.ToImage();
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch
                        {
                            // Recreate framebuffer on failure
                        }

                        profile.DisposeFramebuffer();
                        await Task.Delay(80, cancellationToken);

                        if (profile.Device != null && profile.Client != null)
                        {
                            // Try fresh GetFrameBufferAsync
                            return (Bitmap)await profile.Client.GetFrameBufferAsync(profile.Device, cancellationToken);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
                catch (Exception ex)
                {
                    profile.DisposeFramebuffer();
                    AppLogger.LogWarn($"Framebuffer capture failed on attempt {attempt}: {ex.Message}");

                    if (IsAdbDisconnectedException(ex))
                    {
                        
                        await TryAutoReconnectAsync(profile, cancellationToken);
                    }

                    // Stage 3: High-reliability fallback: exec-out screencap -p
                    if (attempt >= 2 && !string.IsNullOrWhiteSpace(profile.Serial))
                    {
                        try
                        {
                            var fallbackBmp = await CaptureViaExecOutAsync(profile.Serial, cancellationToken);
                            if (fallbackBmp != null)
                            {
                                return fallbackBmp;
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            return null;
                        }
                        catch (Exception fbEx)
                        {
                            AppLogger.LogWarn($"Fallback exec-out screencap failed on attempt {attempt}: {fbEx.Message}");
                        }
                    }

                    if (attempt < 3)
                    {
                        await Task.Delay(150 * attempt, cancellationToken);
                    }
                }
            }

            profile.Status = "screenshot retry...";
            return null;
        }

        public static bool IsAdbDisconnectedException(Exception ex)
        {
            if (ex == null) return false;
            if (ex is NullReferenceException || ex is ArgumentNullException) return true;
            string msg = ex.Message;
            return msg.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("offline", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("closed", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("forcibly closed", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("refused", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("closed by the remote host", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("device unauthorized", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("reset by peer", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("buffer", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains("EOF", StringComparison.OrdinalIgnoreCase);
        }

        public static async Task<bool> TryAutoReconnectAsync(ProfileDetail profile, CancellationToken cancellationToken)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.Serial))
            {
                return false;
            }

            try
            {
                profile.DisposeFramebuffer();
                string adbPath = LDPlayer.Pathadb;
                if (string.IsNullOrWhiteSpace(adbPath) || !File.Exists(adbPath))
                {
                    adbPath = AdbResolver.ResolveAdbPath(null);
                }
                if (!string.IsNullOrWhiteSpace(adbPath) && File.Exists(adbPath))
                {
                    AdbResolver.EnsureAdbServerRunning(adbPath);
                }

                var client = profile.Client ?? new AdbClient();
                profile.Client = client;

                if (profile.Serial?.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase) == true)
                {
                    var emuDevices = client.GetDevices().ToList();
                    var emuMatched = emuDevices.FirstOrDefault(d =>
                        string.Equals(d.Serial, profile.Serial, StringComparison.OrdinalIgnoreCase) &&
                        d.State == DeviceState.Online);

                    if (emuMatched != null)
                    {
                        profile.Device = emuMatched;
                        profile.DisposeFramebuffer();
                        return true;
                    }

                    return false;
                }

                string targetEndpoint = !string.IsNullOrWhiteSpace(profile.Endpoint)
                    ? profile.Endpoint
                    : (profile.Serial?.Contains(':') == true
                        ? profile.Serial
                        : string.Empty);

                if (!string.IsNullOrEmpty(targetEndpoint) && targetEndpoint.Contains(':'))
                {
                    string[] parts = targetEndpoint.Split(':');
                    if (parts.Length == 2 && int.TryParse(parts[1], out int port))
                    {
                        try
                        {
                            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                            cts.CancelAfter(2000);
                            await client.ConnectAsync(new System.Net.DnsEndPoint(parts[0], port), cts.Token);
                        }
                        catch
                        {
                            LDPlayer.ExecuteADB($"connect {targetEndpoint}", 2000, 0);
                        }
                    }
                    else
                    {
                        LDPlayer.ExecuteADB($"connect {targetEndpoint}", 2000, 0);
                    }
                }

                // Refresh device list and find our device
                var devices = client.GetDevices().ToList();
                var matched = devices.FirstOrDefault(d =>
                    (string.Equals(d.Serial, profile.Serial, StringComparison.OrdinalIgnoreCase) ||
                     (!string.IsNullOrEmpty(targetEndpoint) && string.Equals(d.Serial, targetEndpoint, StringComparison.OrdinalIgnoreCase)))
                    && d.State == DeviceState.Online);

                if (matched != null)
                {
                    profile.Device = matched;
                    profile.DisposeFramebuffer();
                    return true;
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogWarn($"TryAutoReconnectAsync failed for {profile.Name} ({profile.Serial}): {ex.Message}");
            }

            return false;
        }

        public static async Task<Bitmap?> CaptureViaExecOutAsync(string serial, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(serial))
            {
                return null;
            }

            string adbPath = LDPlayer.Pathadb;
            if (string.IsNullOrWhiteSpace(adbPath) || !File.Exists(adbPath))
            {
                adbPath = AdbResolver.ResolveAdbPath(null);
            }

            if (string.IsNullOrWhiteSpace(adbPath) || !File.Exists(adbPath))
            {
                return null;
            }

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = adbPath,
                    Arguments = $"-s {serial} exec-out screencap -p",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));
                var linkedToken = timeoutCts.Token;

                using var process = new Process { StartInfo = startInfo };
                if (!process.Start())
                {
                    return null;
                }

                using var ms = new MemoryStream();
                using var reg = linkedToken.Register(() =>
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                        }
                    }
                    catch
                    {
                    }
                });

                var stderrTask = process.StandardError.ReadToEndAsync(linkedToken);
                var stdoutTask = process.StandardOutput.BaseStream.CopyToAsync(ms, linkedToken);
                await Task.WhenAll(stdoutTask, stderrTask);
                await process.WaitForExitAsync(linkedToken);

                if (ms.Length > 0)
                {
                    ms.Position = 0;
                    using var original = new Bitmap(ms);
                    return new Bitmap(original);
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                AppLogger.LogWarn($"CaptureViaExecOutAsync timed out for {serial}");
                return null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"CaptureViaExecOutAsync error for serial {serial}", ex);
            }

            return null;
        }
    }
}
