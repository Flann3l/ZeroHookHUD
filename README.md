# ZeroHookHUD

Anti-cheat-safe, zero-injection Windows FPS counter & alert-only hardware watchdog. Stays minimal until VRAM spill, GPU/CPU throttling, or RAM paging actually happens.

---

## Overview

Most gaming overlays clutter your screen with a constant wall of stats—or inject DLLs into games that can clash with strict anti-cheats. **ZeroHookHUD** is a lightweight, single-file PowerShell + C# HUD that:

- Runs as a sleek, translucent **FPS pill** in the top-right corner (auto-hides on the desktop; only appears when a game is in focus).
- Expands **horizontally on the same bar** only when a real performance bottleneck occurs.
- Uses **zero DLL injection** and ~0 MB VRAM.

## Key Features

- **Zero DLL Injection (Anti-Cheat Safe):** Measures FPS using real-time Windows kernel ETW (`DxgKrnl::Present`), working across DX9, DX10, DX11, DX12, Vulkan, and OpenGL.
- **Alert-Only Hardware Watchdog:** Normal 100% GPU or high CPU load never triggers alerts. Compact inline pills appear next to FPS only when degradation is detected:
  - **VRAM Saturation & Spill:** Polls NVIDIA NVML + Windows GPU Process Memory to catch high VRAM usage and dedicated memory eviction to system RAM.
  - **GPU Thermal & Power-Brake Throttling:** Reads NVML thermal (`SW`/`HW`) and hardware power-brake throttle flags directly.
  - **CPU Throttling & Contention:** Flags sustained clock drops below base frequency under load and severe thread queue starvation.
  - **RAM Pressure / Paging:** Alerts when system memory is nearly exhausted or paging.
- **Translucent Glass HUD:** Per-pixel alpha-blended (`UpdateLayeredWindow`), click-through, DPI-aware, and non-activating.
- **Customizable Global Hotkeys (Zero-Hook `RegisterHotKey`):** Click-to-rebind in Settings (Esc to clear):
  - **Toggle Overlay** (default `Ctrl + Alt + F10`) — Temporarily hide/show the overlay
  - **Switch Mode** (default `Ctrl + Alt + F11`) — Toggle between **Alert-Only** and **Full Stats** mode
  - **Toggle VRAM Boost** (default `Ctrl + Alt + F12`) — One-press toggle into and out of VRAM Boost / Gaming Mode
- **One-Click VRAM Boost / Gaming Mode:** Reclaim significant GPU VRAM & system RAM before gaming and restore everything in one click. Open **Boost Settings** to customize which features to disable, with **real-time per-feature VRAM & RAM readouts** measured live from Windows:
  - **Turn off secondary monitors** (saves exact multi-monitor layout & pauses AIDA64 SensorPanel if active; restores on exit)
  - **Turn off NVIDIA Overlay** (disables ShadowPlay & stops NVIDIA Container; re-enables on exit)
  - **Refresh Windows Desktop Manager** (immediately reclaims stale compositor GPU memory)
  - **Close Chromium-based browsers** (gracefully closes Chrome, Edge, Brave, Opera, Vivaldi & Arc so tabs restore)
  - **Pause Wallpaper Engine** (stops animated wallpapers; relaunches on exit)
  - **Close Discord & Spotify** (closes GPU-accelerated Electron apps; relaunches on exit)
- **System Tray & Live Settings GUI:** Double-click the tray icon anytime to tune position, offsets, opacity, scale, thresholds, hotkeys, VRAM Boost settings, Session Alert Log, Alert Guide, or auto-start with a live rotating **Test HUD** preview.

## Alert Reference

| Badge | Color | Meaning |
| :--- | :--- | :--- |
| `VRM 91%` | Amber | VRAM usage ≥ 90% |
| `VRM 96%` | Red | VRAM usage ≥ 95% or < 700 MB free |
| `VRM 98% SPILL` | Red | Dedicated VRAM actively evicting to system RAM (≥ 100 MB) |
| `GPU 84°C` | Amber | GPU temperature ≥ 83 °C |
| `GPU 87°C THROT` | Red | NVML SW/HW thermal throttling active |
| `GPU PWR BRAKE` | Red | NVML hardware power-brake throttling active |
| `CPU THROT 82%` | Red | CPU frequency < 88% of base while load ≥ 60% for ≥ 4s |
| `CPU QUEUE 28` | Amber | Processor queue length ≥ 1.5× logical cores for ≥ 6s |
| `RAM 91%` | Amber | System RAM ≥ 90% or < 3 GB free |
| `RAM 96% PAGE` | Red | System RAM ≥ 94% or < 2 GB free |

