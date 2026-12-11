using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HanEngFix.Models;
using HanEngFix.Services;

namespace HanEngFix;

/// <summary>
/// 메인 창: 즉시 변환기, 변환 기록, 설정(변환 화면 위쪽)과 트레이 연동. 디자인은 공용 ZipRushTheme을 따른다.
/// </summary>
public partial class MainWindow : Window
{
    #region 필드

    private readonly HotkeyService _hotkeyService = new();
    private readonly TrayIconService _trayService = new();
    private readonly ObservableCollection<ConversionRecord> _history = new();
    private readonly AppSettings _settings = App.Settings;
    private bool _isInitializing = true;
    private bool _isExiting;     // 트레이 "끝내기"로 실제 종료 중인지
    private bool _trayHintShown; // 트레이 상주 안내 말풍선을 이미 보여줬는지

    #endregion

    #region MainWindow, OnSourceInitialized - 초기화

    public MainWindow()
    {
        InitializeComponent();
        HistoryListBox.ItemsSource = _history;
        VersionText.Text = "v" + (typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

        // 저장된 설정을 UI에 반영 (_isInitializing 동안은 변경 이벤트가 무시된다)
        foreach (ComboBoxItem item in HotkeyComboBox.Items)
        {
            if (item.Tag as string == _settings.SelectedHotkey.ToString()) HotkeyComboBox.SelectedItem = item;
        }
        UpdateCustomHotkeyBox();
        SmartTailCheckBox.IsChecked = _settings.SmartTailOnly;
        AutoSelectLineCheckBox.IsChecked = _settings.AutoSelectLineWhenEmpty;
        DarkThemeCheckBox.IsChecked = _settings.DarkTheme;
        StartupCheckBox.IsChecked = _settings.RunAtStartup;
        CloseToTrayCheckBox.IsChecked = _settings.CloseToTray;
        UpdateThemeButton();
        ShowPage(PageConvert);

        _hotkeyService.HotkeyPressed += OnGlobalHotkeyPressed;
        _trayService.OpenRequested += (_, _) => RestoreFromTray();
        _trayService.ReconnectHotkeyRequested += (_, _) => ReconnectHotkey();
        _trayService.ExitRequested += (_, _) => ExitApplication();

        SourceInitialized += OnSourceInitialized;
        Closing += OnWindowClosing;
        _isInitializing = false;
    }

    /// <summary>창 핸들이 만들어지면 단축키 훅을 붙이고 등록한다.</summary>
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        _hotkeyService.Attach(handle);
        ReconnectHotkey();
    }

    #endregion

    #region ReconnectHotkey, OnGlobalHotkeyPressed - 전역 단축키 처리

