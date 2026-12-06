using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MascotaVirtual.Models;
using MascotaVirtual.Services;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfFontFamily = System.Windows.Media.FontFamily;

namespace MascotaVirtual.UI;

public partial class SpeechBubbleWindow : Window
{
    private sealed record ThemePalette(
        WpfColor BodyBg,
        WpfColor OuterBorder,
        double BorderThicknessPx,
        double CornerRadiusPx,
        WpfBrush HeaderBg,
        WpfColor HeaderSubtitle,
        WpfColor FooterBg,
        WpfColor FooterBorder,
        WpfColor NowPlayingBg,
        WpfColor MessageFg,
        WpfColor MutedTextFg,
        WpfColor CardBg,
        WpfColor CardBorder,
        WpfColor PillBg,
        WpfColor PillFg,
        WpfColor PillBorder,
        WpfColor PrimaryBg,
        WpfColor PrimaryFg,
        WpfColor InputBg,
        WpfColor InputFg,
        WpfColor InputBorder,
        string FontFamilyName);

    private readonly SettingsService _settings;
    private readonly HabitTrackerService _habits;
    private readonly MusicService _music;
    private readonly SystemHelperService _systemHelper;

    private MusicProvider _selectedMusicProvider;
    private Window? _anchorWindow;
    private DialogTheme _currentTheme = DialogTheme.Office97;
    private BrainCardType _lastCardType = BrainCardType.None;
    private ThemePalette _palette = BuildPalette(DialogTheme.Office97);
    private string _currentCharacterName = "Clippy";
    private IReadOnlyList<CharacterPack> _availableCharacters = [];

    public event Func<string, Task>? CommandSubmitted;
    public event Action? MuteToggled;
    public event Action? AlwaysOnTopToggled;
    public event Action? ThemeCycleRequested;
    public event Action? QuickMenuRequested;
    public event Action? SettingsRequested;
    public event Action? StartupSuggestionsRequested;
    public event Action? MusicPanelRequested;
    public event Action? TimerPanelRequested;
    public event Action? CharacterPickerRequested;
    public event Action<TimeSpan, string>? TimerStarted;
    public event Action? TimerCancelled;
    public event Action<string>? SwitchCharacterRequested;

    public SpeechBubbleWindow(
        SettingsService settings,
        HabitTrackerService habits,
        MusicService music,
        SystemHelperService systemHelper)
    {
        InitializeComponent();
        _settings = settings;
        _habits = habits;
        _music = music;
        _systemHelper = systemHelper;
        _selectedMusicProvider = _settings.Current.PreferredMusicProvider;

        UpdateMuteIcon();
        UpdateTopmostIcon(_settings.Current.AlwaysOnTop);
        ApplyTheme(_settings.Current.BubbleTheme);
        SizeChanged += (_, _) => RepositionNearLastAnchor();
    }

    public static string GetThemeDisplayName(DialogTheme theme) => theme switch
    {
        DialogTheme.Office97 => "Office 97 (Clásico Crema)",
        DialogTheme.Windows98 => "Windows 98 / 2000 (Gris Clásico)",
        DialogTheme.WindowsXP => "Windows XP (Luna Azul)",
        DialogTheme.Bonzi2000 => "Retro Y2K Morado",
        DialogTheme.TerminalRetro => "Terminal Retro CRT (Verde)",
        _ => "Office 97"
    };

