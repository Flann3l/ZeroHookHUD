using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("ZeroHookHUD")]
[assembly: AssemblyDescription("Minimal FPS counter with live alerts for performance degradation")]
[assembly: AssemblyProduct("ZeroHookHUD")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace ZeroHookHUD {
    public class AppSettings {
        public static readonly string InstallDir   = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroHookHUD");
        public static readonly string SettingsPath = Path.Combine(InstallDir, "settings.ini");
        public static readonly string InstalledExe = Path.Combine(InstallDir, "ZeroHookHUD.exe");
        public static readonly string DesktopLnk   = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "ZeroHookHUD.lnk");
        public const string TaskName = "ZeroHookHUD";

        public bool   ShowFps                   = true;
        public bool   ShowStatsAlways           = false;
        public string HotkeyToggleOverlay       = "Ctrl+Alt+F10";
        public string HotkeyToggleMode          = "Ctrl+Alt+F11";
        public string HotkeyVramBoost           = "Ctrl+Alt+F12";
        public bool   BoostDisableMonitors      = true;
        public bool   BoostDisableNvidiaOverlay = true;
        public bool   BoostRefreshDwm           = true;
        public bool   BoostCloseBrowsers        = false;
        public bool   BoostPauseWallpaperEngine = true;
        public bool   BoostCloseElectronApps    = false;
        public string Corner              = "TopRight";
        public int  OffsetX         = 16;
        public int  OffsetY         = 16;
        public int  OpacityPct      = 100;
        public int  UiScalePct      = 100;
        public int  WarnVramPct     = 90;
        public int  CritVramPct     = 95;
        public int  SpillEvictMB    = 100;
        public int  GpuTempWarnC    = 83;
        public bool IsFirstRun      = false;

        public static string NormalizeCorner(string c) {
            if (string.IsNullOrWhiteSpace(c)) return "TopRight";
            string s = c.Trim().Replace(" ", "").Replace("-", "").Replace("_", "");
            if (s.Equals("TopLeft", StringComparison.OrdinalIgnoreCase))     return "TopLeft";
            if (s.Equals("BottomLeft", StringComparison.OrdinalIgnoreCase))  return "BottomLeft";
            if (s.Equals("BottomRight", StringComparison.OrdinalIgnoreCase)) return "BottomRight";
            return "TopRight";
        }

        public static AppSettings Load() {
            var s = new AppSettings();
            if (!File.Exists(SettingsPath)) {
                s.IsFirstRun = true;
                return s;
            }
            try {
                foreach (string rawLine in File.ReadAllLines(SettingsPath)) {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    bool b; int n;
                    if (k.Equals("ShowFps", StringComparison.OrdinalIgnoreCase) && bool.TryParse(v, out b)) s.ShowFps = b;
                    else if (k.Equals("ShowStatsAlways", StringComparison.OrdinalIgnoreCase) && bool.TryParse(v, out b)) s.ShowStatsAlways = b;
                    else if (k.Equals("HotkeyToggleOverlay", StringComparison.OrdinalIgnoreCase)) s.HotkeyToggleOverlay = string.IsNullOrWhiteSpace(v) ? "None" : v;
                    else if (k.Equals("HotkeyToggleMode", StringComparison.OrdinalIgnoreCase)) s.HotkeyToggleMode = string.IsNullOrWhiteSpace(v) ? "None" : v;
                    else if (k.Equals("HotkeyVramBoost", StringComparison.OrdinalIgnoreCase)) s.HotkeyVramBoost = string.IsNullOrWhiteSpace(v) ? "None" : v;
                    else if (k.Equals("BoostDisableMonitors", StringComparison.OrdinalIgnoreCase) && bool.TryParse(v, out b)) s.BoostDisableMonitors = b;
                    else if (k.Equals("BoostDisableNvidiaOverlay", StringComparison.OrdinalIgnoreCase) && bool.TryParse(v, out b)) s.BoostDisableNvidiaOverlay = b;
                    else if (k.Equals("BoostRefreshDwm", StringComparison.OrdinalIgnoreCase) && bool.TryParse(v, out b)) s.BoostRefreshDwm = b;
                    else if (k.Equals("BoostCloseBrowsers", StringComparison.OrdinalIgnoreCase) && bool.TryParse(v, out b)) s.BoostCloseBrowsers = b;
                    else if (k.Equals("BoostPauseWallpaperEngine", StringComparison.OrdinalIgnoreCase) && bool.TryParse(v, out b)) s.BoostPauseWallpaperEngine = b;
                    else if (k.Equals("BoostCloseElectronApps", StringComparison.OrdinalIgnoreCase) && bool.TryParse(v, out b)) s.BoostCloseElectronApps = b;
                    else if (k.Equals("Corner", StringComparison.OrdinalIgnoreCase)) s.Corner = NormalizeCorner(v);
                    else if (k.Equals("OffsetX", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out n)) s.OffsetX = Clamp(n, 0, 500);
                    else if (k.Equals("OffsetY", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out n)) s.OffsetY = Clamp(n, 0, 500);
                    else if (k.Equals("OpacityPct", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out n)) s.OpacityPct = Clamp(n, 25, 100);
                    else if (k.Equals("UiScalePct", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out n)) s.UiScalePct = Clamp(n, 75, 150);
                    else if (k.Equals("WarnVramPct", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out n)) s.WarnVramPct = Clamp(n, 50, 98);
                    else if (k.Equals("CritVramPct", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out n)) s.CritVramPct = Clamp(n, 55, 99);
                    else if (k.Equals("SpillEvictMB", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out n)) s.SpillEvictMB = Clamp(n, 20, 2048);
                    else if (k.Equals("GpuTempWarnC", StringComparison.OrdinalIgnoreCase) && int.TryParse(v, out n)) s.GpuTempWarnC = Clamp(n, 60, 100);
                }
            } catch {}
            return s;
        }

        public void Save() {
            Directory.CreateDirectory(InstallDir);
            var sb = new StringBuilder();
            sb.AppendLine("# ZeroHookHUD Settings");
            sb.AppendLine("ShowFps=" + ShowFps);
            sb.AppendLine("ShowStatsAlways=" + ShowStatsAlways);
            sb.AppendLine("HotkeyToggleOverlay=" + HotkeyToggleOverlay);
            sb.AppendLine("HotkeyToggleMode=" + HotkeyToggleMode);
            sb.AppendLine("HotkeyVramBoost=" + HotkeyVramBoost);
            sb.AppendLine("BoostDisableMonitors=" + BoostDisableMonitors);
            sb.AppendLine("BoostDisableNvidiaOverlay=" + BoostDisableNvidiaOverlay);
            sb.AppendLine("BoostRefreshDwm=" + BoostRefreshDwm);
            sb.AppendLine("BoostCloseBrowsers=" + BoostCloseBrowsers);
            sb.AppendLine("BoostPauseWallpaperEngine=" + BoostPauseWallpaperEngine);
            sb.AppendLine("BoostCloseElectronApps=" + BoostCloseElectronApps);
            sb.AppendLine("Corner=" + NormalizeCorner(Corner));
            sb.AppendLine("OffsetX=" + OffsetX);
            sb.AppendLine("OffsetY=" + OffsetY);
            sb.AppendLine("OpacityPct=" + OpacityPct);
            sb.AppendLine("UiScalePct=" + UiScalePct);
            sb.AppendLine("WarnVramPct=" + WarnVramPct);
            sb.AppendLine("CritVramPct=" + CritVramPct);
            sb.AppendLine("SpillEvictMB=" + SpillEvictMB);
            sb.AppendLine("GpuTempWarnC=" + GpuTempWarnC);
            File.WriteAllText(SettingsPath, sb.ToString(), Encoding.UTF8);
            IsFirstRun = false;
        }

        private static int Clamp(int v, int min, int max) {
            return (v < min) ? min : ((v > max) ? max : v);
        }
    }

    public static class HardwareNative {
        [StructLayout(LayoutKind.Sequential)]
        public struct nvmlMemory_t {
            public ulong total;
            public ulong free;
            public ulong used;
        }

        public const ulong THROTTLE_SW_THERMAL     = 0x0000000000000020UL;
        public const ulong THROTTLE_HW_THERMAL     = 0x0000000000000040UL;
        public const ulong THROTTLE_HW_POWER_BRAKE = 0x0000000000000080UL;

        [DllImport("nvml.dll")] public static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] public static extern int nvmlShutdown();
        [DllImport("nvml.dll")] public static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll")] public static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out nvmlMemory_t memory);
        [DllImport("nvml.dll")] public static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensorType, out uint temp);
        [DllImport("nvml.dll")] public static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device, out ulong reasons);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MEMORYSTATUSEX {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void EnableDarkTitleBar(IntPtr hwnd) {
            try {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
                DwmSetWindowAttribute(hwnd, 19, ref dark, 4);
            } catch {}
        }

        public static bool GetSystemMemory(out uint pctUsed, out double usedGB, out double totalGB, out double availGB) {
            var ms = new MEMORYSTATUSEX();
            ms.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref ms)) {
                pctUsed = ms.dwMemoryLoad;
                totalGB = ms.ullTotalPhys / 1073741824.0;
                availGB = ms.ullAvailPhys / 1073741824.0;
                usedGB  = totalGB - availGB;
                return true;
            }
            pctUsed = 0; usedGB = 0; totalGB = 0; availGB = 0;
            return false;
        }
    }

    public class EtwFpsTracker : IDisposable {
        private const uint EVENT_TRACE_REAL_TIME_MODE         = 0x00000100;
        private const uint PROCESS_TRACE_MODE_REAL_TIME       = 0x00000100;
        private const uint PROCESS_TRACE_MODE_EVENT_RECORD    = 0x10000000;
        private const uint WNODE_FLAG_TRACED_GUID             = 0x00020000;
        private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
        private const uint EVENT_TRACE_CONTROL_STOP           = 1;

        private static readonly Guid DXGKRNL_PROVIDER = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
        private const ulong DXGKRNL_KW_PRESENT = 0x08000000UL;
        private const string SESSION_NAME = "ZeroHookHUD_FpsSession";

        [StructLayout(LayoutKind.Sequential)]
        private struct WNODE_HEADER {
            public uint BufferSize, ProviderId;
            public ulong HistoricalContext;
            public long TimeStamp;
            public Guid Guid;
            public uint ClientContext, Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_TRACE_PROPERTIES {
            public WNODE_HEADER Wnode;
            public uint BufferSize, MinimumBuffers, MaximumBuffers, MaximumFileSize, LogFileMode, FlushTimer, EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers, FreeBuffers, EventsLost, BuffersWritten, LogBuffersLost, RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset, LoggerNameOffset;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_DESCRIPTOR {
            public ushort Id;
            public byte Version, Channel, Level, Opcode;
            public ushort Task;
            public ulong Keyword;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_HEADER {
            public ushort Size, HeaderType, Flags, EventProperty;
            public uint ThreadId, ProcessId;
            public long TimeStamp;
            public Guid ProviderId;
            public EVENT_DESCRIPTOR EventDescriptor;
            public ulong ProcessorTime;
            public Guid ActivityId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EVENT_RECORD {
            public EVENT_HEADER EventHeader;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void EventRecordCallback(ref EVENT_RECORD eventRecord);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern uint StartTrace(out ulong SessionHandle, string SessionName, IntPtr Properties);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern uint ControlTrace(ulong SessionHandle, string SessionName, IntPtr Properties, uint ControlCode);
        [DllImport("advapi32.dll")] private static extern uint EnableTraceEx2(ulong TraceHandle, ref Guid ProviderId, uint ControlCode, byte Level, ulong MatchAnyKeyword, ulong MatchAllKeyword, uint Timeout, IntPtr EnableParameters);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern ulong OpenTrace(IntPtr Logfile);
        [DllImport("advapi32.dll")] private static extern uint ProcessTrace(ulong[] HandleArray, uint HandleCount, IntPtr StartTime, IntPtr EndTime);
        [DllImport("advapi32.dll")] private static extern uint CloseTrace(ulong TraceHandle);

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int nIndex);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private const uint TH32CS_SNAPPROCESS = 0x00000002;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32W {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private static string GetProcessNameNoHandle(uint pid) {
            IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
            if (snap == IntPtr.Zero || snap == INVALID_HANDLE_VALUE) return null;
            try {
                var pe = new PROCESSENTRY32W();
                pe.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W));
                if (Process32FirstW(snap, ref pe)) {
                    do {
                        if (pe.th32ProcessID == pid) {
                            string exe = pe.szExeFile ?? "";
                            if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) {
                                exe = exe.Substring(0, exe.Length - 4);
                            }
                            return exe;
                        }
                    } while (Process32NextW(snap, ref pe));
                }
            } finally {
                CloseHandle(snap);
            }
            return null;
        }

        private static readonly HashSet<string> NonGameProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "explorer", "chrome", "msedge", "firefox", "brave", "opera", "vivaldi",
            "discord", "steam", "steamwebhelper", "epicgameslauncher", "launcher",
            "rockstarlauncher", "socialclubhelper", "battle.net", "eaapp", "upc",
            "powershell", "pwsh", "windowsterminal", "cmd", "conhost", "code", "devenv",
            "taskmgr", "dwm", "applicationframehost", "shellexperiencehost",
            "startmenuexperiencehost", "searchhost", "textinputhost", "shellhost",
            "nvidia app", "nvidia overlay", "nvcontainer", "fancontrol", "aida64",
            "openrgb", "applemusic", "spotify", "vlc", "msedgewebview2", "agy",
            "notepad", "notepad++", "mspaint", "snippingtool", "systemsettings",
            "lockapp", "logonui", "zerohookhud"
        };

        private readonly object _lock = new object();
        private readonly Dictionary<uint, List<long>> _presentTimes = new Dictionary<uint, List<long>>();
        private readonly long _windowTicks = Stopwatch.Frequency;
        private readonly long _staleTicks  = (long)(Stopwatch.Frequency * 2.5);
        private readonly long _pruneTicks  = Stopwatch.Frequency * 30;
        private readonly long _retryTicks  = Stopwatch.Frequency * 5;

        private ulong _sessionHandle;
        private ulong _traceHandle;
        private IntPtr _propsBuf = IntPtr.Zero;
        private IntPtr _logBuf = IntPtr.Zero;
        private IntPtr _namePtr = IntPtr.Zero;
        private EventRecordCallback _callback;
        private GCHandle _cbHandle;
        private Thread _worker;
        private volatile bool _running;
        private volatile bool _disposed;
        private long _lastRestartAttempt;
        private long _lastPruneTicks;
        private uint _cachedFgPid;
        private string _cachedFgName = "";
        private bool _cachedFgIsNonGame;

        public bool IsActive { get { return _running; } }
        public string CurrentGameName { get { return _cachedFgIsNonGame ? "" : _cachedFgName; } }

        public EtwFpsTracker() {
            _lastPruneTicks = Stopwatch.GetTimestamp();
            try { Start(); } catch { _running = false; }
        }

        private void Start() {
            if (_disposed) return;
            StopInternal();

            int propsSize = Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES)) + 1024;
            _propsBuf = Marshal.AllocHGlobal(propsSize);
            _logBuf = Marshal.AllocHGlobal(512);
            _namePtr = Marshal.StringToHGlobalUni(SESSION_NAME);

            var props = new EVENT_TRACE_PROPERTIES();
            props.Wnode.BufferSize = (uint)propsSize;
            props.Wnode.Flags = WNODE_FLAG_TRACED_GUID;
            props.Wnode.ClientContext = 1;
            props.BufferSize = 64;
            props.MinimumBuffers = 4;
            props.MaximumBuffers = 16;
            props.LogFileMode = EVENT_TRACE_REAL_TIME_MODE;
            props.FlushTimer = 1;
            props.LoggerNameOffset = (uint)Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));

            ZeroMemory(_propsBuf, propsSize);
            Marshal.StructureToPtr(props, _propsBuf, false);
            ControlTrace(0, SESSION_NAME, _propsBuf, EVENT_TRACE_CONTROL_STOP);

            ZeroMemory(_propsBuf, propsSize);
            Marshal.StructureToPtr(props, _propsBuf, false);
            uint err = StartTrace(out _sessionHandle, SESSION_NAME, _propsBuf);
            if (err != 0) return;

            Guid dxgkrnl = DXGKRNL_PROVIDER;
            EnableTraceEx2(_sessionHandle, ref dxgkrnl, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, DXGKRNL_KW_PRESENT, 0, 0, IntPtr.Zero);

            _callback = new EventRecordCallback(OnEvent);
            _cbHandle = GCHandle.Alloc(_callback);

            ZeroMemory(_logBuf, 512);
            Marshal.WriteIntPtr(_logBuf, 8, _namePtr);
            Marshal.WriteInt32(_logBuf, 28, (int)(PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD));
            Marshal.WriteIntPtr(_logBuf, 424, Marshal.GetFunctionPointerForDelegate(_callback));

            _traceHandle = OpenTrace(_logBuf);
            if (_traceHandle == ulong.MaxValue) return;

            ulong traceHandleLocal = _traceHandle;
            _running = true;
            _worker = new Thread(() => {
                try { ProcessTrace(new ulong[] { traceHandleLocal }, 1, IntPtr.Zero, IntPtr.Zero); }
                catch {}
                finally { _running = false; }
            });
            _worker.IsBackground = true;
            _worker.Priority = ThreadPriority.BelowNormal;
            _worker.Start();
        }

        private void EnsureRunning(long now) {
            if (_running || _disposed) return;
            if ((now - _lastRestartAttempt) < _retryTicks) return;
            _lastRestartAttempt = now;
            try { Start(); } catch { _running = false; }
        }

        private void OnEvent(ref EVENT_RECORD rec) {
            var hdr = rec.EventHeader;
            if (hdr.EventDescriptor.Id != 184) return;

            uint pid = hdr.ProcessId;
            if (pid == 0) return;

            long ts = hdr.TimeStamp;
            if (ts <= 0) ts = Stopwatch.GetTimestamp();

            lock (_lock) {
                List<long> list;
                if (!_presentTimes.TryGetValue(pid, out list)) {
                    list = new List<long>(256);
                    _presentTimes[pid] = list;
                }
                list.Add(ts);
                long cutoff = ts - (long)(_windowTicks * 1.5);
                if (list.Count > 512 || (list.Count > 2 && list[0] < cutoff)) {
                    int removeCount = 0;
                    while (removeCount < list.Count - 2 && list[removeCount] < cutoff) removeCount++;
                    if (removeCount > 0) list.RemoveRange(0, removeCount);
                }
            }
        }

        public int GetForegroundGameFps(out bool isGameForeground) {
            isGameForeground = false;
            long now = Stopwatch.GetTimestamp();
            EnsureRunning(now);
            if (!_running) return -1;

            if ((now - _lastPruneTicks) >= _pruneTicks) {
                _lastPruneTicks = now;
                lock (_lock) {
                    List<uint> dead = null;
                    foreach (var kv in _presentTimes) {
                        var l = kv.Value;
                        if (l.Count == 0 || (now - l[l.Count - 1]) > _pruneTicks) {
                            if (dead == null) dead = new List<uint>();
                            dead.Add(kv.Key);
                        }
                    }
                    if (dead != null) {
                        foreach (var pid in dead) _presentTimes.Remove(pid);
                    }
                }
            }

            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return 0;
            uint fgPid;
            GetWindowThreadProcessId(hwnd, out fgPid);
            if (fgPid == 0) return 0;

            if (fgPid != _cachedFgPid) {
                _cachedFgPid = fgPid;
                string procName = GetProcessNameNoHandle(fgPid);
                if (string.IsNullOrEmpty(procName)) {
                    _cachedFgPid = 0;
                    _cachedFgName = "";
                    return 0;
                }
                _cachedFgName = procName;
                _cachedFgIsNonGame = NonGameProcesses.Contains(procName);
            }
            if (_cachedFgIsNonGame) return 0;

            RECT r;
            if (GetWindowRect(hwnd, out r)) {
                int scrW = GetSystemMetrics(0);
                int scrH = GetSystemMetrics(1);
                int w = r.Right - r.Left;
                int h = r.Bottom - r.Top;
                if (scrW > 0 && scrH > 0 && (w < (int)(scrW * 0.6) || h < (int)(scrH * 0.6))) return 0;
            }

            lock (_lock) {
                List<long> list;
                if (!_presentTimes.TryGetValue(fgPid, out list) || list.Count < 2) return 0;

                long newest = list[list.Count - 1];
                if ((now - newest) > _staleTicks) return 0;

                long windowStart = newest - _windowTicks;
                int firstIdx = list.Count - 1;
                while (firstIdx > 0 && list[firstIdx - 1] >= windowStart) firstIdx--;

                int framesInWindow = list.Count - firstIdx;
                if (framesInWindow < 2) return 0;

                double spanSec = (double)(newest - list[firstIdx]) / Stopwatch.Frequency;
                if (spanSec < 0.05) return 0;

                int fps = (int)Math.Round((framesInWindow - 1) / spanSec);
                if (fps >= 5) {
                    isGameForeground = true;
                    return fps;
                }
                return 0;
            }
        }

        private static void ZeroMemory(IntPtr ptr, int len) {
            for (int i = 0; i < len; i++) Marshal.WriteByte(ptr, i, 0);
        }

        private void StopInternal() {
            _running = false;
            try {
                if (_sessionHandle != 0 && _propsBuf != IntPtr.Zero) {
                    ControlTrace(_sessionHandle, SESSION_NAME, _propsBuf, EVENT_TRACE_CONTROL_STOP);
                }
            } catch {}
            _sessionHandle = 0;
            try {
                if (_traceHandle != 0 && _traceHandle != ulong.MaxValue) {
                    CloseTrace(_traceHandle);
                }
            } catch {}
            _traceHandle = 0;
            bool workerStopped = true;
            try {
                if (_worker != null && _worker.IsAlive) {
                    workerStopped = _worker.Join(2000);
                }
            } catch { workerStopped = false; }
            _worker = null;
            if (workerStopped) {
                if (_cbHandle.IsAllocated) _cbHandle.Free();
                if (_namePtr != IntPtr.Zero) { Marshal.FreeHGlobal(_namePtr); _namePtr = IntPtr.Zero; }
                if (_logBuf != IntPtr.Zero)  { Marshal.FreeHGlobal(_logBuf);  _logBuf = IntPtr.Zero; }
                if (_propsBuf != IntPtr.Zero){ Marshal.FreeHGlobal(_propsBuf);_propsBuf = IntPtr.Zero; }
            }
        }

        public void Dispose() {
            _disposed = true;
            StopInternal();
        }
    }

    public class CpuMonitor : IDisposable {
        private PerformanceCounter _cpuTime;
        private PerformanceCounter _freqPct;
        private PerformanceCounter _queueLen;
        public int LogicalCores { get; private set; }

        public CpuMonitor() {
            LogicalCores = Environment.ProcessorCount;
            try {
                _cpuTime  = new PerformanceCounter("Processor Information", "% Processor Time", "_Total", true);
                _freqPct  = new PerformanceCounter("Processor Information", "% of Maximum Frequency", "_Total", true);
                _queueLen = new PerformanceCounter("System", "Processor Queue Length", true);
                _cpuTime.NextValue();
                _freqPct.NextValue();
                _queueLen.NextValue();
            } catch {}
        }

        public void Sample(out float cpuPct, out float freqPct, out float queueLen) {
            cpuPct = 0; freqPct = 100; queueLen = 0;
            try {
                if (_cpuTime  != null) cpuPct   = _cpuTime.NextValue();
                if (_freqPct  != null) freqPct  = _freqPct.NextValue();
                if (_queueLen != null) queueLen = _queueLen.NextValue();
            } catch {}
        }

        public void Dispose() {
            if (_cpuTime  != null) _cpuTime.Dispose();
            if (_freqPct  != null) _freqPct.Dispose();
            if (_queueLen != null) _queueLen.Dispose();
        }
    }

    public class AlertLine {
        public string Text;
        public Color Accent;
        public Color Bg;
        public string CategoryKey;
        public AlertLine(string text, Color accent, Color bg, string categoryKey = null) {
            Text = text; Accent = accent; Bg = bg; CategoryKey = categoryKey ?? text;
        }
    }

    public class AlertLogEntry {
        public DateTime Timestamp;
        public string Badge;
        public Color Accent;
        public string GameName;
    }

    public class SessionAlertLog {
        private const int MaxEntries = 200;
        private readonly object _lock = new object();
        private readonly List<AlertLogEntry> _entries = new List<AlertLogEntry>();
        private readonly Dictionary<string, DateTime> _lastLogged = new Dictionary<string, DateTime>();

        public void Record(string categoryKey, string badge, Color accent, string gameName) {
            DateTime now = DateTime.Now;
            lock (_lock) {
                DateTime prev;
                if (_lastLogged.TryGetValue(categoryKey, out prev) && (now - prev).TotalSeconds < 30.0) {
                    return;
                }
                _lastLogged[categoryKey] = now;
                _entries.Insert(0, new AlertLogEntry {
                    Timestamp = now,
                    Badge     = badge,
                    Accent    = accent,
                    GameName  = string.IsNullOrWhiteSpace(gameName) ? "System" : gameName
                });
                if (_entries.Count > MaxEntries) {
                    _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
                }
            }
        }

        public List<AlertLogEntry> GetSnapshot() {
            lock (_lock) {
                return new List<AlertLogEntry>(_entries);
            }
        }

        public int Count {
            get { lock (_lock) { return _entries.Count; } }
        }

        public void Clear() {
            lock (_lock) {
                _entries.Clear();
                _lastLogged.Clear();
            }
        }
    }

    public class HudOverlayForm : Form {
        private const int WS_EX_LAYERED     = 0x00080000;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOPMOST     = 0x00000008;
        private const int WS_EX_TOOLWINDOW  = 0x00000080;
        private const int WS_EX_NOACTIVATE  = 0x08000000;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int nIndex);
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] public static extern uint GetDpiForSystem();
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; public POINT(int x, int y) { this.x = x; this.y = y; } }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx, cy; public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; } }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        private const byte AC_SRC_OVER  = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const int  ULW_ALPHA    = 0x02;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")]  private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")]  private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")]  private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")]  private static extern bool DeleteObject(IntPtr hObject);

        public static void EnablePerMonitorDpi() {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch {}
        }

        private float _dpiScale = 1.0f;
        private float _uiScale  = 1.0f;
        private List<AlertLine> _lines = new List<AlertLine>();
        private string _lastSignature = "";
        private int _lastW, _lastH, _lastX, _lastY;
        private int _lastOpacity = 100;
        private int _lastUiScale = 100;
        private Font _font;
        private Font _unitFont;
        private int RowHeight = 26;

        public string Corner     { get; set; }
        public int    OffsetX    { get; set; }
        public int    OffsetY    { get; set; }
        public int    OpacityPct { get; set; }
        public int    UiScalePct { get; set; }

        private int S(int v) { return (int)Math.Round(v * _dpiScale * _uiScale); }

        private void RefreshDpiScale() {
            float newDpi = _dpiScale;
            try {
                uint dpi = this.IsHandleCreated ? GetDpiForWindow(this.Handle) : GetDpiForSystem();
                if (dpi >= 96 && dpi <= 288) newDpi = dpi / 96.0f;
            } catch {}

            int clampedScale = (UiScalePct >= 75 && UiScalePct <= 150) ? UiScalePct : 100;
            float newUi = clampedScale / 100.0f;

            bool scaleChanged = (Math.Abs(newDpi - _dpiScale) > 0.01f) || (Math.Abs(newUi - _uiScale) > 0.005f) || (_font == null);
            if (scaleChanged) {
                _dpiScale = newDpi;
                _uiScale  = newUi;
                RowHeight = S(26);
                if (_font != null) _font.Dispose();
                if (_unitFont != null) _unitFont.Dispose();
                _font     = new Font("Segoe UI Semibold", 9.5f * _uiScale, FontStyle.Regular, GraphicsUnit.Point);
                _unitFont = new Font("Segoe UI", 8.25f * _uiScale, FontStyle.Regular, GraphicsUnit.Point);
            }
        }

        public HudOverlayForm() {
            Corner     = "TopRight";
            OffsetX    = 16;
            OffsetY    = 16;
            OpacityPct = 100;
            UiScalePct = 100;
            RefreshDpiScale();
            this.AutoScaleMode = AutoScaleMode.None;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.Size = new Size(S(96), RowHeight);
        }

        protected override CreateParams CreateParams {
            get {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public void ApplyAppearance(AppSettings s) {
            Corner     = s.Corner;
            OffsetX    = s.OffsetX;
            OffsetY    = s.OffsetY;
            OpacityPct = s.OpacityPct;
            UiScalePct = s.UiScalePct;
            if (this.Visible && _lines.Count > 0) {
                UpdateAlerts(new List<AlertLine>(_lines));
            }
        }

        private Point GetCornerLocation(int w, int h) {
            int scrW = GetSystemMetrics(0);
            int scrH = GetSystemMetrics(1);
            if (scrW <= 0) scrW = Screen.PrimaryScreen.Bounds.Right;
            if (scrH <= 0) scrH = Screen.PrimaryScreen.Bounds.Bottom;

            int ox = Math.Max(0, OffsetX);
            int oy = Math.Max(0, OffsetY);
            string c = AppSettings.NormalizeCorner(Corner);
            int x = (c == "TopLeft" || c == "BottomLeft") ? ox : (scrW - w - ox);
            int y = (c == "BottomLeft" || c == "BottomRight") ? (scrH - h - oy) : oy;
            x = Math.Max(0, Math.Min(Math.Max(0, scrW - w), x));
            y = Math.Max(0, Math.Min(Math.Max(0, scrH - h), y));
            return new Point(x, y);
        }

        private float MeasureSegmentWidth(Graphics g, StringFormat sf, string text, int dotSize, int dotGap) {
            if (text.EndsWith(" FPS")) {
                string num = text.Substring(0, text.Length - 4);
                float wNum = g.MeasureString(num, _font, 1000, sf).Width;
                float wGap = S(3);
                float wUnit = g.MeasureString("FPS", _unitFont, 1000, sf).Width;
                return dotSize + dotGap + wNum + wGap + wUnit;
            }
            int sp = text.IndexOf(' ');
            if (sp > 0 && sp < text.Length - 1) {
                string tag = text.Substring(0, sp);
                string rest = text.Substring(sp + 1);
                float wTag = g.MeasureString(tag, _font, 1000, sf).Width;
                float wGap = S(4);
                float wRest = g.MeasureString(rest, _font, 1000, sf).Width;
                return dotSize + dotGap + wTag + wGap + wRest;
            }
            return dotSize + dotGap + g.MeasureString(text, _font, 1000, sf).Width;
        }

        public void UpdateAlerts(List<AlertLine> lines) {
            if (this.IsDisposed || this.Disposing) return;
            if (lines == null || lines.Count == 0) {
                if (this.Visible) this.Hide();
                _lines.Clear();
                _lastSignature = "";
                return;
            }

            string sig = "";
            foreach (var l in lines) sig += l.Text + "|" + l.Accent.ToArgb() + ";";
            bool changed = (sig != _lastSignature);
            _lastSignature = sig;
            _lines = new List<AlertLine>(lines);

            RefreshDpiScale();
            int dotSize = S(5);
            int dotGap  = S(6);
            int padX    = S(10);
            int sepGap  = S(9);

            float contentW = padX * 2;
            using (var tmpBmp = new Bitmap(1, 1, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(tmpBmp))
            using (var sf = (StringFormat)StringFormat.GenericTypographic.Clone()) {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                for (int i = 0; i < _lines.Count; i++) {
                    if (i > 0) contentW += sepGap * 2 + 1;
                    contentW += MeasureSegmentWidth(g, sf, _lines[i].Text, dotSize, dotGap);
                }
            }

            int pillW  = Math.Max(S(74), (int)Math.Ceiling(contentW)) + 4;
            int totalH = RowHeight + 4;
            Point targetLoc = GetCornerLocation(pillW, totalH);

            if (!this.IsHandleCreated) {
                var unused = this.Handle;
            }

            bool geomChanged = (_lastW != pillW || _lastH != totalH || _lastX != targetLoc.X || _lastY != targetLoc.Y);
            bool styleChanged = (_lastOpacity != OpacityPct || _lastUiScale != UiScalePct);

            if (changed || !this.Visible || geomChanged || styleChanged) {
                RenderLayered(pillW, totalH, targetLoc);
                _lastW = pillW; _lastH = totalH; _lastX = targetLoc.X; _lastY = targetLoc.Y;
                _lastOpacity = OpacityPct; _lastUiScale = UiScalePct;
            }

            if (!this.Visible) {
                this.Show();
                SetWindowPos(this.Handle, HWND_TOPMOST, targetLoc.X, targetLoc.Y, pillW, totalH, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            } else if (geomChanged) {
                SetWindowPos(this.Handle, HWND_TOPMOST, targetLoc.X, targetLoc.Y, pillW, totalH, SWP_NOACTIVATE);
            }
        }

        private void RenderLayered(int width, int height, Point location) {
            if (_lines.Count == 0 || width <= 0 || height <= 0) return;

            int bestSev = 0;
            Color barBg = _lines[0].Bg;
            foreach (var seg in _lines) {
                int sev = (seg.Accent.R >= 220 && seg.Accent.G < 130) ? 2 :
                          (seg.Accent.R >= 220 && seg.Accent.G >= 130) ? 1 : 0;
                if (sev > bestSev) {
                    bestSev = sev;
                    barBg = seg.Bg;
                }
            }

            Color borderCol = (bestSev == 2) ? Color.FromArgb(120, 242, 112, 112) :
                              (bestSev == 1) ? Color.FromArgb(115, 245, 176, 65) :
                                               Color.FromArgb(46, 255, 255, 255);

            using (var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb)) {
                using (var g = Graphics.FromImage(bmp)) {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    int radius  = S(7);
                    int dotSize = S(5);
                    int dotGap  = S(6);
                    int padX    = S(10);
                    int sepGap  = S(9);

                    var rect = new RectangleF(1.5f, 1.5f, width - 3.5f, height - 3.5f);
                    using (var path = RoundedRectF(rect, radius))
                    using (var bgBrush = new SolidBrush(barBg))
                    using (var borderPen = new Pen(borderCol, 1f * _dpiScale)) {
                        g.FillPath(bgBrush, path);
                        g.DrawPath(borderPen, path);
                    }

                    using (var primaryBrush = new SolidBrush(Color.FromArgb(236, 232, 236, 242)))
                    using (var unitBrush    = new SolidBrush(Color.FromArgb(170, 165, 175, 190)))
                    using (var sepPen       = new Pen(Color.FromArgb(44, 255, 255, 255), 1f))
                    using (var sf           = (StringFormat)StringFormat.GenericTypographic.Clone()) {
                        sf.LineAlignment = StringAlignment.Center;
                        sf.Alignment = StringAlignment.Near;
                        sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

                        float x = 2f + padX;
                        float centerY = height / 2.0f;
                        float textTop = 1.5f;
                        float textH   = height - 3.0f;

                        for (int i = 0; i < _lines.Count; i++) {
                            var seg = _lines[i];
                            if (i > 0) {
                                x += sepGap;
                                float sepPadY = S(7);
                                g.DrawLine(sepPen, x, sepPadY, x, height - sepPadY);
                                x += 1f + sepGap;
                            }

                            using (var dotBrush = new SolidBrush(seg.Accent)) {
                                g.FillEllipse(dotBrush, x, centerY - dotSize / 2.0f, dotSize, dotSize);
                            }
                            x += dotSize + dotGap;

                            if (seg.Text.EndsWith(" FPS")) {
                                string num = seg.Text.Substring(0, seg.Text.Length - 4);
                                float wNum = g.MeasureString(num, _font, 1000, sf).Width;
                                g.DrawString(num, _font, primaryBrush, new RectangleF(x, textTop, wNum + 4, textH), sf);
                                x += wNum + S(3);

                                float wUnit = g.MeasureString("FPS", _unitFont, 1000, sf).Width;
                                g.DrawString("FPS", _unitFont, unitBrush, new RectangleF(x, textTop + 0.5f, wUnit + 4, textH), sf);
                                x += wUnit;
                            } else {
                                int sp = seg.Text.IndexOf(' ');
                                if (sp > 0 && sp < seg.Text.Length - 1) {
                                    string tag = seg.Text.Substring(0, sp);
                                    string rest = seg.Text.Substring(sp + 1);
                                    float wTag = g.MeasureString(tag, _font, 1000, sf).Width;
                                    using (var tagBrush = new SolidBrush(seg.Accent)) {
                                        g.DrawString(tag, _font, tagBrush, new RectangleF(x, textTop, wTag + 4, textH), sf);
                                    }
                                    x += wTag + S(4);

                                    float wRest = g.MeasureString(rest, _font, 1000, sf).Width;
                                    g.DrawString(rest, _font, primaryBrush, new RectangleF(x, textTop, wRest + 4, textH), sf);
                                    x += wRest;
                                } else {
                                    float wAll = g.MeasureString(seg.Text, _font, 1000, sf).Width;
                                    g.DrawString(seg.Text, _font, primaryBrush, new RectangleF(x, textTop, wAll + 4, textH), sf);
                                    x += wAll;
                                }
                            }
                        }
                    }
                }

                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr hBitmap = IntPtr.Zero;
                IntPtr oldBitmap = IntPtr.Zero;
                try {
                    hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                    oldBitmap = SelectObject(memDc, hBitmap);

                    var size = new SIZE(width, height);
                    var ptSrc = new POINT(0, 0);
                    var ptDst = new POINT(location.X, location.Y);
                    int clampedOp = (OpacityPct >= 25 && OpacityPct <= 100) ? OpacityPct : 100;
                    byte constAlpha = (byte)Math.Max(64, Math.Min(255, (int)Math.Round(255.0 * clampedOp / 100.0)));
                    var blend = new BLENDFUNCTION {
                        BlendOp = AC_SRC_OVER,
                        BlendFlags = 0,
                        SourceConstantAlpha = constAlpha,
                        AlphaFormat = AC_SRC_ALPHA
                    };
                    UpdateLayeredWindow(this.Handle, screenDc, ref ptDst, ref size, memDc, ref ptSrc, 0, ref blend, ULW_ALPHA);
                } finally {
                    if (hBitmap != IntPtr.Zero) {
                        SelectObject(memDc, oldBitmap);
                        DeleteObject(hBitmap);
                    }
                    DeleteDC(memDc);
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
            }
        }

        private static GraphicsPath RoundedRectF(RectangleF bounds, float radius) {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                if (_font != null) { _font.Dispose(); _font = null; }
                if (_unitFont != null) { _unitFont.Dispose(); _unitFont = null; }
            }
            base.Dispose(disposing);
        }
    }

    public static class EvictionProbe {
        public static void QueryEviction(out double evictedMB, out double maxProcessEvictedMB) {
            evictedMB = 0;
            maxProcessEvictedMB = 0;
            try {
                var cat = new PerformanceCounterCategory("GPU Process Memory");
                string[] instances = cat.GetInstanceNames();
                var dedByPid = new Dictionary<string, float>();
                var locByPid = new Dictionary<string, float>();

                foreach (string inst in instances) {
                    if (!inst.Contains("phys_0")) continue;
                    int pidEnd = inst.IndexOf("_luid_");
                    if (pidEnd <= 4) continue;
                    string pidKey = inst.Substring(0, pidEnd);

                    try {
                        using (var cDed = new PerformanceCounter("GPU Process Memory", "Dedicated Usage", inst, true))
                        using (var cLoc = new PerformanceCounter("GPU Process Memory", "Local Usage", inst, true)) {
                            float d = cDed.NextValue();
                            float l = cLoc.NextValue();
                            if (d < 50f * 1048576f) continue;
                            if (!dedByPid.ContainsKey(pidKey)) { dedByPid[pidKey] = 0; locByPid[pidKey] = 0; }
                            dedByPid[pidKey] += d;
                            locByPid[pidKey] += l;
                        }
                    } catch {}
                }

                foreach (var kv in dedByPid) {
                    double diffMB = (kv.Value - locByPid[kv.Key]) / 1048576.0;
                    if (diffMB > 10.0) {
                        evictedMB += diffMB;
                        if (diffMB > maxProcessEvictedMB) maxProcessEvictedMB = diffMB;
                    }
                }
            } catch {}
        }
    }

    internal static class SystemIntegration {
        public static int RunHidden(string exe, string args) {
            var psi = new ProcessStartInfo(exe, args) {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var p = Process.Start(psi)) {
                p.WaitForExit(15000);
                return p.ExitCode;
            }
        }

        public static bool IsAutoStartEnabled() {
            try {
                return RunHidden("schtasks.exe", string.Format("/Query /TN \"{0}\"", AppSettings.TaskName)) == 0;
            } catch { return false; }
        }

        public static void SetAutoStart(bool enable) {
            if (!enable) {
                RunHidden("schtasks.exe", string.Format("/Delete /TN \"{0}\" /F", AppSettings.TaskName));
                return;
            }

            // Copy current EXE to %LOCALAPPDATA%\ZeroHookHUD\ZeroHookHUD.exe so task never breaks if user deletes Downloads
            string currentExe = Assembly.GetExecutingAssembly().Location;
            Directory.CreateDirectory(AppSettings.InstallDir);
            if (!string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(AppSettings.InstalledExe), StringComparison.OrdinalIgnoreCase)) {
                File.Copy(currentExe, AppSettings.InstalledExe, true);
            }

            string userId = WindowsIdentity.GetCurrent().Name;
            string xml = string.Format(
@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{0}</UserId>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{0}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Enabled>true</Enabled>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>{1}</Command>
      <Arguments>--tray</Arguments>
    </Exec>
  </Actions>
</Task>",
                SecurityElement.Escape(userId),
                SecurityElement.Escape(AppSettings.InstalledExe)
            );

            string tmpXml = Path.Combine(Path.GetTempPath(), "ZeroHookHUD_task.xml");
            File.WriteAllText(tmpXml, xml, Encoding.Unicode);
            try {
                int code = RunHidden("schtasks.exe", string.Format("/Create /TN \"{0}\" /XML \"{1}\" /F", AppSettings.TaskName, tmpXml));
                if (code != 0) throw new Exception("schtasks exited with code " + code);
            } finally {
                try { File.Delete(tmpXml); } catch {}
            }
        }

        public static void SetDesktopShortcut(bool enable, bool useTask) {
            if (!enable) {
                if (File.Exists(AppSettings.DesktopLnk)) File.Delete(AppSettings.DesktopLnk);
                return;
            }
            string targetExe = File.Exists(AppSettings.InstalledExe) ? AppSettings.InstalledExe : Assembly.GetExecutingAssembly().Location;
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            dynamic shell = Activator.CreateInstance(shellType);
            dynamic sc = shell.CreateShortcut(AppSettings.DesktopLnk);
            if (useTask) {
                sc.TargetPath = "schtasks.exe";
                sc.Arguments = string.Format("/Run /TN \"{0}\"", AppSettings.TaskName);
            } else {
                sc.TargetPath = targetExe;
                sc.Arguments = "";
            }
            sc.WorkingDirectory = Path.GetDirectoryName(targetExe);
            sc.Description = "ZeroHookHUD Settings & Overlay";
            sc.Save();
        }
    }

    internal sealed class GlobalHotkeyHost : NativeWindow, IDisposable {
        private const int  WM_HOTKEY    = 0x0312;
        private const uint MOD_ALT      = 0x0001;
        private const uint MOD_CONTROL  = 0x0002;
        private const uint MOD_SHIFT    = 0x0004;
        private const uint MOD_NOREPEAT = 0x4000;

        public const int ID_TOGGLE_OVERLAY = 1;
        public const int ID_TOGGLE_MODE    = 2;
        public const int ID_VRAM_BOOST     = 3;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly Action<int> _onHotkey;

        public GlobalHotkeyHost(Action<int> onHotkey) {
            _onHotkey = onHotkey;
            CreateHandle(new CreateParams());
        }

        public static string FormatCombo(bool ctrl, bool alt, bool shift, Keys key) {
            var parts = new List<string>();
            if (ctrl)  parts.Add("Ctrl");
            if (alt)   parts.Add("Alt");
            if (shift) parts.Add("Shift");
            parts.Add(key.ToString());
            return string.Join("+", parts.ToArray());
        }

        public static bool TryParseCombo(string combo, out uint mods, out uint vk) {
            mods = MOD_NOREPEAT;
            vk = 0;
            if (string.IsNullOrWhiteSpace(combo) || combo.Equals("None", StringComparison.OrdinalIgnoreCase)) return false;

            string[] parts = combo.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in parts) {
                string p = raw.Trim();
                if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase)) {
                    mods |= MOD_CONTROL;
                } else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) {
                    mods |= MOD_ALT;
                } else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) {
                    mods |= MOD_SHIFT;
                } else {
                    Keys parsed;
                    if (Enum.TryParse(p, true, out parsed) && parsed != Keys.None) {
                        vk = (uint)parsed;
                    }
                }
            }
            return vk != 0;
        }

        public void ApplyBinds(string toggleOverlayCombo, string toggleModeCombo, string vramBoostCombo) {
            UnregisterAll();
            uint mods, vk;
            if (TryParseCombo(toggleOverlayCombo, out mods, out vk)) {
                RegisterHotKey(this.Handle, ID_TOGGLE_OVERLAY, mods, vk);
            }
            if (TryParseCombo(toggleModeCombo, out mods, out vk)) {
                RegisterHotKey(this.Handle, ID_TOGGLE_MODE, mods, vk);
            }
            if (TryParseCombo(vramBoostCombo, out mods, out vk)) {
                RegisterHotKey(this.Handle, ID_VRAM_BOOST, mods, vk);
            }
        }

        public void UnregisterAll() {
            if (this.Handle == IntPtr.Zero) return;
            UnregisterHotKey(this.Handle, ID_TOGGLE_OVERLAY);
            UnregisterHotKey(this.Handle, ID_TOGGLE_MODE);
            UnregisterHotKey(this.Handle, ID_VRAM_BOOST);
        }

        protected override void WndProc(ref Message m) {
            if (m.Msg == WM_HOTKEY && _onHotkey != null) {
                _onHotkey(m.WParam.ToInt32());
            }
            base.WndProc(ref m);
        }

        public void Dispose() {
            UnregisterAll();
            if (this.Handle != IntPtr.Zero) DestroyHandle();
        }
    }

    internal static class Program {
        private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "ZeroHookHUD_error.log");
        private const string ShowSettingsEventName = "Local\\ZeroHookHUD_ShowSettings";

        private static readonly Color ColRedAccent   = Color.FromArgb(235, 242, 112, 112);
        private static readonly Color ColRedBg       = Color.FromArgb(168, 28, 14, 16);
        private static readonly Color ColAmberAccent = Color.FromArgb(235, 245, 176, 65);
        private static readonly Color ColAmberBg     = Color.FromArgb(162, 26, 20, 12);
        private static readonly Color ColGreenAccent = Color.FromArgb(220, 96, 211, 148);
        private static readonly Color ColGreenBg     = Color.FromArgb(148, 14, 17, 22);

        private static void LogError(string context, Exception ex) {
            try {
                File.AppendAllText(LogPath, string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}: {2}\r\n", DateTime.Now, context, ex));
            } catch {}
        }

        [STAThread]
        static int Main(string[] args) {
            bool startInTrayOnly = false;
            bool forceOpenSettings = false;

            var settings = AppSettings.Load();
            for (int i = 0; i < args.Length; i++) {
                string a = args[i].Trim();
                if (a.Equals("--tray", StringComparison.OrdinalIgnoreCase) || a.Equals("-Tray", StringComparison.OrdinalIgnoreCase)) {
                    startInTrayOnly = true;
                } else if (a.Equals("--settings", StringComparison.OrdinalIgnoreCase) || a.Equals("-Settings", StringComparison.OrdinalIgnoreCase)) {
                    forceOpenSettings = true;
                } else if (a.Equals("-ShowStatsAlways", StringComparison.OrdinalIgnoreCase) || a.Equals("--show-stats", StringComparison.OrdinalIgnoreCase)) {
                    settings.ShowStatsAlways = true;
                } else if (a.Equals("-HideFps", StringComparison.OrdinalIgnoreCase) || a.Equals("--hide-fps", StringComparison.OrdinalIgnoreCase)) {
                    settings.ShowFps = false;
                } else if ((a.Equals("-WarnVramPct", StringComparison.OrdinalIgnoreCase) || a.Equals("--warn-vram", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length) {
                    int.TryParse(args[++i], out settings.WarnVramPct);
                } else if ((a.Equals("-CritVramPct", StringComparison.OrdinalIgnoreCase) || a.Equals("--crit-vram", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length) {
                    int.TryParse(args[++i], out settings.CritVramPct);
                } else if ((a.Equals("-SpillEvictMB", StringComparison.OrdinalIgnoreCase) || a.Equals("--spill-mb", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length) {
                    int.TryParse(args[++i], out settings.SpillEvictMB);
                } else if ((a.Equals("-GpuTempWarnC", StringComparison.OrdinalIgnoreCase) || a.Equals("--gpu-temp", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length) {
                    int.TryParse(args[++i], out settings.GpuTempWarnC);
                } else if ((a.Equals("-Corner", StringComparison.OrdinalIgnoreCase) || a.Equals("--corner", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length) {
                    settings.Corner = AppSettings.NormalizeCorner(args[++i]);
                }
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "Local\\ZeroHookHUD_Overlay", out createdNew)) {
                if (!createdNew) {
                    // Already running: signal the active instance to pop open its Settings window!
                    try {
                        using (var ev = EventWaitHandle.OpenExisting(ShowSettingsEventName)) {
                            ev.Set();
                        }
                    } catch {}
                    return 0;
                }

                HudOverlayForm.EnablePerMonitorDpi();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (var gpu = GpuTelemetryFactory.Create())
                using (var appIcon = AppIconFactory.CreateHudIcon(32))
                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName))
                using (var fpsTracker = new EtwFpsTracker())
                using (var cpuMon = new CpuMonitor())
                using (var overlay = new HudOverlayForm())
                using (var tray = new NotifyIcon())
                using (var menu = new ContextMenuStrip())
                using (var timer = new System.Windows.Forms.Timer()) {
                    bool vramAlerting = false;
                    bool hudPaused = false;
                    bool liveTestMode = false;
                    AppSettings liveTestDraft = null;
                    int liveTestPhase = 0;
                    int liveTestTick  = 0;
                    DateTime testUntil = DateTime.MinValue;
                    DateTime lastEvictCheck = DateTime.MinValue;
                    double cachedMaxEvictMB = 0.0;
                    int cpuThrottleTicks = 0;
                    int cpuStarveTicks = 0;
                    int tickCount = 0;
                    var cachedHwAlerts = new List<AlertLine>();
                    var sessionLog = new SessionAlertLog();
                    AlertLine cachedStatsLine = null;
                    string lastTipSummary = "";

                    SettingsForm settingsForm = null;

                    overlay.ApplyAppearance(settings);

                    Func<AppSettings, int, List<AlertLine>> buildPreviewLines = (s, phase) => {
                        var list = new List<AlertLine>();
                        if (s.ShowFps) {
                            list.Add(new AlertLine("118 FPS", ColGreenAccent, ColGreenBg));
                        }
                        if (s.ShowStatsAlways) {
                            list.Add(new AlertLine("VRM 54% \u00B7 GPU 64\u00B0C \u00B7 RAM 48%", ColGreenAccent, ColGreenBg));
                        }
                        if (phase == 1) {
                            list.Add(new AlertLine(string.Format("VRM {0}%", Math.Min(98, s.WarnVramPct + 2)), ColAmberAccent, ColAmberBg));
                        } else if (phase == 2) {
                            list.Add(new AlertLine(string.Format("VRM {0}% SPILL", Math.Min(99, s.CritVramPct + 2)), ColRedAccent, ColRedBg));
                        } else if (phase >= 3) {
                            list.Add(new AlertLine(string.Format("VRM {0}% SPILL", Math.Min(99, s.CritVramPct + 2)), ColRedAccent, ColRedBg));
                            list.Add(new AlertLine(string.Format("GPU {0}\u00B0C THROT", s.GpuTempWarnC + 4), ColRedAccent, ColRedBg));
                            list.Add(new AlertLine("CPU THROT 82%", ColAmberAccent, ColAmberBg));
                            list.Add(new AlertLine("RAM 96% PAGE", ColRedAccent, ColRedBg));
                        }
                        if (list.Count == 0) {
                            // If FPS & Stats are both hidden during Phase 0, still show a subtle idle indicator in Test Mode
                            list.Add(new AlertLine("HUD IDLE (NO ALERTS)", ColGreenAccent, ColGreenBg));
                        }
                        return list;
                    };

                    Action triggerPreview5s = () => {
                        overlay.ApplyAppearance(settings);
                        testUntil = DateTime.Now.AddSeconds(5);
                        overlay.UpdateAlerts(buildPreviewLines(settings, 3));
                    };

                    Action<AppSettings> setLiveTest = (draft) => {
                        if (draft == null) {
                            liveTestMode = false;
                            liveTestDraft = null;
                            overlay.ApplyAppearance(settings);
                            overlay.UpdateAlerts(null);
                        } else {
                            bool wasTesting = liveTestMode;
                            liveTestMode = true;
                            liveTestDraft = draft;
                            if (!wasTesting) {
                                liveTestPhase = 0;
                                liveTestTick = 0;
                            }
                            overlay.ApplyAppearance(draft);
                            overlay.UpdateAlerts(buildPreviewLines(draft, liveTestPhase));
                        }
                    };

                    ToolStripMenuItem itemPause = null;
                    ToolStripMenuItem itemFps = null;
                    ToolStripMenuItem itemMode = null;
                    ToolStripMenuItem itemVramBoost = null;
                    bool trayVramBoostBusy = false;
                    GlobalHotkeyHost hotkeyHost = null;

                    Action syncMenuLabels = () => {
                        if (!liveTestMode) overlay.ApplyAppearance(settings);
                        if (hotkeyHost != null) hotkeyHost.ApplyBinds(settings.HotkeyToggleOverlay, settings.HotkeyToggleMode, settings.HotkeyVramBoost);
                        string hkOv = string.IsNullOrWhiteSpace(settings.HotkeyToggleOverlay) || settings.HotkeyToggleOverlay == "None" ? "" : ("   " + settings.HotkeyToggleOverlay);
                        string hkMd = string.IsNullOrWhiteSpace(settings.HotkeyToggleMode) || settings.HotkeyToggleMode == "None" ? "" : ("   " + settings.HotkeyToggleMode);
                        string hkVb = string.IsNullOrWhiteSpace(settings.HotkeyVramBoost) || settings.HotkeyVramBoost == "None" ? "" : ("   " + settings.HotkeyVramBoost);
                        if (itemPause != null) {
                            itemPause.Text = (hudPaused ? "Overlay Paused" : "Overlay Active") + hkOv;
                            itemPause.Checked = !hudPaused;
                        }
                        if (itemFps != null) {
                            itemFps.Text = "Show FPS Counter";
                            itemFps.Checked = settings.ShowFps;
                        }
                        if (itemMode != null) {
                            itemMode.Text = (settings.ShowStatsAlways ? "Full Stats Mode" : "Alert-Only Mode") + hkMd;
                            itemMode.Checked = settings.ShowStatsAlways;
                        }
                        if (itemVramBoost != null) {
                            bool boostOn = VramBoostController.IsActive(settings);
                            itemVramBoost.Text = trayVramBoostBusy
                                ? "VRAM Boost (Working...)"
                                : ((boostOn ? "Restore Desktop (VRAM Boost ON)" : "Enable VRAM Boost") + hkVb);
                            itemVramBoost.Checked = boostOn;
                            itemVramBoost.Enabled = !trayVramBoostBusy;
                        }
                    };

                    Action triggerVramBoost = () => {
                        if (trayVramBoostBusy) return;
                        trayVramBoostBusy = true;
                        syncMenuLabels();
                        var _ = overlay.Handle;
                        var t = new Thread(() => {
                            VramBoostController.Toggle(settings);
                            try {
                                if (!overlay.IsDisposed && overlay.IsHandleCreated) {
                                    overlay.BeginInvoke((Action)(() => {
                                        trayVramBoostBusy = false;
                                        syncMenuLabels();
                                        if (settingsForm != null && !settingsForm.IsDisposed) {
                                            settingsForm.UpdateVramBoostButton();
                                        }
                                    }));
                                }
                            } catch {}
                        });
                        t.IsBackground = true;
                        t.Start();
                    };

                    hotkeyHost = new GlobalHotkeyHost((id) => {
                        if (id == GlobalHotkeyHost.ID_TOGGLE_OVERLAY) {
                            hudPaused = !hudPaused;
                            if (hudPaused && !liveTestMode) overlay.UpdateAlerts(null);
                            syncMenuLabels();
                        } else if (id == GlobalHotkeyHost.ID_TOGGLE_MODE) {
                            settings.ShowStatsAlways = !settings.ShowStatsAlways;
                            try { settings.Save(); } catch {}
                            if (settingsForm != null && !settingsForm.IsDisposed && settingsForm.Visible) {
                                settingsForm.SyncFromSettings();
                            }
                            syncMenuLabels();
                        } else if (id == GlobalHotkeyHost.ID_VRAM_BOOST) {
                            triggerVramBoost();
                        }
                    });
                    hotkeyHost.ApplyBinds(settings.HotkeyToggleOverlay, settings.HotkeyToggleMode, settings.HotkeyVramBoost);

                    Action exitApp = () => {
                        timer.Stop();
                        if (hotkeyHost != null) { hotkeyHost.Dispose(); hotkeyHost = null; }
                        tray.Visible = false;
                        if (settingsForm != null && !settingsForm.IsDisposed) {
                            settingsForm.Dispose();
                        }
                        overlay.Close();
                        Application.Exit();
                    };

                    Action openSettings = () => {
                        if (settingsForm == null || settingsForm.IsDisposed) {
                            settingsForm = new SettingsForm(settings, sessionLog, syncMenuLabels, setLiveTest, exitApp, syncMenuLabels);
                            settingsForm.Icon = appIcon;
                        } else {
                            settingsForm.SyncFromSettings();
                        }
                        if (!settingsForm.Visible) settingsForm.Show();
                        if (settingsForm.WindowState == FormWindowState.Minimized) settingsForm.WindowState = FormWindowState.Normal;
                        settingsForm.Activate();
                    };

                    Action openAlertLog = () => {
                        double dpi = 1.0;
                        try {
                            uint d = HudOverlayForm.GetDpiForSystem();
                            if (d >= 96 && d <= 288) dpi = d / 96.0;
                        } catch {}
                        using (var dlg = new AlertLogForm(dpi, sessionLog, settings, appIcon)) {
                            dlg.ShowDialog();
                        }
                    };

                    tray.Icon = appIcon;
                    tray.Text = "ZeroHookHUD (double-click for Settings)";
                    tray.Visible = true;
                    tray.DoubleClick += (s, e) => openSettings();

                    menu.Renderer = new DarkMenuRenderer();
                    menu.Font = new Font("Segoe UI", 9.25f, FontStyle.Regular);
                    menu.ShowImageMargin = true;
                    menu.ShowCheckMargin = true;
                    menu.Padding = new Padding(2, 5, 2, 5);
                    menu.BackColor = Color.FromArgb(20, 24, 32);

                    var itemHeader = new ToolStripMenuItem("ZeroHookHUD");
                    itemHeader.Enabled = false;
                    itemHeader.Font = new Font("Segoe UI Semibold", 9.25f, FontStyle.Regular);
                    itemHeader.Padding = new Padding(0, 3, 8, 3);

                    var itemSettings = new ToolStripMenuItem("Open Settings...");
                    itemSettings.Font = new Font("Segoe UI Semibold", 9.25f, FontStyle.Regular);
                    itemSettings.Padding = new Padding(0, 4, 8, 4);
                    itemSettings.Click += (s, e) => openSettings();

                    itemPause = new ToolStripMenuItem();
                    itemPause.Padding = new Padding(0, 4, 8, 4);
                    itemPause.Click += (s, e) => {
                        hudPaused = !hudPaused;
                        if (hudPaused && !liveTestMode) overlay.UpdateAlerts(null);
                        syncMenuLabels();
                    };

                    itemFps = new ToolStripMenuItem();
                    itemFps.Padding = new Padding(0, 4, 8, 4);
                    itemFps.Click += (s, e) => {
                        settings.ShowFps = !settings.ShowFps;
                        try { settings.Save(); } catch {}
                        syncMenuLabels();
                    };

                    itemMode = new ToolStripMenuItem();
                    itemMode.Padding = new Padding(0, 4, 8, 4);
                    itemMode.Click += (s, e) => {
                        settings.ShowStatsAlways = !settings.ShowStatsAlways;
                        try { settings.Save(); } catch {}
                        syncMenuLabels();
                    };

                    var itemLog = new ToolStripMenuItem("Session Alert Log...");
                    itemLog.Padding = new Padding(0, 4, 8, 4);
                    itemLog.Click += (s, e) => openAlertLog();

                    itemVramBoost = new ToolStripMenuItem();
                    itemVramBoost.Padding = new Padding(0, 4, 8, 4);
                    itemVramBoost.Click += (s, e) => triggerVramBoost();

                    var itemTest = new ToolStripMenuItem("Preview Alerts (5s)");
                    itemTest.Padding = new Padding(0, 4, 8, 4);
                    itemTest.Click += (s, e) => triggerPreview5s();

                    var itemExit = new ToolStripMenuItem("Exit ZeroHookHUD");
                    itemExit.Tag = "danger";
                    itemExit.Padding = new Padding(0, 4, 8, 4);
                    itemExit.Click += (s, e) => exitApp();

                    syncMenuLabels();

                    menu.Items.Add(itemHeader);
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(itemSettings);
                    menu.Items.Add(itemLog);
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(itemVramBoost);
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(itemPause);
                    menu.Items.Add(itemFps);
                    menu.Items.Add(itemMode);
                    menu.Items.Add(itemTest);
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(itemExit);
                    menu.Opening += (s, e) => syncMenuLabels();
                    tray.ContextMenuStrip = menu;

                    timer.Interval = 500;
                    timer.Tick += (s, e) => {
                        try {
                            // Check if a second launch requested the Settings window
                            if (showEvent.WaitOne(0)) {
                                openSettings();
                            }

                            if (liveTestMode) {
                                liveTestTick++;
                                if ((liveTestTick % 4) == 0 && liveTestDraft != null) {
                                    liveTestPhase = (liveTestPhase + 1) % 4;
                                    overlay.UpdateAlerts(buildPreviewLines(liveTestDraft, liveTestPhase));
                                }
                                return;
                            }
                            if (DateTime.Now < testUntil) return;

                            bool isGameActive;
                            int fps = fpsTracker.GetForegroundGameFps(out isGameActive);

                            if ((tickCount % 4) == 0) {
                                var hwAlerts = new List<AlertLine>();
                                var gSnap = gpu.Sample();

                                if (gSnap.HasVram) {
                                    if (gSnap.VramPct >= (settings.WarnVramPct - 2)) {
                                        if ((DateTime.Now - lastEvictCheck).TotalSeconds >= 4) {
                                            double totEvict, maxEvict;
                                            EvictionProbe.QueryEviction(out totEvict, out maxEvict);
                                            cachedMaxEvictMB = maxEvict;
                                            lastEvictCheck = DateTime.Now;
                                        }
                                    } else {
                                        cachedMaxEvictMB = 0.0;
                                    }

                                    bool isSpilling = (gSnap.VramPct >= settings.CritVramPct) || (gSnap.FreeMB < 700) || (cachedMaxEvictMB >= settings.SpillEvictMB);
                                    bool isWarning  = (!isSpilling) && (gSnap.VramPct >= settings.WarnVramPct);

                                    if (isSpilling || isWarning) vramAlerting = true;
                                    else if (gSnap.VramPct < (settings.WarnVramPct - 3) && cachedMaxEvictMB < 50) vramAlerting = false;

                                    if (isSpilling) {
                                        bool hasEvict = cachedMaxEvictMB >= settings.SpillEvictMB;
                                        string txt = hasEvict
                                            ? string.Format(CultureInfo.InvariantCulture, "VRM {0:F0}% SPILL", gSnap.VramPct)
                                            : string.Format(CultureInfo.InvariantCulture, "VRM {0:F0}%", gSnap.VramPct);
                                        hwAlerts.Add(new AlertLine(txt, ColRedAccent, ColRedBg, hasEvict ? "vram_spill" : "vram_crit"));
                                    } else if (isWarning || vramAlerting) {
                                        hwAlerts.Add(new AlertLine(string.Format(CultureInfo.InvariantCulture, "VRM {0:F0}%", gSnap.VramPct), ColAmberAccent, ColAmberBg, "vram_warn"));
                                    }
                                }

                                if (gSnap.ThermalThrottle) {
                                    string tTxt = gSnap.HasTemp ? string.Format("GPU {0}\u00B0C THROT", gSnap.TempC) : "GPU THROT";
                                    hwAlerts.Add(new AlertLine(tTxt, ColRedAccent, ColRedBg, "gpu_throt"));
                                } else if (gSnap.HasTemp && gSnap.TempC >= settings.GpuTempWarnC) {
                                    hwAlerts.Add(new AlertLine(string.Format("GPU {0}\u00B0C", gSnap.TempC), ColAmberAccent, ColAmberBg, "gpu_temp"));
                                }

                                if (gSnap.PowerBrake) {
                                    hwAlerts.Add(new AlertLine("GPU PWR BRAKE", ColRedAccent, ColRedBg, "gpu_pwr"));
                                }

                                float cpuPct, freqPct, queueLen;
                                cpuMon.Sample(out cpuPct, out freqPct, out queueLen);

                                if (cpuPct >= 60 && freqPct > 0 && freqPct < 88) cpuThrottleTicks++;
                                else cpuThrottleTicks = 0;

                                if (cpuThrottleTicks >= 2) {
                                    hwAlerts.Add(new AlertLine(string.Format(CultureInfo.InvariantCulture, "CPU THROT {0:F0}%", freqPct), ColRedAccent, ColRedBg, "cpu_throt"));
                                }

                                int starveThreshold = Math.Max(16, (int)(cpuMon.LogicalCores * 1.5));
                                if (queueLen >= starveThreshold) cpuStarveTicks++;
                                else cpuStarveTicks = 0;

                                if (cpuStarveTicks >= 3) {
                                    hwAlerts.Add(new AlertLine(string.Format(CultureInfo.InvariantCulture, "CPU QUEUE {0:F0}", queueLen), ColAmberAccent, ColAmberBg, "cpu_queue"));
                                }

                                uint ramPct; double ramUsedGB, ramTotalGB, ramAvailGB;
                                if (HardwareNative.GetSystemMemory(out ramPct, out ramUsedGB, out ramTotalGB, out ramAvailGB)) {
                                    if (ramPct >= 94 || ramAvailGB < 2.0) {
                                        hwAlerts.Add(new AlertLine(string.Format("RAM {0}% PAGE", ramPct), ColRedAccent, ColRedBg, "ram_page"));
                                    } else if (ramPct >= 90 || ramAvailGB < 3.0) {
                                        hwAlerts.Add(new AlertLine(string.Format("RAM {0}%", ramPct), ColAmberAccent, ColAmberBg, "ram_warn"));
                                    }
                                }

                                if (isGameActive && hwAlerts.Count > 0) {
                                    string game = fpsTracker.CurrentGameName;
                                    foreach (var al in hwAlerts) {
                                        sessionLog.Record(al.CategoryKey, al.Text, al.Accent, game);
                                    }
                                }

                                cachedHwAlerts = hwAlerts;

                                var tipParts = new List<string>();
                                var statParts = new List<string>();
                                if (gSnap.HasVram) {
                                    tipParts.Add(string.Format(CultureInfo.InvariantCulture, "VRAM {0:F1}/{1:F1}G ({2:F0}%)", gSnap.UsedGB, gSnap.TotalGB, gSnap.VramPct));
                                    statParts.Add(string.Format(CultureInfo.InvariantCulture, "VRM {0:F0}%", gSnap.VramPct));
                                }
                                if (gSnap.HasTemp) {
                                    tipParts.Add(string.Format("GPU {0}\u00B0C", gSnap.TempC));
                                    statParts.Add(string.Format("GPU {0}\u00B0C", gSnap.TempC));
                                }
                                tipParts.Add(string.Format("RAM {0}%", ramPct));
                                statParts.Add(string.Format("RAM {0}%", ramPct));

                                lastTipSummary = string.Join(" | ", tipParts.ToArray());
                                cachedStatsLine = new AlertLine(string.Join(" \u00B7 ", statParts.ToArray()), ColGreenAccent, ColGreenBg);
                            }

                            tickCount++;

                            string fpsPrefix = (fps > 0) ? (fps + " FPS | ") : ((fps < 0) ? "ETW OFF | " : "");
                            string tip = fpsPrefix + lastTipSummary;
                            if (tip.Length > 63) tip = tip.Substring(0, 63);
                            if (tip.Length > 0) tray.Text = tip;

                            var displayLines = new List<AlertLine>();
                            if (isGameActive && !hudPaused) {
                                if (settings.ShowFps) {
                                    displayLines.Add(new AlertLine(fps + " FPS", ColGreenAccent, ColGreenBg));
                                }
                                if (settings.ShowStatsAlways && cachedStatsLine != null) {
                                    displayLines.Add(cachedStatsLine);
                                }
                                displayLines.AddRange(cachedHwAlerts);
                            }

                            overlay.UpdateAlerts(displayLines);
                        } catch (Exception ex) {
                            LogError("Tick error", ex);
                        }
                    };

                    timer.Start();

                    // Open Settings GUI automatically on first launch or when explicitly launched interactively (not --tray)
                    if (!startInTrayOnly || forceOpenSettings || settings.IsFirstRun) {
                        openSettings();
                    }

                    try {
                        Application.Run();
                    } catch (Exception ex) {
                        LogError("Fatal error", ex);
                    } finally {
                        try { timer.Stop(); } catch {}
                        try { if (hotkeyHost != null) hotkeyHost.Dispose(); } catch {}
                        try { tray.Visible = false; } catch {}
                        try { if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.Dispose(); } catch {}
                    }
                }
            }
            return 0;
        }
    }
}
