param(
  [ValidateSet("Debug", "Release")]
  [string] $Configuration = "Debug",
  [switch] $NoBuild
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$outputRoot = Join-Path $root "src\VoiceInput.App\bin\x64\$Configuration\net8.0-windows10.0.19041.0"

# The project sets a RuntimeIdentifier, so MSBuild nests the binaries in a win-x64
# folder. The un-nested path is kept as a fallback for RID-less builds.
$candidates = @(
  (Join-Path $outputRoot "win-x64\CodexVoiceInput.exe"),
  (Join-Path $outputRoot "CodexVoiceInput.exe")
)

if (-not $NoBuild) {
  & (Join-Path $root "build.ps1") -Configuration $Configuration
}

$exe = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $exe) {
  throw "CodexVoiceInput.exe was not found. Looked in:`n  $($candidates -join "`n  ")"
}

# A second instance fights the first one for the global hotkey and the tray icon, so the
# previous build is retired before the new one starts.
Get-Process -Name CodexVoiceInput -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Process -FilePath $exe
Write-Host "Started $exe"
