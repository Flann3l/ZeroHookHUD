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

    [DllImport("user32.dll")]
    public static extern uint GetDpiForSystem();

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

# Exact DPI scaling factor so layout matches scaled fonts cleanly at 100%, 125%, 150%, 200%, etc.
$script:dpiScale = 1.0
try {
    $sysDpi = [SetupNative]::GetDpiForSystem()
    if ($sysDpi -ge 96 -and $sysDpi -le 288) {
        $script:dpiScale = $sysDpi / 96.0
    }
} catch {}

function S([double]$v) { return [int][math]::Round($v * $script:dpiScale) }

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
$cBg        = [System.Drawing.Color]::FromArgb(18, 21, 27)
$cCard      = [System.Drawing.Color]::FromArgb(25, 29, 38)
$cBorder    = [System.Drawing.Color]::FromArgb(44, 51, 66)
$cInputBg   = [System.Drawing.Color]::FromArgb(15, 18, 24)
$cText      = [System.Drawing.Color]::FromArgb(232, 236, 242)
$cMuted     = [System.Drawing.Color]::FromArgb(148, 160, 180)
$cAccent    = [System.Drawing.Color]::FromArgb(52, 199, 132)
$cAccentBtn = [System.Drawing.Color]::FromArgb(34, 158, 104)
$cAccentHov = [System.Drawing.Color]::FromArgb(42, 178, 118)
$cDangerBg  = [System.Drawing.Color]::FromArgb(44, 22, 26)
$cDangerHov = [System.Drawing.Color]::FromArgb(62, 28, 34)
$cDangerFg  = [System.Drawing.Color]::FromArgb(242, 112, 112)
$cBtnHov    = [System.Drawing.Color]::FromArgb(36, 42, 54)

$fTitle = New-Object System.Drawing.Font("Segoe UI Semibold", 15, [System.Drawing.FontStyle]::Regular)
$fSub   = New-Object System.Drawing.Font("Segoe UI", 9, [System.Drawing.FontStyle]::Regular)
$fSec   = New-Object System.Drawing.Font("Segoe UI Semibold", 8.5, [System.Drawing.FontStyle]::Regular)
$fBody  = New-Object System.Drawing.Font("Segoe UI", 9.5, [System.Drawing.FontStyle]::Regular)
$fBtn   = New-Object System.Drawing.Font("Segoe UI Semibold", 9.5, [System.Drawing.FontStyle]::Regular)

$winW  = S 560
$pad   = S 22
$cardW = $winW - ($pad * 2)

$form = New-Object System.Windows.Forms.Form
$form.Text = "ZeroHookHUD Setup"
$form.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::FixedDialog
$form.MaximizeBox = $false
$form.StartPosition = [System.Windows.Forms.FormStartPosition]::CenterScreen
$form.BackColor = $cBg
$form.ForeColor = $cText
$form.AutoScaleMode = [System.Windows.Forms.AutoScaleMode]::None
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

function New-CheckRow($parent, $text, $y, $checked) {
    $cb = New-Object System.Windows.Forms.CheckBox
    $cb.Text = $text
    $cb.Font = $fBody
    $cb.ForeColor = $cText
    $cb.Checked = $checked
    $cb.AutoSize = $false
    $cb.Size = New-Object System.Drawing.Size(($parent.Width - (S 32)), (S 24))
    $cb.Location = New-Object System.Drawing.Point((S 16), $y)
    $cb.Cursor = [System.Windows.Forms.Cursors]::Hand
    $parent.Controls.Add($cb)
    return $cb
}

# Header
$lblTitle = New-Object System.Windows.Forms.Label
$lblTitle.Text = "ZeroHookHUD"
$lblTitle.Font = $fTitle
$lblTitle.ForeColor = $cText
$lblTitle.AutoSize = $true
$lblTitle.Location = New-Object System.Drawing.Point($pad, (S 16))
$form.Controls.Add($lblTitle)

