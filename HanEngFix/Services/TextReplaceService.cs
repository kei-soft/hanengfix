using System.Runtime.InteropServices;
using System.Windows;

namespace HanEngFix.Services;

/// <summary>
/// 현재 활성 창에서 선택된 텍스트(또는 현재 줄)를 복사 → 변환 → 붙여넣기 하는 서비스.
/// </summary>
public static class TextReplaceService
{
    #region 상수 (Win32 가상 키 / SendInput 플래그)

    private const uint InputKeyboard = 1;
    private const uint KeyeventfKeyup = 0x0002;
    private const uint KeyeventfExtendedKey = 0x0001;
    private const ushort VkHangul = 0x15;
    private const ushort VkControl = 0x11;
    private const ushort VkShift = 0x10;
    private const ushort VkMenu = 0x12; // Alt
    private const ushort VkLWin = 0x5B;
    private const ushort VkRWin = 0x5C;
    private const ushort VkHome = 0x24;
    private const ushort VkC = 0x43;
    private const ushort VkV = 0x56;

    #endregion

    #region ReplaceActiveSelectionAsync - 공개 API
    /// <summary>
    /// 활성 창의 선택 텍스트(없으면 커서 앞 줄)를 복사 → 변환 → 붙여넣기 한다.
    /// </summary>
    /// <param name="smartTailOnly">마지막 공백·괄호 뒤 구간만 변환할지 여부</param>
    /// <param name="autoSelectLineWhenEmpty">선택이 없을 때 Shift+Home으로 줄 앞부분을 자동 선택할지 여부</param>
    /// <returns>성공 여부, 원문, 변환문, 방향 라벨, 실패 시 오류 메시지</returns>
    public static async Task<(bool Success, string Original, string Converted, string DirectionLabel, string? Error)>
        ReplaceActiveSelectionAsync(bool smartTailOnly, bool autoSelectLineWhenEmpty)
    {
        var backup = BackupClipboard();

        try
        {
            // 단축키 조합키(Alt/Ctrl/Shift)가 눌린 채로 Ctrl+C를 보내면 Ctrl+Alt+C 등으로 오인되어 복사가 안 된다.
            await WaitForModifiersReleasedAsync();

            // 1. 클립보드를 비우고 Ctrl+C로 선택 텍스트 읽기
            Retry(System.Windows.Clipboard.Clear);
            await SendKeyComboAsync(VkControl, VkC);
            string copied = await WaitForClipboardTextAsync();

            // 선택된 글자가 없고 줄 자동 선택 옵션이 켜진 경우 Shift+Home 후 다시 복사
            bool lineSelected = false;
            if (string.IsNullOrEmpty(copied) && autoSelectLineWhenEmpty)
            {
                await SendKeyComboAsync(VkShift, VkHome);
                await Task.Delay(50);
                await SendKeyComboAsync(VkControl, VkC);
                copied = await WaitForClipboardTextAsync();
                lineSelected = true;
            }

            if (string.IsNullOrWhiteSpace(copied))
            {
                return (false, string.Empty, string.Empty, string.Empty,
                    "선택된 텍스트가 없습니다. 변환할 글자를 드래그한 뒤 단축키를 눌러주세요.");
            }

            // 사용자가 직접 선택한 영역은 통째로 변환하고, 자동 선택된 줄에만 스마트 부분 변환을 적용한다.
            var result = HangulConverter.Convert(copied, ConversionDirection.Auto, smartTailOnly || lineSelected);
            if (!result.Changed)
            {
                return (false, copied, result.ConvertedText, result.DirectionLabel,
                    "변환할 영문/한글 자모가 감지되지 않았습니다.");
            }

            // 2. 변환 결과를 클립보드에 넣고 Ctrl+V로 덮어쓰기
            Retry(() => System.Windows.Clipboard.SetText(result.ConvertedText));
            await SendKeyComboAsync(VkControl, VkV);
            await Task.Delay(200); // 대상 앱이 클립보드를 읽을 시간

            // 잘못된 모드로 쳤던 것이므로 입력 상태도 반대로 한 번 전환한다(영타→한글이면 한글 입력으로).
            await ToggleImeAsync();

            return (true, copied, result.ConvertedText, result.DirectionLabel, null);
        }
        catch (Exception ex)
        {
            return (false, string.Empty, string.Empty, string.Empty, $"변환 중 오류: {ex.Message}");
        }
        finally
        {
            // 어떤 경로로 끝나든 사용자의 원래 클립보드를 되돌린다.
            RestoreClipboard(backup);
        }
    }

    #endregion

    #region WaitForModifiersReleasedAsync, IsDown - 조합키 대기
    /// <summary>단축키의 Alt/Ctrl/Shift/Win 이 모두 떼어질 때까지 최대 1.5초 대기한다.</summary>
    private static async Task WaitForModifiersReleasedAsync()
    {
        for (int i = 0; i < 100 && (IsDown(VkMenu) || IsDown(VkControl) || IsDown(VkShift) || IsDown(VkLWin) || IsDown(VkRWin)); i++)
        {
            await Task.Delay(15);
        }
        await Task.Delay(30);
    }

