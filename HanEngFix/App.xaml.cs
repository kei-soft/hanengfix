using System.Windows;
using System.Windows.Interop;
using HanEngFix.Models;
using HanEngFix.Services;

namespace HanEngFix;

/// <summary>애플리케이션 진입점. 설정 로드, 테마 적용, 트레이 시작(--tray) 처리를 맡는다.</summary>
public partial class App : System.Windows.Application
{
    /// <summary>앱 전체가 공유하는 사용자 설정.</summary>
    public static AppSettings Settings { get; } = AppSettings.Load();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Theme.Apply(Settings.DarkTheme); // 공용 ZipRushDark.cs
        StartupService.Apply(Settings.RunAtStartup); // 실행 파일 위치가 바뀌었을 때 경로 갱신

        var window = new MainWindow();
        if (e.Args.Contains("--tray"))
        {
            // 창은 띄우지 않고 핸들만 만들어 단축키·트레이를 활성화한다(Windows 시작 시 실행용).
            new WindowInteropHelper(window).EnsureHandle();
        }
        else
        {
            window.Show();
        }
    }
}
