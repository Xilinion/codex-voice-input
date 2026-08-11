using VoiceInput.App.Services;

if (HotkeyDefinition.Default.Display != "Ctrl+Win" || !HotkeyDefinition.Default.IsModifierOnly)
{
    throw new InvalidOperationException("The default shortcut must be the two-key Ctrl+Win chord.");
}

if (!HotkeyDefinition.TryParse("windows + ctl", out var modifierOnly, out var modifierOnlyError))
{
    throw new InvalidOperationException($"Modifier-only shortcut was rejected: {modifierOnlyError}");
}
if (modifierOnly.Display != "Ctrl+Win" || modifierOnly.VirtualKey != 0 || !modifierOnly.IsModifierOnly)
{
    throw new InvalidOperationException("Modifier-only shortcut was not normalized correctly.");
}

if (HotkeyDefinition.TryParse("ctrl", out _, out var singleModifierError))
{
    throw new InvalidOperationException("A single modifier must be rejected.");
}
if (!singleModifierError.Contains("至少需要两个", StringComparison.Ordinal))
{
    throw new InvalidOperationException($"Unexpected single-modifier error: {singleModifierError}");
}

if (HotkeyDefinition.TryParse("Ctrl+A+B", out _, out var multipleKeyError))
{
    throw new InvalidOperationException("Multiple ordinary keys must be rejected.");
}
if (!multipleKeyError.Contains("一个普通按键", StringComparison.Ordinal))
{
    throw new InvalidOperationException($"Unexpected multiple-key error: {multipleKeyError}");
}

if (!HotkeyDefinition.TryParse("ctl + alt + k", out var letterShortcut, out var letterError))
{
    throw new InvalidOperationException($"Valid letter shortcut was rejected: {letterError}");
}
if (letterShortcut.Display != "Ctrl+Alt+K" || letterShortcut.VirtualKey != 'K' || letterShortcut.IsModifierOnly)
{
    throw new InvalidOperationException("Letter shortcut was not normalized correctly.");
}

if (!HotkeyDefinition.TryParse("shift+ctrl+f12", out var functionShortcut, out var functionError))
{
    throw new InvalidOperationException($"Valid function shortcut was rejected: {functionError}");
}
if (functionShortcut.Display != "Ctrl+Shift+F12")
{
    throw new InvalidOperationException("Function shortcut was not normalized correctly.");
}

// A stored legacy default moves to the two-key chord once, and a shortcut the user
// picked afterwards is never touched again.
var legacy = new AppConfig { Hotkey = HotkeyDefinition.LegacyDefaultDisplay };
legacy.MigrateHotkeyDefault();
if (legacy.Hotkey != "Ctrl+Win" || !legacy.HotkeyDefaultMigrated)
{
    throw new InvalidOperationException("The legacy default was not migrated to Ctrl+Win.");
}

var chosen = new AppConfig { Hotkey = "Ctrl+Alt+K" };
chosen.MigrateHotkeyDefault();
if (chosen.Hotkey != "Ctrl+Alt+K")
{
    throw new InvalidOperationException("A user-chosen shortcut must survive the migration.");
}

var alreadyMigrated = new AppConfig { Hotkey = HotkeyDefinition.LegacyDefaultDisplay, HotkeyDefaultMigrated = true };
alreadyMigrated.MigrateHotkeyDefault();
if (alreadyMigrated.Hotkey != HotkeyDefinition.LegacyDefaultDisplay)
{
    throw new InvalidOperationException("The migration must only run once per configuration.");
}

Console.WriteLine("hotkey-contract=pass");