    public void ApplyTheme(DialogTheme theme)
    {
        _currentTheme = theme;
        _palette = BuildPalette(theme);

        OuterBorder.Background = new SolidColorBrush(_palette.BodyBg);
        OuterBorder.BorderBrush = new SolidColorBrush(_palette.OuterBorder);
        OuterBorder.BorderThickness = new Thickness(_palette.BorderThicknessPx);
        OuterBorder.CornerRadius = new CornerRadius(_palette.CornerRadiusPx);

        double innerRadius = Math.Max(0, _palette.CornerRadiusPx - 2);
        HeaderBorder.Background = _palette.HeaderBg;
        HeaderBorder.CornerRadius = new CornerRadius(innerRadius, innerRadius, 0, 0);
        CharacterBadgeText.Foreground = new SolidColorBrush(_palette.HeaderSubtitle);

        NowPlayingBar.Background = new SolidColorBrush(_palette.NowPlayingBg);
        NowPlayingBar.BorderBrush = new SolidColorBrush(_palette.FooterBorder);
        NowPlayingText.Foreground = new SolidColorBrush(_palette.MessageFg);
        PrevTrackBtn.Foreground = new SolidColorBrush(_palette.MessageFg);
        PlayPauseBtn.Foreground = new SolidColorBrush(_palette.MessageFg);
        NextTrackBtn.Foreground = new SolidColorBrush(_palette.MessageFg);

        ActiveTimerBar.Background = new SolidColorBrush(_palette.CardBg);
        ActiveTimerBar.BorderBrush = new SolidColorBrush(_palette.FooterBorder);
        ActiveTimerText.Foreground = new SolidColorBrush(_palette.MessageFg);
        CancelTimerBtn.Foreground = new SolidColorBrush(_palette.MutedTextFg);

        MessageText.Foreground = new SolidColorBrush(_palette.MessageFg);
        MessageText.FontFamily = new WpfFontFamily(_palette.FontFamilyName);

        InputBarBorder.Background = new SolidColorBrush(_palette.FooterBg);
        InputBarBorder.BorderBrush = new SolidColorBrush(_palette.FooterBorder);
        InputBarBorder.CornerRadius = new CornerRadius(0, 0, innerRadius, innerRadius);

        InputBox.Background = new SolidColorBrush(_palette.InputBg);
        InputBox.Foreground = new SolidColorBrush(_palette.InputFg);
        InputBox.CaretBrush = new SolidColorBrush(_palette.InputFg);
        InputBox.BorderBrush = new SolidColorBrush(_palette.InputBorder);
        InputBox.FontFamily = new WpfFontFamily(_palette.FontFamilyName);

        SendButton.Background = new SolidColorBrush(_palette.PrimaryBg);
        SendButton.Foreground = new SolidColorBrush(_palette.PrimaryFg);

        BubbleTail.Fill = new SolidColorBrush(_palette.FooterBg);
        BubbleTail.Stroke = new SolidColorBrush(_palette.OuterBorder);
        BubbleTail.StrokeThickness = _palette.BorderThicknessPx;

        ThemeButton.ToolTip = $"Estilo retro: {GetThemeDisplayName(theme)} (clic para cambiar)";

        // Re-render current card if visible so pills/borders match immediately
        if (CardHost.Visibility == Visibility.Visible && _lastCardType != BrainCardType.None)
        {
            RenderCard(_lastCardType);
        }
    }

