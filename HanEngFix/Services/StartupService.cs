using Microsoft.Win32;

namespace HanEngFix.Services;

/// <summary>
/// Windows 시작 시 자동 실행 등록(HKCU\...\Run). 관리자 권한이 필요 없다.
/// 시작 때는 창을 띄우지 않고 트레이로만 실행하도록 --tray 인자를 붙인다.
/// </summary>
public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "HanEngFix";

    /// <summary>자동 실행을 켜거나(현재 실행 파일 경로로 갱신) 끈다.</summary>
    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null) return;

            if (enabled && Environment.ProcessPath is { } exe)
            {
                key.SetValue(ValueName, $"\"{exe}\" --tray");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // 레지스트리 접근 실패는 치명적이지 않음
        }
    }
}