    /// <summary>단축키를 다시 등록하고 상태 배지·안내 배너를 갱신한다.</summary>
    private void ReconnectHotkey()
    {
        bool ok = _hotkeyService.Register(
            _settings.SelectedHotkey, _settings.CustomModifiers, _settings.CustomVk);
        if (ok)
        {
            StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x16, 0xA3, 0x4A));
            StatusBadgeText.Text = _hotkeyService.StatusMessage;
            HideNotice();
        }
        else
        {
            StatusDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD9, 0x36, 0x3E));
            StatusBadgeText.Text = "단축키 미연결";
            ShowNotice(_hotkeyService.StatusMessage);
        }
    }

    /// <summary>전역 단축키가 눌리면 활성 창의 텍스트를 변환하고 결과를 기록한다.</summary>
    private async void OnGlobalHotkeyPressed(object? sender, EventArgs e)
    {
        var result = await TextReplaceService.ReplaceActiveSelectionAsync(
            _settings.SmartTailOnly,
            _settings.AutoSelectLineWhenEmpty);

        if (!result.Success)
        {
            if (!string.IsNullOrEmpty(result.Error))
            {
                ShowNotice(result.Error);
                // 창이 가려져 있어도 실패를 알 수 있도록 트레이 알림도 표시
                _trayService.ShowBalloon("한영픽스", result.Error);
            }
            return;
        }

        HideNotice();
        AddHistory(result.Original, result.Converted, result.DirectionLabel, _settings.SmartTailOnly);
    }

    #endregion

    #region AddHistory, RefreshLivePreview, ShowNotice, HideNotice - 기록 / 미리보기 / 안내 배너

    /// <summary>변환 기록을 맨 위에 추가하고 최대 20건만 유지한다.</summary>
    private void AddHistory(string original, string converted, string directionLabel, bool smartTail)
    {
        _history.Insert(0, new ConversionRecord
        {
            OriginalText = original,
            ConvertedText = converted,
            DirectionLabel = directionLabel,
            UsedSmartTail = smartTail
        });

        while (_history.Count > 20)
        {
            _history.RemoveAt(_history.Count - 1);
        }

        EmptyHistoryText.Visibility = _history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryListBox.Visibility = _history.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>입력창 내용을 현재 옵션으로 변환해 결과창에 표시한다.</summary>
    private void RefreshLivePreview()
    {
        string input = InputTextBox.Text;
        if (string.IsNullOrEmpty(input))
        {
            OutputTextBox.Text = string.Empty;
            DirectionLabelText.Text = "자동 감지 대기";
            return;
        }

        var result = HangulConverter.Convert(input, ConversionDirection.Auto, _settings.SmartTailOnly);
        OutputTextBox.Text = result.ConvertedText;
        DirectionLabelText.Text = result.DirectionLabel;
    }

    /// <summary>상단 붉은 안내 배너를 표시한다.</summary>
    private void ShowNotice(string message)
    {
        NoticeBannerText.Text = message;
        NoticeBanner.Visibility = Visibility.Visible;
    }

    /// <summary>안내 배너를 숨긴다.</summary>
    private void HideNotice()
    {
        NoticeBanner.Visibility = Visibility.Collapsed;
    }

    #endregion

    #region RestoreFromTray, ExitApplication, OnWindowClosing, OnCloseClick, OnDrag - 창 / 트레이 동작

    /// <summary>트레이에 숨겨진 창을 다시 보여준다.</summary>
    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>단축키·트레이 자원을 해제하고 앱을 완전히 종료한다.</summary>
    private void ExitApplication()
    {
        _isExiting = true;
        _hotkeyService.Dispose();
        _trayService.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>닫기 시 설정에 따라 종료 대신 트레이로 숨긴다.</summary>
    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_isExiting && _settings.CloseToTray)
        {
            e.Cancel = true;
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _trayService.ShowBalloon("한영픽스", "트레이에서 계속 실행 중입니다. 아이콘을 더블클릭하면 다시 열립니다.");
            }
            return;
        }

        // ShutdownMode가 OnExplicitShutdown이라 직접 종료해야 한다.
        ExitApplication();
    }

    /// <summary>X 버튼: 설정에 따라 트레이로 숨기거나 종료한다.</summary>
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    /// <summary>테두리 없는 창을 사이드바·제목 영역을 잡고 끌어 옮긴다.</summary>
    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    #endregion

    #region OnNavClick, ShowPage, OnThemeClick, UpdateThemeButton - 페이지 이동 / 테마 버튼

    /// <summary>사이드바의 변환·기록 버튼 → 해당 페이지를 보여 준다.</summary>
    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        ShowPage(sender == NavHistory ? PageHistory : PageConvert);
    }

    /// <summary>한 페이지만 보이게 하고, 사이드바에서 현재 페이지 버튼 글자를 흰색으로 강조한다.</summary>
    private void ShowPage(FrameworkElement page)
    {
        PageConvert.Visibility = page == PageConvert ? Visibility.Visible : Visibility.Collapsed;
        PageHistory.Visibility = page == PageHistory ? Visibility.Visible : Visibility.Collapsed;

        foreach (var (button, target) in new[] { (NavConvert, PageConvert), (NavHistory, PageHistory) })
        {
            if (page == target) button.Foreground = System.Windows.Media.Brushes.White;
            else button.ClearValue(Control.ForegroundProperty);
        }
    }

    /// <summary>사이드바 다크/라이트 전환 버튼.</summary>
    private void OnThemeClick(object sender, RoutedEventArgs e)
    {
        DarkThemeCheckBox.IsChecked = !(DarkThemeCheckBox.IsChecked == true); // OnAppOptionChanged가 저장·적용
    }

    /// <summary>라이트일 땐 "다크"(달), 다크일 땐 "라이트"(해)로 버튼 표시를 바꾼다.</summary>
    private void UpdateThemeButton()
    {
        ThemeButton.Tag = _settings.DarkTheme ? "" : "";
        ThemeButton.Content = _settings.DarkTheme ? "라이트" : "다크";
    }

    #endregion

    #region OnHotkeyChanged, UpdateCustomHotkeyBox, OnCustomHotkeyKeyDown, OnOptionChanged, OnAppOptionChanged, OnReconnectHotkeyClick - UI 이벤트 핸들러 - 설정

    /// <summary>단축키 콤보박스 변경 → 저장 후 재등록.</summary>
    private void OnHotkeyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (HotkeyComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag &&
            Enum.TryParse<HotkeyPreset>(tag, out var preset))
        {
            _settings.SelectedHotkey = preset;
            _settings.Save();
            UpdateCustomHotkeyBox();
            ReconnectHotkey();
        }
    }

    /// <summary>"직접 지정"일 때만 입력 칸을 보이고, 저장된 조합을 표시한다.</summary>
    private void UpdateCustomHotkeyBox()
    {
        CustomHotkeyBox.Visibility = _settings.SelectedHotkey == HotkeyPreset.Custom
            ? Visibility.Visible : Visibility.Collapsed;
        CustomHotkeyBox.Text = _settings.CustomVk == 0
            ? "여기를 클릭 후 키 입력"
            : HotkeyService.GetCustomLabel(_settings.CustomModifiers, _settings.CustomVk);
    }

    /// <summary>입력 칸에서 누른 키 조합을 단축키로 저장하고 재등록한다.</summary>
    private void OnCustomHotkeyKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // 수식키만 눌린 상태는 아직 조합이 완성되지 않은 것
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None)
        {
            return;
        }

        uint mods = 0;
        var pressed = Keyboard.Modifiers;
        if (pressed.HasFlag(ModifierKeys.Control)) mods |= HotkeyService.ModControl;
        if (pressed.HasFlag(ModifierKeys.Alt)) mods |= HotkeyService.ModAlt;
        if (pressed.HasFlag(ModifierKeys.Shift)) mods |= HotkeyService.ModShift;
        if (pressed.HasFlag(ModifierKeys.Windows)) mods |= HotkeyService.ModWin;

        _settings.CustomModifiers = mods;
        _settings.CustomVk = (uint)KeyInterop.VirtualKeyFromKey(key);
        _settings.Save();
        UpdateCustomHotkeyBox();
        ReconnectHotkey();
    }

    /// <summary>변환 동작 옵션 변경 → 저장 후 미리보기 갱신.</summary>
    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.SmartTailOnly = SmartTailCheckBox.IsChecked == true;
        _settings.AutoSelectLineWhenEmpty = AutoSelectLineCheckBox.IsChecked == true;
        _settings.Save();
        RefreshLivePreview();
    }

    /// <summary>앱 옵션(다크 모드, 시작 시 실행, 트레이 상주) 변경 → 저장 후 즉시 적용.</summary>
    private void OnAppOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.DarkTheme = DarkThemeCheckBox.IsChecked == true;
        _settings.RunAtStartup = StartupCheckBox.IsChecked == true;
        _settings.CloseToTray = CloseToTrayCheckBox.IsChecked == true;
        _settings.Save();

        Theme.Apply(_settings.DarkTheme);
        UpdateThemeButton();
        StartupService.Apply(_settings.RunAtStartup);
    }

    /// <summary>"훅 재연결" 버튼.</summary>
    private void OnReconnectHotkeyClick(object sender, RoutedEventArgs e) => ReconnectHotkey();

    #endregion

    #region OnInputTextChanged, OnInsertSampleClick, OnClearInputClick, OnCopyOutputClick, OnClearHistoryClick, OnHistoryDoubleClick - UI 이벤트 핸들러 - 즉시 변환기 / 기록

    /// <summary>입력이 바뀔 때마다 실시간 변환.</summary>
    private void OnInputTextChanged(object sender, TextChangedEventArgs e) => RefreshLivePreview();

    /// <summary>예시 문장을 입력창에 넣는다.</summary>
    private void OnInsertSampleClick(object sender, RoutedEventArgs e)
    {
        InputTextBox.Text = "안녕하세요(ㅗ디ㅣㅐ";
        CopyStatusText.Text = "예시를 넣었습니다. 위의 마지막 구간만 변환 옵션을 켜고 끄며 차이를 확인해 보세요.";
    }

    /// <summary>입력창을 비운다.</summary>
    private void OnClearInputClick(object sender, RoutedEventArgs e)
    {
        InputTextBox.Clear();
        CopyStatusText.Text = "입력과 동시에 실시간으로 변환됩니다. (예: dkssudgktpdy)";
    }

    /// <summary>변환 결과를 클립보드에 복사하고 기록에 남긴다.</summary>
    private void OnCopyOutputClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(OutputTextBox.Text))
        {
            CopyStatusText.Text = "복사할 변환 결과가 없습니다.";
            return;
        }

        System.Windows.Clipboard.SetText(OutputTextBox.Text);
        CopyStatusText.Text = "변환 결과를 클립보드에 복사했습니다.";
        AddHistory(InputTextBox.Text, OutputTextBox.Text, DirectionLabelText.Text, _settings.SmartTailOnly);
    }

    /// <summary>변환 기록을 모두 지운다.</summary>
    private void OnClearHistoryClick(object sender, RoutedEventArgs e)
    {
        _history.Clear();
        EmptyHistoryText.Visibility = Visibility.Visible;
        HistoryListBox.Visibility = Visibility.Collapsed;
    }

    /// <summary>기록 항목을 더블클릭하면 변환 결과를 클립보드에 복사한다.</summary>
    private void OnHistoryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (HistoryListBox.SelectedItem is ConversionRecord record)
        {
            System.Windows.Clipboard.SetText(record.ConvertedText);
            CopyStatusText.Text = $"기록에서 '{record.ConvertedText}'를 클립보드에 복사했습니다.";
        }
    }

    #endregion
}