    private static ThemePalette BuildPalette(DialogTheme theme) => theme switch
    {
        DialogTheme.Windows98 => new ThemePalette(
            BodyBg: WpfColor.FromRgb(0xD4, 0xD0, 0xC8),
            OuterBorder: WpfColor.FromRgb(0x40, 0x40, 0x40),
            BorderThicknessPx: 2.0,
            CornerRadiusPx: 2.0,
            HeaderBg: new LinearGradientBrush(
                WpfColor.FromRgb(0x0A, 0x24, 0x6A),
                WpfColor.FromRgb(0xA6, 0xCA, 0xF0),
                0),
            HeaderSubtitle: WpfColor.FromRgb(0xE0, 0xEC, 0xFF),
            FooterBg: WpfColor.FromRgb(0xC8, 0xC4, 0xBC),
            FooterBorder: WpfColor.FromRgb(0x80, 0x80, 0x80),
            NowPlayingBg: WpfColor.FromRgb(0xDF, 0xDC, 0xD5),
            MessageFg: WpfColor.FromRgb(0x00, 0x00, 0x00),
            MutedTextFg: WpfColor.FromRgb(0x3B, 0x3B, 0x3B),
            CardBg: WpfColor.FromRgb(0xDF, 0xDC, 0xD5),
            CardBorder: WpfColor.FromRgb(0x80, 0x80, 0x80),
            PillBg: WpfColor.FromRgb(0xE8, 0xE5, 0xDE),
            PillFg: WpfColor.FromRgb(0x00, 0x00, 0x00),
            PillBorder: WpfColor.FromRgb(0x7A, 0x7A, 0x7A),
            PrimaryBg: WpfColor.FromRgb(0x0A, 0x24, 0x6A),
            PrimaryFg: Colors.White,
            InputBg: Colors.White,
            InputFg: Colors.Black,
            InputBorder: WpfColor.FromRgb(0x69, 0x69, 0x69),
            FontFamilyName: "Tahoma"),

        DialogTheme.WindowsXP => new ThemePalette(
            BodyBg: WpfColor.FromRgb(0xFF, 0xFF, 0xF8),
            OuterBorder: WpfColor.FromRgb(0x00, 0x54, 0xE3),
            BorderThicknessPx: 2.0,
            CornerRadiusPx: 10.0,
            HeaderBg: new LinearGradientBrush(
                WpfColor.FromRgb(0x00, 0x58, 0xEE),
                WpfColor.FromRgb(0x3A, 0x93, 0xFF),
                90),
            HeaderSubtitle: WpfColor.FromRgb(0xD8, 0xEA, 0xFF),
            FooterBg: WpfColor.FromRgb(0xED, 0xF3, 0xFE),
            FooterBorder: WpfColor.FromRgb(0x9E, 0xBE, 0xF5),
            NowPlayingBg: WpfColor.FromRgb(0xE3, 0xEE, 0xFF),
            MessageFg: WpfColor.FromRgb(0x16, 0x24, 0x3D),
            MutedTextFg: WpfColor.FromRgb(0x45, 0x60, 0x8A),
            CardBg: WpfColor.FromRgb(0xF0, 0xF5, 0xFF),
            CardBorder: WpfColor.FromRgb(0x9E, 0xBE, 0xF5),
            PillBg: WpfColor.FromRgb(0xE1, 0xEC, 0xFF),
            PillFg: WpfColor.FromRgb(0x0B, 0x30, 0x70),
            PillBorder: WpfColor.FromRgb(0x7D, 0xA2, 0xCE),
            PrimaryBg: WpfColor.FromRgb(0x1E, 0x6E, 0xE8),
            PrimaryFg: Colors.White,
            InputBg: Colors.White,
            InputFg: WpfColor.FromRgb(0x16, 0x24, 0x3D),
            InputBorder: WpfColor.FromRgb(0x7F, 0x9D, 0xB9),
            FontFamilyName: "Tahoma"),

        DialogTheme.Bonzi2000 => new ThemePalette(
            BodyBg: WpfColor.FromRgb(0xFA, 0xF5, 0xFF),
            OuterBorder: WpfColor.FromRgb(0x4C, 0x1D, 0x95),
            BorderThicknessPx: 1.8,
            CornerRadiusPx: 12.0,
            HeaderBg: new LinearGradientBrush(
                WpfColor.FromRgb(0x5B, 0x2C, 0x91),
                WpfColor.FromRgb(0x8B, 0x5C, 0xF6),
                0),
            HeaderSubtitle: WpfColor.FromRgb(0xE9, 0xD5, 0xFF),
            FooterBg: WpfColor.FromRgb(0xF3, 0xE8, 0xFF),
            FooterBorder: WpfColor.FromRgb(0xC4, 0xB5, 0xFD),
            NowPlayingBg: WpfColor.FromRgb(0xED, 0xE9, 0xFE),
            MessageFg: WpfColor.FromRgb(0x2E, 0x10, 0x65),
            MutedTextFg: WpfColor.FromRgb(0x6B, 0x21, 0xA8),
            CardBg: WpfColor.FromRgb(0xF5, 0xEE, 0xFF),
            CardBorder: WpfColor.FromRgb(0xC4, 0xB5, 0xFD),
            PillBg: WpfColor.FromRgb(0xED, 0xE9, 0xFE),
            PillFg: WpfColor.FromRgb(0x3B, 0x07, 0x64),
            PillBorder: WpfColor.FromRgb(0xA7, 0x8B, 0xFA),
            PrimaryBg: WpfColor.FromRgb(0x6D, 0x28, 0xD9),
            PrimaryFg: Colors.White,
            InputBg: Colors.White,
            InputFg: WpfColor.FromRgb(0x2E, 0x10, 0x65),
            InputBorder: WpfColor.FromRgb(0xA7, 0x8B, 0xFA),
            FontFamilyName: "Segoe UI"),

        DialogTheme.TerminalRetro => new ThemePalette(
            BodyBg: WpfColor.FromRgb(0x0D, 0x15, 0x10),
            OuterBorder: WpfColor.FromRgb(0x33, 0xFF, 0x66),
            BorderThicknessPx: 1.8,
            CornerRadiusPx: 3.0,
            HeaderBg: new SolidColorBrush(WpfColor.FromRgb(0x10, 0x29, 0x18)),
            HeaderSubtitle: WpfColor.FromRgb(0x86, 0xEF, 0xAC),
            FooterBg: WpfColor.FromRgb(0x0A, 0x11, 0x0D),
            FooterBorder: WpfColor.FromRgb(0x26, 0xA6, 0x41),
            NowPlayingBg: WpfColor.FromRgb(0x13, 0x2B, 0x1B),
            MessageFg: WpfColor.FromRgb(0x5C, 0xFF, 0x8A),
            MutedTextFg: WpfColor.FromRgb(0x4A, 0xDE, 0x80),
            CardBg: WpfColor.FromRgb(0x10, 0x21, 0x16),
            CardBorder: WpfColor.FromRgb(0x26, 0xA6, 0x41),
            PillBg: WpfColor.FromRgb(0x13, 0x2B, 0x1B),
            PillFg: WpfColor.FromRgb(0x5C, 0xFF, 0x8A),
            PillBorder: WpfColor.FromRgb(0x26, 0xA6, 0x41),
            PrimaryBg: WpfColor.FromRgb(0x1B, 0x5E, 0x2E),
            PrimaryFg: WpfColor.FromRgb(0xCC, 0xFF, 0xD9),
            InputBg: WpfColor.FromRgb(0x07, 0x0D, 0x09),
            InputFg: WpfColor.FromRgb(0x5C, 0xFF, 0x8A),
            InputBorder: WpfColor.FromRgb(0x26, 0xA6, 0x41),
            FontFamilyName: "Consolas"),

        _ => new ThemePalette( // Office97
            BodyBg: WpfColor.FromRgb(0xFF, 0xFD, 0xF0),
            OuterBorder: WpfColor.FromRgb(0x46, 0x41, 0x33),
            BorderThicknessPx: 1.5,
            CornerRadiusPx: 12.0,
            HeaderBg: new SolidColorBrush(WpfColor.FromRgb(0x2C, 0x52, 0x8C)),
            HeaderSubtitle: WpfColor.FromRgb(0xC8, 0xDC, 0xFF),
            FooterBg: WpfColor.FromRgb(0xF5, 0xEE, 0xD2),
            FooterBorder: WpfColor.FromRgb(0xDD, 0xD3, 0xA6),
            NowPlayingBg: WpfColor.FromRgb(0xF2, 0xEB, 0xC9),
            MessageFg: WpfColor.FromRgb(0x22, 0x20, 0x19),
            MutedTextFg: WpfColor.FromRgb(0x69, 0x62, 0x4E),
            CardBg: WpfColor.FromRgb(0xF7, 0xF1, 0xD6),
            CardBorder: WpfColor.FromRgb(0xD2, 0xC6, 0x95),
            PillBg: WpfColor.FromRgb(0xEF, 0xE8, 0xC8),
            PillFg: WpfColor.FromRgb(0x2D, 0x2A, 0x22),
            PillBorder: WpfColor.FromRgb(0xB9, 0xAE, 0x7E),
            PrimaryBg: WpfColor.FromRgb(0x2C, 0x52, 0x8C),
            PrimaryFg: Colors.White,
            InputBg: Colors.White,
            InputFg: WpfColor.FromRgb(0x1F, 0x1D, 0x18),
            InputBorder: WpfColor.FromRgb(0xBF, 0xB4, 0x88),
            FontFamilyName: "Segoe UI")
    };

