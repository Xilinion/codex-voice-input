using System.ComponentModel;
using System.Runtime.InteropServices;

namespace VoiceInput.App.Services;

public static class Win32TextInjector
{
    private const uint KeyEventExtendedKey = 0x0001;
    private const uint KeyEventKeyUp = 0x0002;
    private const uint KeyEventUnicode = 0x0004;
    private const uint MapVkToVsc = 0x0000;

    private const ushort VkBack = 0x08;
    private const ushort VkTab = 0x09;
    private const ushort VkReturn = 0x0D;
    private const ushort VkShift = 0x10;
    private const ushort VkControl = 0x11;
    private const ushort VkMenu = 0x12;
    private const ushort VkLWin = 0x5B;
    private const ushort VkRWin = 0x5C;
    private const ushort VkV = 0x56;
    private const ushort VkLShift = 0xA0;
    private const ushort VkRShift = 0xA1;
    private const ushort VkLControl = 0xA2;
    private const ushort VkRControl = 0xA3;
    private const ushort VkLMenu = 0xA4;
    private const ushort VkRMenu = 0xA5;
    private const ushort VkUnassigned = 0xE8;

    // SendInput refuses batches that are too large on some drivers, and very long
    // batches are dropped by applications that cannot drain their input queue fast
    // enough. Chunking keeps every call small and independently verifiable.
    private const int MaxEventsPerCall = 256;

    private static readonly ushort[] ModifierProbes = [VkControl, VkMenu, VkShift, VkLWin, VkRWin];

    private static readonly ushort[] ModifierReleaseKeys =
        [VkLControl, VkRControl, VkLMenu, VkRMenu, VkLShift, VkRShift, VkLWin, VkRWin];

    /// <summary>
    /// Pastes <paramref name="text"/> into the focused control by placing it on the
    /// clipboard and synthesising Ctrl+V. This is the reliable path: a single key
    /// chord instead of thousands of synthetic characters, and it leaves the text on
    /// the clipboard so it can be pasted again manually.
    /// </summary>
    public static void PasteText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        if (!ClipboardService.TrySetText(text, out var clipboardError))
        {
            throw new InvalidOperationException($"无法写入剪贴板：{clipboardError}");
        }

        ReleaseHeldModifiers();

        var inputs = new List<Input>(4)
        {
            Input.VirtualKey(VkControl, keyUp: false),
            Input.VirtualKey(VkV, keyUp: false),
            Input.VirtualKey(VkV, keyUp: true),
            Input.VirtualKey(VkControl, keyUp: true),
        };
        SendAll(inputs);
    }

    public static void TypeText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        ReleaseHeldModifiers();

        var inputs = new List<Input>(text.Length * 2);
        foreach (var ch in text)
        {
            // Synthetic Unicode events for these control characters are ignored by most
            // targets, so they are sent as the real virtual keys instead.
            switch (ch)
            {
                case '\r':
                    continue;
                case '\n':
                    inputs.Add(Input.VirtualKey(VkReturn, keyUp: false));
                    inputs.Add(Input.VirtualKey(VkReturn, keyUp: true));
                    continue;
                case '\t':
                    inputs.Add(Input.VirtualKey(VkTab, keyUp: false));
                    inputs.Add(Input.VirtualKey(VkTab, keyUp: true));
                    continue;
                case '\b':
                    inputs.Add(Input.VirtualKey(VkBack, keyUp: false));
                    inputs.Add(Input.VirtualKey(VkBack, keyUp: true));
                    continue;
                default:
                    inputs.Add(Input.UnicodeKey(ch, keyUp: false));
                    inputs.Add(Input.UnicodeKey(ch, keyUp: true));
                    continue;
            }
        }

        SendAll(inputs);
    }

    /// <summary>
    /// Waits for the physically held modifier keys to be released, then force-releases
    /// whatever is still down. The global hotkey that triggers injection is itself a
    /// modifier chord, so without this every injected keystroke reaches the target
    /// application as Ctrl+key or Alt+key and is swallowed as a shortcut.
    /// </summary>
    public static void ReleaseHeldModifiers(int timeoutMilliseconds = 1200)
    {
        var deadline = Environment.TickCount64 + timeoutMilliseconds;
        while (Environment.TickCount64 < deadline && AnyModifierHeld())
        {
            Thread.Sleep(20);
        }

        var stuck = new List<Input>();
        foreach (var key in ModifierReleaseKeys)
        {
            if (IsKeyDown(key))
            {
                stuck.Add(Input.VirtualKey(key, keyUp: true));
            }
        }

        if (stuck.Count > 0)
        {
            SendAll(stuck);
            // Give the target application a chance to observe the released modifier
            // state before the payload arrives.
            Thread.Sleep(30);
        }
    }

    /// <summary>
    /// Sends a keystroke the shell counts but no application acts on, so that releasing
    /// the Windows key of a Win-based chord does not open the Start menu. 0xE8 is
    /// unassigned, which is why it is the traditional choice for this.
    /// </summary>
    public static void SuppressStartMenu()
    {
        SendAll([Input.VirtualKey(VkUnassigned, keyUp: false), Input.VirtualKey(VkUnassigned, keyUp: true)]);
    }

    public static bool AnyModifierHeld() => ModifierProbes.Any(IsKeyDown);

    private static bool IsKeyDown(ushort virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private static void SendAll(List<Input> inputs)
    {
        var size = Marshal.SizeOf<Input>();
        for (var offset = 0; offset < inputs.Count; offset += MaxEventsPerCall)
        {
            var count = Math.Min(MaxEventsPerCall, inputs.Count - offset);
            var chunk = inputs.GetRange(offset, count).ToArray();
            var sent = SendInput((uint)chunk.Length, chunk, size);
            if (sent != chunk.Length)
            {
                var nativeError = Marshal.GetLastPInvokeError();
                throw new Win32Exception(
                    nativeError,
                    $"SendInput sent {sent} of {chunk.Length} events (INPUT size {size}).");
            }
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint cInputs, Input[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Union;

        public static Input UnicodeKey(char ch, bool keyUp)
        {
            return new Input
            {
                Type = 1,
                Union = new InputUnion
                {
                    Keyboard = new KeyboardInput
                    {
                        VirtualKey = 0,
                        ScanCode = ch,
                        Flags = keyUp ? KeyEventUnicode | KeyEventKeyUp : KeyEventUnicode,
                    },
                },
            };
        }

        public static Input VirtualKey(ushort virtualKey, bool keyUp)
        {
            var flags = keyUp ? KeyEventKeyUp : 0u;
            if (virtualKey is VkRControl or VkRMenu or VkLWin or VkRWin)
            {
                flags |= KeyEventExtendedKey;
            }

            return new Input
            {
                Type = 1,
                Union = new InputUnion
                {
                    Keyboard = new KeyboardInput
                    {
                        VirtualKey = virtualKey,
                        // Applications that read raw scan codes (Chromium and several
                        // terminals among them) discard events whose scan code is zero.
                        ScanCode = (ushort)MapVirtualKey(virtualKey, MapVkToVsc),
                        Flags = flags,
                    },
                },
            };
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }
}
