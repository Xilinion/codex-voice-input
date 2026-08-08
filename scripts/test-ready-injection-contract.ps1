$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$injector = Get-Content -Raw (Join-Path $root "src\VoiceInput.App\Services\Win32TextInjector.cs")
$window = Get-Content -Raw (Join-Path $root "src\VoiceInput.App\MainWindow.xaml.cs")
$capsule = Get-Content -Raw (Join-Path $root "src\VoiceInput.App\Services\LayeredCapsuleWindow.cs")
$config = Get-Content -Raw (Join-Path $root "src\VoiceInput.App\Services\AppConfig.cs")
$failures = [System.Collections.Generic.List[string]]::new()

if ($injector -notmatch "LayoutKind\.Explicit, Size\s*=\s*32") {
    $failures.Add("x64 INPUT union must be 32 bytes so SendInput receives cbSize=40")
}
if ($injector -notmatch "GetLastPInvokeError") {
    $failures.Add("SendInput failures must preserve the native Win32 error")
}
if ($capsule -notmatch "snapshot\.PreviewText") {
    $failures.Add("ready state must render the recognized PreviewText")
}
if ($window -notmatch "catch[\s\S]{0,240}capsuleWindow\.Show\(\)") {
    $failures.Add("injection failure must restore the capsule window")
}

# Injection is triggered by a modifier chord, so the payload must not be replayed while
# Ctrl or Alt are still physically held or the target swallows every event as a shortcut.
if ($injector -notmatch "ReleaseHeldModifiers") {
    $failures.Add("injection must wait for held modifier keys to clear before replaying text")
}
if ($injector -notmatch "GetAsyncKeyState") {
    $failures.Add("held modifier detection must read the live keyboard state")
}
if ($injector -notmatch "PasteText") {
    $failures.Add("injection must offer a clipboard paste path instead of only synthetic keystrokes")
}
if ($injector -notmatch "VkReturn") {
    $failures.Add("synthetic typing must send newlines as a real Return key")
}
if ($config -notmatch "AutoCopyToClipboard") {
    $failures.Add("recognized text must be copied to the clipboard without a manual click")
}
if ($window -notmatch "AutoCopyRecognition") {
    $failures.Add("ready recognitions must reach the clipboard automatically")
}
if ($config -notmatch "InjectionMode") {
    $failures.Add("injection mode must be configurable between paste and synthetic typing")
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Output "FAIL: $_" }
    exit 1
}

Write-Output "ready-injection-contract=pass"