    public void SetCharactersList(IReadOnlyList<CharacterPack> characters)
    {
        _availableCharacters = characters;
        if (CardHost.Visibility == Visibility.Visible && _lastCardType == BrainCardType.CharacterPicker)
        {
            RenderCard(BrainCardType.CharacterPicker);
        }
    }

    public void UpdateActiveTimer(TimeSpan? remaining, string? label)
    {
        if (!remaining.HasValue || remaining.Value <= TimeSpan.Zero)
        {
            ActiveTimerBar.Visibility = Visibility.Collapsed;
            return;
        }

        var rem = remaining.Value;
        string clock = rem.TotalHours >= 1
            ? $"{(int)rem.TotalHours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}"
            : $"{rem.Minutes:D2}:{rem.Seconds:D2}";

        string title = string.IsNullOrWhiteSpace(label) ? "Temporizador" : label;
        ActiveTimerText.Text = $"⏱ {title} — {clock}";
        ActiveTimerBar.Visibility = Visibility.Visible;
    }

    public void UpdateCharacterHeader(CharacterPack pack)
    {
        _currentCharacterName = pack.Name;
        CharacterTitleText.Text = pack.DisplayName;
        CharacterBadgeText.Text = pack.IsCustom ? " • Personalizado" : " • Asistente";
    }

    public void UpdateMuteIcon()
    {
        MuteButton.Content = _settings.Current.EnableTts ? "🔊" : "🔇";
    }

    public void UpdateTopmostIcon(bool alwaysOnTop)
    {
        PinTopmostButton.Opacity = alwaysOnTop ? 1.0 : 0.45;
        PinTopmostButton.Background = alwaysOnTop
            ? new SolidColorBrush(WpfColor.FromArgb(0x88, 0xFF, 0xFF, 0xFF))
            : System.Windows.Media.Brushes.Transparent;
        PinTopmostButton.ToolTip = alwaysOnTop
            ? "Siempre encima: Activado (clic para desactivar)"
            : "Siempre encima: Desactivado (clic para activar)";
    }

    public void SetThinkingState(bool thinking)
    {
        if (thinking)
        {
            MessageText.Text = "Pensando...";
            CardHost.Visibility = Visibility.Collapsed;
            InputBox.IsEnabled = false;
            SendButton.IsEnabled = false;
            ShowAndAnchor();
        }
        else
        {
            InputBox.IsEnabled = true;
            SendButton.IsEnabled = true;
            InputBox.Focus();
        }
    }

    public void UpdateNowPlaying(NowPlayingInfo? info)
    {
        if (info is null || string.IsNullOrWhiteSpace(info.Title))
        {
            NowPlayingBar.Visibility = Visibility.Collapsed;
            return;
        }

        NowPlayingText.Text = $"♪ {info.DisplayText} ({info.SourceApp})";
        PlayPauseBtn.Content = info.IsPlaying ? "⏸" : "▶";
        NowPlayingBar.Visibility = Visibility.Visible;
    }

    public void ShowMessage(string message, BrainCardType card = BrainCardType.None)
    {
        MessageText.Text = message;
        RenderCard(card);
        ShowAndAnchor();
    }

    public void ShowAndAnchor(Window? anchor = null)
    {
        if (anchor is not null)
        {
            _anchorWindow = anchor;
        }

        if (!IsVisible)
        {
            Show();
        }

        UpdateLayout();
        RepositionNearLastAnchor();
    }

