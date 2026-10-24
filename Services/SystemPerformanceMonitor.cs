using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Hauto.Core;
using Hauto.Model;

namespace Hauto.Services
{
    public static class SystemPerformanceMonitor
    {
        #region Win32 P/Invoke

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;

            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetSystemTimes(
            out System.Runtime.InteropServices.ComTypes.FILETIME lpIdleTime,
            out System.Runtime.InteropServices.ComTypes.FILETIME lpKernelTime,
            out System.Runtime.InteropServices.ComTypes.FILETIME lpUserTime);

        [StructLayout(LayoutKind.Sequential)]
        public struct MIB_TCPROW_OWNER_PID
        {
            public uint dwState;
            public uint dwLocalAddr;
            public byte localPort1;
            public byte localPort2;
            public byte localPort3;
            public byte localPort4;
            public uint dwRemoteAddr;
            public byte remotePort1;
            public byte remotePort2;
            public byte remotePort3;
            public byte remotePort4;
            public int dwOwningPid;

            public int LocalPort => (localPort1 << 8) | localPort2;
            public int RemotePort => (remotePort1 << 8) | remotePort2;
        }

        [DllImport("iphlpapi.dll", SetLastError = true)]
        public static extern uint GetExtendedTcpTable(
            IntPtr pTcpTable,
            ref int pdwSize,
            bool bOrder,
            int ulAf,
            int tableClass,
            uint reserved = 0);

        private const int AF_INET = 2;
        private const int TCP_TABLE_OWNER_PID_ALL = 5;

        #endregion

        private static ulong _prevIdleTime;
        private static ulong _prevKernelTime;
        private static ulong _prevUserTime;
        private static bool _hasPrevSystemTimes = false;

        private static readonly Dictionary<int, (TimeSpan TotalTime, DateTime Timestamp)> _processCpuHistory = new();
        private static readonly object _syncLock = new();

