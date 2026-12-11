using System.Drawing;
using Forms = System.Windows.Forms;

namespace HanEngFix.Services;

/// <summary>
/// 시스템 트레이 아이콘과 우클릭 메뉴를 관리한다(WinForms NotifyIcon 사용).
/// </summary>
public sealed class TrayIconService : IDisposable
{
    #region 필드 / 이벤트

    private readonly Forms.NotifyIcon _notifyIcon;

    /// <summary>"열기" 메뉴 또는 아이콘 더블클릭.</summary>
    public event EventHandler? OpenRequested;
    /// <summary>"단축키 훅 다시 연결" 메뉴.</summary>
    public event EventHandler? ReconnectHotkeyRequested;
    /// <summary>"끝내기" 메뉴.</summary>
    public event EventHandler? ExitRequested;

    #endregion

    #region TrayIconService, LoadIcon, ShowBalloon, Dispose - 생성 / 해제
    public TrayIconService()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("한영픽스 열기", null, (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add("단축키 훅 다시 연결", null, (_, _) => ReconnectHotkeyRequested?.Invoke(this, EventArgs.Empty));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("끝내기", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "한영픽스 (HanEngFix) · 오프라인 한영 변환기",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>트레이 말풍선 알림을 2초간 표시한다.</summary>
    /// <summary>임베디드 리소스의 앱 아이콘을 읽는다. 실패하면 기본 아이콘.</summary>
    private static Icon LoadIcon()
    {
        try
        {
            var info = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            return new Icon(info.Stream);
        }
        catch
        {
            return SystemIcons.Application;
        }
    }

    public void ShowBalloon(string title, string text)
    {
        _notifyIcon.ShowBalloonTip(2000, title, text, Forms.ToolTipIcon.Info);
    }

    /// <summary>종료 시 아이콘이 트레이에 남지 않도록 숨기고 해제한다.</summary>
    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }

    #endregion
}