    public void RepositionNear(Window mascotWindow)
    {
        _anchorWindow = mascotWindow;
        RepositionNearLastAnchor();
    }

    private void RepositionNearLastAnchor()
    {
        if (_anchorWindow is null || !IsVisible) return;

        var workArea = SystemParameters.WorkArea;
        double bubbleW = ActualWidth > 0 ? ActualWidth : Width;
        double bubbleH = ActualHeight > 0 ? ActualHeight : 260;

        double targetLeft = _anchorWindow.Left + (_anchorWindow.ActualWidth * 0.6) - bubbleW + 30;
        double targetTop = _anchorWindow.Top - bubbleH + 4;

        if (targetTop < workArea.Top + 8)
        {
            targetTop = _anchorWindow.Top + _anchorWindow.ActualHeight + 4;
            BubbleTail.Visibility = Visibility.Collapsed;
        }
        else
        {
            BubbleTail.Visibility = Visibility.Visible;
        }

        Left = Math.Clamp(targetLeft, workArea.Left + 8, Math.Max(workArea.Left + 8, workArea.Right - bubbleW - 8));
        Top = Math.Clamp(targetTop, workArea.Top + 8, Math.Max(workArea.Top + 8, workArea.Bottom - bubbleH - 8));
    }

    private void RenderCard(BrainCardType card)
    {
        _lastCardType = card;
        CardHost.Child = null;
        CardHost.Visibility = Visibility.Collapsed;

        switch (card)
        {
            case BrainCardType.StartupSuggestions:
                CardHost.Child = BuildStartupSuggestionsCard();
                CardHost.Visibility = Visibility.Visible;
                break;

            case BrainCardType.MusicPanel:
                CardHost.Child = BuildMusicPanelCard();
                CardHost.Visibility = Visibility.Visible;
                break;

            case BrainCardType.QuickActions:
                CardHost.Child = BuildQuickActionsCard();
                CardHost.Visibility = Visibility.Visible;
                break;

            case BrainCardType.TimerPanel:
                CardHost.Child = BuildTimerPanelCard();
                CardHost.Visibility = Visibility.Visible;
                break;

            case BrainCardType.CharacterPicker:
                CardHost.Child = BuildCharacterPickerCard();
                CardHost.Visibility = Visibility.Visible;
                break;
        }
    }

    private Border CreateThemedCardContainer() => new()
    {
        Background = new SolidColorBrush(_palette.CardBg),
        BorderBrush = new SolidColorBrush(_palette.CardBorder),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(Math.Max(2, _palette.CornerRadiusPx - 3)),
        Padding = new Thickness(8)
    };

    private UIElement BuildQuickActionsCard()
    {
        var container = CreateThemedCardContainer();
        var root = new StackPanel();

        root.Children.Add(new TextBlock
        {
            Text = "Preguntas rápidas:",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(_palette.MutedTextFg),
            Margin = new Thickness(0, 0, 0, 4)
        });

        var questionsWrap = new WrapPanel();
        AddPill(questionsWrap, "😄 Cuéntame un chiste", () => _ = SubmitProgrammaticCommandAsync("cuéntame un chiste"));
        AddPill(questionsWrap, "💡 Dato curioso", () => _ = SubmitProgrammaticCommandAsync("Cuéntame un dato curioso e interesante en dos frases"));
        AddPill(questionsWrap, "🧠 Organiza mi día", () => _ = SubmitProgrammaticCommandAsync("Dame 3 consejos breves para organizar mi día de forma productiva"));
        AddPill(questionsWrap, "💻 Estado del PC", () => _ = SubmitProgrammaticCommandAsync("estado del pc"));
        root.Children.Add(questionsWrap);

        root.Children.Add(new TextBlock
        {
            Text = "Acciones rápidas:",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(_palette.MutedTextFg),
            Margin = new Thickness(0, 2, 0, 4)
        });

        var actionsWrap = new WrapPanel();
        int startupCount = _habits.GetStartupSuggestions(5).Count;
        string startupLabel = startupCount > 0 ? $"🚀 Apps de inicio ({startupCount})" : "🚀 Apps de inicio";
        AddPill(actionsWrap, startupLabel, () => StartupSuggestionsRequested?.Invoke());
        AddPill(actionsWrap, "🎵 Poner música", () => MusicPanelRequested?.Invoke());
        AddPill(actionsWrap, "⏱️ Temporizador", () => TimerPanelRequested?.Invoke());
        AddPill(actionsWrap, "🎭 Cambiar mascota", () => CharacterPickerRequested?.Invoke());
        root.Children.Add(actionsWrap);

        container.Child = root;
        return container;
    }

