<#
.SYNOPSIS
    Builds ZeroHookHUD.exe, ZeroHookHUD-Setup.exe, a release ZIP, and SHA256SUMS.txt.
.DESCRIPTION
    Uses the built-in 64-bit .NET Framework C# compiler (csc.exe) included on Windows 10/11,
    so zero extra SDKs are required to build from source.
#>
param(
    [string]$Version = "1.0.0"
)

$ErrorActionPreference = 'Stop'

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    throw "Could not find 64-bit csc.exe at $csc"
}

$root     = $PSScriptRoot
$srcDir   = Join-Path $root 'src'
$distDir  = Join-Path $root 'dist'
$manifest = Join-Path $srcDir 'app.manifest'

if (Test-Path $distDir) { Remove-Item $distDir -Recurse -Force }
New-Item -ItemType Directory -Path $distDir -Force | Out-Null

$hudExe   = Join-Path $distDir 'ZeroHookHUD.exe'
$setupExe = Join-Path $distDir 'ZeroHookHUD-Setup.exe'

Write-Host "Building ZeroHookHUD.exe..." -ForegroundColor Cyan
& $csc /nologo /target:winexe /platform:x64 /optimize+ /warn:4 `
    /win32manifest:"$manifest" `
    /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll `
    /out:"$hudExe" `
    (Join-Path $srcDir 'ZeroHookHUD.cs')
if ($LASTEXITCODE -ne 0) { throw "Failed to compile ZeroHookHUD.exe" }

Write-Host "Building ZeroHookHUD-Setup.exe..." -ForegroundColor Cyan
& $csc /nologo /target:winexe /platform:x64 /optimize+ /warn:4 `
    /win32manifest:"$manifest" `
    /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll `
    /reference:Microsoft.CSharp.dll `
    /out:"$setupExe" `
    (Join-Path $srcDir 'ZeroHookHUD.Setup.cs')
if ($LASTEXITCODE -ne 0) { throw "Failed to compile ZeroHookHUD-Setup.exe" }

# Create release ZIP containing both EXEs + README + LICENSE
$zipName = "ZeroHookHUD-v$Version-win64.zip"
$zipPath = Join-Path $distDir $zipName
Compress-Archive -Path @(
    $hudExe,
    $setupExe,
    (Join-Path $root 'README.md'),
    (Join-Path $root 'LICENSE')
) -DestinationPath $zipPath -Force

# Generate SHA256SUMS.txt (standard format: "<hash>  <filename>")
$artifacts = @($hudExe, $setupExe, $zipPath)
$sumLines = foreach ($file in $artifacts) {
    $hash = (Get-FileHash -Path $file -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path $file -Leaf)"
}
$sumPath = Join-Path $distDir 'SHA256SUMS.txt'
Set-Content -Path $sumPath -Value $sumLines -Encoding Ascii

Write-Host "`nBuild succeeded! Artifacts in $distDir :" -ForegroundColor Green
Get-ChildItem $distDir | Select-Object Name, @{N='SizeKB';E={[math]::Round($_.Length/1KB,1)}} | Format-Table -AutoSize
Write-Host "SHA256SUMS.txt:" -ForegroundColor Cyan
Get-Content $sumPath
