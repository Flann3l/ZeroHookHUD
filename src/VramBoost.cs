using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace ZeroHookHUD {
    internal static class DisplayConfigNative {
        public const uint QDC_ALL_PATHS         = 0x00000001;
        public const uint QDC_ONLY_ACTIVE_PATHS = 0x00000002;

        public const uint DISPLAYCONFIG_DEVICE_INFO_GET_ADAPTER_NAME = 4;

        public const uint SDC_TOPOLOGY_EXTEND             = 0x00000004;
        public const uint SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x00000020;
        public const uint SDC_APPLY                       = 0x00000080;
        public const uint SDC_SAVE_TO_DATABASE            = 0x00000200;
        public const uint SDC_ALLOW_CHANGES               = 0x00000400;

        public const uint DISPLAYCONFIG_PATH_MODE_IDX_INVALID = 0xFFFFFFFF;

        [StructLayout(LayoutKind.Sequential)]
        public struct LUID {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DISPLAYCONFIG_PATH_SOURCE_INFO {
            public LUID adapterId;
            public uint id;
            public uint modeInfoIdx;
            public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DISPLAYCONFIG_RATIONAL {
            public uint Numerator;
            public uint Denominator;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DISPLAYCONFIG_PATH_TARGET_INFO {
            public LUID adapterId;
            public uint id;
            public uint modeInfoIdx;
            public uint outputTechnology;
            public uint rotation;
            public uint scaling;
            public DISPLAYCONFIG_RATIONAL refreshRate;
            public uint scanLineOrdering;
            public int targetAvailable;
            public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DISPLAYCONFIG_PATH_INFO {
            public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
            public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DISPLAYCONFIG_MODE_INFO {
            public uint infoType;
            public uint id;
            public LUID adapterId;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)]
            public byte[] modeData;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DISPLAYCONFIG_DEVICE_INFO_HEADER {
            public uint type;
            public uint size;
            public LUID adapterId;
            public uint id;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAYCONFIG_ADAPTER_NAME {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string adapterDevicePath;
        }

        [DllImport("user32.dll")]
        private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_ADAPTER_NAME requestPacket);

        [DllImport("user32.dll")]
        private static extern int GetDisplayConfigBufferSizes(
            uint flags,
            out uint numPathArrayElements,
            out uint numModeInfoArrayElements);

        [DllImport("user32.dll")]
        private static extern int QueryDisplayConfig(
            uint flags,
            ref uint numPathArrayElements,
            [Out] DISPLAYCONFIG_PATH_INFO[] pathArray,
            ref uint numModeInfoArrayElements,
            [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
            IntPtr currentTopologyId);

        [DllImport("user32.dll")]
        private static extern int SetDisplayConfig(
            uint numPathArrayElements,
            [In] DISPLAYCONFIG_PATH_INFO[] pathArray,
            uint numModeInfoArrayElements,
            [In] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
            uint flags);

        public class DisplaySnapshot {
            public DISPLAYCONFIG_PATH_INFO[] Paths;
            public DISPLAYCONFIG_MODE_INFO[] Modes;
        }

        public static DisplaySnapshot GetConfig(uint flags) {
            uint numPaths, numModes;
            int err = GetDisplayConfigBufferSizes(flags, out numPaths, out numModes);
            if (err != 0) throw new InvalidOperationException("GetDisplayConfigBufferSizes failed with error " + err);

            var paths = new DISPLAYCONFIG_PATH_INFO[numPaths];
            var modes = new DISPLAYCONFIG_MODE_INFO[numModes];
            err = QueryDisplayConfig(flags, ref numPaths, paths, ref numModes, modes, IntPtr.Zero);
            if (err != 0) throw new InvalidOperationException("QueryDisplayConfig failed with error " + err);

            if (paths.Length != numPaths) Array.Resize(ref paths, (int)numPaths);
            if (modes.Length != numModes) Array.Resize(ref modes, (int)numModes);

            return new DisplaySnapshot { Paths = paths, Modes = modes };
        }

        public static DisplaySnapshot GetActiveConfig() {
            return GetConfig(QDC_ONLY_ACTIVE_PATHS);
        }

        public static DisplaySnapshot GetAllPathsConfig() {
            return GetConfig(QDC_ALL_PATHS);
        }

        public static int CountConnectedDisplays() {
            var all = GetAllPathsConfig();
            var seen = new HashSet<string>();
            for (int i = 0; i < all.Paths.Length; i++) {
                var t = all.Paths[i].targetInfo;
                if (t.targetAvailable != 0 || (all.Paths[i].flags & 1) != 0) {
                    string key = LuidKey(t.adapterId) + ":" + t.id.ToString(CultureInfo.InvariantCulture);
                    seen.Add(key);
                }
            }
            return seen.Count;
        }

        public static string GetAdapterDevicePath(LUID adapterId) {
            var req = new DISPLAYCONFIG_ADAPTER_NAME();
            req.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_ADAPTER_NAME;
            req.header.size = (uint)Marshal.SizeOf(typeof(DISPLAYCONFIG_ADAPTER_NAME));
            req.header.adapterId = adapterId;
            int err = DisplayConfigGetDeviceInfo(ref req);
            return err == 0 ? (req.adapterDevicePath ?? "") : "";
        }

        private static string LuidKey(LUID luid) {
            return luid.HighPart.ToString(CultureInfo.InvariantCulture) + ":" + luid.LowPart.ToString(CultureInfo.InvariantCulture);
        }

        public static void RemapAdapterLuids(
            DISPLAYCONFIG_PATH_INFO[] paths,
            DISPLAYCONFIG_MODE_INFO[] modes,
            string[] savedAdapterDevicePaths) {
            var live = GetAllPathsConfig();

            var liveByDevicePath = new Dictionary<string, LUID>(StringComparer.OrdinalIgnoreCase);
            var liveByTarget = new Dictionary<string, LUID>();
            var liveLuidSet = new HashSet<string>();

            for (int i = 0; i < live.Paths.Length; i++) {
                var lp = live.Paths[i];
                var luid = lp.targetInfo.adapterId;
                string lKey = LuidKey(luid);
                if (liveLuidSet.Add(lKey)) {
                    string devPath = GetAdapterDevicePath(luid);
                    if (!string.IsNullOrEmpty(devPath) && !liveByDevicePath.ContainsKey(devPath)) {
                        liveByDevicePath[devPath] = luid;
                    }
                }
                if (lp.targetInfo.targetAvailable != 0 || (lp.flags & 1) != 0) {
                    string tKey = lp.targetInfo.id.ToString(CultureInfo.InvariantCulture) + ":" + lp.targetInfo.outputTechnology.ToString(CultureInfo.InvariantCulture);
                    if (!liveByTarget.ContainsKey(tKey)) {
                        liveByTarget[tKey] = luid;
                    }
                }
            }

            var luidMap = new Dictionary<string, LUID>();
            for (int i = 0; i < paths.Length; i++) {
                string oldKey = LuidKey(paths[i].targetInfo.adapterId);
                if (luidMap.ContainsKey(oldKey)) continue;

                if (liveLuidSet.Contains(oldKey)) {
                    luidMap[oldKey] = paths[i].targetInfo.adapterId;
                    continue;
                }

                LUID mapped;
                string savedDevPath = (savedAdapterDevicePaths != null && i < savedAdapterDevicePaths.Length)
                    ? savedAdapterDevicePaths[i] : null;
                if (!string.IsNullOrEmpty(savedDevPath) && liveByDevicePath.TryGetValue(savedDevPath, out mapped)) {
                    luidMap[oldKey] = mapped;
                    continue;
                }

                string tKey = paths[i].targetInfo.id.ToString(CultureInfo.InvariantCulture) + ":" + paths[i].targetInfo.outputTechnology.ToString(CultureInfo.InvariantCulture);
                if (liveByTarget.TryGetValue(tKey, out mapped)) {
                    luidMap[oldKey] = mapped;
                }
            }

            for (int i = 0; i < paths.Length; i++) {
                LUID mapped;
                if (luidMap.TryGetValue(LuidKey(paths[i].sourceInfo.adapterId), out mapped)) {
                    paths[i].sourceInfo.adapterId = mapped;
                }
                if (luidMap.TryGetValue(LuidKey(paths[i].targetInfo.adapterId), out mapped)) {
                    paths[i].targetInfo.adapterId = mapped;
                }
            }

            for (int i = 0; i < modes.Length; i++) {
                LUID mapped;
                if (luidMap.TryGetValue(LuidKey(modes[i].adapterId), out mapped)) {
                    modes[i].adapterId = mapped;
                }
            }
        }

        public static int SwitchToPrimaryOnly(DisplaySnapshot current) {
            int primaryIdx = 0;
            for (int i = 0; i < current.Paths.Length; i++) {
                uint sIdx = current.Paths[i].sourceInfo.modeInfoIdx;
                if (sIdx != DISPLAYCONFIG_PATH_MODE_IDX_INVALID && sIdx < current.Modes.Length) {
                    int x = BitConverter.ToInt32(current.Modes[sIdx].modeData, 12);
                    int y = BitConverter.ToInt32(current.Modes[sIdx].modeData, 16);
                    if (x == 0 && y == 0) {
                        primaryIdx = i;
                        break;
                    }
                }
            }

            var singlePath = new DISPLAYCONFIG_PATH_INFO[1];
            singlePath[0] = current.Paths[primaryIdx];

            var modeList = new List<DISPLAYCONFIG_MODE_INFO>();
            uint origSrcIdx = singlePath[0].sourceInfo.modeInfoIdx;
            if (origSrcIdx != DISPLAYCONFIG_PATH_MODE_IDX_INVALID && origSrcIdx < current.Modes.Length) {
                singlePath[0].sourceInfo.modeInfoIdx = (uint)modeList.Count;
                modeList.Add(current.Modes[origSrcIdx]);
            }

            uint origTgtIdx = singlePath[0].targetInfo.modeInfoIdx;
            if (origTgtIdx != DISPLAYCONFIG_PATH_MODE_IDX_INVALID && origTgtIdx < current.Modes.Length) {
                singlePath[0].targetInfo.modeInfoIdx = (uint)modeList.Count;
                modeList.Add(current.Modes[origTgtIdx]);
            }

            var singleModes = modeList.ToArray();
            return SetDisplayConfig(
                (uint)singlePath.Length,
                singlePath,
                (uint)singleModes.Length,
                singleModes,
                SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_SAVE_TO_DATABASE);
        }

        public static int RestoreSnapshot(DISPLAYCONFIG_PATH_INFO[] paths, DISPLAYCONFIG_MODE_INFO[] modes) {
            return SetDisplayConfig(
                (uint)paths.Length,
                paths,
                (uint)modes.Length,
                modes,
                SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_SAVE_TO_DATABASE);
        }

        public static int RestoreExtendTopology() {
            // Note: SDC_SAVE_TO_DATABASE is invalid with SDC_TOPOLOGY_EXTEND (returns Win32 error 87)
            int err = SetDisplayConfig(0, null, 0, null, SDC_APPLY | SDC_TOPOLOGY_EXTEND);
            if (err != 0) {
                try {
                    string ds = Path.Combine(Environment.SystemDirectory, "DisplaySwitch.exe");
                    if (File.Exists(ds)) {
                        using (var p = Process.Start(new ProcessStartInfo(ds, "/extend") { CreateNoWindow = true, UseShellExecute = false })) {
                            if (p != null) p.WaitForExit(5000);
                        }
                        var after = GetActiveConfig();
                        if (after != null && after.Paths != null && after.Paths.Length > 1) return 0;
                    }
                } catch {}
            }
            return err;
        }
    }

    internal class VramBoostResult {
        public bool Success;
        public bool IsNowActive;
        public string Summary;
    }

    internal class VramBoostProbe {
        public int ActiveDisplays;
        public int ConnectedDisplays;
        public int ExtraDisplays;
        public int AdapterVramUsedMB;
        public bool HasNvidiaService;
        public bool NvidiaOverlayEnabled;
        public int DwmVramMB;
        public int DwmRamMB;
        public int AidaVramMB;
        public int AidaRamMB;
        public int NvidiaVramMB;
        public int NvidiaRamMB;
        public int BrowserVramMB;
        public int BrowserRamMB;
        public int BrowserProcCount;
        public int WallpaperVramMB;
        public int WallpaperRamMB;
        public int WallpaperProcCount;
        public int ElectronVramMB;
        public int ElectronRamMB;
        public int ElectronProcCount;
    }

    internal class VramBoostEstimate {
        public int VramMB;
        public int RamMB;
        public int EnabledCount;
        public bool UsedLiveData;
        public string[] PerToggleBadges; // 6 badges matching the 6 settings toggles

        public static string FormatSize(int mb) {
            if (mb <= 0) return "0 MB";
            if (mb >= 1024) return string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB", mb / 1024.0);
            return string.Format(CultureInfo.InvariantCulture, "{0} MB", mb);
        }

        public string FormatSummary() {
            if (EnabledCount == 0) {
                return "Live estimate: 0 MB (enable options in Boost Settings)";
            }
            if (VramMB <= 0 && RamMB <= 0) {
                return "Live reclaimable: 0 MB right now (targets already off / not running)";
            }
            return string.Format("Est. live reclaimable: ~{0} VRAM  \u00B7  ~{1} RAM",
                FormatSize(VramMB), FormatSize(RamMB));
        }
    }

    internal static class VramBoostController {
        private static readonly string StatePath = Path.Combine(AppSettings.InstallDir, "vram_boost_state.ini");
        private const string NvServiceName = "NvContainerLocalSystem";
        private const string NvRegSubKey   = @"Software\NVIDIA Corporation\Global\ShadowPlay\NVSPCAPS";
        private const string AidaTaskName  = "AIDA64 AutoStart";
        private const string AidaExePath   = @"C:\Program Files (x86)\FinalWire\AIDA64 Extreme\aida64.exe";
        private const string AidaRegSubKey = @"Software\FinalWire\AIDA64";

        private static readonly string[] AidaSensorKeys = {
            "SensorPanelPosX", "SensorPanelPosY",
            "SensorPanelPosRelX", "SensorPanelPosRelY",
            "SensorPanelWidth", "SensorPanelHeight"
        };

        private static readonly string[] NvidiaOverlayProcs = {
            "NVIDIA Overlay", "nvsphelper64", "nvcontainer", "NVIDIA Share"
        };

        private static readonly string[] ChromiumBrowserProcs = {
            "chrome", "msedge", "brave", "opera", "vivaldi", "arc"
        };

        private static readonly string[] WallpaperEngineProcs = {
            "wallpaper64", "wallpaper32"
        };

        private static readonly string[] ElectronAppProcs = {
            "Discord", "Spotify"
        };

        private static int _inProgress = 0;

        public static bool IsBusy {
            get { return Interlocked.CompareExchange(ref _inProgress, 0, 0) != 0; }
        }

        public static void ClearSavedState() {
            DeleteState();
        }

        private class SavedState {
            public bool Active;
            public bool DisplaysDisabled;
            public bool NvidiaOverlayWasEnabled;
            public bool Aida64WasRunning;
            public bool Aida64AutoStartWasEnabled;
            public Dictionary<string, string> AidaSensorVals = new Dictionary<string, string>();
            public List<string> RelaunchExes = new List<string>();
            public DisplayConfigNative.DISPLAYCONFIG_PATH_INFO[] Paths;
            public DisplayConfigNative.DISPLAYCONFIG_MODE_INFO[] Modes;
            public string[] AdapterDevicePaths;
        }

        private static int ReadLiveAdapterVramUsedMB() {
            double totalBytes = 0;
            try {
                var cat = new PerformanceCounterCategory("GPU Adapter Memory");
                var data = cat.ReadCategory();
                if (data.Contains("Dedicated Usage")) {
                    var col = data["Dedicated Usage"];
                    foreach (InstanceData inst in col.Values) {
                        if (inst.RawValue > 0) totalBytes += inst.RawValue;
                    }
                }
            } catch {}
            return (int)Math.Round(totalBytes / (1024.0 * 1024.0));
        }

        private static Dictionary<int, double> ReadLiveVramByPidMB(int adapterVramUsedMB) {
            var map = new Dictionary<int, double>();
            try {
                var cat = new PerformanceCounterCategory("GPU Process Memory");
                var data = cat.ReadCategory();
                // Prefer "Local Usage" (actual physical resident VRAM on the GPU's local memory segment).
                // WDDM's "Dedicated Usage" counter can double-count/leak shared surfaces (e.g. NVIDIA Overlay,
                // DWM) and report tens of GB above physical VRAM.
                InstanceDataCollection col = null;
                if (data.Contains("Local Usage")) col = data["Local Usage"];
                else if (data.Contains("Dedicated Usage")) col = data["Dedicated Usage"];
                if (col == null) return map;

                InstanceDataCollection committedCol = data.Contains("Total Committed") ? data["Total Committed"] : null;

                foreach (InstanceData inst in col.Values) {
                    string name = inst.InstanceName;
                    if (string.IsNullOrEmpty(name)) continue;
                    int idx = name.IndexOf("pid_", StringComparison.OrdinalIgnoreCase);
                    if (idx < 0) continue;
                    int start = idx + 4;
                    int end = name.IndexOf('_', start);
                    if (end <= start) continue;
                    int pid;
                    if (int.TryParse(name.Substring(start, end - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out pid)) {
                        long raw = inst.RawValue;
                        if (raw < 0) raw = 0;
                        if (committedCol != null && committedCol.Contains(name)) {
                            long committed = committedCol[name].RawValue;
                            if (committed > 0 && raw > committed) raw = committed;
                        }
                        double mb = raw / (1024.0 * 1024.0);
                        double prev;
                        if (map.TryGetValue(pid, out prev)) map[pid] = prev + mb;
                        else map[pid] = mb;
                    }
                }

                if (adapterVramUsedMB > 0) {
                    var keys = new List<int>(map.Keys);
                    foreach (int pid in keys) {
                        if (map[pid] > adapterVramUsedMB) map[pid] = adapterVramUsedMB;
                    }
                }
            } catch {}
            return map;
        }

        private static void MeasureProcessGroup(string[] procNames, Dictionary<int, double> vramByPid, out int vramMB, out int ramMB, out int count) {
            double totalVram = 0;
            long totalRam = 0;
            count = 0;
            foreach (string name in procNames) {
                try {
                    foreach (var p in Process.GetProcessesByName(name)) {
                        count++;
                        try { totalRam += p.WorkingSet64; } catch {}
                        try {
                            double v;
                            if (vramByPid != null && vramByPid.TryGetValue(p.Id, out v)) totalVram += v;
                        } catch {}
                        try { p.Dispose(); } catch {}
                    }
                } catch {}
            }
            vramMB = (int)Math.Round(totalVram);
            ramMB  = (int)(totalRam / (1024L * 1024L));
        }

        public static VramBoostProbe CaptureProbe() {
            var probe = new VramBoostProbe();
            try {
                var active = DisplayConfigNative.GetActiveConfig();
                probe.ActiveDisplays = (active != null && active.Paths != null) ? active.Paths.Length : 1;
                probe.ConnectedDisplays = DisplayConfigNative.CountConnectedDisplays();
                probe.ExtraDisplays = Math.Max(0, probe.ConnectedDisplays - 1);
            } catch {
                probe.ActiveDisplays = 1;
                probe.ConnectedDisplays = 1;
            }
            probe.HasNvidiaService = IsNvidiaServicePresent();
            probe.NvidiaOverlayEnabled = probe.HasNvidiaService && IsNvidiaOverlayEnabled();
            probe.AdapterVramUsedMB = ReadLiveAdapterVramUsedMB();

            var vramByPid = ReadLiveVramByPidMB(probe.AdapterVramUsedMB);
            int dummy;
            MeasureProcessGroup(new[] { "dwm" }, vramByPid, out probe.DwmVramMB, out probe.DwmRamMB, out dummy);
            MeasureProcessGroup(new[] { "aida64" }, vramByPid, out probe.AidaVramMB, out probe.AidaRamMB, out dummy);
            MeasureProcessGroup(NvidiaOverlayProcs, vramByPid, out probe.NvidiaVramMB, out probe.NvidiaRamMB, out dummy);
            MeasureProcessGroup(ChromiumBrowserProcs, vramByPid, out probe.BrowserVramMB, out probe.BrowserRamMB, out probe.BrowserProcCount);
            MeasureProcessGroup(WallpaperEngineProcs, vramByPid, out probe.WallpaperVramMB, out probe.WallpaperRamMB, out probe.WallpaperProcCount);
            MeasureProcessGroup(ElectronAppProcs, vramByPid, out probe.ElectronVramMB, out probe.ElectronRamMB, out probe.ElectronProcCount);
            return probe;
        }

        public static VramBoostEstimate EstimateSavings(AppSettings settings, VramBoostProbe probe = null) {
            if (settings == null) settings = new AppSettings();
            if (probe == null) probe = CaptureProbe();
            return EstimateSavings(
                settings.BoostDisableMonitors,
                settings.BoostDisableNvidiaOverlay,
                settings.BoostRefreshDwm,
                settings.BoostCloseBrowsers,
                settings.BoostPauseWallpaperEngine,
                settings.BoostCloseElectronApps,
                probe);
        }

        public static VramBoostEstimate EstimateSavings(
            bool disableMonitors,
            bool disableNvidia,
            bool refreshDwm,
            bool closeBrowsers,
            bool pauseWallpaper,
            bool closeElectron,
            VramBoostProbe probe) {
            var est = new VramBoostEstimate {
                UsedLiveData = true,
                PerToggleBadges = new string[6]
            };
            if (probe == null) probe = CaptureProbe();

            // 0. Secondary monitors (proportional share of live DWM VRAM + live AIDA64)
            int monVram = 0, monRam = 0;
            if (probe.ActiveDisplays > 1) {
                int extraActive = probe.ActiveDisplays - 1;
                monVram = (int)Math.Round(probe.DwmVramMB * ((double)extraActive / probe.ActiveDisplays) * 0.75) + probe.AidaVramMB;
                monRam  = (int)Math.Round(probe.DwmRamMB  * ((double)extraActive / probe.ActiveDisplays) * 0.5)  + probe.AidaRamMB;
                est.PerToggleBadges[0] = string.Format("Live: ~{0} VRAM \u00B7 {1} RAM ({2} active displays)",
                    VramBoostEstimate.FormatSize(monVram), VramBoostEstimate.FormatSize(monRam), probe.ActiveDisplays);
            } else if (probe.ExtraDisplays > 0) {
                est.PerToggleBadges[0] = "Already on 1 display (0 MB live)";
            } else {
                est.PerToggleBadges[0] = "1 monitor connected (0 MB)";
            }
            if (disableMonitors) {
                est.EnabledCount++;
                est.VramMB += monVram;
                est.RamMB  += monRam;
            }

            // 1. NVIDIA Overlay (exact live VRAM + RAM of NVIDIA Overlay / nvcontainer / nvsphelper64)
            int nvVram = probe.NvidiaVramMB;
            int nvRam  = probe.NvidiaRamMB;
            if (!probe.HasNvidiaService) {
                est.PerToggleBadges[1] = "Not installed";
            } else if (probe.NvidiaOverlayEnabled || nvVram > 0 || nvRam > 0) {
                est.PerToggleBadges[1] = string.Format("Live: {0} VRAM \u00B7 {1} RAM",
                    VramBoostEstimate.FormatSize(nvVram), VramBoostEstimate.FormatSize(nvRam));
            } else {
                est.PerToggleBadges[1] = "Currently off (0 MB live)";
            }
            if (disableNvidia) {
                est.EnabledCount++;
                est.VramMB += nvVram;
                est.RamMB  += nvRam;
            }

            // 2. Refresh Windows Desktop Manager (live DWM VRAM; estimates stale overhead above ~350 MB baseline)
            int remainingDwmVram = Math.Max(0, probe.DwmVramMB - (disableMonitors ? monVram : 0));
            int dwmReclaimVram = (remainingDwmVram > 350) ? (int)Math.Round((remainingDwmVram - 350) * 0.45) : 0;
            int dwmReclaimRam  = (probe.DwmRamMB > 120)   ? (int)Math.Round((probe.DwmRamMB - 120) * 0.4)     : 0;
            est.PerToggleBadges[2] = string.Format("Desktop Manager live: {0} VRAM (est. ~{1} reclaimable)",
                VramBoostEstimate.FormatSize(probe.DwmVramMB), VramBoostEstimate.FormatSize(dwmReclaimVram));
            if (refreshDwm) {
                est.EnabledCount++;
                est.VramMB += dwmReclaimVram;
                est.RamMB  += dwmReclaimRam;
            }

            // 3. Chromium-based browsers (exact live VRAM + RAM)
            if (probe.BrowserProcCount > 0) {
                est.PerToggleBadges[3] = string.Format("Live: {0} VRAM \u00B7 {1} RAM",
                    VramBoostEstimate.FormatSize(probe.BrowserVramMB), VramBoostEstimate.FormatSize(probe.BrowserRamMB));
            } else {
                est.PerToggleBadges[3] = "Not running (0 MB live)";
            }
            if (closeBrowsers) {
                est.EnabledCount++;
                est.VramMB += probe.BrowserVramMB;
                est.RamMB  += probe.BrowserRamMB;
            }

            // 4. Wallpaper Engine (exact live VRAM + RAM)
            if (probe.WallpaperProcCount > 0) {
                est.PerToggleBadges[4] = string.Format("Live: {0} VRAM \u00B7 {1} RAM",
                    VramBoostEstimate.FormatSize(probe.WallpaperVramMB), VramBoostEstimate.FormatSize(probe.WallpaperRamMB));
            } else {
                est.PerToggleBadges[4] = "Not running (0 MB live)";
            }
            if (pauseWallpaper) {
                est.EnabledCount++;
                est.VramMB += probe.WallpaperVramMB;
                est.RamMB  += probe.WallpaperRamMB;
            }

            // 5. Discord & Spotify (exact live VRAM + RAM)
            if (probe.ElectronProcCount > 0) {
                est.PerToggleBadges[5] = string.Format("Live: {0} VRAM \u00B7 {1} RAM",
                    VramBoostEstimate.FormatSize(probe.ElectronVramMB), VramBoostEstimate.FormatSize(probe.ElectronRamMB));
            } else {
                est.PerToggleBadges[5] = "Not running (0 MB live)";
            }
            if (closeElectron) {
                est.EnabledCount++;
                est.VramMB += probe.ElectronVramMB;
                est.RamMB  += probe.ElectronRamMB;
            }

            if (probe.AdapterVramUsedMB > 0 && est.VramMB > probe.AdapterVramUsedMB) {
                est.VramMB = probe.AdapterVramUsedMB;
            }

            return est;
        }

        public static bool IsActive(AppSettings settings = null) {
            var st = LoadState();
            int activeDisplays = 1;
            int connectedDisplays = 1;
            try {
                var active = DisplayConfigNative.GetActiveConfig();
                if (active != null && active.Paths != null) activeDisplays = active.Paths.Length;
                connectedDisplays = DisplayConfigNative.CountConnectedDisplays();
            } catch {}

            if (st != null && st.Active) {
                if (st.DisplaysDisabled && activeDisplays > 1) return false;
                return true;
            }

            // Live detection when entered externally (e.g. via shortcut or Windows Display Settings)
            bool checkMonitors = (settings == null || settings.BoostDisableMonitors);
            if (checkMonitors && connectedDisplays > 1) {
                return activeDisplays <= 1;
            }

            bool checkNvidia = (settings == null || settings.BoostDisableNvidiaOverlay);
            if (checkNvidia && IsNvidiaServicePresent() && !IsNvidiaOverlayEnabled()) {
                return true;
            }
            return false;
        }

        public static VramBoostResult Toggle(AppSettings settings) {
            if (Interlocked.CompareExchange(ref _inProgress, 1, 0) != 0) {
                return new VramBoostResult {
                    Success = false,
                    IsNowActive = IsActive(settings),
                    Summary = "VRAM Boost toggle is already in progress."
                };
            }
            try {
                if (IsActive(settings)) {
                    return Disable();
                } else {
                    return Enable(settings);
                }
            } finally {
                Interlocked.Exchange(ref _inProgress, 0);
            }
        }

        public static VramBoostResult Enable(AppSettings settings) {
            if (settings == null) settings = new AppSettings();
            var actions = new List<string>();
            var st = new SavedState { Active = true };

            try {
                // 1. Check current displays
                DisplayConfigNative.DisplaySnapshot current = null;
                bool multiDisplay = false;
                if (settings.BoostDisableMonitors) {
                    try {
                        current = DisplayConfigNative.GetActiveConfig();
                        multiDisplay = (current != null && current.Paths.Length > 1);
                    } catch {}
                }

                // 2. If multi-display, pause AIDA64 first so SensorPanel doesn't jump to primary monitor
                if (multiDisplay) {
                    st.AidaSensorVals = ReadAidaSensorSettings();
                    st.Aida64AutoStartWasEnabled = DisableAida64AutoStart();
                    st.Aida64WasRunning = StopAida64();
                    if (st.Aida64WasRunning) actions.Add("AIDA64 paused");

                    st.Paths = current.Paths;
                    st.Modes = current.Modes;
                    st.AdapterDevicePaths = new string[current.Paths.Length];
                    for (int i = 0; i < current.Paths.Length; i++) {
                        st.AdapterDevicePaths[i] = DisplayConfigNative.GetAdapterDevicePath(current.Paths[i].targetInfo.adapterId);
                    }
                }

                // 3. Turn off NVIDIA Overlay (if enabled in settings & service exists)
                if (settings.BoostDisableNvidiaOverlay && IsNvidiaServicePresent()) {
                    st.NvidiaOverlayWasEnabled = IsNvidiaOverlayEnabled();
                    SetNvidiaOverlay(false);
                    if (st.NvidiaOverlayWasEnabled) actions.Add("NVIDIA Overlay off");
                }

                // 4. Close Chromium-based browsers gracefully (if enabled)
                if (settings.BoostCloseBrowsers) {
                    int closed = CloseProcessGroup(ChromiumBrowserProcs, null);
                    if (closed > 0) actions.Add("browsers closed");
                }

                // 5. Pause Wallpaper Engine (if enabled & running)
                if (settings.BoostPauseWallpaperEngine) {
                    int closed = CloseProcessGroup(WallpaperEngineProcs, st.RelaunchExes);
                    if (closed > 0) actions.Add("Wallpaper Engine paused");
                }

                // 6. Close Discord & Spotify (if enabled & running)
                if (settings.BoostCloseElectronApps) {
                    int closed = CloseProcessGroup(ElectronAppProcs, st.RelaunchExes);
                    if (closed > 0) actions.Add("Discord/Spotify closed");
                }

                // 7. Switch to primary display only (if multi-display)
                if (multiDisplay && current != null) {
                    st.DisplaysDisabled = true;
                    SaveState(st);

                    int err = DisplayConfigNative.SwitchToPrimaryOnly(current);
                    if (err != 0) {
                        if (st.Aida64AutoStartWasEnabled) EnableAida64AutoStart();
                        if (st.Aida64WasRunning) StartAida64(st.AidaSensorVals);
                        DeleteState();
                        return new VramBoostResult {
                            Success = false,
                            IsNowActive = false,
                            Summary = "Failed to disable extra monitors (Win32 error " + err + ")."
                        };
                    }
                    actions.Add("extra monitors off");
                } else {
                    st.DisplaysDisabled = false;
                    SaveState(st);
                }

                // 8. Refresh Windows Desktop Manager (dwm.exe) to reclaim stale compositor VRAM
                if (settings.BoostRefreshDwm) {
                    Thread.Sleep(600);
                    RestartDwm();
                    actions.Add("Windows Desktop Manager refreshed");

                    // Safety check: if Windows woke any secondary display on DWM respawn, re-apply primary-only
                    if (multiDisplay && current != null) {
                        Thread.Sleep(1200);
                        try {
                            var after = DisplayConfigNative.GetActiveConfig();
                            if (after.Paths.Length > 1) {
                                DisplayConfigNative.SwitchToPrimaryOnly(current);
                            }
                        } catch {}
                    }
                }

                string summary = actions.Count > 0
                    ? ("VRAM Boost ON — " + string.Join(", ", actions.ToArray()) + ".")
                    : "VRAM Boost ON — no enabled targets were active.";

                return new VramBoostResult {
                    Success = true,
                    IsNowActive = true,
                    Summary = summary
                };
            } catch (Exception ex) {
                return new VramBoostResult {
                    Success = false,
                    IsNowActive = IsActive(settings),
                    Summary = "VRAM Boost error: " + ex.Message
                };
            }
        }

        public static VramBoostResult Disable() {
            var actions = new List<string>();
            var st = LoadState();

            try {
                // Detect live state in case VRAM Boost was entered externally (e.g. via shortcut or Windows Display Settings)
                int activeDisplays = 1;
                int connectedDisplays = 1;
                try {
                    var active = DisplayConfigNative.GetActiveConfig();
                    if (active != null && active.Paths != null) activeDisplays = active.Paths.Length;
                    connectedDisplays = DisplayConfigNative.CountConnectedDisplays();
                } catch {}

                bool needRestoreDisplays = (st != null && st.DisplaysDisabled) || (connectedDisplays > 1 && activeDisplays <= 1);
                bool needRestoreNvidia   = (st != null) ? st.NvidiaOverlayWasEnabled : (IsNvidiaServicePresent() && !IsNvidiaOverlayEnabled());
                bool aidaTaskDisabled    = IsAida64AutoStartDisabled();
                bool needRestoreAidaTask = (st != null) ? st.Aida64AutoStartWasEnabled : aidaTaskDisabled;
                bool needRestoreAidaApp  = (st != null) ? st.Aida64WasRunning : aidaTaskDisabled;

                // 1. Restore secondary displays if they are currently disabled
                if (needRestoreDisplays) {
                    bool restored = false;
                    if (st != null && st.Paths != null && st.Paths.Length > 0 && st.Modes != null && st.Modes.Length > 0) {
                        try {
                            DisplayConfigNative.RemapAdapterLuids(st.Paths, st.Modes, st.AdapterDevicePaths);
                            int err = DisplayConfigNative.RestoreSnapshot(st.Paths, st.Modes);
                            if (err == 0) restored = true;
                        } catch {
                            restored = false;
                        }
                    }

                    if (!restored) {
                        int err = DisplayConfigNative.RestoreExtendTopology();
                        if (err != 0) {
                            return new VramBoostResult {
                                Success = false,
                                IsNowActive = true,
                                Summary = "Failed to restore extra monitors (Win32 error " + err + ")."
                            };
                        }
                    }
                    actions.Add("displays restored");
                }

                // 2. Restore NVIDIA Overlay if it was enabled before (or if restoring from an external boost state)
                if (needRestoreNvidia && IsNvidiaServicePresent()) {
                    try {
                        SetNvidiaOverlay(true);
                        actions.Add("NVIDIA Overlay on");
                    } catch {}
                }

                // 3. Re-enable AIDA64 AutoStart & restart AIDA64 if it was paused
                if (needRestoreAidaTask) {
                    EnableAida64AutoStart();
                }
                if (needRestoreAidaApp) {
                    StartAida64(st != null ? st.AidaSensorVals : null);
                    actions.Add("AIDA64 restored");
                }

                // 4. Relaunch any paused apps (e.g. Wallpaper Engine, Discord, Spotify)
                if (st != null && st.RelaunchExes != null && st.RelaunchExes.Count > 0) {
                    int relaunched = 0;
                    foreach (string exePath in st.RelaunchExes) {
                        if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath)) {
                            try {
                                Process.Start(new ProcessStartInfo {
                                    FileName = exePath,
                                    WorkingDirectory = Path.GetDirectoryName(exePath),
                                    UseShellExecute = true
                                });
                                relaunched++;
                            } catch {}
                        }
                    }
                    if (relaunched > 0) actions.Add("apps relaunched");
                }

                DeleteState();

                string detail = actions.Count > 0 ? string.Join(", ", actions.ToArray()) : "state cleared";
                return new VramBoostResult {
                    Success = true,
                    IsNowActive = false,
                    Summary = "Desktop restored — " + detail + "."
                };
            } catch (Exception ex) {
                return new VramBoostResult {
                    Success = false,
                    IsNowActive = IsActive(),
                    Summary = "Restore error: " + ex.Message
                };
            }
        }

        // --- DWM & App Process Helpers ---
        private static int CloseProcessGroup(string[] procNames, List<string> recordExePaths) {
            int closedApps = 0;
            var recorded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string procName in procNames) {
                Process[] procs = null;
                try { procs = Process.GetProcessesByName(procName); } catch {}
                if (procs == null || procs.Length == 0) continue;

                closedApps++;
                if (recordExePaths != null) {
                    foreach (var p in procs) {
                        try {
                            string path = p.MainModule != null ? p.MainModule.FileName : null;
                            if (!string.IsNullOrEmpty(path) && File.Exists(path) && recorded.Add(path)) {
                                recordExePaths.Add(path);
                            }
                        } catch {}
                    }
                }

                // Request graceful window close first (preserves browser session restore)
                foreach (var p in procs) {
                    try {
                        if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow();
                    } catch {}
                }
                foreach (var p in procs) { try { p.Dispose(); } catch {} }
            }

            if (closedApps == 0) return 0;

            // Wait up to 2.5s for graceful exit, then clean up lingering background/GPU child processes
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(2500);
            while (DateTime.UtcNow < deadline) {
                bool anyLeft = false;
                foreach (string procName in procNames) {
                    var rem = Process.GetProcessesByName(procName);
                    if (rem.Length > 0) anyLeft = true;
                    foreach (var p in rem) { try { p.Dispose(); } catch {} }
                }
                if (!anyLeft) break;
                Thread.Sleep(150);
            }

            foreach (string procName in procNames) {
                try {
                    foreach (var p in Process.GetProcessesByName(procName)) {
                        try { p.Kill(); } catch {}
                        try { p.Dispose(); } catch {}
                    }
                } catch {}
            }

            return closedApps;
        }

        private static void RestartDwm() {
            try {
                foreach (var p in Process.GetProcessesByName("dwm")) {
                    try { p.Kill(); } catch {}
                    try { p.Dispose(); } catch {}
                }
            } catch {}
        }

        // --- NVIDIA Overlay ---
        private static bool IsNvidiaServicePresent() {
            try {
                using (var sc = new ServiceController(NvServiceName)) {
                    var _ = sc.Status;
                    return true;
                }
            } catch {
                return false;
            }
        }

        private static bool IsNvidiaOverlayEnabled() {
            bool svcRunning = false;
            try {
                using (var sc = new ServiceController(NvServiceName)) {
                    svcRunning = (sc.Status == ServiceControllerStatus.Running);
                }
            } catch {
                return false;
            }

            bool regEnabled = false;
            try {
                using (var key = Registry.CurrentUser.OpenSubKey(NvRegSubKey, false)) {
                    if (key != null) {
                        var val = key.GetValue("IsShadowPlayEnabled") as byte[];
                        if (val != null && val.Length > 0 && val[0] == 1) regEnabled = true;
                    }
                }
            } catch {}

            bool procRunning = false;
            try {
                var procs = Process.GetProcessesByName("NVIDIA Overlay");
                procRunning = (procs.Length > 0);
                foreach (var p in procs) { try { p.Dispose(); } catch {} }
            } catch {}

            return svcRunning && (regEnabled || procRunning);
        }

        private static void SetNvidiaOverlay(bool enable) {
            using (var sc = new ServiceController(NvServiceName)) {
                // Stop NvContainerLocalSystem first so it does not overwrite registry changes
                if (sc.Status != ServiceControllerStatus.Stopped && sc.Status != ServiceControllerStatus.StopPending) {
                    sc.Stop();
                }
                if (sc.Status != ServiceControllerStatus.Stopped) {
                    try { sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(8)); } catch {}
                }

                // Wait briefly for overlay/container processes to exit
                DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                string[] nvProcs = { "NVIDIA Overlay", "nvsphelper64", "nvcontainer" };
                while (DateTime.UtcNow < deadline) {
                    bool anyRunning = false;
                    foreach (string name in nvProcs) {
                        var ps = Process.GetProcessesByName(name);
                        if (ps.Length > 0) anyRunning = true;
                        foreach (var p in ps) { try { p.Dispose(); } catch {} }
                    }
                    if (!anyRunning) break;
                    Thread.Sleep(200);
                }

                // Update ShadowPlay / Overlay registry flags
                using (var key = Registry.CurrentUser.CreateSubKey(NvRegSubKey)) {
                    if (key != null) {
                        byte[] binVal = new byte[] { enable ? (byte)1 : (byte)0, 0, 0, 0 };
                        key.SetValue("IsShadowPlayEnabled", binVal, RegistryValueKind.Binary);
                        key.SetValue("IsShadowPlayEnabledUser", binVal, RegistryValueKind.Binary);
                    }
                }

                // Only start NvContainerLocalSystem when turning the overlay ON
                if (enable) {
                    sc.Refresh();
                    if (sc.Status == ServiceControllerStatus.Stopped) {
                        sc.Start();
                        try { sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(8)); } catch {}
                    }
                }
            }
        }

        // --- AIDA64 (optional / only if present) ---
        private static Dictionary<string, string> ReadAidaSensorSettings() {
            var map = new Dictionary<string, string>();
            try {
                using (var key = Registry.CurrentUser.OpenSubKey(AidaRegSubKey, false)) {
                    if (key != null) {
                        foreach (string k in AidaSensorKeys) {
                            object v = key.GetValue(k);
                            if (v != null) map[k] = v.ToString();
                        }
                    }
                }
            } catch {}
            return map;
        }

        private static bool IsAida64AutoStartDisabled() {
            string output;
            int code = RunHiddenCapture("schtasks.exe", string.Format("/Query /TN \"{0}\" /FO LIST", AidaTaskName), out output);
            if (code != 0) return false;
            return output.IndexOf("Disabled", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool DisableAida64AutoStart() {
            string output;
            int code = RunHiddenCapture("schtasks.exe", string.Format("/Query /TN \"{0}\" /FO LIST", AidaTaskName), out output);
            if (code != 0) return false;
            bool wasEnabled = output.IndexOf("Disabled", StringComparison.OrdinalIgnoreCase) < 0;
            RunHiddenCapture("schtasks.exe", string.Format("/Change /TN \"{0}\" /DISABLE", AidaTaskName), out output);
            return wasEnabled;
        }

        private static void EnableAida64AutoStart() {
            string output;
            RunHiddenCapture("schtasks.exe", string.Format("/Change /TN \"{0}\" /ENABLE", AidaTaskName), out output);
        }

        private static bool StopAida64() {
            var procs = Process.GetProcessesByName("aida64");
            bool wasRunning = procs.Length > 0;
            foreach (var p in procs) { try { p.Dispose(); } catch {} }
            if (!wasRunning) return false;

            string output;
            RunHiddenCapture("schtasks.exe", string.Format("/End /TN \"{0}\"", AidaTaskName), out output);
            foreach (var p in Process.GetProcessesByName("aida64")) {
                try { p.Kill(); } catch {}
                try { p.Dispose(); } catch {}
            }

            DateTime deadline = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < deadline) {
                var rem = Process.GetProcessesByName("aida64");
                int cnt = rem.Length;
                foreach (var p in rem) { try { p.Dispose(); } catch {} }
                if (cnt == 0) break;
                Thread.Sleep(100);
            }
            return true;
        }

        private static void StartAida64(Dictionary<string, string> sensorVals) {
            // Stop if already running so SensorPanel re-initializes cleanly on restored display
            StopAida64();

            // Wait up to 4s for Windows to report multiple active displays
            DateTime deadline = DateTime.UtcNow.AddSeconds(4);
            while (DateTime.UtcNow < deadline) {
                try {
                    var active = DisplayConfigNative.GetActiveConfig();
                    if (active.Paths.Length > 1) break;
                } catch {}
                Thread.Sleep(250);
            }
            Thread.Sleep(1000);

            // Restore saved SensorPanel coordinates if present
            if (sensorVals != null && sensorVals.Count > 0) {
                try {
                    using (var key = Registry.CurrentUser.OpenSubKey(AidaRegSubKey, true)) {
                        if (key != null) {
                            foreach (var kv in sensorVals) {
                                key.SetValue(kv.Key, kv.Value);
                            }
                        }
                    }
                } catch {}
            }

            string output;
            int qCode = RunHiddenCapture("schtasks.exe", string.Format("/Query /TN \"{0}\" /FO LIST", AidaTaskName), out output);
            if (qCode == 0 && output.IndexOf("Disabled", StringComparison.OrdinalIgnoreCase) < 0) {
                RunHiddenCapture("schtasks.exe", string.Format("/Run /TN \"{0}\"", AidaTaskName), out output);
            } else if (File.Exists(AidaExePath)) {
                try {
                    Process.Start(new ProcessStartInfo { FileName = AidaExePath, UseShellExecute = true });
                } catch {}
            }
        }

        private static int RunHiddenCapture(string fileName, string arguments, out string stdout) {
            stdout = "";
            try {
                var psi = new ProcessStartInfo {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi)) {
                    stdout = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(10000);
                    return p.ExitCode;
                }
            } catch {
                return -1;
            }
        }

        // --- State persistence ---
        private static void SaveState(SavedState st) {
            Directory.CreateDirectory(AppSettings.InstallDir);
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("# ZeroHookHUD VRAM Boost State");
            sb.AppendLine("Active=" + st.Active);
            sb.AppendLine("DisplaysDisabled=" + st.DisplaysDisabled);
            sb.AppendLine("NvidiaOverlayWasEnabled=" + st.NvidiaOverlayWasEnabled);
            sb.AppendLine("Aida64WasRunning=" + st.Aida64WasRunning);
            sb.AppendLine("Aida64AutoStartWasEnabled=" + st.Aida64AutoStartWasEnabled);

            if (st.AidaSensorVals != null) {
                foreach (var kv in st.AidaSensorVals) {
                    sb.AppendLine("Aida." + kv.Key + "=" + kv.Value);
                }
            }

            int rCount = (st.RelaunchExes != null) ? st.RelaunchExes.Count : 0;
            sb.AppendLine("RelaunchCount=" + rCount.ToString(inv));
            for (int i = 0; i < rCount; i++) {
                sb.AppendLine("Relaunch." + i.ToString(inv) + "=" + st.RelaunchExes[i]);
            }

            int pCount = (st.Paths != null) ? st.Paths.Length : 0;
            sb.AppendLine("PathCount=" + pCount.ToString(inv));
            for (int i = 0; i < pCount; i++) {
                var p = st.Paths[i];
                string devB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes((st.AdapterDevicePaths != null && i < st.AdapterDevicePaths.Length ? st.AdapterDevicePaths[i] : "") ?? ""));
                sb.AppendFormat(inv,
                    "Path.{0}={1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}|{10}|{11}|{12}|{13}|{14}|{15}|{16}|{17}|{18}|{19}\r\n",
                    i,
                    p.flags,
                    p.sourceInfo.adapterId.LowPart,
                    p.sourceInfo.adapterId.HighPart,
                    p.sourceInfo.id,
                    p.sourceInfo.modeInfoIdx,
                    p.sourceInfo.statusFlags,
                    p.targetInfo.adapterId.LowPart,
                    p.targetInfo.adapterId.HighPart,
                    p.targetInfo.id,
                    p.targetInfo.modeInfoIdx,
                    p.targetInfo.outputTechnology,
                    p.targetInfo.rotation,
                    p.targetInfo.scaling,
                    p.targetInfo.refreshRate.Numerator,
                    p.targetInfo.refreshRate.Denominator,
                    p.targetInfo.scanLineOrdering,
                    p.targetInfo.targetAvailable,
                    p.targetInfo.statusFlags,
                    devB64);
            }

            int mCount = (st.Modes != null) ? st.Modes.Length : 0;
            sb.AppendLine("ModeCount=" + mCount.ToString(inv));
            for (int i = 0; i < mCount; i++) {
                var m = st.Modes[i];
                string dataB64 = Convert.ToBase64String(m.modeData ?? new byte[48]);
                sb.AppendFormat(inv,
                    "Mode.{0}={1}|{2}|{3}|{4}|{5}\r\n",
                    i,
                    m.infoType,
                    m.id,
                    m.adapterId.LowPart,
                    m.adapterId.HighPart,
                    dataB64);
            }

            File.WriteAllText(StatePath, sb.ToString(), Encoding.UTF8);
        }

        private static SavedState LoadState() {
            if (!File.Exists(StatePath)) return null;
            try {
                var inv = CultureInfo.InvariantCulture;
                var lines = File.ReadAllLines(StatePath, Encoding.UTF8);
                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in lines) {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    dict[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }

                var st = new SavedState();
                bool b; int n;
                if (dict.ContainsKey("Active") && bool.TryParse(dict["Active"], out b)) st.Active = b;
                if (dict.ContainsKey("DisplaysDisabled") && bool.TryParse(dict["DisplaysDisabled"], out b)) st.DisplaysDisabled = b;
                if (dict.ContainsKey("NvidiaOverlayWasEnabled") && bool.TryParse(dict["NvidiaOverlayWasEnabled"], out b)) st.NvidiaOverlayWasEnabled = b;
                if (dict.ContainsKey("Aida64WasRunning") && bool.TryParse(dict["Aida64WasRunning"], out b)) st.Aida64WasRunning = b;
                if (dict.ContainsKey("Aida64AutoStartWasEnabled") && bool.TryParse(dict["Aida64AutoStartWasEnabled"], out b)) st.Aida64AutoStartWasEnabled = b;

                foreach (string k in AidaSensorKeys) {
                    string dk = "Aida." + k;
                    if (dict.ContainsKey(dk)) st.AidaSensorVals[k] = dict[dk];
                }

                int rCount = 0;
                if (dict.ContainsKey("RelaunchCount") && int.TryParse(dict["RelaunchCount"], NumberStyles.Integer, inv, out n) && n > 0) {
                    rCount = n;
                    for (int i = 0; i < rCount; i++) {
                        string rk = "Relaunch." + i.ToString(inv);
                        if (dict.ContainsKey(rk) && !string.IsNullOrWhiteSpace(dict[rk])) {
                            st.RelaunchExes.Add(dict[rk]);
                        }
                    }
                }

                int pCount = 0;
                if (dict.ContainsKey("PathCount") && int.TryParse(dict["PathCount"], NumberStyles.Integer, inv, out n) && n > 0) {
                    pCount = n;
                    st.Paths = new DisplayConfigNative.DISPLAYCONFIG_PATH_INFO[pCount];
                    st.AdapterDevicePaths = new string[pCount];
                    for (int i = 0; i < pCount; i++) {
                        string pk = "Path." + i.ToString(inv);
                        if (!dict.ContainsKey(pk)) continue;
                        string[] parts = dict[pk].Split('|');
                        if (parts.Length < 19) continue;

                        var p = new DisplayConfigNative.DISPLAYCONFIG_PATH_INFO();
                        p.flags = uint.Parse(parts[0], inv);
                        p.sourceInfo.adapterId.LowPart  = uint.Parse(parts[1], inv);
                        p.sourceInfo.adapterId.HighPart = int.Parse(parts[2], inv);
                        p.sourceInfo.id          = uint.Parse(parts[3], inv);
                        p.sourceInfo.modeInfoIdx = uint.Parse(parts[4], inv);
                        p.sourceInfo.statusFlags = uint.Parse(parts[5], inv);

                        p.targetInfo.adapterId.LowPart  = uint.Parse(parts[6], inv);
                        p.targetInfo.adapterId.HighPart = int.Parse(parts[7], inv);
                        p.targetInfo.id               = uint.Parse(parts[8], inv);
                        p.targetInfo.modeInfoIdx      = uint.Parse(parts[9], inv);
                        p.targetInfo.outputTechnology = uint.Parse(parts[10], inv);
                        p.targetInfo.rotation         = uint.Parse(parts[11], inv);
                        p.targetInfo.scaling          = uint.Parse(parts[12], inv);
                        p.targetInfo.refreshRate.Numerator   = uint.Parse(parts[13], inv);
                        p.targetInfo.refreshRate.Denominator = uint.Parse(parts[14], inv);
                        p.targetInfo.scanLineOrdering = uint.Parse(parts[15], inv);
                        p.targetInfo.targetAvailable  = int.Parse(parts[16], inv);
                        p.targetInfo.statusFlags      = uint.Parse(parts[17], inv);

                        st.Paths[i] = p;
                        st.AdapterDevicePaths[i] = Encoding.UTF8.GetString(Convert.FromBase64String(parts[18]));
                    }
                }

                int mCount = 0;
                if (dict.ContainsKey("ModeCount") && int.TryParse(dict["ModeCount"], NumberStyles.Integer, inv, out n) && n > 0) {
                    mCount = n;
                    st.Modes = new DisplayConfigNative.DISPLAYCONFIG_MODE_INFO[mCount];
                    for (int i = 0; i < mCount; i++) {
                        string mk = "Mode." + i.ToString(inv);
                        if (!dict.ContainsKey(mk)) continue;
                        string[] parts = dict[mk].Split('|');
                        if (parts.Length < 5) continue;

                        var m = new DisplayConfigNative.DISPLAYCONFIG_MODE_INFO();
                        m.infoType = uint.Parse(parts[0], inv);
                        m.id       = uint.Parse(parts[1], inv);
                        m.adapterId.LowPart  = uint.Parse(parts[2], inv);
                        m.adapterId.HighPart = int.Parse(parts[3], inv);
                        m.modeData = Convert.FromBase64String(parts[4]);
                        st.Modes[i] = m;
                    }
                }

                return st;
            } catch {
                return null;
            }
        }

        private static void DeleteState() {
            try {
                if (File.Exists(StatePath)) File.Delete(StatePath);
            } catch {}
        }
    }
}
