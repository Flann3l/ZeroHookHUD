<#
.SYNOPSIS
    Graphical Setup & Uninstaller for ZeroHookHUD.
.DESCRIPTION
    Lets users configure overlay options, alert thresholds, install directory,
    Desktop shortcut, and Windows Task Scheduler auto-start with zero UAC prompts.
#>

$ErrorActionPreference = 'Stop'

# Self-elevate as Administrator (needed for Scheduled Task registration & ETW)
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator
)
if (-not $isAdmin) {
    Start-Process -FilePath "powershell.exe" -ArgumentList "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$PSCommandPath`"" -Verb RunAs
    exit 0
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class SetupNative {
    [DllImport("user32.dll")]
    public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void EnableDarkTitleBar(IntPtr hwnd) {
        try {
            int dark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, 4); // Windows 10 2004+ / Windows 11
            DwmSetWindowAttribute(hwnd, 19, ref dark, 4); // Older Windows 10 fallback
        } catch {}
    }
}
'@

try { [SetupNative]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null } catch {}

$sourceScript = Join-Path $PSScriptRoot 'ZeroHookHUD.ps1'
if (-not (Test-Path $sourceScript)) {
    [System.Windows.Forms.MessageBox]::Show(
        "Could not find ZeroHookHUD.ps1 next to Setup-ZeroHookHUD.ps1.`n`nMake sure both files are in the same folder.",
        "ZeroHookHUD Setup",
        [System.Windows.Forms.MessageBoxButtons]::OK,
        [System.Windows.Forms.MessageBoxIcon]::Error
    ) | Out-Null
    exit 1
}

# Colors (matches ZeroHookHUD's dark slate + emerald palette)
$cBg       = [System.Drawing.Color]::FromArgb(18, 21, 27)
$cCard     = [System.Drawing.Color]::FromArgb(25, 29, 38)
$cBorder   = [System.Drawing.Color]::FromArgb(44, 51, 66)
$cInputBg  = [System.Drawing.Color]::FromArgb(15, 18, 24)
$cText     = [System.Drawing.Color]::FromArgb(232, 236, 242)
$cMuted    = [System.Drawing.Color]::FromArgb(148, 160, 180)
$cAccent   = [System.Drawing.Color]::FromArgb(52, 199, 132)
$cAccentDk = [System.Drawing.Color]::FromArgb(36, 165, 108)
$cDangerBg = [System.Drawing.Color]::FromArgb(46, 24, 28)
$cDangerFg = [System.Drawing.Color]::FromArgb(242, 112, 112)

$fTitle  = New-Object System.Drawing.Font("Segoe UI Semibold", 15, [System.Drawing.FontStyle]::Regular)
$fSub    = New-Object System.Drawing.Font("Segoe UI", 9, [System.Drawing.FontStyle]::Regular)
$fSec    = New-Object System.Drawing.Font("Segoe UI Semibold", 9.5, [System.Drawing.FontStyle]::Regular)
$fBody   = New-Object System.Drawing.Font("Segoe UI", 9.5, [System.Drawing.FontStyle]::Regular)
$fBtn    = New-Object System.Drawing.Font("Segoe UI Semibold", 9.5, [System.Drawing.FontStyle]::Regular)

$form = New-Object System.Windows.Forms.Form
$form.Text = "ZeroHookHUD Setup"
$form.ClientSize = New-Object System.Drawing.Size(480, 520)
$form.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::FixedDialog
$form.MaximizeBox = $false
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::CenterScreen
$form.BackColor = $cBg
$form.ForeColor = $cText
$form.AutoScaleMode = [System.Windows.Forms.AutoScaleMode]::Dpi
$form.Add_HandleCreated({ [SetupNative]::EnableDarkTitleBar($form.Handle) })

function New-Card($x, $y, $w, $h) {
    $p = New-Object System.Windows.Forms.Panel
    $p.Location = New-Object System.Drawing.Point($x, $y)
    $p.Size = New-Object System.Drawing.Size($w, $h)
    $p.BackColor = $cCard
    $p.Add_Paint({
        param($s, $e)
        $pen = New-Object System.Drawing.Pen($cBorder, 1)
        $e.Graphics.DrawRectangle($pen, 0, 0, $s.Width - 1, $s.Height - 1)
        $pen.Dispose()
    })
    return $p
}

# Header
$lblTitle = New-Object System.Windows.Forms.Label
$lblTitle.Text = "ZeroHookHUD"
$lblTitle.Font = $fTitle
$lblTitle.ForeColor = $cText
$lblTitle.AutoSize = $true
$lblTitle.Location = New-Object System.Drawing.Point(20, 16)
$form.Controls.Add($lblTitle)

