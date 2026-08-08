$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$capsule = Get-Content -Raw (Join-Path $root "src\VoiceInput.App\Services\LayeredCapsuleWindow.cs")
$settingsCode = Get-Content -Raw (Join-Path $root "src\VoiceInput.App\SettingsWindow.xaml.cs")
$settingsXaml = Get-Content -Raw (Join-Path $root "src\VoiceInput.App\SettingsWindow.xaml")
$config = Get-Content -Raw (Join-Path $root "src\VoiceInput.App\Services\AppConfig.cs")
$window = Get-Content -Raw (Join-Path $root "src\VoiceInput.App\MainWindow.xaml.cs")
$failures = [System.Collections.Generic.List[string]]::new()

# GDI+ stamps new bitmaps with the desktop resolution, so point-sized fonts would be
# converted at the monitor DPI and then magnified again by the ScaleTransform. Without
# the explicit 96 DPI pin every capsule label renders oversized and clips.
if ($capsule -notmatch "SetResolution\(96f,\s*96f\)") {
    $failures.Add("capsule bitmap must be pinned to 96 DPI so point-sized fonts are not scaled twice")
}
if ($capsule -notmatch "GetDpiForWindow") {
    $failures.Add("capsule must read its own monitor DPI instead of only the primary display")
}
if ($capsule -notmatch "monitorScale \* userScale") {
    $failures.Add("capsule render scale must combine the monitor DPI with the user size multiplier")
}
if ($capsule -notmatch "SetUiScale") {
    $failures.Add("capsule must expose a runtime size multiplier")
}
if ($capsule -notmatch "StringTrimming\.None") {
    $failures.Add("recording elapsed time must render without trimming so the seconds survive")
}

if ($config -notmatch "CapsuleScale" -or $config -notmatch "MinCapsuleScale" -or $config -notmatch "MaxCapsuleScale") {
    $failures.Add("configuration must persist a bounded capsule size multiplier")
}
if ($config -notmatch "SettingsWindowWidth" -or $config -notmatch "SettingsWindowHeight") {
    $failures.Add("configuration must persist the settings window size")
}

if ($window -notmatch "capsuleWindow\.SetUiScale") {
    $failures.Add("capsule size must follow the configured multiplier at startup and when settings change")
}

# AppWindow.Resize takes physical pixels, so the requested device-independent size has to
# be multiplied by the window DPI or the window shrinks on a scaled display.
if ($settingsCode -notmatch "GetDpiForWindow") {
    $failures.Add("settings window must size itself against its own monitor DPI")
}
if ($settingsCode -notmatch "SettingsWindowWidth \* scale") {
    $failures.Add("settings window must convert its device-independent size into physical pixels")
}
if ($settingsCode -notmatch "IsResizable = true") {
    $failures.Add("settings window must be resizable")
}
if ($settingsCode -notmatch "PersistWindowSize") {
    $failures.Add("settings window must remember the size the user dragged it to")
}
if ($settingsXaml -notmatch "CapsuleScaleSlider") {
    $failures.Add("settings UI must expose the capsule size control")
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Output "FAIL: $_" }
    exit 1
}

Write-Output "dpi-scaling-contract=pass"
