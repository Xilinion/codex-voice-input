namespace VoiceInput.App.Services;

/// <summary>
/// A global shortcut. <paramref name="VirtualKey"/> is <c>0</c> for modifier-only
/// chords such as Ctrl+Win, which are detected with a low-level keyboard hook because
/// <c>RegisterHotKey</c> always demands an ordinary trigger key.
/// </summary>
public sealed record HotkeyDefinition(uint Modifiers, uint VirtualKey, string Display)
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    public static HotkeyDefinition Default { get; } = new(ModControl | ModWin, 0, "Ctrl+Win");

    /// <summary>Legacy default kept so old configurations can be migrated once.</summary>
    public const string LegacyDefaultDisplay = "Ctrl+Alt+Space";

    /// <summary>True when the chord is only modifiers, e.g. Ctrl+Win.</summary>
    public bool IsModifierOnly => VirtualKey == 0;

    public static HotkeyDefinition Parse(string value)
    {
        return TryParse(value, out var definition, out _) ? definition : Default;
    }

    public static bool TryParse(string value, out HotkeyDefinition definition, out string error)
    {
        definition = Default;
        error = string.Empty;
        var modifiers = 0u;
        uint? key = null;
        string? keyDisplay = null;
        var parts = value
            .Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.ToLowerInvariant())
            .ToArray();

        if (parts.Length == 0)
        {
            error = "请输入快捷键，例如 Ctrl+Win。";
            return false;
        }

        foreach (var part in parts)
        {
            switch (part)
            {
                case "ctrl":
                case "control":
                case "ctl":
                    modifiers |= ModControl;
                    break;
                case "alt":
                    modifiers |= ModAlt;
                    break;
                case "shift":
                    modifiers |= ModShift;
                    break;
                case "win":
                case "windows":
                case "meta":
                case "super":
                    modifiers |= ModWin;
                    break;
                case "space":
                    if (key is not null)
                    {
                        error = "快捷键只能包含一个普通按键。";
                        return false;
                    }
                    key = 0x20;
                    keyDisplay = "Space";
                    break;
                default:
                    if (part.Length == 1 && char.IsLetterOrDigit(part[0]))
                    {
                        if (key is not null)
                        {
                            error = "快捷键只能包含一个普通按键。";
                            return false;
                        }
                        key = char.ToUpperInvariant(part[0]);
                        keyDisplay = part.ToUpperInvariant();
                    }
                    else if (part.StartsWith('f') && int.TryParse(part[1..], out var fKey) && fKey is >= 1 and <= 24)
                    {
                        if (key is not null)
                        {
                            error = "快捷键只能包含一个普通按键。";
                            return false;
                        }
                        key = (uint)(0x70 + fKey - 1);
                        keyDisplay = $"F{fKey}";
                    }
                    else
                    {
                        error = $"无法识别按键“{part}”。请使用字母、数字、F1-F24 或 Space。";
                        return false;
                    }
                    break;
            }
        }

        if (modifiers == 0)
        {
            error = "快捷键至少需要 Ctrl、Alt、Shift 或 Win 中的一个修饰键。";
            return false;
        }
        if (key is null && ModifierCount(modifiers) < 2)
        {
            // A single modifier would fire on every ordinary Ctrl or Alt press.
            error = "只有修饰键时至少需要两个，例如 Ctrl+Win；或者再加一个普通按键。";
            return false;
        }

        var displayParts = new List<string>();
        if ((modifiers & ModControl) != 0) displayParts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) displayParts.Add("Alt");
        if ((modifiers & ModShift) != 0) displayParts.Add("Shift");
        if ((modifiers & ModWin) != 0) displayParts.Add("Win");
        if (keyDisplay is not null) displayParts.Add(keyDisplay);

        definition = new HotkeyDefinition(modifiers, key ?? 0, string.Join('+', displayParts));
        return true;
    }

    private static int ModifierCount(uint modifiers)
    {
        return System.Numerics.BitOperations.PopCount(modifiers);
    }
}
