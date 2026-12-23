<#
.SYNOPSIS
    Lightweight, click-through persistent FPS counter + GPU/CPU/RAM degradation watchdog.
.DESCRIPTION
    - Anti-cheat safe FPS counter via real-time Windows ETW (Microsoft-Windows-DXGI &
      Microsoft-Windows-D3D9 Present events filtered to the foreground window PID;
      zero DLL injection, zero child processes, ~0 MB VRAM).
    - Polls NVIDIA NVML (nvml.dll), Win32 GlobalMemoryStatusEx, and persistent Windows
      PerfMon counters every 2 seconds.
    - Normal 100% GPU or high CPU utilization does NOT trigger alerts. Only actual
      performance-degrading conditions appear underneath the FPS pill:
        * VRAM High (>= 90%, amber) / Critical or Spilling to RAM (>= 95%, < 700 MB free,
          or >= 100 MB dedicated evicted, red)
        * GPU Thermal Throttling (NVML SW/HW Thermal Slowdown or Temp >= 83 C)
        * GPU HW Power Brake Slowdown (NVML HW Power Brake bit)
        * CPU Thermal/Power Throttling (freq < 88% of base while CPU load >= 60% for >= 4s)
        * CPU Thread Starvation (Processor Queue Length >= 1.5x logical cores for >= 6s)
        * System RAM Pressure / Paging (>= 90% amber, >= 94% red)
#>

param(
    [switch]$ShowStatsAlways,
    [switch]$HideFps,
    [int]$WarnVramPct   = 90,
    [int]$CritVramPct   = 95,
    [int]$SpillEvictMB  = 100,
    [int]$GpuTempWarnC  = 83
)

$ErrorActionPreference = 'Stop'