$lblSub = New-Object System.Windows.Forms.Label
$lblSub.Text = "Zero-injection ETW FPS counter & alert-only hardware watchdog"
$lblSub.Font = $fSub
$lblSub.ForeColor = $cMuted
$lblSub.AutoSize = $true
$lblSub.Location = New-Object System.Drawing.Point(($pad + (S 2)), (S 48))
$form.Controls.Add($lblSub)

# Card 1: Overlay & Startup Options
$cardOptsY = S 80
$cardOptsH = S 198
$cardOpts = New-Card $pad $cardOptsY $cardW $cardOptsH
$form.Controls.Add($cardOpts)

$lblOpts = New-Object System.Windows.Forms.Label
$lblOpts.Text = "OPTIONS"
$lblOpts.Font = $fSec
$lblOpts.ForeColor = $cAccent
$lblOpts.AutoSize = $true
$lblOpts.Location = New-Object System.Drawing.Point((S 16), (S 14))
$cardOpts.Controls.Add($lblOpts)

$chkShowFps     = New-CheckRow $cardOpts "Show FPS counter while a game is in focus"                    (S 40)  $true
$chkAlwaysStats = New-CheckRow $cardOpts "Always show compact VRAM / GPU / RAM stats (off = alert-only)" (S 70)  $false
$chkAutoStart   = New-CheckRow $cardOpts "Auto-start at Windows login (Task Scheduler, no UAC prompt)"   (S 100) $true
$chkShortcut    = New-CheckRow $cardOpts "Create Desktop shortcut"                                       (S 130) $false
$chkLaunch      = New-CheckRow $cardOpts "Launch ZeroHookHUD right after setup"                          (S 160) $true

# Card 2: Alert Thresholds
$cardThreshY = $cardOptsY + $cardOptsH + (S 14)
$cardThreshH = S 102
$cardThresh = New-Card $pad $cardThreshY $cardW $cardThreshH
$form.Controls.Add($cardThresh)

$lblThresh = New-Object System.Windows.Forms.Label
$lblThresh.Text = "ALERT THRESHOLDS"
$lblThresh.Font = $fSec
$lblThresh.ForeColor = $cAccent
$lblThresh.AutoSize = $true
$lblThresh.Location = New-Object System.Drawing.Point((S 16), (S 14))
$cardThresh.Controls.Add($lblThresh)

function New-NumField($parent, $label, $x, $min, $max, $val) {
    $l = New-Object System.Windows.Forms.Label
    $l.Text = $label
    $l.Font = $fSub
    $l.ForeColor = $cMuted
    $l.AutoSize = $true
    $l.Location = New-Object System.Drawing.Point($x, (S 38))
    $parent.Controls.Add($l)

    $n = New-Object System.Windows.Forms.NumericUpDown
    $n.Minimum = $min; $n.Maximum = $max; $n.Value = $val
    $n.Font = $fBody
    $n.BackColor = $cInputBg
    $n.ForeColor = $cText
    $n.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
    $n.Size = New-Object System.Drawing.Size((S 100), (S 26))
    $n.Location = New-Object System.Drawing.Point($x, (S 60))
    $parent.Controls.Add($n)
    return $n
}

$colStep = [int][math]::Floor(($cardW - (S 32)) / 3)
$numVramWarn = New-NumField $cardThresh "VRAM Warn (%)"     (S 16)                    50  98 90
$numVramCrit = New-NumField $cardThresh "VRAM Critical (%)" ((S 16) + $colStep)       55  99 95
$numGpuTemp  = New-NumField $cardThresh "GPU Temp (°C)"     ((S 16) + ($colStep * 2)) 60 100 83

# Card 3: Install Location
$cardPathY = $cardThreshY + $cardThreshH + (S 14)
$cardPathH = S 86
$cardPath = New-Card $pad $cardPathY $cardW $cardPathH
$form.Controls.Add($cardPath)