$lblSub = New-Object System.Windows.Forms.Label
$lblSub.Text = "Zero-injection ETW FPS counter & alert-only hardware watchdog"
$lblSub.Font = $fSub
$lblSub.ForeColor = $cMuted
$lblSub.AutoSize = $true
$lblSub.Location = New-Object System.Drawing.Point(22, 46)
$form.Controls.Add($lblSub)

# Card 1: Overlay & Startup Options
$cardOpts = New-Card 20 76 440 182
$form.Controls.Add($cardOpts)

$lblOpts = New-Object System.Windows.Forms.Label
$lblOpts.Text = "OPTIONS"
$lblOpts.Font = $fSec
$lblOpts.ForeColor = $cAccent
$lblOpts.AutoSize = $true
$lblOpts.Location = New-Object System.Drawing.Point(14, 12)
$cardOpts.Controls.Add($lblOpts)

$chkShowFps = New-Object System.Windows.Forms.CheckBox
$chkShowFps.Text = "Show FPS counter while a game is in focus"
$chkShowFps.Font = $fBody; $chkShowFps.ForeColor = $cText; $chkShowFps.Checked = $true
$chkShowFps.AutoSize = $true; $chkShowFps.Location = New-Object System.Drawing.Point(16, 38)
$cardOpts.Controls.Add($chkShowFps)

$chkAlwaysStats = New-Object System.Windows.Forms.CheckBox
$chkAlwaysStats.Text = "Always show compact VRAM / GPU / RAM stats (off = alert-only)"
$chkAlwaysStats.Font = $fBody; $chkAlwaysStats.ForeColor = $cText; $chkAlwaysStats.Checked = $false
$chkAlwaysStats.AutoSize = $true; $chkAlwaysStats.Location = New-Object System.Drawing.Point(16, 66)
$cardOpts.Controls.Add($chkAlwaysStats)

$chkAutoStart = New-Object System.Windows.Forms.CheckBox
$chkAutoStart.Text = "Auto-start at Windows login (Task Scheduler, no UAC prompt)"
$chkAutoStart.Font = $fBody; $chkAutoStart.ForeColor = $cText; $chkAutoStart.Checked = $true
$chkAutoStart.AutoSize = $true; $chkAutoStart.Location = New-Object System.Drawing.Point(16, 94)
$cardOpts.Controls.Add($chkAutoStart)

$chkShortcut = New-Object System.Windows.Forms.CheckBox
$chkShortcut.Text = "Create Desktop shortcut"
$chkShortcut.Font = $fBody; $chkShortcut.ForeColor = $cText; $chkShortcut.Checked = $false
$chkShortcut.AutoSize = $true; $chkShortcut.Location = New-Object System.Drawing.Point(16, 122)
$cardOpts.Controls.Add($chkShortcut)

$chkLaunch = New-Object System.Windows.Forms.CheckBox
$chkLaunch.Text = "Launch ZeroHookHUD right after setup"
$chkLaunch.Font = $fBody; $chkLaunch.ForeColor = $cText; $chkLaunch.Checked = $true
$chkLaunch.AutoSize = $true; $chkLaunch.Location = New-Object System.Drawing.Point(16, 150)
$cardOpts.Controls.Add($chkLaunch)

# Card 2: Alert Thresholds
$cardThresh = New-Card 20 270 440 84
$form.Controls.Add($cardThresh)

$lblThresh = New-Object System.Windows.Forms.Label
$lblThresh.Text = "ALERT THRESHOLDS"
$lblThresh.Font = $fSec
$lblThresh.ForeColor = $cAccent
$lblThresh.AutoSize = $true
$lblThresh.Location = New-Object System.Drawing.Point(14, 12)
$cardThresh.Controls.Add($lblThresh)

function New-NumField($parent, $label, $x, $min, $max, $val) {
    $l = New-Object System.Windows.Forms.Label
    $l.Text = $label; $l.Font = $fSub; $l.ForeColor = $cMuted; $l.AutoSize = $true
    $l.Location = New-Object System.Drawing.Point($x, 38)
    $parent.Controls.Add($l)

    $n = New-Object System.Windows.Forms.NumericUpDown
    $n.Minimum = $min; $n.Maximum = $max; $n.Value = $val
    $n.Font = $fBody; $n.BackColor = $cInputBg; $n.ForeColor = $cText
    $n.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
    $n.Size = New-Object System.Drawing.Size(72, 24)
    $n.Location = New-Object System.Drawing.Point($x, 54)
    $parent.Controls.Add($n)
    return $n
}

$numVramWarn = New-NumField $cardThresh "VRAM Warn (%)"     16  50  98 90
$numVramCrit = New-NumField $cardThresh "VRAM Critical (%)" 160 55  99 95
$numGpuTemp  = New-NumField $cardThresh "GPU Temp (°C)"     312 60 100 83