# Single-instance guard
$createdNew = $false
$mutex = New-Object System.Threading.Mutex($true, 'Local\VramWatchdog_Overlay', [ref]$createdNew)
if (-not $createdNew) {
    exit 0
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$CSharpCode = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

public static class HardwareNative {
    // --- NVML ---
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

    // --- System RAM ---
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
    private const uint EVENT_TRACE_REAL_TIME_MODE      = 0x00000100;
    private const uint PROCESS_TRACE_MODE_REAL_TIME    = 0x00000100;
    private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    private const uint WNODE_FLAG_TRACED_GUID          = 0x00020000;
    private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
    private const uint EVENT_TRACE_CONTROL_STOP        = 1;

    private static readonly Guid DXGKRNL_PROVIDER = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
    private const ulong DXGKRNL_KW_PRESENT = 0x08000000UL;
    private const string SESSION_NAME = "VramWatchdog_FpsSession";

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

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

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
        "lockapp", "logonui"
    };

    private readonly object _lock = new object();
    private readonly Dictionary<uint, List<long>> _presentTimes = new Dictionary<uint, List<long>>();
    private readonly long _windowTicks = Stopwatch.Frequency;             // 1.0s measurement window
    private readonly long _staleTicks  = (long)(Stopwatch.Frequency * 2.5); // 2.5s idle timeout (handles 1s ETW flush)
    private readonly long _pruneTicks  = Stopwatch.Frequency * 30;        // 30s PID prune threshold
    private readonly long _retryTicks  = Stopwatch.Frequency * 5;         // 5s ETW self-heal backoff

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
    private bool _cachedFgIsNonGame;

    public bool IsActive { get { return _running; } }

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
        props.Wnode.ClientContext = 1; // QPC timestamps matching Stopwatch.GetTimestamp()
        props.BufferSize = 64;         // 64 KB buffers to prevent EventsLost at 120-240+ FPS / FG
        props.MinimumBuffers = 4;
        props.MaximumBuffers = 16;
        props.LogFileMode = EVENT_TRACE_REAL_TIME_MODE;
        props.FlushTimer = 1;
        props.LoggerNameOffset = (uint)Marshal.SizeOf(typeof(EVENT_TRACE_PROPERTIES));

        // Stop any orphaned session from a prior run
        ZeroMemory(_propsBuf, propsSize);
        Marshal.StructureToPtr(props, _propsBuf, false);
        ControlTrace(0, SESSION_NAME, _propsBuf, EVENT_TRACE_CONTROL_STOP);

        // Start fresh session
        ZeroMemory(_propsBuf, propsSize);
        Marshal.StructureToPtr(props, _propsBuf, false);
        uint err = StartTrace(out _sessionHandle, SESSION_NAME, _propsBuf);
        if (err != 0) return;

        // Enable universal DxgKrnl Present events (works across DX9, DX10, DX11, DX12, Vulkan, OpenGL)
        Guid dxgkrnl = DXGKRNL_PROVIDER;
        EnableTraceEx2(_sessionHandle, ref dxgkrnl, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, DXGKRNL_KW_PRESENT, 0, 0, IntPtr.Zero);

        _callback = new EventRecordCallback(OnEvent);
        _cbHandle = GCHandle.Alloc(_callback);

        ZeroMemory(_logBuf, 512);
        Marshal.WriteIntPtr(_logBuf, 8, _namePtr);                                                               // LoggerName
        Marshal.WriteInt32(_logBuf, 28, (int)(PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD));  // ProcessTraceMode
        Marshal.WriteIntPtr(_logBuf, 424, Marshal.GetFunctionPointerForDelegate(_callback));                     // EventRecordCallback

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
        // Event ID 184 = DxgKrnl::Present (1 event per presented frame for every graphics API on Windows)
        if (hdr.EventDescriptor.Id != 184) return;

        uint pid = hdr.ProcessId;
        if (pid == 0) return;

        // Use the actual kernel QPC presentation timestamp (immune to ETW buffer flush batching!)
        long ts = hdr.TimeStamp;
        if (ts <= 0) ts = Stopwatch.GetTimestamp();

        lock (_lock) {
            List<long> list;
            if (!_presentTimes.TryGetValue(pid, out list)) {
                list = new List<long>(256);
                _presentTimes[pid] = list;
            }
            list.Add(ts);
            // Keep ~1.5s of history relative to newest frame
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

        // Periodically prune dead/idle PIDs from _presentTimes so it never grows unbounded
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

        // Check if foreground process is a known non-game desktop/browser/launcher app (cached per PID, zero OpenProcess handle)
        if (fgPid != _cachedFgPid) {
            _cachedFgPid = fgPid;
            string procName = GetProcessNameNoHandle(fgPid);
            if (string.IsNullOrEmpty(procName)) {
                _cachedFgPid = 0;
                return 0;
            }
            _cachedFgIsNonGame = NonGameProcesses.Contains(procName);
        }
        if (_cachedFgIsNonGame) return 0;

        // Ignore tiny utility/popup windows; require at least 60% of primary screen dimensions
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
}

public class HudOverlayForm : Form {
    private const int WS_EX_LAYERED     = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOPMOST     = 0x00000008;
    private const int WS_EX_TOOLWINDOW  = 0x00000080;
    private const int WS_EX_NOACTIVATE  = 0x08000000;

    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOMOVE     = 0x0002;
    private const uint SWP_NOSIZE     = 0x0001;
    private const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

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

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    public static void EnablePerMonitorDpi() {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
    }

    private float _dpiScale = 1.0f;
    private List<AlertLine> _lines = new List<AlertLine>();
    private string _lastSignature = "";
    private int _lastW, _lastH, _lastX, _lastY;
    private Font _font;
    private Font _unitFont;
    private int RowHeight = 26;
    private int MarginPx  = 16;

    private int S(int v) { return (int)Math.Round(v * _dpiScale); }

    private void RefreshDpiScale() {
        float newScale = _dpiScale;
        try {
            uint dpi = this.IsHandleCreated ? GetDpiForWindow(this.Handle) : GetDpiForSystem();
            if (dpi >= 96 && dpi <= 288) newScale = dpi / 96.0f;
        } catch { }
        if (Math.Abs(newScale - _dpiScale) > 0.01f || _font == null) {
            _dpiScale = newScale;
            RowHeight = S(26);
            MarginPx  = S(16);
            if (_font == null) {
                _font     = new Font("Segoe UI Semibold", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
                _unitFont = new Font("Segoe UI", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
            }
        }
    }

    public HudOverlayForm() {
        RefreshDpiScale();

        this.AutoScaleMode = AutoScaleMode.None;
        this.FormBorderStyle = FormBorderStyle.None;
        this.StartPosition = FormStartPosition.Manual;
        this.ShowInTaskbar = false;
        this.TopMost = true;
        this.Size = new Size(S(96), RowHeight);
        PositionTopRight();
    }

    protected override CreateParams CreateParams {
        get {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    private Point GetTopRightLocation(int w) {
        int scrW = GetSystemMetrics(0);
        if (scrW <= 0) scrW = Screen.PrimaryScreen.Bounds.Right;
        return new Point(scrW - w - MarginPx, MarginPx);
    }

    public void PositionTopRight() {
        Point pt = GetTopRightLocation(this.Width);
        if (this.Left != pt.X || this.Top != pt.Y) {
            this.Location = pt;
        }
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
        Point targetLoc = GetTopRightLocation(pillW);

        if (!this.IsHandleCreated) {
            var _ = this.Handle;
        }

        bool geomChanged = (_lastW != pillW || _lastH != totalH || _lastX != targetLoc.X || _lastY != targetLoc.Y);

        if (changed || !this.Visible || geomChanged) {
            RenderLayered(pillW, totalH, targetLoc);
            _lastW = pillW; _lastH = totalH; _lastX = targetLoc.X; _lastY = targetLoc.Y;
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

        // Pick highest-severity styling across segments (Red > Amber > Normal)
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

                        // Soft subtle dot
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
                var blend = new BLENDFUNCTION {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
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
'@

Add-Type -TypeDefinition $CSharpCode -ReferencedAssemblies System.Windows.Forms, System.Drawing

# Initialize NVML
$nvmlErr = [HardwareNative]::nvmlInit_v2()
if ($nvmlErr -ne 0) {
    $mutex.ReleaseMutex()
    exit $nvmlErr
}

$gpuHandle = [IntPtr]::Zero
$nvmlErr = [HardwareNative]::nvmlDeviceGetHandleByIndex_v2(0, [ref]$gpuHandle)
if ($nvmlErr -ne 0) {
    [HardwareNative]::nvmlShutdown() | Out-Null
    $mutex.ReleaseMutex()
    exit $nvmlErr
}

$fpsTracker = New-Object EtwFpsTracker
$cpuMon     = New-Object CpuMonitor
[HudOverlayForm]::EnablePerMonitorDpi()
$overlay    = New-Object HudOverlayForm

$colRedAccent   = [System.Drawing.Color]::FromArgb(235, 242, 112, 112)
$colRedBg       = [System.Drawing.Color]::FromArgb(168, 28, 14, 16)
$colAmberAccent = [System.Drawing.Color]::FromArgb(235, 245, 176, 65)
$colAmberBg     = [System.Drawing.Color]::FromArgb(162, 26, 20, 12)
$colGreenAccent = [System.Drawing.Color]::FromArgb(220, 96, 211, 148)
$colGreenBg     = [System.Drawing.Color]::FromArgb(148, 14, 17, 22)
$colMutedAccent = [System.Drawing.Color]::FromArgb(180, 145, 152, 165)
$colMutedBg     = [System.Drawing.Color]::FromArgb(142, 14, 17, 22)

$script:showFps           = -not [bool]$HideFps
$script:showStatsAlways   = [bool]$ShowStatsAlways
$script:vramAlerting      = $false
$script:testUntil         = [DateTime]::MinValue
$script:lastEvictCheck    = [DateTime]::MinValue
$script:cachedMaxEvictMB  = 0.0
$script:cpuThrottleTicks  = 0
$script:cpuStarveTicks    = 0
$script:tickCount         = 0
$script:cachedHwAlerts    = New-Object 'System.Collections.Generic.List[AlertLine]'
$script:cachedStatsLine   = $null
$script:lastTipSummary    = ''

$tray = New-Object System.Windows.Forms.NotifyIcon
$tray.Icon = [System.Drawing.SystemIcons]::Information
$tray.Text = 'HW Watchdog: starting...'
$tray.Visible = $true

$menu = New-Object System.Windows.Forms.ContextMenuStrip

$itemFps = New-Object System.Windows.Forms.ToolStripMenuItem
$itemFps.Text = if ($script:showFps) { 'FPS Counter: Shown (click to hide)' } else { 'FPS Counter: Hidden (click to show)' }
$itemFps.Add_Click({
    $script:showFps = -not $script:showFps
    $itemFps.Text = if ($script:showFps) { 'FPS Counter: Shown (click to hide)' } else { 'FPS Counter: Hidden (click to show)' }
})

$itemMode = New-Object System.Windows.Forms.ToolStripMenuItem
$itemMode.Text = if ($script:showStatsAlways) { 'VRAM/Temp Bar: Always Visible' } else { 'VRAM/Temp Bar: Alert-Only' }
$itemMode.Add_Click({
    $script:showStatsAlways = -not $script:showStatsAlways
    $itemMode.Text = if ($script:showStatsAlways) { 'VRAM/Temp Bar: Always Visible' } else { 'VRAM/Temp Bar: Alert-Only' }
})

$itemTest = New-Object System.Windows.Forms.ToolStripMenuItem
$itemTest.Text = 'Preview Alerts (5s)'
$itemTest.Add_Click({
    $script:testUntil = (Get-Date).AddSeconds(5)
    $preview = New-Object 'System.Collections.Generic.List[AlertLine]'
    $l0 = New-Object AlertLine; $l0.Text = '118 FPS';        $l0.Accent = $colGreenAccent; $l0.Bg = $colGreenBg
    $l1 = New-Object AlertLine; $l1.Text = 'VRM 98% SPILL';  $l1.Accent = $colRedAccent;   $l1.Bg = $colRedBg
    $l2 = New-Object AlertLine; $l2.Text = 'GPU 87°C THROT'; $l2.Accent = $colRedAccent;   $l2.Bg = $colRedBg
    $l3 = New-Object AlertLine; $l3.Text = 'CPU THROT 82%';  $l3.Accent = $colAmberAccent; $l3.Bg = $colAmberBg
    $preview.Add($l0); $preview.Add($l1); $preview.Add($l2); $preview.Add($l3)
    $overlay.UpdateAlerts($preview)
})

$itemExit = New-Object System.Windows.Forms.ToolStripMenuItem
$itemExit.Text = 'Exit Hardware Watchdog'
$itemExit.Add_Click({
    $timer.Stop()
    $tray.Visible = $false
    $tray.Dispose()
    $overlay.Close()
    [System.Windows.Forms.Application]::Exit()
})

$menu.Items.Add($itemFps) | Out-Null
$menu.Items.Add($itemMode) | Out-Null
$menu.Items.Add($itemTest) | Out-Null
$menu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator)) | Out-Null
$menu.Items.Add($itemExit) | Out-Null
$tray.ContextMenuStrip = $menu

# 500ms tick: FPS updates every 500ms; NVML/CPU/RAM hardware checks run every 2s (every 4th tick)
$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 500
$timer.Add_Tick({
    try {
    if ((Get-Date) -lt $script:testUntil) { return }

    $isGameActive = $false
    $fps = $fpsTracker.GetForegroundGameFps([ref]$isGameActive)

    # Run hardware degradation checks every 2 seconds (tick 0, 4, 8, ...)
    if (($script:tickCount % 4) -eq 0) {
        $hwAlerts = New-Object 'System.Collections.Generic.List[AlertLine]'

        # --- 1. GPU VRAM (NVML) ---
        $mem = New-Object HardwareNative+nvmlMemory_t
        $r = [HardwareNative]::nvmlDeviceGetMemoryInfo($gpuHandle, [ref]$mem)
        $usedGB = 0.0; $totalGB = 0.0; $freeMB = 0.0; $vramPct = 0.0
        if ($r -eq 0 -and $mem.total -gt 0) {
            $usedGB  = $mem.used  / 1073741824.0
            $totalGB = $mem.total / 1073741824.0
            $freeMB  = $mem.free  / 1048576.0
            $vramPct = ($mem.used * 100.0) / $mem.total

            if ($vramPct -ge ($WarnVramPct - 2)) {
                if (((Get-Date) - $script:lastEvictCheck).TotalSeconds -ge 4) {
                    $totEvict = 0.0; $maxEvict = 0.0
                    [EvictionProbe]::QueryEviction([ref]$totEvict, [ref]$maxEvict)
                    $script:cachedMaxEvictMB = $maxEvict
                    $script:lastEvictCheck = Get-Date
                }
            } else {
                $script:cachedMaxEvictMB = 0.0
            }

            $isSpilling = ($vramPct -ge $CritVramPct) -or ($freeMB -lt 700) -or ($script:cachedMaxEvictMB -ge $SpillEvictMB)
            $isWarning  = (-not $isSpilling) -and ($vramPct -ge $WarnVramPct)

            if ($isSpilling -or $isWarning) {
                $script:vramAlerting = $true
            } elseif ($vramPct -lt ($WarnVramPct - 3) -and $script:cachedMaxEvictMB -lt 50) {
                $script:vramAlerting = $false
            }

            if ($isSpilling) {
                $a = New-Object AlertLine
                $a.Text = if ($script:cachedMaxEvictMB -ge $SpillEvictMB) {
                    "VRM {0:F0}% SPILL" -f $vramPct
                } else {
                    "VRM {0:F0}%" -f $vramPct
                }
                $a.Accent = $colRedAccent; $a.Bg = $colRedBg
                $hwAlerts.Add($a)
            } elseif ($isWarning -or $script:vramAlerting) {
                $a = New-Object AlertLine
                $a.Text = "VRM {0:F0}%" -f $vramPct
                $a.Accent = $colAmberAccent; $a.Bg = $colAmberBg
                $hwAlerts.Add($a)
            }
        }

        # --- 2. GPU Thermal & HW Power-Brake Throttling (NVML) ---
        [uint32]$gpuTemp = 0
        [uint64]$throttleMask = 0
        [HardwareNative]::nvmlDeviceGetTemperature($gpuHandle, 0, [ref]$gpuTemp) | Out-Null
        [HardwareNative]::nvmlDeviceGetCurrentClocksThrottleReasons($gpuHandle, [ref]$throttleMask) | Out-Null

        $hwThermal = ($throttleMask -band [HardwareNative]::THROTTLE_HW_THERMAL) -ne 0
        $swThermal = ($throttleMask -band [HardwareNative]::THROTTLE_SW_THERMAL) -ne 0
        $hwPwrBrk  = ($throttleMask -band [HardwareNative]::THROTTLE_HW_POWER_BRAKE) -ne 0

        if ($hwThermal -or $swThermal) {
            $a = New-Object AlertLine
            $a.Text = "GPU {0}°C THROT" -f $gpuTemp
            $a.Accent = $colRedAccent; $a.Bg = $colRedBg
            $hwAlerts.Add($a)
        } elseif ($gpuTemp -ge $GpuTempWarnC) {
            $a = New-Object AlertLine
            $a.Text = "GPU {0}°C" -f $gpuTemp
            $a.Accent = $colAmberAccent; $a.Bg = $colAmberBg
            $hwAlerts.Add($a)
        }

        if ($hwPwrBrk) {
            $a = New-Object AlertLine
            $a.Text = "GPU PWR BRAKE"
            $a.Accent = $colRedAccent; $a.Bg = $colRedBg
            $hwAlerts.Add($a)
        }

        # --- 3. CPU Throttling & Thread Starvation ---
        [float]$cpuPct = 0; [float]$freqPct = 100; [float]$queueLen = 0
        $cpuMon.Sample([ref]$cpuPct, [ref]$freqPct, [ref]$queueLen)

        if ($cpuPct -ge 60 -and $freqPct -gt 0 -and $freqPct -lt 88) {
            $script:cpuThrottleTicks++
        } else {
            $script:cpuThrottleTicks = 0
        }
        if ($script:cpuThrottleTicks -ge 2) {
            $a = New-Object AlertLine
            $a.Text = "CPU THROT {0:F0}%" -f $freqPct
            $a.Accent = $colRedAccent; $a.Bg = $colRedBg
            $hwAlerts.Add($a)
        }

        $starveThreshold = [math]::Max(16, [int]($cpuMon.LogicalCores * 1.5))
        if ($queueLen -ge $starveThreshold) {
            $script:cpuStarveTicks++
        } else {
            $script:cpuStarveTicks = 0
        }
        if ($script:cpuStarveTicks -ge 3) {
            $a = New-Object AlertLine
            $a.Text = "CPU QUEUE {0:F0}" -f $queueLen
            $a.Accent = $colAmberAccent; $a.Bg = $colAmberBg
            $hwAlerts.Add($a)
        }

        # --- 4. System RAM Pressure / Paging ---
        [uint32]$ramPct = 0; [double]$ramUsedGB = 0; [double]$ramTotalGB = 0; [double]$ramAvailGB = 0
        if ([HardwareNative]::GetSystemMemory([ref]$ramPct, [ref]$ramUsedGB, [ref]$ramTotalGB, [ref]$ramAvailGB)) {
            if ($ramPct -ge 94 -or $ramAvailGB -lt 2.0) {
                $a = New-Object AlertLine
                $a.Text = "RAM {0}% PAGE" -f $ramPct
                $a.Accent = $colRedAccent; $a.Bg = $colRedBg
                $hwAlerts.Add($a)
            } elseif ($ramPct -ge 90 -or $ramAvailGB -lt 3.0) {
                $a = New-Object AlertLine
                $a.Text = "RAM {0}%" -f $ramPct
                $a.Accent = $colAmberAccent; $a.Bg = $colAmberBg
                $hwAlerts.Add($a)
            }
        }

        $script:cachedHwAlerts = $hwAlerts
        $script:lastTipSummary = "VRAM {0:F1}/{1:F1}G ({2:F0}%) | GPU {3}°C | RAM {4}%" -f $usedGB, $totalGB, $vramPct, $gpuTemp, $ramPct

        $statsLine = New-Object AlertLine
        $statsLine.Text = "VRM {0:F0}% · GPU {1}°C · RAM {2}%" -f $vramPct, $gpuTemp, $ramPct
        $statsLine.Accent = $colGreenAccent; $statsLine.Bg = $colGreenBg
        $script:cachedStatsLine = $statsLine
    }

    $script:tickCount++

    # Tray tooltip
    $fpsPrefix = if ($fps -gt 0) { "$fps FPS | " } elseif ($fps -lt 0) { 'ETW OFF | ' } else { '' }
    $tip = $fpsPrefix + $script:lastTipSummary
    if ($tip.Length -gt 63) { $tip = $tip.Substring(0, 63) }
    if ($tip.Length -gt 0) { $tray.Text = $tip }

    # Build final right-aligned pill stack (only visible while a game is actively in focus)
    $displayLines = New-Object 'System.Collections.Generic.List[AlertLine]'

    if ($isGameActive) {
        if ($script:showFps) {
            $fpsLine = New-Object AlertLine
            $fpsLine.Text   = "{0} FPS" -f $fps
            $fpsLine.Accent = $colGreenAccent
            $fpsLine.Bg     = $colGreenBg
            $displayLines.Add($fpsLine)
        }

        if ($script:showStatsAlways -and $null -ne $script:cachedStatsLine) {
            $displayLines.Add($script:cachedStatsLine)
        }

        foreach ($al in $script:cachedHwAlerts) {
            $displayLines.Add($al)
        }
    }

    $overlay.UpdateAlerts($displayLines)
    } catch {
        try {
            "[{0}] Tick error: {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $_.Exception.ToString() | Add-Content -Path (Join-Path $env:TEMP "ZeroHookHUD_error.log") -ErrorAction SilentlyContinue
        } catch {}
    }
})

$timer.Start()

try {
    [System.Windows.Forms.Application]::Run()
} catch {
    try {
        "[{0}] Fatal error: {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $_.Exception.ToString() | Add-Content -Path (Join-Path $env:TEMP "ZeroHookHUD_error.log") -ErrorAction SilentlyContinue
    } catch {}
} finally {
    try { $timer.Stop() } catch {}
    try { $tray.Visible = $false; $tray.Dispose() } catch {}
    try { if (-not $overlay.IsDisposed) { $overlay.Dispose() } } catch {}
    try { $fpsTracker.Dispose() } catch {}
    try { $cpuMon.Dispose() } catch {}
    try { [HardwareNative]::nvmlShutdown() | Out-Null } catch {}
    try { $mutex.ReleaseMutex() } catch {}
    try { $mutex.Dispose() } catch {}
}