    /// <summary>해당 가상 키가 지금 눌려 있는지 확인한다.</summary>
    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    #endregion

    #region WaitForClipboardTextAsync, Retry, BackupClipboard, RestoreClipboard - 클립보드 도우미
    /// <summary>클립보드에 텍스트가 나타날 때까지 폴링한다. 끝내 없으면 빈 문자열.</summary>
    private static async Task<string> WaitForClipboardTextAsync()
    {
        for (int i = 0; i < 20; i++) // 최대 약 0.5초
        {
            await Task.Delay(25);
            try
            {
                if (System.Windows.Clipboard.ContainsText())
                {
                    return System.Windows.Clipboard.GetText();
                }
            }
            catch (COMException)
            {
                // 다른 프로세스가 클립보드를 잠시 점유 중 → 재시도
            }
        }
        return string.Empty;
    }

    /// <summary>다른 프로세스가 클립보드를 점유해 COMException이 날 때 최대 5회 재시도한다.</summary>
    private static void Retry(Action action)
    {
        for (int i = 0; ; i++)
        {
            try { action(); return; }
            catch (COMException) when (i < 5) { Thread.Sleep(30); }
        }
    }

    // GetDataObject()는 클립보드를 가리키는 참조라 Clear() 후엔 비어 버리므로 포맷별로 복사해 둔다.
    // ponytail: 지연 렌더링되는 포맷은 건너뜀. 필요하면 포맷별 처리 추가.
    private static System.Windows.DataObject? BackupClipboard()
    {
        try
        {
            var live = System.Windows.Clipboard.GetDataObject();
            if (live is null) return null;

            var copy = new System.Windows.DataObject();
            foreach (var format in live.GetFormats(false))
            {
                try
                {
                    var data = live.GetData(format, false);
                    if (data is not null) copy.SetData(format, data);
                }
                catch { }
            }
            return copy;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>백업해 둔 클립보드 내용을 복원한다. 실패해도 변환 결과에는 영향 없다.</summary>
    private static void RestoreClipboard(System.Windows.DataObject? backup)
    {
        if (backup is null || backup.GetFormats().Length == 0) return;
        try { Retry(() => System.Windows.Clipboard.SetDataObject(backup, true)); }
        catch { }
    }

    #endregion

    #region SendKeyComboAsync, SendSingleKeyAsync, CreateKeyInput - 키 입력 전송
    /// <summary>
    /// 수식키+일반키 조합(예: Ctrl+C)을 보낸다.
    /// 한 번에 보내지 않고 키 사이에 간격을 둬야 느린 앱(새 메모장 등)이 놓치지 않는다.
    /// </summary>
    private static async Task SendKeyComboAsync(ushort modifierVk, ushort keyVk)
    {
        var inputs = new[]
        {
            CreateKeyInput(modifierVk, false),
            CreateKeyInput(keyVk, false),
            CreateKeyInput(keyVk, true),
            CreateKeyInput(modifierVk, true)
        };
        foreach (var input in inputs)
        {
            SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
            await Task.Delay(15);
        }
    }

    /// <summary>수식키 없이 키 하나를 누르고 뗀다. scan은 하드웨어 스캔 코드(한/영 키는 0xF2).</summary>
    private static async Task SendSingleKeyAsync(ushort vk, ushort scan)
    {
        foreach (bool up in new[] { false, true })
        {
            var input = CreateKeyInput(vk, up);
            input.U.ki.wScan = scan;
            SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
            await Task.Delay(15);
        }
    }

    /// <summary>키 누름/뗌 INPUT 구조체를 만든다. Home은 확장 키 플래그가 필요하다(없으면 숫자패드 7로 해석).</summary>
    private static INPUT CreateKeyInput(ushort vk, bool keyUp)
    {
        return new INPUT
        {
            type = InputKeyboard,
            U = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = vk,
                    wScan = 0,
                    dwFlags = (keyUp ? KeyeventfKeyup : 0) | (vk == VkHome ? KeyeventfExtendedKey : 0u),
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };
    }

    #endregion

    #region ToggleImeAsync - IME 한/영 상태 전환

    /// <summary>
    /// 한/영 키를 한 번 눌러 입력 상태를 뒤집는다.
    /// 오타를 고친다는 것은 직전까지 잘못된 모드였다는 뜻이므로, 현재 상태를 읽지 않고 한 번 뒤집으면 올바른 모드가 된다.
    /// (IME API로 모드를 지정하는 방식은 새 메모장 같은 TSF 앱에서 실제 입력에 반영되지 않았다.)
    /// </summary>
    private static async Task ToggleImeAsync()
    {
        await WaitForModifiersReleasedAsync(); // 한/영 키를 두 번 누른 직후라면 키가 뗄 때까지 기다린다.
        await SendSingleKeyAsync(VkHangul, 0xF2);
        await Task.Delay(100);
    }

    #endregion

    #region GetAsyncKeyState, SendInput - Win32 interop
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    // INPUT 구조체는 mouse 멤버가 가장 크므로 공용체에 포함해야 x64에서 크기가 맞는다(40바이트).
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    #endregion
}