# Card 3: Install Location
$cardPath = New-Card 20 366 440 76
$form.Controls.Add($cardPath)

$lblPath = New-Object System.Windows.Forms.Label
$lblPath.Text = "INSTALL LOCATION"
$lblPath.Font = $fSec
$lblPath.ForeColor = $cAccent
$lblPath.AutoSize = $true
$lblPath.Location = New-Object System.Drawing.Point(14, 12)
$cardPath.Controls.Add($lblPath)

$txtPath = New-Object System.Windows.Forms.TextBox
$txtPath.Text = Join-Path $env:LOCALAPPDATA 'ZeroHookHUD'
$txtPath.Font = $fBody
$txtPath.BackColor = $cInputBg
$txtPath.ForeColor = $cText
$txtPath.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
$txtPath.Size = New-Object System.Drawing.Size(330, 24)
$txtPath.Location = New-Object System.Drawing.Point(16, 38)
$cardPath.Controls.Add($txtPath)

$btnBrowse = New-Object System.Windows.Forms.Button
$btnBrowse.Text = "Browse..."
$btnBrowse.Font = $fSub
$btnBrowse.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
$btnBrowse.BackColor = $cBg
$btnBrowse.ForeColor = $cText
$btnBrowse.FlatAppearance.BorderColor = $cBorder
$btnBrowse.Size = New-Object System.Drawing.Size(72, 24)
$btnBrowse.Location = New-Object System.Drawing.Point(354, 38)
$btnBrowse.Add_Click({
    $fbd = New-Object System.Windows.Forms.FolderBrowserDialog
    $fbd.SelectedPath = $txtPath.Text
    if ($fbd.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
        $txtPath.Text = $fbd.SelectedPath
    }
    $fbd.Dispose()
})
$cardPath.Controls.Add($btnBrowse)

# Status line
$lblStatus = New-Object System.Windows.Forms.Label
$lblStatus.Text = "Ready to install."
$lblStatus.Font = $fSub
$lblStatus.ForeColor = $cMuted
$lblStatus.Size = New-Object System.Drawing.Size(440, 20)
$lblStatus.Location = New-Object System.Drawing.Point(20, 448)
$form.Controls.Add($lblStatus)

# Action Buttons
$btnUninstall = New-Object System.Windows.Forms.Button
$btnUninstall.Text = "Uninstall"
$btnUninstall.Font = $fBtn
$btnUninstall.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
$btnUninstall.BackColor = $cDangerBg
$btnUninstall.ForeColor = $cDangerFg
$btnUninstall.FlatAppearance.BorderColor = $cDangerFg
$btnUninstall.Size = New-Object System.Drawing.Size(110, 34)
$btnUninstall.Location = New-Object System.Drawing.Point(20, 474)
$form.Controls.Add($btnUninstall)

$btnInstall = New-Object System.Windows.Forms.Button
$btnInstall.Text = "Install / Apply"
$btnInstall.Font = $fBtn
$btnInstall.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
$btnInstall.BackColor = $cAccentDk
$btnInstall.ForeColor = [System.Drawing.Color]::White
$btnInstall.FlatAppearance.BorderSize = 0
$btnInstall.Size = New-Object System.Drawing.Size(150, 34)
$btnInstall.Location = New-Object System.Drawing.Point(310, 474)
$form.Controls.Add($btnInstall)