## Requirements

- **OS:** Windows 10 / 11 (64-bit)
- **GPU:**
  - **NVIDIA:** Full telemetry via standard drivers (`nvml.dll`) — VRAM, spill, GPU temp, thermal & power-brake throttling.
  - **AMD Radeon:** Full telemetry via standard Adrenalin drivers (`atiadlxx.dll` + DXGI/WDDM) — VRAM, spill, GPU edge/hotspot temp & thermal throttling.
  - **Intel Arc / iGPU (Universal Fallback):** DXGI/WDDM VRAM + spill, ETW FPS, CPU throttling/contention, and RAM pressure.
- **Privileges:** Administrator rights (required by Windows to subscribe to real-time kernel ETW `DxgKrnl` Present events)

## Quick Start

### Option 1: Download Single Executable (Recommended)
1. Download **`ZeroHookHUD.exe`** (or `ZeroHookHUD-v1.1.1-win64.zip`) from the **[Releases](https://github.com/Flann3l/ZeroHookHUD/releases)** page.
2. *(Optional)* Verify the download integrity against `SHA256SUMS.txt`:
   ```powershell
   Get-FileHash .\ZeroHookHUD.exe -Algorithm SHA256
   ```
3. Run **`ZeroHookHUD.exe`**:
   - Opens the dark-mode **Settings** window where you can configure FPS visibility, alert-only vs. always-on stats, **HUD corner position, pixel offsets, opacity, and UI scale**, VRAM/GPU thresholds, **Auto-start at Windows login**, Desktop shortcut, and click **Preview (5s)** live.
   - Closing the window minimizes it quietly to your system tray.
   - Double-click the tray icon (or right-click -> **Settings...**, or launch `ZeroHookHUD.exe` again) anytime to reopen the GUI.

### Option 2: Build From Source (Zero SDKs Needed)
Uses Windows 10/11's built-in 64-bit C# compiler (`csc.exe`)—no Visual Studio or .NET SDK download required:
```powershell
git clone https://github.com/Flann3l/ZeroHookHUD.git
cd ZeroHookHUD
.\build.ps1
```
`ZeroHookHUD.exe`, the release ZIP, and `SHA256SUMS.txt` are output to `dist\`.

### Option 3: Run Standalone PowerShell Script (No Compile)
Run `ZeroHookHUD.ps1` directly in an Administrator PowerShell:
```powershell
powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File .\ZeroHookHUD.ps1
```

### Optional Parameters

```powershell
# Always show compact VRAM/GPU/RAM stats alongside FPS
.\ZeroHookHUD.ps1 -ShowStatsAlways

# Hide FPS counter (show hardware degradation alerts only)
.\ZeroHookHUD.ps1 -HideFps

# Customize thresholds
.\ZeroHookHUD.ps1 -WarnVramPct 88 -CritVramPct 95 -GpuTempWarnC 80
```

### Auto-Start on Login (Optional)

Run this once in an **Administrator PowerShell** (adjust the script path if needed):

```powershell
$action   = New-ScheduledTaskAction -Execute "powershell.exe" -Argument "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$PWD\ZeroHookHUD.ps1`""
$trigger  = New-ScheduledTaskTrigger -AtLogOn
$principal = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Highest
Register-ScheduledTask -TaskName "ZeroHookHUD" -Action $action -Trigger $trigger -Principal $principal -Force
```

## Anti-Cheat Compatibility

ZeroHookHUD is designed from the ground up to be **anti-cheat friendly**:
- **Zero DLL injection** and **zero graphics API hooks** (no DX/Vulkan/OpenGL Present hooks).
- **Zero game process handles** (`CreateToolhelp32Snapshot` is used instead of `OpenProcess`, and no memory is ever read or written).
- **No kernel drivers** — uses only standard Windows ETW (`DxgKrnl::Present`, identical to Intel PresentMon), PerfMon, and NVIDIA's signed `nvml.dll`.
- **No anti-capture tricks** — renders as a tiny corner pill without `WDA_EXCLUDEFROMCAPTURE` or tight `SetWindowPos` loops.

> **Note:** As with any third-party external overlay (including RTSS, PresentMon, or HWiNFO overlays), strict kernel-level anti-cheats such as Riot Vanguard or FACEIT Anti-Cheat may still inspect topmost layered windows from unsigned processes. Use at your own discretion in competitive titles with strict kernel anti-cheats.

## License

[MIT](LICENSE)
