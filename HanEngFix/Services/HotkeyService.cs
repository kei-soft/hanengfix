using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using HanEngFix.Models;

namespace HanEngFix.Services;

/// <summary>
/// 전역 단축키 서비스.
/// 일반 단축키는 Win32 RegisterHotKey, "한/영 키 두 번"은 저수준 키보드 훅(WH_KEYBOARD_LL)으로 감지한다.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    #region 상수 / 필드

    private const int WmHotkey = 0x0312;
    private const int HotkeyId = 0x4845; // "HE"

    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    private const uint ModNoRepeat = 0x4000;

    private const uint VkSpace = 0x20;
    private const uint VkK = 0x4B;
    private const uint VkF9 = 0x78;

    // 한/영 키 두 번 감지용
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int VkHangul = 0x15;
    private const long DoublePressMs = 400; // 두 번 누름으로 인정하는 최대 간격

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    private HwndSource? _source;
    private bool _isRegistered;
    private IntPtr _hookHandle;
    private LowLevelKeyboardProc? _hookProc; // GC로 수거되지 않도록 필드에 보관
    private bool _hangulDown;
    private long _lastHangulTick;

    #endregion

    #region Attach, Register, Unregister, GetCustomLabel - 공개 멤버

    /// <summary>등록한 단축키가 눌렸을 때 발생한다.</summary>
    public event EventHandler? HotkeyPressed;

    /// <summary>현재 단축키가 시스템에 등록돼 있는지 여부.</summary>
    public bool IsRegistered => _isRegistered;

    /// <summary>UI에 표시할 연결 상태 문구.</summary>
    public string StatusMessage { get; private set; } = "초기화 대기 중";

    /// <summary>메시지를 받을 창 핸들에 WndProc 훅을 연결한다. 기존 연결은 해제된다.</summary>
    public void Attach(IntPtr windowHandle)
    {
        Detach();
        _source = HwndSource.FromHwnd(windowHandle);
        _source?.AddHook(WndProc);
    }

    /// <summary>
    /// 선택한 방식으로 단축키를 (재)등록한다. 다른 앱과 충돌하면 false.
    /// </summary>
    /// <param name="customModifiers">Custom 프리셋일 때 수식키 비트(Mod*)</param>
    /// <param name="customVk">Custom 프리셋일 때 가상 키 코드</param>
    public bool Register(HotkeyPreset preset, uint customModifiers = 0, uint customVk = 0)
    {
        if (_source is null || _source.Handle == IntPtr.Zero)
        {
            _isRegistered = false;
            StatusMessage = "창 핸들이 준비되지 않았습니다.";
            return false;
        }

        Unregister();

        if (preset == HotkeyPreset.HangulDouble)
        {
            return InstallHangulHook();
        }

        if (preset == HotkeyPreset.Custom && customVk == 0)
        {
            StatusMessage = "직접 지정할 단축키를 입력해 주세요.";
            return false;
        }

        var (modifiers, vk, label) = preset == HotkeyPreset.Custom
            ? (customModifiers, customVk, GetCustomLabel(customModifiers, customVk))
            : GetPresetBinding(preset);

        bool ok = RegisterHotKey(_source.Handle, HotkeyId, modifiers | ModNoRepeat, vk);
        _isRegistered = ok;

        if (ok)
        {
            StatusMessage = $"{label} 연결됨 (Win10/11 공통)";
        }
        else
        {
            int err = Marshal.GetLastWin32Error();
            StatusMessage = $"단축키 등록 실패 (오류 {err}) · 다른 앱과 충돌 가능";
        }

        return ok;
    }

    /// <summary>등록된 단축키와 키보드 훅을 모두 해제한다.</summary>
    public void Unregister()
    {
        if (_source is not null && _source.Handle != IntPtr.Zero && _isRegistered && _hookHandle == IntPtr.Zero)
        {
            UnregisterHotKey(_source.Handle, HotkeyId);
        }

        if (_hookHandle != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
            _hookProc = null;
        }

        _isRegistered = false;
        _hangulDown = false;
        _lastHangulTick = 0;
    }

    /// <summary>수식키 비트와 가상 키를 "Ctrl + Alt + X" 형태의 표시 문자열로 만든다.</summary>
    public static string GetCustomLabel(uint modifiers, uint vk)
    {
        var parts = new List<string>();
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(KeyInterop.KeyFromVirtualKey((int)vk).ToString());
        return string.Join(" + ", parts);
    }

    #endregion

    #region InstallHangulHook, HangulHookProc, GetPresetBinding, WndProc, Detach, Dispose - 내부 구현

    /// <summary>한/영 키 두 번 감지를 위한 저수준 키보드 훅을 설치한다.</summary>
    private bool InstallHangulHook()
    {
        _hookProc = HangulHookProc;
        _hookHandle = SetWindowsHookEx(WhKeyboardLl, _hookProc, GetModuleHandle(null), 0);
        _isRegistered = _hookHandle != IntPtr.Zero;
        StatusMessage = _isRegistered
            ? "한/영 키 두 번 연결됨"
            : $"키보드 훅 설치 실패 (오류 {Marshal.GetLastWin32Error()})";
        return _isRegistered;
    }

    /// <summary>
    /// 키 입력을 가로채지 않고 통과시키며, 한/영 키가 400ms 안에 두 번 눌리면 이벤트를 발생시킨다.
    /// 훅 안에서는 무거운 작업을 하면 안 되므로 이벤트는 Dispatcher로 넘긴다.
    /// </summary>
    private IntPtr HangulHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        // KBDLLHOOKSTRUCT: vkCode(+0), flags(+8). 우리가 보낸 가짜 키(LLKHF_INJECTED)는 무시한다.
        if (nCode >= 0 && Marshal.ReadInt32(lParam) == VkHangul && (Marshal.ReadInt32(lParam, 8) & 0x10) == 0)
        {
            int msg = wParam.ToInt32();
            if (msg is WmKeyDown or WmSysKeyDown)
            {
                if (!_hangulDown) // 키 반복(누르고 있기)은 무시
                {
                    _hangulDown = true;
                    long now = Environment.TickCount64;
                    if (_lastHangulTick != 0 && now - _lastHangulTick <= DoublePressMs)
                    {
                        _lastHangulTick = 0;
                        System.Windows.Application.Current.Dispatcher.BeginInvoke(
                            new Action(() => HotkeyPressed?.Invoke(this, EventArgs.Empty)));
                    }
                    else
                    {
                        _lastHangulTick = now;
                    }
                }
            }
            else if (msg is WmKeyUp or WmSysKeyUp)
            {
                _hangulDown = false;
            }
        }

        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    /// <summary>프리셋을 (수식키, 가상키, 표시 이름)으로 변환한다.</summary>
    private static (uint Modifiers, uint VirtualKey, string Label) GetPresetBinding(HotkeyPreset preset) =>
        preset switch
        {
            HotkeyPreset.AltSpace => (ModAlt, VkSpace, "Alt + Space"),
            HotkeyPreset.CtrlShiftK => (ModControl | ModShift, VkK, "Ctrl + Shift + K"),
            HotkeyPreset.CtrlAltSpace => (ModControl | ModAlt, VkSpace, "Ctrl + Alt + Space"),
            HotkeyPreset.F9 => (0, VkF9, "F9"),
            _ => (ModControl | ModShift, VkK, "Ctrl + Shift + K")
        };

    /// <summary>WM_HOTKEY 메시지를 가로채 HotkeyPressed 이벤트로 전달한다.</summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>단축키·훅 해제 후 메시지 훅을 제거한다.</summary>
    public void Detach()
    {
        Unregister();
        if (_source is not null)
        {
            _source.RemoveHook(WndProc);
            _source = null;
        }
    }

    public void Dispose() => Detach();

    #endregion

    #region RegisterHotKey, UnregisterHotKey, SetWindowsHookEx, UnhookWindowsHookEx, CallNextHookEx, GetModuleHandle - Win32 interop

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    #endregion
}