    private UIElement BuildTimerPanelCard()
    {
        var container = CreateThemedCardContainer();
        var stack = new StackPanel();

        stack.Children.Add(new TextBlock
        {
            Text = "Tiempos rápidos:",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(_palette.MutedTextFg),
            Margin = new Thickness(0, 0, 0, 4)
        });

        var presetsWrap = new WrapPanel();
        var presets = new (string Label, TimeSpan Duration, string TimerTitle)[]
        {
            ("30 seg", TimeSpan.FromSeconds(30), "Temporizador (30s)"),
            ("1 min", TimeSpan.FromMinutes(1), "Temporizador (1m)"),
            ("3 min", TimeSpan.FromMinutes(3), "Temporizador (3m)"),
            ("5 min", TimeSpan.FromMinutes(5), "Temporizador (5m)"),
            ("10 min", TimeSpan.FromMinutes(10), "Temporizador (10m)"),
            ("15 min", TimeSpan.FromMinutes(15), "Temporizador (15m)"),
            ("🍅 Pomodoro 25m", TimeSpan.FromMinutes(25), "Pomodoro"),
            ("1 hora", TimeSpan.FromHours(1), "Temporizador (1h)")
        };

        foreach (var (pLabel, pDur, pTitle) in presets)
        {
            var dur = pDur;
            var title = pTitle;
            AddPill(presetsWrap, pLabel, () => TimerStarted?.Invoke(dur, title));
        }
        stack.Children.Add(presetsWrap);

        stack.Children.Add(new TextBlock
        {
            Text = "Duración personalizada:",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(_palette.MutedTextFg),
            Margin = new Thickness(0, 2, 0, 4)
        });

        var customGrid = new Grid();
        customGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        customGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        customGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var numBox = new System.Windows.Controls.TextBox
        {
            Text = "3",
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12,
            Background = new SolidColorBrush(_palette.InputBg),
            Foreground = new SolidColorBrush(_palette.InputFg),
            BorderBrush = new SolidColorBrush(_palette.InputBorder),
            BorderThickness = new Thickness(1),
            VerticalContentAlignment = VerticalAlignment.Center
        };

        var unitCombo = new System.Windows.Controls.ComboBox
        {
            Margin = new Thickness(6, 0, 6, 0),
            FontSize = 12,
            SelectedIndex = 0
        };
        unitCombo.Items.Add("Minutos");
        unitCombo.Items.Add("Segundos");
        unitCombo.Items.Add("Horas");

        var startBtn = new System.Windows.Controls.Button
        {
            Content = "▶ Iniciar",
            Style = (Style)FindResource("PrimaryButton"),
            Background = new SolidColorBrush(_palette.PrimaryBg),
            Foreground = new SolidColorBrush(_palette.PrimaryFg)
        };

        void LaunchCustom()
        {
            if (!int.TryParse(numBox.Text.Trim(), out int val) || val <= 0)
            {
                MessageText.Text = "Escribe un número válido mayor a 0.";
                return;
            }

            TimeSpan dur = unitCombo.SelectedIndex switch
            {
                1 => TimeSpan.FromSeconds(val),
                2 => TimeSpan.FromHours(Math.Min(val, 24)),
                _ => TimeSpan.FromMinutes(Math.Min(val, 24 * 60))
            };
            string title = $"Temporizador ({AssistantBrainService.FormatDurationCompact(dur)})";
            TimerStarted?.Invoke(dur, title);
        }

        startBtn.Click += (_, _) => LaunchCustom();
        numBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                LaunchCustom();
            }
        };

        Grid.SetColumn(numBox, 0);
        Grid.SetColumn(unitCombo, 1);
        Grid.SetColumn(startBtn, 2);
        customGrid.Children.Add(numBox);
        customGrid.Children.Add(unitCombo);
        customGrid.Children.Add(startBtn);
        stack.Children.Add(customGrid);

        container.Child = stack;
        return container;
    }

    private UIElement BuildCharacterPickerCard()
    {
        var container = CreateThemedCardContainer();
        var stack = new StackPanel();

        stack.Children.Add(new TextBlock
        {
            Text = "Selecciona una mascota:",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(_palette.MutedTextFg),
            Margin = new Thickness(0, 0, 0, 5)
        });

        var wrap = new WrapPanel();
        foreach (var ch in _availableCharacters)
        {
            var pack = ch;
            bool isCurrent = pack.Name.Equals(_currentCharacterName, StringComparison.OrdinalIgnoreCase);
            var btn = CreateThemedPillButton(isCurrent ? $"✓ {pack.DisplayName}" : pack.DisplayName);
            btn.ToolTip = pack.Tagline;
            if (isCurrent)
            {
                btn.Background = new SolidColorBrush(_palette.PrimaryBg);
                btn.Foreground = new SolidColorBrush(_palette.PrimaryFg);
            }
            btn.Click += (_, _) => SwitchCharacterRequested?.Invoke(pack.Name);
            wrap.Children.Add(btn);
        }
        stack.Children.Add(wrap);

        container.Child = stack;
        return container;
    }

    private UIElement BuildStartupSuggestionsCard()
    {
        var container = CreateThemedCardContainer();
        var stack = new StackPanel();
        var suggestions = _habits.GetStartupSuggestions(5);

        if (suggestions.Count == 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "Todas tus apps frecuentes ya están abiertas o aún no hay datos nuevos.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Foreground = new SolidColorBrush(_palette.MutedTextFg)
            });
            container.Child = stack;
            return container;
        }

        var checkItems = new List<(System.Windows.Controls.CheckBox Box, StartupAppSuggestion Item)>();

        foreach (var item in suggestions)
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cb = new System.Windows.Controls.CheckBox
            {
                IsChecked = true,
                VerticalContentAlignment = VerticalAlignment.Center
            };

            var labelStack = new StackPanel();
            labelStack.Children.Add(new TextBlock
            {
                Text = item.DisplayName,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.2,
                Foreground = new SolidColorBrush(_palette.MessageFg)
            });
            labelStack.Children.Add(new TextBlock
            {
                Text = item.ReasonBadge,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(_palette.MutedTextFg)
            });
            cb.Content = labelStack;

            var ignoreBtn = new System.Windows.Controls.Button
            {
                Content = "✕",
                ToolTip = "No volver a sugerir esta app",
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(_palette.MutedTextFg),
                Cursor = System.Windows.Input.Cursors.Hand,
                Padding = new Thickness(6, 2, 6, 2)
            };
            var procName = item.ProcessName;
            ignoreBtn.Click += (_, _) =>
            {
                _habits.SetAppIgnored(procName, true);
                RenderCard(BrainCardType.StartupSuggestions);
            };

            Grid.SetColumn(cb, 0);
            Grid.SetColumn(ignoreBtn, 1);
            row.Children.Add(cb);
            row.Children.Add(ignoreBtn);

            stack.Children.Add(row);
            checkItems.Add((cb, item));
        }

        var btnBar = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(0, 6, 0, 0)
        };

        var openSelBtn = new System.Windows.Controls.Button
        {
            Content = "Abrir seleccionadas",
            Style = (Style)FindResource("PrimaryButton"),
            Background = new SolidColorBrush(_palette.PrimaryBg),
            Foreground = new SolidColorBrush(_palette.PrimaryFg),
            Margin = new Thickness(0, 0, 6, 0)
        };
        openSelBtn.Click += (_, _) =>
        {
            int opened = 0;
            foreach (var (box, suggestion) in checkItems)
            {
                if (box.IsChecked == true && _systemHelper.LaunchTarget(suggestion.LaunchTarget))
                {
                    opened++;
                }
            }
            MessageText.Text = opened > 0
                ? $"¡Listo! Abrí {opened} {(opened == 1 ? "aplicación" : "aplicaciones")} para tu sesión."
                : "No pude abrir las aplicaciones seleccionadas.";
            CardHost.Visibility = Visibility.Collapsed;
        };

        var dismissBtn = CreateThemedPillButton("Ahora no");
        dismissBtn.Margin = new Thickness(0);
        dismissBtn.Click += (_, _) => CardHost.Visibility = Visibility.Collapsed;

        btnBar.Children.Add(openSelBtn);
        btnBar.Children.Add(dismissBtn);
        stack.Children.Add(btnBar);

        container.Child = stack;
        return container;
    }

    private UIElement BuildMusicPanelCard()
    {
        var suggestion = _habits.BuildMusicSuggestion();
        _selectedMusicProvider = suggestion.RecommendedProvider;

        var container = CreateThemedCardContainer();
        var stack = new StackPanel();

        stack.Children.Add(new TextBlock
        {
            Text = "Plataforma:",
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(_palette.MutedTextFg),
            Margin = new Thickness(0, 0, 0, 4)
        });

        var providerWrap = new WrapPanel();
        var providerButtons = new Dictionary<MusicProvider, System.Windows.Controls.Button>();

        void RefreshProviderStyles()
        {
            foreach (var (prov, btn) in providerButtons)
            {
                bool active = prov == _selectedMusicProvider;
                btn.Background = active
                    ? new SolidColorBrush(_palette.PrimaryBg)
                    : new SolidColorBrush(_palette.PillBg);
                btn.Foreground = active
                    ? new SolidColorBrush(_palette.PrimaryFg)
                    : new SolidColorBrush(_palette.PillFg);
            }
        }

        foreach (var prov in new[] { MusicProvider.Spotify, MusicProvider.AppleMusic, MusicProvider.YouTubeMusic })
        {
            var p = prov;
            var btn = CreateThemedPillButton(MusicService.GetProviderDisplayName(p));
            btn.Click += (_, _) =>
            {
                _selectedMusicProvider = p;
                _settings.Current.PreferredMusicProvider = p;
                _settings.Save();
                RefreshProviderStyles();
            };
            providerButtons[p] = btn;
            providerWrap.Children.Add(btn);
        }
        RefreshProviderStyles();
        stack.Children.Add(providerWrap);

        var searchGrid = new Grid { Margin = new Thickness(0, 2, 0, 6) };
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var queryBox = new System.Windows.Controls.TextBox
        {
            Padding = new Thickness(6, 4, 6, 4),
            FontSize = 12,
            Background = new SolidColorBrush(_palette.InputBg),
            Foreground = new SolidColorBrush(_palette.InputFg),
            BorderBrush = new SolidColorBrush(_palette.InputBorder),
            BorderThickness = new Thickness(1)
        };
        var playCustomBtn = new System.Windows.Controls.Button
        {
            Content = "▶ Poner",
            Style = (Style)FindResource("PrimaryButton"),
            Background = new SolidColorBrush(_palette.PrimaryBg),
            Foreground = new SolidColorBrush(_palette.PrimaryFg),
            Margin = new Thickness(5, 0, 0, 0)
        };

        void LaunchFromQueryBox()
        {
            var q = queryBox.Text.Trim();
            var res = _music.PlayQuery(q, _selectedMusicProvider);
            MessageText.Text = res.Message;
        }

        playCustomBtn.Click += (_, _) => LaunchFromQueryBox();
        queryBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                LaunchFromQueryBox();
            }
        };

        Grid.SetColumn(queryBox, 0);
        Grid.SetColumn(playCustomBtn, 1);
        searchGrid.Children.Add(queryBox);
        searchGrid.Children.Add(playCustomBtn);
        stack.Children.Add(searchGrid);

        var moodWrap = new WrapPanel();
        foreach (var mood in suggestion.SuggestedMoods)
        {
            var q = mood.Query;
            AddPill(moodWrap, mood.Label, () =>
            {
                var res = _music.PlayQuery(q, _selectedMusicProvider);
                MessageText.Text = res.Message;
            });
        }
        stack.Children.Add(moodWrap);

        if (suggestion.RecentQueries.Count > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "Recientes:",
                FontSize = 10.5,
                Foreground = new SolidColorBrush(_palette.MutedTextFg),
                Margin = new Thickness(0, 2, 0, 3)
            });

            var recentWrap = new WrapPanel();
            foreach (var rq in suggestion.RecentQueries)
            {
                var q = rq;
                AddPill(recentWrap, $"↻ {q}", () =>
                {
                    var res = _music.PlayQuery(q, _selectedMusicProvider);
                    MessageText.Text = res.Message;
                });
            }
            stack.Children.Add(recentWrap);
        }

        container.Child = stack;
        return container;
    }

    private System.Windows.Controls.Button CreateThemedPillButton(string text) => new()
    {
        Content = text,
        Style = (Style)FindResource("PillButton"),
        Background = new SolidColorBrush(_palette.PillBg),
        Foreground = new SolidColorBrush(_palette.PillFg),
        BorderBrush = new SolidColorBrush(_palette.PillBorder),
        FontFamily = new WpfFontFamily(_palette.FontFamilyName)
    };

    private void AddPill(WrapPanel panel, string text, Action onClick)
    {
        var btn = CreateThemedPillButton(text);
        btn.Click += (_, _) => onClick();
        panel.Children.Add(btn);
    }

    private async Task SubmitProgrammaticCommandAsync(string command)
    {
        if (CommandSubmitted is not null)
        {
            await CommandSubmitted.Invoke(command);
        }
    }

    private async void SendButton_Click(object sender, RoutedEventArgs e) => await SubmitInputAsync();

    private async void InputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await SubmitInputAsync();
        }
    }

    private async Task SubmitInputAsync()
    {
        var text = InputBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        InputBox.Clear();
        if (CommandSubmitted is not null)
        {
            await CommandSubmitted.Invoke(text);
        }
    }

    private void HomeMenuButton_Click(object sender, RoutedEventArgs e) => QuickMenuRequested?.Invoke();
    private void ThemeButton_Click(object sender, RoutedEventArgs e) => ThemeCycleRequested?.Invoke();

    private void PinTopmostButton_Click(object sender, RoutedEventArgs e)
    {
        AlwaysOnTopToggled?.Invoke();
    }

    private void MuteButton_Click(object sender, RoutedEventArgs e)
    {
        MuteToggled?.Invoke();
        UpdateMuteIcon();
    }

    private void MusicHeaderButton_Click(object sender, RoutedEventArgs e) => MusicPanelRequested?.Invoke();
    private void SettingsHeaderButton_Click(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void CloseHeaderButton_Click(object sender, RoutedEventArgs e) => Hide();

    private async void PrevTrack_Click(object sender, RoutedEventArgs e) => await _music.PreviousTrackAsync();
    private async void PlayPause_Click(object sender, RoutedEventArgs e) => await _music.TogglePlayPauseAsync();
    private async void NextTrack_Click(object sender, RoutedEventArgs e) => await _music.NextTrackAsync();
    private void CancelTimer_Click(object sender, RoutedEventArgs e) => TimerCancelled?.Invoke();
}
