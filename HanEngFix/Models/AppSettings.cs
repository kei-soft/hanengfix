using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HanEngFix.Models;

/// <summary>선택 가능한 전역 단축키 프리셋.</summary>
public enum HotkeyPreset
{
    AltSpace,
    CtrlShiftK,
    CtrlAltSpace,
    F9,
    /// <summary>한/영 키를 연속 두 번</summary>
    HangulDouble,
    /// <summary>사용자가 직접 지정한 조합</summary>
    Custom
}

/// <summary>
/// 사용자 설정. %APPDATA%\HanEngFix\settings.json 에 JSON으로 저장된다.
/// </summary>
public sealed class AppSettings
{
    #region 저장소 설정

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HanEngFix", "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    #endregion

    #region 설정 값

    // 기본값은 한/영 키 두 번. (Alt+Space는 시스템 창 메뉴 단축키와 겹쳐 기본값에서 제외)
    public HotkeyPreset SelectedHotkey { get; set; } = HotkeyPreset.HangulDouble;
    /// <summary>Custom 단축키의 수식키 비트(Alt=1, Ctrl=2, Shift=4, Win=8)</summary>
    public uint CustomModifiers { get; set; }
    /// <summary>Custom 단축키의 가상 키 코드 (0 = 미지정)</summary>
    public uint CustomVk { get; set; }
    public bool SmartTailOnly { get; set; } = false;
    public bool AutoSelectLineWhenEmpty { get; set; } = true;
    /// <summary>창을 닫아도 종료하지 않고 트레이에 상주</summary>
    public bool CloseToTray { get; set; } = true;
    public bool DarkTheme { get; set; } = false;
    /// <summary>Windows 시작 시 자동 실행(트레이로 시작)</summary>
    public bool RunAtStartup { get; set; } = true;

    #endregion

    #region Load, Save - 불러오기 / 저장
    /// <summary>설정 파일을 읽는다. 없거나 손상되면 기본값을 돌려준다.</summary>
    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new();
            }
        }
        catch
        {
            // 손상된 설정 파일은 무시하고 기본값 사용
        }
        return new();
    }

    /// <summary>현재 설정을 파일에 저장한다. 실패해도 예외를 던지지 않는다.</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            // 저장 실패는 치명적이지 않음
        }
    }

    #endregion
}
