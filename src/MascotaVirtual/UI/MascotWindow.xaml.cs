using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MascotaVirtual.Models;
using MascotaVirtual.Services;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfMenuItem = System.Windows.Controls.MenuItem;

namespace MascotaVirtual.UI;

public partial class MascotWindow : Window
{
    private readonly SpriteAnimationEngine _engine;
    private readonly SettingsService _settings;

    private bool _isDragging;
    private System.Windows.Point _dragStartMouse;
    private double _dragStartLeft;
    private double _dragStartTop;
    private bool _dragMoved;

    public event Action? MascotClicked;
    public event Action? StartupSuggestionsRequested;
    public event Action? MusicPanelRequested;
    public event Action<MusicProvider>? OpenMusicProviderRequested;
    public event Action<string>? SwitchCharacterRequested;
    public event Action<DialogTheme>? ThemeSelected;
    public event Action? PlayTrickRequested;
    public event Action? AlwaysOnTopToggled;
    public event Action? AssertTopmostRequested;
    public event Action? SettingsRequested;
    public event Action? HideRequested;
    public event Action? ExitRequested;
    public event Action? PositionChanged;

    public MascotWindow(SpriteAnimationEngine engine, SettingsService settings)
    {
        InitializeComponent();
        _engine = engine;
        _settings = settings;

        _engine.AttachHost(SpriteHost);

        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        MouseRightButtonUp += OnMouseRightButtonUp;
        Deactivated += (_, _) => AssertTopmostRequested?.Invoke();
    }

    public void ApplyCharacterScale(CharacterPack pack)
    {
        double scale = Math.Clamp(_settings.Current.Scale, 0.75, 2.25);
        SpriteHost.LayoutTransform = new ScaleTransform(scale, scale);
        UpdateLayout();
    }

    public void RestoreOrPlaceDefaultPosition()
    {
        var workArea = SystemParameters.WorkArea;
        if (_settings.Current.WindowLeft.HasValue && _settings.Current.WindowTop.HasValue)
        {
            double left = Math.Clamp(_settings.Current.WindowLeft.Value, workArea.Left, Math.Max(workArea.Left, workArea.Right - 180));
            double top = Math.Clamp(_settings.Current.WindowTop.Value, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - 160));
            Left = left;
            Top = top;
        }
        else
        {
            Left = workArea.Right - 220;
            Top = workArea.Bottom - 200;
        }
    }

    public void RebuildContextMenu(IReadOnlyList<CharacterPack> characters, CharacterPack? current)
    {
        var menu = new WpfContextMenu();

        var talkItem = new WpfMenuItem { Header = "💬 Hablar / Abrir globo" };
        talkItem.Click += (_, _) => MascotClicked?.Invoke();
        menu.Items.Add(talkItem);

        var startupItem = new WpfMenuItem { Header = "🚀 Sugerencias de inicio" };
        startupItem.Click += (_, _) => StartupSuggestionsRequested?.Invoke();
        menu.Items.Add(startupItem);

        var musicMenu = new WpfMenuItem { Header = "🎵 Música" };
        var openMusicPanel = new WpfMenuItem { Header = "Abrir panel y sugerencias de música" };
        openMusicPanel.Click += (_, _) => MusicPanelRequested?.Invoke();
        musicMenu.Items.Add(openMusicPanel);
        musicMenu.Items.Add(new Separator());
        foreach (var provider in new[] { MusicProvider.Spotify, MusicProvider.AppleMusic, MusicProvider.YouTubeMusic })
        {
            var p = provider;
            var pItem = new WpfMenuItem { Header = $"Abrir {MusicService.GetProviderDisplayName(p)}" };
            pItem.Click += (_, _) => OpenMusicProviderRequested?.Invoke(p);
            musicMenu.Items.Add(pItem);
        }
        menu.Items.Add(musicMenu);

        var trickItem = new WpfMenuItem { Header = "✨ Hacer truco / animación" };
        trickItem.Click += (_, _) => PlayTrickRequested?.Invoke();
        menu.Items.Add(trickItem);

        menu.Items.Add(new Separator());

        var charMenu = new WpfMenuItem { Header = "🎭 Cambiar personaje" };
        foreach (var ch in characters)
        {
            var name = ch.Name;
            var item = new WpfMenuItem
            {
                Header = ch.DisplayName,
                IsChecked = current is not null && ch.Name.Equals(current.Name, StringComparison.OrdinalIgnoreCase)
            };
            item.Click += (_, _) => SwitchCharacterRequested?.Invoke(name);
            charMenu.Items.Add(item);
        }
        menu.Items.Add(charMenu);

        var themeMenu = new WpfMenuItem { Header = "🎨 Estilo del globo" };
        foreach (DialogTheme t in Enum.GetValues<DialogTheme>())
        {
            var theme = t;
            var tItem = new WpfMenuItem
            {
                Header = SpeechBubbleWindow.GetThemeDisplayName(theme),
                IsChecked = _settings.Current.BubbleTheme == theme
            };
            tItem.Click += (_, _) => ThemeSelected?.Invoke(theme);
            themeMenu.Items.Add(tItem);
        }
        menu.Items.Add(themeMenu);

        var settingsItem = new WpfMenuItem { Header = "⚙️ Configuración..." };
        settingsItem.Click += (_, _) => SettingsRequested?.Invoke();
        menu.Items.Add(settingsItem);

        var topmostItem = new WpfMenuItem
        {
            Header = "📌 Siempre encima de otras apps",
            IsChecked = _settings.Current.AlwaysOnTop
        };
        topmostItem.Click += (_, _) => AlwaysOnTopToggled?.Invoke();
        menu.Items.Add(topmostItem);

        var hideItem = new WpfMenuItem { Header = "🙈 Ocultar a la bandeja" };
        hideItem.Click += (_, _) => HideRequested?.Invoke();
        menu.Items.Add(hideItem);

        menu.Items.Add(new Separator());

        var exitItem = new WpfMenuItem { Header = "❌ Salir" };
        exitItem.Click += (_, _) => ExitRequested?.Invoke();
        menu.Items.Add(exitItem);

        ContextMenu = menu;
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            MascotClicked?.Invoke();
            return;
        }

        _isDragging = true;
        _dragMoved = false;
        _dragStartMouse = PointToScreen(e.GetPosition(this));
        _dragStartLeft = Left;
        _dragStartTop = Top;
        CaptureMouse();
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging) return;

        var currentScreen = PointToScreen(e.GetPosition(this));
        double dx = currentScreen.X - _dragStartMouse.X;
        double dy = currentScreen.Y - _dragStartMouse.Y;

        if (Math.Abs(dx) > 4 || Math.Abs(dy) > 4)
        {
            _dragMoved = true;
        }

        var workArea = SystemParameters.WorkArea;
        double maxLeft = Math.Max(workArea.Left, workArea.Right - ActualWidth);
        double maxTop = Math.Max(workArea.Top, workArea.Bottom - ActualHeight);

        Left = Math.Clamp(_dragStartLeft + dx, workArea.Left, maxLeft);
        Top = Math.Clamp(_dragStartTop + dy, workArea.Top, maxTop);
        PositionChanged?.Invoke();
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        ReleaseMouseCapture();

        if (_dragMoved)
        {
            _settings.Current.WindowLeft = Left;
            _settings.Current.WindowTop = Top;
            _settings.Save();
            PositionChanged?.Invoke();
        }
        else
        {
            MascotClicked?.Invoke();
        }
    }

    private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        // Let ContextMenu open naturally.
    }
}