$lblPath = New-Object System.Windows.Forms.Label
$lblPath.Text = "INSTALL LOCATION"
$lblPath.Font = $fSec
$lblPath.ForeColor = $cAccent
$lblPath.AutoSize = $true
$lblPath.Location = New-Object System.Drawing.Point((S 16), (S 14))
$cardPath.Controls.Add($lblPath)

$browseW = S 88
$gapX    = S 10
$txtW    = $cardW - (S 32) - $browseW - $gapX

$txtPath = New-Object System.Windows.Forms.TextBox
$txtPath.Text = Join-Path $env:LOCALAPPDATA 'ZeroHookHUD'
$txtPath.Font = $fBody
$txtPath.BackColor = $cInputBg
$txtPath.ForeColor = $cText
$txtPath.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
$txtPath.Size = New-Object System.Drawing.Size($txtW, (S 26))
$txtPath.Location = New-Object System.Drawing.Point((S 16), (S 42))
$cardPath.Controls.Add($txtPath)

$btnBrowse = New-Object System.Windows.Forms.Button
$btnBrowse.Text = "Browse..."
$btnBrowse.Font = $fSub
$btnBrowse.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
$btnBrowse.BackColor = $cBg
$btnBrowse.ForeColor = $cText
$btnBrowse.FlatAppearance.BorderColor = $cBorder
$btnBrowse.FlatAppearance.MouseOverBackColor = $cBtnHov
$btnBrowse.Cursor = [System.Windows.Forms.Cursors]::Hand
$btnBrowse.Size = New-Object System.Drawing.Size($browseW, (S 26))
$btnBrowse.Location = New-Object System.Drawing.Point(((S 16) + $txtW + $gapX), (S 42))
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
$statusY = $cardPathY + $cardPathH + (S 12)
$lblStatus = New-Object System.Windows.Forms.Label
$lblStatus.Text = "Ready to install."
$lblStatus.Font = $fSub
$lblStatus.ForeColor = $cMuted
$lblStatus.Size = New-Object System.Drawing.Size($cardW, (S 20))
$lblStatus.Location = New-Object System.Drawing.Point($pad, $statusY)
$form.Controls.Add($lblStatus)

# Action Buttons
$btnY = $statusY + (S 28)
$btnH = S 36

$btnUninstall = New-Object System.Windows.Forms.Button
$btnUninstall.Text = "Uninstall"
$btnUninstall.Font = $fBtn
$btnUninstall.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
$btnUninstall.BackColor = $cDangerBg
$btnUninstall.ForeColor = $cDangerFg
$btnUninstall.FlatAppearance.BorderColor = $cDangerFg
$btnUninstall.FlatAppearance.MouseOverBackColor = $cDangerHov
$btnUninstall.Cursor = [System.Windows.Forms.Cursors]::Hand
$btnUninstall.Size = New-Object System.Drawing.Size((S 116), $btnH)
$btnUninstall.Location = New-Object System.Drawing.Point($pad, $btnY)
$form.Controls.Add($btnUninstall)

$btnInstallW = S 164
$btnInstall = New-Object System.Windows.Forms.Button
$btnInstall.Text = "Install / Apply"
$btnInstall.Font = $fBtn
$btnInstall.FlatStyle = [System.Windows.Forms.FlatStyle]::Flat
$btnInstall.BackColor = $cAccentBtn
$btnInstall.ForeColor = [System.Drawing.Color]::White
$btnInstall.FlatAppearance.BorderSize = 0
$btnInstall.FlatAppearance.MouseOverBackColor = $cAccentHov
$btnInstall.Cursor = [System.Windows.Forms.Cursors]::Hand
$btnInstall.Size = New-Object System.Drawing.Size($btnInstallW, $btnH)
$btnInstall.Location = New-Object System.Drawing.Point(($winW - $pad - $btnInstallW), $btnY)
$form.Controls.Add($btnInstall)

$form.ClientSize = New-Object System.Drawing.Size($winW, ($btnY + $btnH + (S 20)))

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
