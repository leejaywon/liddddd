# Publishes the app and builds artifacts/Liddddd-Setup.exe.
#   powershell -ExecutionPolicy Bypass -File scripts/build-installer.ps1 [-X64Only]
# -X64Only leaves out the ARM64 program, which needs Visual Studio's C++ ARM64 build tools.
param([switch]$X64Only)

$ErrorActionPreference = 'Stop'
$windows = Split-Path $PSScriptRoot

function Find-Program([string]$name, [string[]]$candidates) {
    $command = Get-Command $name -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $found = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $found) { throw "$name was not found." }
    return $found
}

$dotnet = Find-Program 'dotnet.exe' @("$env:ProgramFiles\dotnet\dotnet.exe")
$iscc = Find-Program 'ISCC.exe' @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe")

# The .NET SDK looks for the native linker with vswhere, but only on PATH.
if (-not (Get-Command 'vswhere.exe' -ErrorAction SilentlyContinue)) {
    $env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
}

$version = ([xml](Get-Content "$windows\Directory.Build.props" -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Unexpected version '$version' in Directory.Build.props." }

$runtimes = if ($X64Only) { @('win-x64') } else { @('win-x64', 'win-arm64') }
foreach ($runtime in $runtimes) {
    & $dotnet publish "$windows\src\Liddddd" -c Release -r $runtime
    if ($LASTEXITCODE -ne 0) { throw "Publishing for $runtime failed." }
}

$defines = @("/DAppVersion=$version")
if ($X64Only) { $defines += '/DX64Only' }
& $iscc /Q @defines "$windows\installer\Liddddd.iss"
if ($LASTEXITCODE -ne 0) { throw 'Building the installer failed.' }
Write-Output "Built $windows\artifacts\Liddddd-Setup.exe ($version)"