function Stop-RunningHud {
    Get-CimInstance Win32_Process -ErrorAction SilentlyContinue |
        Where-Object { $_.ProcessId -ne $PID -and $_.Name -eq 'powershell.exe' -and $_.CommandLine -match 'ZeroHookHUD\.ps1' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
}

$taskName = "ZeroHookHUD"
$desktopShortcut = Join-Path ([Environment]::GetFolderPath('Desktop')) 'ZeroHookHUD.lnk'

$btnInstall.Add_Click({
    try {
        $installDir = $txtPath.Text.Trim()
        if ([string]::IsNullOrWhiteSpace($installDir)) {
            throw "Please choose a valid install folder."
        }
        $vWarn = [int]$numVramWarn.Value
        $vCrit = [int]$numVramCrit.Value
        if ($vCrit -le $vWarn) {
            $vCrit = [math]::Min(99, $vWarn + 2)
            $numVramCrit.Value = $vCrit
        }
        $gTemp = [int]$numGpuTemp.Value

        $lblStatus.ForeColor = $cMuted
        $lblStatus.Text = "Installing ZeroHookHUD..."
        $form.Refresh()

        Stop-RunningHud

        if (-not (Test-Path $installDir)) {
            New-Item -ItemType Directory -Path $installDir -Force | Out-Null
        }

        $destScript = Join-Path $installDir 'ZeroHookHUD.ps1'
        if ((Resolve-Path $sourceScript).Path -ne $destScript) {
            Copy-Item -Path $sourceScript -Destination $destScript -Force
        }

        # Build runtime arguments from selected options
        $argList = @(
            '-NoProfile',
            '-WindowStyle Hidden',
            '-ExecutionPolicy Bypass',
            "-File `"$destScript`"",
            "-WarnVramPct $vWarn",
            "-CritVramPct $vCrit",
            "-GpuTempWarnC $gTemp"
        )
        if (-not $chkShowFps.Checked)     { $argList += '-HideFps' }
        if ($chkAlwaysStats.Checked)      { $argList += '-ShowStatsAlways' }
        $psArgs = $argList -join ' '

        # Scheduled Task (Auto-Start)
        if ($chkAutoStart.Checked) {
            $action    = New-ScheduledTaskAction -Execute "powershell.exe" -Argument $psArgs
            $trigger   = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
            $principal = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Highest
            $settings  = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
            Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force | Out-Null
        } else {
            Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
        }

        # Desktop Shortcut
        if ($chkShortcut.Checked) {
            $ws = New-Object -ComObject WScript.Shell
            $sc = $ws.CreateShortcut($desktopShortcut)
            if ($chkAutoStart.Checked) {
                $sc.TargetPath = "schtasks.exe"
                $sc.Arguments  = "/Run /TN `"$taskName`""
            } else {
                $sc.TargetPath = "powershell.exe"
                $sc.Arguments  = $psArgs
            }
            $sc.WorkingDirectory = $installDir
            $sc.WindowStyle = 7 # Minimized
            $sc.Description = "Launch ZeroHookHUD"
            $sc.Save()
        } elseif (Test-Path $desktopShortcut) {
            Remove-Item $desktopShortcut -Force -ErrorAction SilentlyContinue
        }

        # Launch now if requested
        if ($chkLaunch.Checked) {
            if ($chkAutoStart.Checked) {
                Start-ScheduledTask -TaskName $taskName
            } else {
                Start-Process -FilePath "powershell.exe" -ArgumentList $psArgs -WindowStyle Hidden
            }
        }

        $lblStatus.ForeColor = $cAccent
        $lblStatus.Text = "Installed successfully! Look for ZeroHookHUD in your system tray."
        [System.Windows.Forms.MessageBox]::Show(
            "ZeroHookHUD has been installed to:`n$installDir`n`nRight-click the system tray icon -> 'Preview Alerts (5s)' to test it.",
            "ZeroHookHUD Setup Complete",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Information
        ) | Out-Null
    } catch {
        $lblStatus.ForeColor = $cDangerFg
        $lblStatus.Text = "Error: $($_.Exception.Message)"
        [System.Windows.Forms.MessageBox]::Show(
            "Installation failed:`n$($_.Exception.Message)",
            "ZeroHookHUD Setup Error",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Error
        ) | Out-Null
    }
})

$btnUninstall.Add_Click({
    $confirm = [System.Windows.Forms.MessageBox]::Show(
        "Stop ZeroHookHUD, remove auto-start, shortcut, and installed files?",
        "Uninstall ZeroHookHUD",
        [System.Windows.Forms.MessageBoxButtons]::YesNo,
        [System.Windows.Forms.MessageBoxIcon]::Question
    )
    if ($confirm -ne [System.Windows.Forms.DialogResult]::Yes) { return }

    try {
        Stop-RunningHud
        Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
        if (Test-Path $desktopShortcut) { Remove-Item $desktopShortcut -Force -ErrorAction SilentlyContinue }

        $installDir = $txtPath.Text.Trim()
        if ($installDir -and (Test-Path $installDir)) {
            $normInstall = (Resolve-Path $installDir).Path.TrimEnd('\')
            $normSource  = (Resolve-Path $PSScriptRoot).Path.TrimEnd('\')
            if ($normInstall -ne $normSource) {
                Remove-Item -Path $installDir -Recurse -Force -ErrorAction SilentlyContinue
            }
        }

        $lblStatus.ForeColor = $cAccent
        $lblStatus.Text = "ZeroHookHUD uninstalled."
        [System.Windows.Forms.MessageBox]::Show(
            "ZeroHookHUD has been uninstalled.",
            "ZeroHookHUD Uninstalled",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Information
        ) | Out-Null
    } catch {
        $lblStatus.ForeColor = $cDangerFg
        $lblStatus.Text = "Uninstall error: $($_.Exception.Message)"
    }
})

[void]$form.ShowDialog()
$form.Dispose()
