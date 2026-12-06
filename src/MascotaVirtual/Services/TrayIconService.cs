using System.Drawing;
using System.IO;
using MascotaVirtual.Models;
using Forms = System.Windows.Forms;

namespace MascotaVirtual.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private Forms.ToolStripMenuItem? _alwaysOnTopItem;

    public event Action? ToggleMascotRequested;
    public event Action? ToggleAlwaysOnTopRequested;
    public event Action? OpenBubbleRequested;
    public event Action? ShowStartupSuggestionsRequested;
    public event Action? ShowMusicPanelRequested;
    public event Action? TogglePlayPauseRequested;
    public event Action? NextTrackRequested;
    public event Action<MusicProvider>? OpenMusicProviderRequested;
    public event Action<string>? SwitchCharacterRequested;
    public event Action? OpenSettingsRequested;
    public event Action? ExitRequested;

    public TrayIconService(IReadOnlyList<CharacterPack> characters, bool alwaysOnTop)
    {
        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = LoadAppIcon(),
            Text = "Mascota Virtual Windows",
            Visible = true,
            ContextMenuStrip = BuildMenu(characters, alwaysOnTop)
        };

        _notifyIcon.DoubleClick += (_, _) => OpenBubbleRequested?.Invoke();
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 7 && current is not null; i++)
            {
                var candidate = Path.Combine(current.FullName, "assets", "app.ico");
                if (File.Exists(candidate))
                {
                    return new Icon(candidate);
                }
                current = current.Parent;
            }
        }
        catch
        {
            // Ignore and use fallback system icon.
        }
        return SystemIcons.Information;
    }

    public void UpdateAlwaysOnTopState(bool alwaysOnTop)
    {
        if (_alwaysOnTopItem is not null)
        {
            _alwaysOnTopItem.Checked = alwaysOnTop;
        }
    }

    public void RebuildMenu(IReadOnlyList<CharacterPack> characters, bool alwaysOnTop)
    {
        var old = _notifyIcon.ContextMenuStrip;
        _notifyIcon.ContextMenuStrip = BuildMenu(characters, alwaysOnTop);
        old?.Dispose();
    }

    private Forms.ContextMenuStrip BuildMenu(IReadOnlyList<CharacterPack> characters, bool alwaysOnTop)
    {
        var menu = new Forms.ContextMenuStrip();

        menu.Items.Add("Hablar / Abrir globo", null, (_, _) => OpenBubbleRequested?.Invoke());
        menu.Items.Add("Mostrar / Ocultar mascota", null, (_, _) => ToggleMascotRequested?.Invoke());

        _alwaysOnTopItem = new Forms.ToolStripMenuItem("Siempre encima de otras apps")
        {
            Checked = alwaysOnTop
        };
        _alwaysOnTopItem.Click += (_, _) => ToggleAlwaysOnTopRequested?.Invoke();
        menu.Items.Add(_alwaysOnTopItem);

        menu.Items.Add("Sugerencias de inicio", null, (_, _) => ShowStartupSuggestionsRequested?.Invoke());
        menu.Items.Add(new Forms.ToolStripSeparator());

        var musicMenu = new Forms.ToolStripMenuItem("Música");
        musicMenu.DropDownItems.Add("Panel de música y sugerencias", null, (_, _) => ShowMusicPanelRequested?.Invoke());
        musicMenu.DropDownItems.Add("Reproducir / Pausar", null, (_, _) => TogglePlayPauseRequested?.Invoke());
        musicMenu.DropDownItems.Add("Siguiente canción", null, (_, _) => NextTrackRequested?.Invoke());
        musicMenu.DropDownItems.Add(new Forms.ToolStripSeparator());
        musicMenu.DropDownItems.Add("Abrir Spotify", null, (_, _) => OpenMusicProviderRequested?.Invoke(MusicProvider.Spotify));
        musicMenu.DropDownItems.Add("Abrir Apple Music", null, (_, _) => OpenMusicProviderRequested?.Invoke(MusicProvider.AppleMusic));
        musicMenu.DropDownItems.Add("Abrir YouTube Music", null, (_, _) => OpenMusicProviderRequested?.Invoke(MusicProvider.YouTubeMusic));
        menu.Items.Add(musicMenu);

        var charsMenu = new Forms.ToolStripMenuItem("Cambiar personaje");
        foreach (var ch in characters)
        {
            var name = ch.Name;
            charsMenu.DropDownItems.Add(ch.DisplayName, null, (_, _) => SwitchCharacterRequested?.Invoke(name));
        }
        menu.Items.Add(charsMenu);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Configuración...", null, (_, _) => OpenSettingsRequested?.Invoke());
        menu.Items.Add("Salir", null, (_, _) => ExitRequested?.Invoke());

        return menu;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
