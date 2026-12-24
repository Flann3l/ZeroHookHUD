using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ZeroHookHUD {
    public struct GpuTelemetrySnapshot {
        public bool HasVram;
        public double UsedGB;
        public double TotalGB;
        public double FreeMB;
        public double VramPct;

        public bool HasTemp;
        public uint TempC;

        public bool ThermalThrottle;
        public bool PowerBrake;
    }

    public interface IGpuTelemetryProvider : IDisposable {
        string Name { get; }
        GpuTelemetrySnapshot Sample();
    }

    public static class GpuTelemetryFactory {
        public static IGpuTelemetryProvider Create() {
            // 1. NVIDIA NVML (preferred on NVIDIA GPUs — full VRAM, temp, thermal & power-brake flags)
            var nv = NvidiaNvmlProvider.TryCreate();
            if (nv != null) return nv;

            // 2. AMD ADL2 + DXGI/WDDM (AMD Radeon GPUs — RDNA/Polaris/Vega temp + exact DXGI/WDDM VRAM)
            var amd = AmdAdlProvider.TryCreate();
            if (amd != null) return amd;

            // 3. Universal DXGI/WDDM fallback (Intel Arc, iGPUs, or any WDDM GPU — VRAM + spill)
            return new GenericDxgiProvider();
        }
    }

    internal sealed class NvidiaNvmlProvider : IGpuTelemetryProvider {
        private IntPtr _gpuHandle;
        private bool _disposed;

        public string Name { get { return "NVIDIA NVML"; } }

        private NvidiaNvmlProvider(IntPtr handle) {
            _gpuHandle = handle;
        }

        public static NvidiaNvmlProvider TryCreate() {
            try {
                if (HardwareNative.nvmlInit_v2() != 0) return null;
                IntPtr handle;
                if (HardwareNative.nvmlDeviceGetHandleByIndex_v2(0, out handle) != 0 || handle == IntPtr.Zero) {
                    HardwareNative.nvmlShutdown();
                    return null;
                }
                return new NvidiaNvmlProvider(handle);
            } catch {
                return null;
            }
        }

        public GpuTelemetrySnapshot Sample() {
            var snap = new GpuTelemetrySnapshot();
            if (_disposed || _gpuHandle == IntPtr.Zero) return snap;

            try {
                HardwareNative.nvmlMemory_t mem;
                if (HardwareNative.nvmlDeviceGetMemoryInfo(_gpuHandle, out mem) == 0 && mem.total > 0) {
                    snap.HasVram = true;
                    snap.UsedGB  = mem.used  / 1073741824.0;
                    snap.TotalGB = mem.total / 1073741824.0;
                    snap.FreeMB  = mem.free  / 1048576.0;
                    snap.VramPct = (mem.used * 100.0) / mem.total;
                }

                uint temp = 0;
                if (HardwareNative.nvmlDeviceGetTemperature(_gpuHandle, 0, out temp) == 0) {
                    snap.HasTemp = true;
                    snap.TempC = temp;
                }

                ulong throttleMask = 0;
                if (HardwareNative.nvmlDeviceGetCurrentClocksThrottleReasons(_gpuHandle, out throttleMask) == 0) {
                    snap.ThermalThrottle = ((throttleMask & (HardwareNative.THROTTLE_HW_THERMAL | HardwareNative.THROTTLE_SW_THERMAL)) != 0);
                    snap.PowerBrake      = ((throttleMask & HardwareNative.THROTTLE_HW_POWER_BRAKE) != 0);
                }
            } catch {}

            return snap;
        }

        public void Dispose() {
            if (_disposed) return;
            _disposed = true;
            try { HardwareNative.nvmlShutdown(); } catch {}
        }
    }

    /// <summary>
    /// Vendor-agnostic VRAM monitor using DXGI (for exact dedicated VRAM capacity + LUID)
    /// and Windows WDDM "GPU Adapter Memory" performance counters (for live Dedicated Usage).
    /// Works on AMD, Intel, and NVIDIA GPUs with zero external dependencies.
    /// </summary>
    internal sealed class DxgiVramMonitor : IDisposable {
        private static readonly Guid IID_IDXGIFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID {
            public uint LowPart;
            public int  HighPart;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1 {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint   VendorId;
            public uint   DeviceId;
            public uint   SubSysId;
            public uint   Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public LUID   AdapterLuid;
            public uint   Flags;
        }

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1Del(IntPtr factory, uint index, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDesc1Del(IntPtr adapter, out DXGI_ADAPTER_DESC1 desc);

        private readonly ulong _totalBytes;
        private readonly uint  _vendorId;
        private PerformanceCounter _dedicatedUsageCounter;
        private bool _disposed;

        public uint VendorId { get { return _vendorId; } }
        public bool HasVram  { get { return _totalBytes > 0 && _dedicatedUsageCounter != null; } }

        public DxgiVramMonitor() {
            ulong bestMem = 0;
            uint bestVendor = 0;
            LUID bestLuid = new LUID();

            IntPtr factory = IntPtr.Zero;
            try {
                Guid iid = IID_IDXGIFactory1;
                if (CreateDXGIFactory1(ref iid, out factory) == 0 && factory != IntPtr.Zero) {
                    IntPtr vtbl = Marshal.ReadIntPtr(factory);
                    var enumAdapters = (EnumAdapters1Del)Marshal.GetDelegateForFunctionPointer(
                        Marshal.ReadIntPtr(vtbl, 12 * IntPtr.Size), typeof(EnumAdapters1Del));

                    for (uint i = 0; i < 16; i++) {
                        IntPtr adapter = IntPtr.Zero;
                        if (enumAdapters(factory, i, out adapter) != 0 || adapter == IntPtr.Zero) break;
                        try {
                            IntPtr aVtbl = Marshal.ReadIntPtr(adapter);
                            var getDesc = (GetDesc1Del)Marshal.GetDelegateForFunctionPointer(
                                Marshal.ReadIntPtr(aVtbl, 10 * IntPtr.Size), typeof(GetDesc1Del));
                            DXGI_ADAPTER_DESC1 desc;
                            if (getDesc(adapter, out desc) == 0) {
                                // Skip WARP / software adapters (DXGI_ADAPTER_FLAG_SOFTWARE = 2)
                                if ((desc.Flags & 2u) != 0) continue;
                                ulong mem = desc.DedicatedVideoMemory.ToUInt64();
                                if (mem > bestMem) {
                                    bestMem = mem;
                                    bestVendor = desc.VendorId;
                                    bestLuid = desc.AdapterLuid;
                                }
                            }
                        } finally {
                            Marshal.Release(adapter);
                        }
                    }
                }
            } catch {} finally {
                if (factory != IntPtr.Zero) Marshal.Release(factory);
            }

            _totalBytes = bestMem;
            _vendorId   = bestVendor;

            if (_totalBytes > 0) {
                try {
                    string targetPrefix = string.Format("luid_0x{0:X8}_0x{1:X8}_phys_0", (uint)bestLuid.HighPart, bestLuid.LowPart);
                    var cat = new PerformanceCounterCategory("GPU Adapter Memory");
                    string matched = null;
                    foreach (string inst in cat.GetInstanceNames()) {
                        if (inst.Equals(targetPrefix, StringComparison.OrdinalIgnoreCase)) {
                            matched = inst;
                            break;
                        }
                    }
                    if (matched != null) {
                        _dedicatedUsageCounter = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", matched, true);
                        _dedicatedUsageCounter.NextValue();
                    }
                } catch {}
            }
        }

        public void FillVram(ref GpuTelemetrySnapshot snap) {
            if (_disposed || !HasVram) return;
            try {
                double usedBytes = _dedicatedUsageCounter.NextValue();
                if (usedBytes < 0) usedBytes = 0;
                double totalBytes = (double)_totalBytes;
                double freeBytes = Math.Max(0.0, totalBytes - usedBytes);
                snap.HasVram = true;
                snap.UsedGB  = usedBytes  / 1073741824.0;
                snap.TotalGB = totalBytes / 1073741824.0;
                snap.FreeMB  = freeBytes  / 1048576.0;
                snap.VramPct = Math.Min(100.0, (usedBytes * 100.0) / totalBytes);
            } catch {}
        }

        public void Dispose() {
            if (_disposed) return;
            _disposed = true;
            if (_dedicatedUsageCounter != null) {
                _dedicatedUsageCounter.Dispose();
                _dedicatedUsageCounter = null;
            }
        }
    }

    internal sealed class AmdAdlProvider : IGpuTelemetryProvider {
        private const string AdlDll = "atiadlxx.dll";
        private const int ADL_OK = 0;
        private const int PMLOG_TEMPERATURE_GFX     = 3;
        private const int PMLOG_TEMPERATURE_EDGE    = 8;
        private const int PMLOG_TEMPERATURE_HOTSPOT = 9;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr AdlMainMemoryAlloc(int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLSingleSensorData {
            public int Supported;
            public int Value;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLPMLogDataOutput {
            public int Size;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ADLSingleSensorData[] Sensors;
        }

        [DllImport(AdlDll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_Main_Control_Create(AdlMainMemoryAlloc callback, int enumConnectedAdapters, out IntPtr context);

        [DllImport(AdlDll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_Main_Control_Destroy(IntPtr context);

        [DllImport(AdlDll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int numAdapters);

        [DllImport(AdlDll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapterIndex, ref ADLPMLogDataOutput dataOutput);

        [DllImport(AdlDll, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_OverdriveN_Temperature_Get(IntPtr context, int adapterIndex, int tempType, out int temperature);

        private readonly IntPtr _context;
        private readonly int _adapterIndex;
        private readonly AdlMainMemoryAlloc _allocCallback;
        private readonly GCHandle _allocHandle;
        private readonly DxgiVramMonitor _vram;
        private bool _disposed;

        public string Name { get { return "AMD ADL + DXGI"; } }

        private AmdAdlProvider(IntPtr ctx, int adapterIdx, AdlMainMemoryAlloc cb, GCHandle handle, DxgiVramMonitor vram) {
            _context = ctx;
            _adapterIndex = adapterIdx;
            _allocCallback = cb;
            _allocHandle = handle;
            _vram = vram;
        }

        public static AmdAdlProvider TryCreate() {
            IntPtr ctx = IntPtr.Zero;
            AdlMainMemoryAlloc cb = (size) => Marshal.AllocHGlobal(size);
            GCHandle handle = GCHandle.Alloc(cb);
            try {
                if (ADL2_Main_Control_Create(cb, 1, out ctx) != ADL_OK || ctx == IntPtr.Zero) {
                    handle.Free();
                    return null;
                }
                int numAdapters = 0;
                if (ADL2_Adapter_NumberOfAdapters_Get(ctx, out numAdapters) != ADL_OK || numAdapters <= 0) {
                    ADL2_Main_Control_Destroy(ctx);
                    handle.Free();
                    return null;
                }

                // Pick the first adapter index that returns a valid temperature reading
                int chosenIdx = 0;
                for (int i = 0; i < Math.Min(numAdapters, 16); i++) {
                    uint t; bool hot;
                    if (TryReadTemp(ctx, i, out t, out hot) && t > 0) {
                        chosenIdx = i;
                        break;
                    }
                }

                var vram = new DxgiVramMonitor();
                return new AmdAdlProvider(ctx, chosenIdx, cb, handle, vram);
            } catch {
                try { if (ctx != IntPtr.Zero) ADL2_Main_Control_Destroy(ctx); } catch {}
                if (handle.IsAllocated) handle.Free();
                return null;
            }
        }

        private static bool TryReadTemp(IntPtr ctx, int adapterIndex, out uint tempC, out bool hotspotThrottle) {
            tempC = 0;
            hotspotThrottle = false;

            // 1. Modern RDNA / RDNA2 / RDNA3 / RDNA4 via PMLog
            try {
                var log = new ADLPMLogDataOutput {
                    Size = Marshal.SizeOf(typeof(ADLPMLogDataOutput)),
                    Sensors = new ADLSingleSensorData[256]
                };
                if (ADL2_New_QueryPMLogData_Get(ctx, adapterIndex, ref log) == ADL_OK && log.Sensors != null) {
                    int edge = (log.Sensors[PMLOG_TEMPERATURE_EDGE].Supported != 0) ? log.Sensors[PMLOG_TEMPERATURE_EDGE].Value : 0;
                    int gfx  = (log.Sensors[PMLOG_TEMPERATURE_GFX].Supported  != 0) ? log.Sensors[PMLOG_TEMPERATURE_GFX].Value  : 0;
                    int hot  = (log.Sensors[PMLOG_TEMPERATURE_HOTSPOT].Supported != 0) ? log.Sensors[PMLOG_TEMPERATURE_HOTSPOT].Value : 0;

                    int chosen = (edge > 0) ? edge : gfx;
                    if (chosen > 1000) chosen /= 1000;
                    if (hot > 1000) hot /= 1000;

                    if (chosen > 0 && chosen < 150) {
                        tempC = (uint)chosen;
                        hotspotThrottle = (hot >= 105 || chosen >= 95);
                        return true;
                    }
                }
            } catch {}

            // 2. Fallback for older Polaris / Vega GPUs via OverdriveN
            try {
                int milliC = 0;
                if (ADL2_OverdriveN_Temperature_Get(ctx, adapterIndex, 1, out milliC) == ADL_OK && milliC > 0) {
                    int c = (milliC > 1000) ? (milliC / 1000) : milliC;
                    if (c > 0 && c < 150) {
                        tempC = (uint)c;
                        hotspotThrottle = (c >= 95);
                        return true;
                    }
                }
            } catch {}

            return false;
        }

        public GpuTelemetrySnapshot Sample() {
            var snap = new GpuTelemetrySnapshot();
            if (_disposed) return snap;

            _vram.FillVram(ref snap);

            uint t; bool hotThrottle;
            if (TryReadTemp(_context, _adapterIndex, out t, out hotThrottle)) {
                snap.HasTemp = true;
                snap.TempC = t;
                snap.ThermalThrottle = hotThrottle;
            }
            return snap;
        }

        public void Dispose() {
            if (_disposed) return;
            _disposed = true;
            try { _vram.Dispose(); } catch {}
            try { if (_context != IntPtr.Zero) ADL2_Main_Control_Destroy(_context); } catch {}
            if (_allocHandle.IsAllocated) _allocHandle.Free();
        }
    }

    internal sealed class GenericDxgiProvider : IGpuTelemetryProvider {
        private readonly DxgiVramMonitor _vram = new DxgiVramMonitor();
        public string Name { get { return "WDDM / DXGI"; } }

        public GpuTelemetrySnapshot Sample() {
            var snap = new GpuTelemetrySnapshot();
            _vram.FillVram(ref snap);
            return snap;
        }

        public void Dispose() {
            _vram.Dispose();
        }
    }
}