        private static ulong FileTimeToUInt64(System.Runtime.InteropServices.ComTypes.FILETIME ft)
        {
            return ((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
        }

        public static double GetSystemCpuPercentage()
        {
            lock (_syncLock)
            {
                if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
                {
                    return 0;
                }

                ulong idle = FileTimeToUInt64(idleFt);
                ulong kernel = FileTimeToUInt64(kernelFt);
                ulong user = FileTimeToUInt64(userFt);

                if (!_hasPrevSystemTimes)
                {
                    _prevIdleTime = idle;
                    _prevKernelTime = kernel;
                    _prevUserTime = user;
                    _hasPrevSystemTimes = true;
                    return 0;
                }

                ulong kernelDiff = kernel - _prevKernelTime;
                ulong userDiff = user - _prevUserTime;
                ulong idleDiff = idle - _prevIdleTime;

                _prevIdleTime = idle;
                _prevKernelTime = kernel;
                _prevUserTime = user;

                ulong total = kernelDiff + userDiff;
                if (total == 0) return 0;

                double cpu = (double)(total - idleDiff) * 100.0 / total;
                return Math.Clamp(cpu, 0.0, 100.0);
            }
        }

        public static (double UsedGb, double TotalGb, int Percent) GetSystemMemory()
        {
            try
            {
                var mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem))
                {
                    double totalGb = (double)mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                    double availGb = (double)mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                    double usedGb = Math.Max(0, totalGb - availGb);
                    return (usedGb, totalGb, (int)mem.dwMemoryLoad);
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("GetSystemMemory error", ex);
            }
            return (0, 0, 0);
        }

        public static Dictionary<int, int> GetPortToPidMap()
        {
            var map = new Dictionary<int, int>();
            int bufferSize = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref bufferSize, true, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
            if (bufferSize <= 0) return map;

            IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
            try
            {
                uint res = GetExtendedTcpTable(buffer, ref bufferSize, true, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
                if (res == 0)
                {
                    int numEntries = Marshal.ReadInt32(buffer);
                    IntPtr rowPtr = IntPtr.Add(buffer, 4);
                    int rowSize = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();

                    for (int i = 0; i < numEntries; i++)
                    {
                        var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(rowPtr);
                        int lPort = row.LocalPort;
                        int pid = row.dwOwningPid;
                        if (pid > 0 && lPort > 0)
                        {
                            if (!map.ContainsKey(lPort) || row.dwState == 2)
                            {
                                map[lPort] = pid;
                            }
                        }
                        rowPtr = IntPtr.Add(rowPtr, rowSize);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("GetPortToPidMap error", ex);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
            return map;
        }

        public static int ExtractPort(ProfileDetail profile)
        {
            if (profile == null) return 0;

            // 1. If MuMu Player: resolve actual host VM port (e.g. 16416 for E7-3, 16448 for E7)
            if (profile.DeviceType == "MuMu Player" || Hautoo.Winapi.AdbResolver.IsMuMuRunning())
            {
                int mPort = Hautoo.Winapi.AdbResolver.TryResolveMuMuPort(profile.Serial, profile.Name);
                if (mPort > 0) return mPort;
            }

            // 2. From Endpoint (e.g. 127.0.0.1:16384 or 127.0.0.1:5557)
            if (!string.IsNullOrWhiteSpace(profile.Endpoint))
            {
                int colon = profile.Endpoint.LastIndexOf(':');
                if (colon >= 0 && int.TryParse(profile.Endpoint.Substring(colon + 1), out int p) && p > 0)
                {
                    return p;
                }
            }

            // 2. From Serial (e.g. emulator-5556 -> 5557 or 127.0.0.1:5557)
            if (!string.IsNullOrWhiteSpace(profile.Serial))
            {
                if (profile.Serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(profile.Serial.Substring("emulator-".Length), out int cport) && cport > 0)
                    {
                        return cport + 1; // adbd port
                    }
                }

                int colon = profile.Serial.LastIndexOf(':');
                if (colon >= 0 && int.TryParse(profile.Serial.Substring(colon + 1), out int p) && p > 0)
                {
                    return p;
                }
            }

            // 3. From LDPlayer index: 5555 + (2 * index)
            if (profile.DeviceType == "LDPlayer" && profile.Index >= 0)
            {
                return 5555 + (profile.Index * 2);
            }

            return 0;
        }

        public static (string CpuText, string RamText, double CpuPercent, double RamMb) GetProcessStats(int pid)
        {
            if (pid <= 0) return ("—", "—", 0, 0);

            try
            {
                using var proc = Process.GetProcessById(pid);
                if (proc.HasExited) return ("—", "—", 0, 0);

                long wsBytes = proc.WorkingSet64;
                double ramMb = (double)wsBytes / (1024.0 * 1024.0);
                double ramGb = ramMb / 1024.0;
                string ramStr = ramGb >= 1.0 ? $"{ramGb:0.00} GB" : $"{ramMb:0} MB";

                TimeSpan totalTime = proc.TotalProcessorTime;
                DateTime now = DateTime.UtcNow;

                double cpuPercent = 0.0;
                lock (_syncLock)
                {
                    if (_processCpuHistory.TryGetValue(pid, out var prev))
                    {
                        double elapsedMs = (now - prev.Timestamp).TotalMilliseconds;
                        if (elapsedMs > 200)
                        {
                            double cpuMs = (totalTime - prev.TotalTime).TotalMilliseconds;
                            cpuPercent = (cpuMs / (elapsedMs * Environment.ProcessorCount)) * 100.0;
                            cpuPercent = Math.Clamp(cpuPercent, 0.0, 100.0);
                        }
                    }

                    _processCpuHistory[pid] = (totalTime, now);
                }

                string cpuStr = $"{cpuPercent:0.0}%";
                return (cpuStr, ramStr, cpuPercent, ramMb);
            }
            catch
            {
                return ("—", "—", 0, 0);
            }
        }

        public static void CleanupDeadPids(IEnumerable<int> activePids)
        {
            lock (_syncLock)
            {
                var activeSet = new HashSet<int>(activePids);
                var dead = _processCpuHistory.Keys.Where(k => !activeSet.Contains(k)).ToList();
                foreach (var d in dead)
                {
                    _processCpuHistory.Remove(d);
                }
            }
        }
    }
}
