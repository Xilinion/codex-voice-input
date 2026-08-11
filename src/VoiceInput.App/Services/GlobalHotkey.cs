using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace VoiceInput.App.Services;

public sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 0x5649;
    private const int WmHotkey = 0x0312;
    private const int WmQuit = 0x0012;
    private const uint ModNoRepeat = 0x4000;

    private const int WhKeyboardLowLevel = 13;
    private const int HcAction = 0;
    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;
    private const uint WmSysKeyDown = 0x0104;
    private const uint WmSysKeyUp = 0x0105;
    private const uint LlkhfInjected = 0x0010;

    private readonly DispatcherQueue dispatcher;
    private readonly HotkeyDefinition hotkey;
    private readonly ManualResetEventSlim ready = new();
    private Thread? thread;
    private uint threadId;
    private Exception? startupError;

    // Only touched on the hotkey thread: the hook callback runs there while the thread
    // pumps messages.
    private LowLevelKeyboardProc? hookProc;
    private nint hookHandle;
    private uint heldModifiers;
    private bool chordArmed;
    private bool chordAborted;

    public event EventHandler? Pressed;

    public GlobalHotkey(Window window, HotkeyDefinition hotkey)
    {
        dispatcher = window.DispatcherQueue;
        this.hotkey = hotkey;
    }

    public void Register()
    {
        if (thread is not null) return;

        thread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "VoiceInput.GlobalHotkey",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait(TimeSpan.FromSeconds(3));

        if (startupError is not null)
        {
            throw startupError;
        }

        if (threadId == 0)
        {
            throw new InvalidOperationException("Global hotkey thread did not start.");
        }
    }

    public void Dispose()
    {
        if (threadId != 0)
        {
            PostThreadMessage(threadId, WmQuit, 0, 0);
            threadId = 0;
        }

        if (thread is { IsAlive: true })
        {
            thread.Join(TimeSpan.FromSeconds(1));
        }

        ready.Dispose();
        GC.SuppressFinalize(this);
    }

    private void MessageLoop()
    {
        threadId = GetCurrentThreadId();
        _ = PeekMessage(out _, 0, 0, 0, 0);

        if (!TryInstallTrigger())
        {
            ready.Set();
            return;
        }

        ready.Set();
        try
        {
            while (GetMessage(out var message, 0, 0, 0) > 0)
            {
                if (message.Message == WmHotkey && message.WParam == (nuint)HotkeyId)
                {
                    RaisePressed();
                }
            }
        }
        finally
        {
            RemoveTrigger();
        }
    }

    private bool TryInstallTrigger()
    {
        if (!hotkey.IsModifierOnly)
        {
            if (RegisterHotKey(0, HotkeyId, hotkey.Modifiers | ModNoRepeat, hotkey.VirtualKey))
            {
                return true;
            }

            startupError = new InvalidOperationException($"Failed to register {hotkey.Display} hotkey.");
            return false;
        }

        // RegisterHotKey cannot express a modifier-only chord, so the keyboard stream is
        // observed directly. The delegate is stored in a field so it stays alive for as
        // long as the hook is installed.
        hookProc = HookCallback;
        hookHandle = SetWindowsHookEx(WhKeyboardLowLevel, hookProc, GetModuleHandle(null), 0);
        if (hookHandle != 0)
        {
            return true;
        }

        startupError = new InvalidOperationException($"Failed to install the {hotkey.Display} keyboard hook.");
        return false;
    }

    private void RemoveTrigger()
    {
        if (hotkey.IsModifierOnly)
        {
            if (hookHandle != 0)
            {
                UnhookWindowsHookEx(hookHandle);
                hookHandle = 0;
            }

            hookProc = null;
            return;
        }

        UnregisterHotKey(0, HotkeyId);
    }

    private void RaisePressed()
    {
        dispatcher.TryEnqueue(() => Pressed?.Invoke(this, EventArgs.Empty));
    }

    private nint HookCallback(int code, nuint wParam, nint lParam)
    {
        if (code == HcAction)
        {
            var data = Marshal.PtrToStructure<KeyboardHookData>(lParam);

            // Synthetic keystrokes (our own Ctrl+V injection, the Start-menu defuse key)
            // must never look like a hotkey press.
            if ((data.Flags & LlkhfInjected) == 0)
            {
                var message = (uint)wParam;
                if (message is WmKeyDown or WmSysKeyDown)
                {
                    OnKeyDown(data.VirtualKey);
                }
                else if (message is WmKeyUp or WmSysKeyUp)
                {
                    OnKeyUp(data.VirtualKey);
                }
            }
        }

        return CallNextHookEx(0, code, wParam, lParam);
    }

    private void OnKeyDown(uint virtualKey)
    {
        var modifier = ModifierFor(virtualKey);
        if (modifier == 0 || (hotkey.Modifiers & modifier) == 0)
        {
            // Ctrl+C, Ctrl+Win+Left and friends stay ordinary shortcuts: once another key
            // joins the chord it is no longer a hotkey press. Ordinary typing while no
            // chord key is held has nothing to cancel.
            chordArmed = false;
            chordAborted = heldModifiers != 0;
            return;
        }

        heldModifiers |= modifier;
        if (chordArmed || chordAborted || heldModifiers != hotkey.Modifiers)
        {
            return;
        }

        chordArmed = true;
        if ((hotkey.Modifiers & HotkeyDefinition.ModWin) != 0)
        {
            // The shell opens the Start menu when the Windows key goes up with nothing
            // pressed in between, so an ignored key is injected while it is still down.
            Win32TextInjector.SuppressStartMenu();
        }
    }

    private void OnKeyUp(uint virtualKey)
    {
        var modifier = ModifierFor(virtualKey);
        if (modifier == 0 || (hotkey.Modifiers & modifier) == 0)
        {
            return;
        }

        // Firing on release keeps chords that merely start with these modifiers
        // (Ctrl+Win+Left) working, and hands the target application a keyboard with no
        // modifiers held down before the recognised text is injected.
        var pressed = chordArmed && !chordAborted;
        heldModifiers &= ~modifier;
        chordArmed = false;
        if (heldModifiers == 0)
        {
            chordAborted = false;
        }

        if (pressed)
        {
            RaisePressed();
        }
    }

    private static uint ModifierFor(uint virtualKey)
    {
        return virtualKey switch
        {
            0x10 or 0xA0 or 0xA1 => HotkeyDefinition.ModShift,
            0x11 or 0xA2 or 0xA3 => HotkeyDefinition.ModControl,
            0x12 or 0xA4 or 0xA5 => HotkeyDefinition.ModAlt,
            0x5B or 0x5C => HotkeyDefinition.ModWin,
            _ => 0,
        };
    }

    private delegate nint LowLevelKeyboardProc(int code, nuint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardHookData
    {
        public uint VirtualKey;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint Hwnd;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int PointX;
        public int PointY;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nuint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint GetModuleHandle(string? moduleName);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out Msg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out Msg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostThreadMessage(uint idThread, int msg, nuint wParam, nint lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
