[CmdletBinding()]
param(
    [string]$OutDir,
    [switch]$DebugBuild
)

# NOTE: keep this file ASCII-only. Windows PowerShell 5.1 reads .ps1 as ANSI
# (GBK on zh-CN) unless the file has a BOM, which breaks non-ASCII content.

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'dist' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (from .NET Framework 4) not found; cannot build.' }

$srcDir = Join-Path $root 'src'
$sources = @(Get-ChildItem -Path $srcDir -Filter *.cs | Sort-Object Name | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw "No .cs files under $srcDir" }

$ico = Join-Path $root 'icon.ico'
if (-not (Test-Path $ico)) { throw "icon.ico not found: $ico (run tools/make_icon.py)" }

$out = Join-Path $OutDir 'GamepadMouse.exe'
if (Test-Path $out) { Remove-Item $out -Force }

$cscArgs = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/langversion:5'
    '/codepage:65001'
    '/r:System.Windows.Forms.dll'
    '/r:System.Drawing.dll'
    '/r:System.ServiceProcess.dll'
    '/win32icon:' + $ico
    '/resource:' + $ico + ',GamepadMouse.icon.ico'
    '/out:' + $out
)
if ($DebugBuild) { $cscArgs += '/debug+' } else { $cscArgs += '/optimize+' }
$cscArgs += $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed: csc exited with $LASTEXITCODE" }

$info = Get-Item $out
Write-Host ("Build OK -> {0} ({1:N0} bytes)" -f $info.FullName, $info.Length)
