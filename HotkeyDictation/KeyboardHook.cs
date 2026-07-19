using System.Runtime.InteropServices;

namespace SenseVoiceHotkey;

internal static class KeyboardHook
{
    private static readonly NativeMethods.LowLevelKeyboardProc _proc = HookCallback;
    private static IntPtr _hookId = IntPtr.Zero;

    private static bool _ctrlDown, _winDown;
    private static bool _chordActive;
    private static bool _winSentToOs;
    private static System.Threading.Timer? _winResolveTimer;
    private static bool _isProcessing;
    private static readonly object _stateLock = new();
    private const int WinResolveDelayMs = 30;

    public static event Action? ChordActivated;
    public static event Action? ChordDeactivated;

    public static void Install()
    {
        using var curProcess = System.Diagnostics.Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule!;
        _hookId = NativeMethods.SetWindowsHookEx(
            NativeMethods.WH_KEYBOARD_LL, _proc,
            NativeMethods.GetModuleHandle(curModule.ModuleName), 0);

        if (_hookId == IntPtr.Zero)
            throw new InvalidOperationException(
                "SetWindowsHookEx 失败: " + Marshal.GetLastWin32Error());
    }

    public static void Uninstall()
    {
        if (_hookId != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }

    private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
            return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);

        var kb = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);

        if (kb.dwExtraInfo == NativeMethods.OurTag)
            return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);

        int msg = wParam.ToInt32();
        bool isDown = msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN;
        bool isUp = msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP;

        bool isCtrl = kb.vkCode == NativeMethods.VK_LCONTROL || kb.vkCode == NativeMethods.VK_RCONTROL;
        bool isWin = kb.vkCode == NativeMethods.VK_LWIN || kb.vkCode == NativeMethods.VK_RWIN;
        bool isAlt = kb.vkCode == NativeMethods.VK_LMENU || kb.vkCode == NativeMethods.VK_RMENU;

        // ---- Ctrl: always pass through but track state ----
        if (isCtrl)
        {
            if (isDown)
            {
                lock (_stateLock) { _ctrlDown = true; CheckChord(); }
            }
            else if (isUp)
            {
                lock (_stateLock) { _ctrlDown = false; TryEndChord(); }
            }
            return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        // ---- Win: always suppress unless released to OS ----
        if (isWin)
        {
            if (isDown)
            {
                lock (_stateLock)
                {
                    _winDown = true;
                    CancelWinTimer();
                    if (!_chordActive)
                    {
                        // Start timer: if Ctrl doesn't arrive, release Win to OS
                        _winResolveTimer = new System.Threading.Timer(_ =>
                        {
                            lock (_stateLock)
                            {
                                if (_winDown && !_chordActive && !_winSentToOs)
                                    ReleaseWinToOs();
                                _winResolveTimer = null;
                            }
                        }, null, WinResolveDelayMs, System.Threading.Timeout.Infinite);
                    }
                    CheckChord();
                }
                return (IntPtr)1;
            }
            else
            {
                bool passThrough;
                lock (_stateLock)
                {
                    _winDown = false;
                    CancelWinTimer();
                    TryEndChord();
                    passThrough = _winSentToOs;
                    _winSentToOs = false;
                }
                return passThrough
                    ? NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam)
                    : (IntPtr)1;
            }
        }

        // ---- Chord active: block all non-modifier keys ----
        if (_chordActive)
            return (IntPtr)1;

        // ---- Alt while Win pending resolve: release Win so Alt+Tab still works ----
        if (isAlt && isDown)
        {
            lock (_stateLock)
            {
                if (_winDown && !_chordActive && !_winSentToOs)
                {
                    CancelWinTimer();
                    ReleaseWinToOs();
                }
            }
            return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        // ---- Non-modifier key while Win pending resolve: release Win to OS ----
        if (isDown)
        {
            lock (_stateLock)
            {
                if (_winDown && !_chordActive && !_winSentToOs)
                {
                    CancelWinTimer();
                    ReleaseWinToOs();
                }
            }
        }

        return NativeMethods.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private static void CheckChord()
    {
        if (_ctrlDown && _winDown && !_chordActive && !_isProcessing)
        {
            CancelWinTimer();
            _chordActive = true;
            _isProcessing = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                ChordActivated?.Invoke();
            });
        }
    }

    public static void MarkProcessingDone()
    {
        _isProcessing = false;
    }

    private static void TryEndChord()
    {
        if (_chordActive && !(_ctrlDown && _winDown))
        {
            _chordActive = false;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                ChordDeactivated?.Invoke();
            });
        }
    }

    private static void ReleaseWinToOs()
    {
        byte scan = (byte)NativeMethods.MapVirtualKey(NativeMethods.VK_LWIN, 0);
        NativeMethods.keybd_event((byte)NativeMethods.VK_LWIN, scan, 0, NativeMethods.OurTag);
        _winSentToOs = true;
    }

    private static void CancelWinTimer()
    {
        _winResolveTimer?.Dispose();
        _winResolveTimer = null;
    }

    public static void ResetStuckKeys()
    {
        ReleaseModifiers();
        lock (_stateLock)
        {
            _ctrlDown = false;
            _winDown = false;
            _chordActive = false;
            _winSentToOs = false;
            _isProcessing = false;
            CancelWinTimer();
        }
    }

    private static void ReleaseModifiers()
    {
        byte[] keys =
        [
            (byte)NativeMethods.VK_LCONTROL, (byte)NativeMethods.VK_RCONTROL,
            (byte)NativeMethods.VK_LSHIFT, (byte)NativeMethods.VK_RSHIFT,
            (byte)NativeMethods.VK_LMENU, (byte)NativeMethods.VK_RMENU,
            (byte)NativeMethods.VK_LWIN, (byte)NativeMethods.VK_RWIN,
        ];
        foreach (byte k in keys)
        {
            byte scan = (byte)NativeMethods.MapVirtualKey(k, 0);
            NativeMethods.keybd_event(k, scan, NativeMethods.KEYEVENTF_KEYUP, NativeMethods.OurTag);
        }
    }
}
