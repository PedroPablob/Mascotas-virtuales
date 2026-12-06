using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using MascotaVirtual.Models;
using Forms = System.Windows.Forms;

namespace MascotaVirtual.Services;

public sealed record ForegroundAppInfo(string ProcessName, string DisplayName, string ExecutablePath);
public sealed record InstalledAppEntry(string Name, string LaunchTarget, bool IsAppsFolder);
public sealed record ResolvedLaunchTarget(string Target, bool IsAppsFolder, string MatchedName);

public sealed class SystemHelperService
{
    private static readonly HashSet<string> IgnoredSystemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer",
        "SearchHost",
        "ShellExperienceHost",
        "StartMenuExperienceHost",
        "LockApp",
        "ApplicationFrameHost",
        "TextInputHost",
        "dwm",
        "svchost",
        "csrss",
        "winlogon",
        "taskmgr",
        "Idle",
        "System",
        "MascotaVirtual",
        "dotnet"
    };

    private static readonly Dictionary<string, string[]> AppAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = new[] { "Google Chrome", "chrome" },
        ["google chrome"] = new[] { "Google Chrome", "chrome" },
        ["edge"] = new[] { "Microsoft Edge", "msedge" },
        ["opera"] = new[] { "Navegador Opera", "Opera", "opera" },
        ["brave"] = new[] { "Brave", "brave" },
        ["firefox"] = new[] { "Mozilla Firefox", "firefox" },
        ["vscode"] = new[] { "Visual Studio Code", "code" },
        ["code"] = new[] { "Visual Studio Code", "code" },
        ["visual studio code"] = new[] { "Visual Studio Code", "code" },
        ["discord"] = new[] { "Discord" },
        ["spotify"] = new[] { "Spotify" },
        ["whatsapp"] = new[] { "WhatsApp" },
        ["notepad"] = new[] { "Bloc de notas", "notepad.exe" },
        ["bloc de notas"] = new[] { "Bloc de notas", "notepad.exe" },
        ["calculadora"] = new[] { "Calculadora", "Calculator", "calc.exe" },
        ["calc"] = new[] { "Calculadora", "Calculator", "calc.exe" },
        ["terminal"] = new[] { "Terminal", "Windows Terminal", "wt.exe", "cmd.exe" },
        ["cmd"] = new[] { "cmd.exe" },
        ["powershell"] = new[] { "powershell.exe" },
        ["paint"] = new[] { "Paint", "mspaint.exe" },
        ["word"] = new[] { "Word", "winword" },
        ["excel"] = new[] { "Excel", "excel" },
        ["powerpoint"] = new[] { "PowerPoint", "powerpnt" },
        ["outlook"] = new[] { "Outlook", "olk", "outlook" },
        ["steam"] = new[] { "Steam", "steam" },
        ["itunes"] = new[] { "Apple Music", "iTunes" },
        ["apple music"] = new[] { "Apple Music", "iTunes" },
        ["configuracion"] = new[] { "ms-settings:" },
        ["configuración"] = new[] { "ms-settings:" },
        ["ajustes"] = new[] { "ms-settings:" },
        ["fotos"] = new[] { "Fotos", "Photos" },
        ["explorador"] = new[] { "explorer.exe" }
    };

    private static readonly string[] BuiltInWindowsExes =
    [
        "notepad.exe",
        "calc.exe",
        "mspaint.exe",
        "cmd.exe",
        "wt.exe",
        "explorer.exe",
        "powershell.exe"
    ];

    private List<(string Name, string ShortcutPath)>? _startMenuCache;
    private List<InstalledAppEntry>? _installedAppsCache;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int pquns);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNoTopmost = new(-2);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;

    private const int QunsBusy = 2;
    private const int QunsRunningD3dFullScreen = 3;
    private const int QunsPresentationMode = 4;

    private const uint KeyeventfExtendedKey = 0x0001;
    private const uint KeyeventfKeyUp = 0x0002;

    public bool IsFullscreenOrBusy()
    {
        try
        {
            if (SHQueryUserNotificationState(out int state) == 0)
            {
                return state == QunsBusy || state == QunsRunningD3dFullScreen || state == QunsPresentationMode;
            }
        }
        catch
        {
            // Ignore.
        }
        return false;
    }

    public ForegroundAppInfo? GetForegroundAppInfo()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return null;

            _ = GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return null;

            using var proc = Process.GetProcessById((int)pid);
            var procName = proc.ProcessName;
            if (string.IsNullOrWhiteSpace(procName) || IgnoredSystemProcesses.Contains(procName))
                return null;

            string exePath = string.Empty;
            string displayName = NormalizeFriendlyName(procName);

            try
            {
                exePath = proc.MainModule?.FileName ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    var info = FileVersionInfo.GetVersionInfo(exePath);
                    if (!string.IsNullOrWhiteSpace(info.FileDescription) &&
                        info.FileDescription.Length <= 42)
                    {
                        displayName = info.FileDescription.Trim();
                    }
                    else if (!string.IsNullOrWhiteSpace(info.ProductName) &&
                             info.ProductName.Length <= 42)
                    {
                        displayName = info.ProductName.Trim();
                    }
                }
            }
            catch
            {
                // Protected processes deny MainModule; process name is still usable.
            }

            return new ForegroundAppInfo(procName, displayName, exePath);
        }
        catch
        {
            return null;
        }
    }

    public bool IsProcessRunning(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        try
        {
            var clean = Path.GetFileNameWithoutExtension(processName);
            return Process.GetProcessesByName(clean).Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public bool LaunchTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return false;

        try
        {
            if (target.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", target) { UseShellExecute = true });
                return true;
            }

            if (Uri.TryCreate(target, UriKind.Absolute, out var uri) &&
                (uri.Scheme is "http" or "https" or "spotify" or "ms-windows-store" or "ms-settings" or "shell" or "steam" or "discord" or "calculator"))
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }

            if (File.Exists(target))
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }

            return LaunchAppByName(target);
        }
        catch
        {
            return false;
        }
    }

    public bool LaunchAppByName(string query, IEnumerable<AppUsageRecord>? learnedApps = null)
    {
        var resolved = ResolveAppLaunchTarget(query, learnedApps);
        if (resolved is null) return false;

        try
        {
            if (resolved.IsAppsFolder)
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{resolved.Target}")
                {
                    UseShellExecute = true
                });
                return true;
            }

            Process.Start(new ProcessStartInfo(resolved.Target) { UseShellExecute = true });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public ResolvedLaunchTarget? ResolveAppLaunchTarget(string query, IEnumerable<AppUsageRecord>? learnedApps = null)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;
        string trimmed = query.Trim().Trim('"', '\'');

        // 1. Direct file or supported URI
        if (File.Exists(trimmed))
            return new ResolvedLaunchTarget(trimmed, false, Path.GetFileNameWithoutExtension(trimmed));

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https" or "spotify" or "ms-windows-store" or "ms-settings" or "steam")
        {
            return new ResolvedLaunchTarget(trimmed, false, trimmed);
        }

        // Expand alias search terms
        var searchTerms = new List<string> { trimmed };
        if (AppAliases.TryGetValue(trimmed, out var aliasCandidates))
        {
            foreach (var alias in aliasCandidates)
            {
                if (alias.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase))
                    return new ResolvedLaunchTarget(alias, false, trimmed);
                if (!searchTerms.Contains(alias, StringComparer.OrdinalIgnoreCase))
                    searchTerms.Add(alias);
            }
        }

        // 2. Learned apps with verified ExecutablePath
        if (learnedApps is not null)
        {
            foreach (var term in searchTerms)
            {
                var learned = learnedApps.FirstOrDefault(a =>
                    !string.IsNullOrWhiteSpace(a.ExecutablePath) &&
                    File.Exists(a.ExecutablePath) &&
                    (a.DisplayName.Equals(term, StringComparison.OrdinalIgnoreCase) ||
                     a.ProcessName.Equals(term, StringComparison.OrdinalIgnoreCase) ||
                     a.DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase)));
                if (learned is not null)
                {
                    return new ResolvedLaunchTarget(learned.ExecutablePath, false, learned.DisplayName);
                }
            }
        }

        // 3. Installed Windows apps (shell:AppsFolder + Start Menu + Desktop + Registry App Paths + Steam)
        var installed = DiscoverAllInstalledApps();
        foreach (var term in searchTerms)
        {
            var exact = installed
                .Where(a => a.Name.Equals(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(a => a.IsAppsFolder)
                .FirstOrDefault();
            if (exact is not null)
                return new ResolvedLaunchTarget(exact.LaunchTarget, exact.IsAppsFolder, exact.Name);
        }

        foreach (var term in searchTerms)
        {
            var startsWith = installed
                .Where(a => a.Name.StartsWith(term, StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a.Name.Length)
                .ThenByDescending(a => a.IsAppsFolder)
                .FirstOrDefault();
            if (startsWith is not null)
                return new ResolvedLaunchTarget(startsWith.LaunchTarget, startsWith.IsAppsFolder, startsWith.Name);
        }

        foreach (var term in searchTerms)
        {
            if (term.Length < 2) continue;
            var contains = installed
                .Where(a => a.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderBy(a => a.Name.Length)
                .ThenByDescending(a => a.IsAppsFolder)
                .FirstOrDefault();
            if (contains is not null)
                return new ResolvedLaunchTarget(contains.LaunchTarget, contains.IsAppsFolder, contains.Name);
        }

        // 4. Built-in Windows executables
        foreach (var term in searchTerms)
        {
            var exeMatch = BuiltInWindowsExes.FirstOrDefault(e =>
                e.Equals(term, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileNameWithoutExtension(e).Equals(term, StringComparison.OrdinalIgnoreCase));
            if (exeMatch is not null)
                return new ResolvedLaunchTarget(exeMatch, false, exeMatch);
        }

        return null;
    }

    public IReadOnlyList<InstalledAppEntry> DiscoverAllInstalledApps()
    {
        if (_installedAppsCache is not null)
            return _installedAppsCache;

        var list = new List<InstalledAppEntry>();

        // 1. Windows 11 shell:AppsFolder (requires STA thread)
        list.AddRange(EnumerateAppsFolderStaSafe());

        // 2. Start Menu & Desktop shortcuts
        var shortcutRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        };

        foreach (var root in shortcutRoots.Where(r => !string.IsNullOrWhiteSpace(r) && Directory.Exists(r)))
        {
            try
            {
                foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    var name = Path.GetFileNameWithoutExtension(lnk);
                    if (ShouldSkipAppName(name)) continue;
                    list.Add(new InstalledAppEntry(name, lnk, IsAppsFolder: false));
                }
            }
            catch
            {
                // Ignore restricted directories.
            }
        }

        // 3. Registry App Paths (HKLM & HKCU)
        AddRegistryAppPaths(Registry.LocalMachine, list);
        AddRegistryAppPaths(Registry.CurrentUser, list);

        // 4. Steam explicit registry lookup fallback
        try
        {
            using var steamKey = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var steamExe = steamKey?.GetValue("SteamExe")?.ToString()?.Replace('/', '\\');
            if (!string.IsNullOrWhiteSpace(steamExe) && File.Exists(steamExe))
            {
                list.Add(new InstalledAppEntry("Steam", steamExe, IsAppsFolder: false));
            }
        }
        catch
        {
            // Ignore.
        }

        _installedAppsCache = list
            .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.IsAppsFolder).First())
            .OrderBy(a => a.Name)
            .ToList();

        return _installedAppsCache;
    }

    private static List<InstalledAppEntry> EnumerateAppsFolderStaSafe()
    {
        var results = new List<InstalledAppEntry>();

        void EnumerateCore()
        {
            try
            {
                var shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType is null) return;
                dynamic? shell = Activator.CreateInstance(shellType);
                if (shell is null) return;
                dynamic? folder = shell.NameSpace("shell:AppsFolder");
                if (folder is null) return;

                foreach (dynamic item in folder.Items())
                {
                    try
                    {
                        string name = item.Name as string ?? string.Empty;
                        string path = item.Path as string ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path))
                            continue;
                        if (ShouldSkipAppName(name))
                            continue;
                        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                            continue;

                        results.Add(new InstalledAppEntry(name.Trim(), path, IsAppsFolder: true));
                    }
                    catch
                    {
                        // Skip malformed shell item.
                    }
                }
            }
            catch
            {
                // Ignore COM errors.
            }
        }

        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            EnumerateCore();
        }
        else
        {
            var thread = new Thread(EnumerateCore);
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join(4000);
        }

        return results;
    }

    private static void AddRegistryAppPaths(RegistryKey hive, List<InstalledAppEntry> list)
    {
        try
        {
            using var appPaths = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths");
            if (appPaths is null) return;

            foreach (var subKeyName in appPaths.GetSubKeyNames())
            {
                try
                {
                    using var sub = appPaths.OpenSubKey(subKeyName);
                    string? rawPath = sub?.GetValue(null)?.ToString()?.Trim().Trim('"');
                    if (string.IsNullOrWhiteSpace(rawPath) || !File.Exists(rawPath))
                        continue;

                    string name = Path.GetFileNameWithoutExtension(subKeyName);
                    if (string.IsNullOrWhiteSpace(name) || ShouldSkipAppName(name))
                        continue;

                    list.Add(new InstalledAppEntry(name, rawPath, IsAppsFolder: false));
                }
                catch
                {
                    // Ignore restricted key.
                }
            }
        }
        catch
        {
            // Ignore.
        }
    }

    private static bool ShouldSkipAppName(string name) =>
        name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Desinstalar", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Readme", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Support Center", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<(string Name, string ShortcutPath)> DiscoverStartMenuApps()
    {
        if (_startMenuCache is not null)
            return _startMenuCache;

        _startMenuCache = DiscoverAllInstalledApps()
            .Select(a => (a.Name, a.IsAppsFolder ? $"shell:AppsFolder\\{a.LaunchTarget}" : a.LaunchTarget))
            .ToList();

        return _startMenuCache;
    }

    public void SendVirtualKey(byte vk)
    {
        try
        {
            keybd_event(vk, 0, KeyeventfExtendedKey, UIntPtr.Zero);
            keybd_event(vk, 0, KeyeventfExtendedKey | KeyeventfKeyUp, UIntPtr.Zero);
        }
        catch
        {
            // Ignore.
        }
    }

    public void ApplyWindowTopmost(Window? window, bool alwaysOnTop)
    {
        if (window is null) return;
        try
        {
            window.Topmost = alwaysOnTop;
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetWindowPos(
                    hwnd,
                    alwaysOnTop ? HwndTopmost : HwndNoTopmost,
                    0, 0, 0, 0,
                    SwpNoMove | SwpNoSize | SwpNoActivate);
            }
        }
        catch
        {
            // Ignore Win32 errors if window handle is not yet created or closing.
        }
    }

    public bool CreateShortcut(
        string shortcutPath,
        string targetPath,
        string workingDirectory,
        string? iconPath,
        string description)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return false;

            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell is null) return false;

            var dir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = targetPath;
            shortcut.WorkingDirectory = workingDirectory;
            shortcut.Description = description;
            if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
            {
                shortcut.IconLocation = iconPath;
            }
            shortcut.Save();
            return File.Exists(shortcutPath);
        }
        catch
        {
            return false;
        }
    }

    public string GetSystemHealthSummary()
    {
        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var power = Forms.SystemInformation.PowerStatus;

        string batteryText = power.BatteryChargeStatus == Forms.BatteryChargeStatus.NoSystemBattery
            ? "PC de escritorio (sin batería)"
            : $"Batería: {Math.Round(power.BatteryLifePercent * 100)}%" +
              (power.PowerLineStatus == Forms.PowerLineStatus.Online ? " (conectada)" : " (en uso)");

        string memText = TryGetMemoryUsageText();
        return $"Tiempo encendido: {(int)uptime.TotalHours}h {uptime.Minutes}m\n{memText}\n{batteryText}";
    }

    private static string TryGetMemoryUsageText()
    {
        try
        {
            var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref status))
            {
                double totalGb = status.ullTotalPhys / (1024.0 * 1024 * 1024);
                double availGb = status.ullAvailPhys / (1024.0 * 1024 * 1024);
                double usedGb = totalGb - availGb;
                return $"RAM en uso: {status.dwMemoryLoad}% ({usedGb:F1} / {totalGb:F1} GB)";
            }
        }
        catch
        {
            // Ignore.
        }

        var procMem = Process.GetCurrentProcess().WorkingSet64 / (1024.0 * 1024.0);
        return $"Memoria de la mascota: {procMem:F0} MB";
    }

    private static string NormalizeFriendlyName(string procName)
    {
        return procName.ToLowerInvariant() switch
        {
            "msedge" => "Microsoft Edge",
            "chrome" => "Google Chrome",
            "firefox" => "Mozilla Firefox",
            "code" => "Visual Studio Code",
            "devenv" => "Visual Studio",
            "spotify" => "Spotify",
            "discord" => "Discord",
            "winword" => "Microsoft Word",
            "excel" => "Microsoft Excel",
            "powerpnt" => "PowerPoint",
            "olk" => "Outlook",
            "wt" => "Windows Terminal",
            "notepad" => "Bloc de notas",
            _ => char.ToUpperInvariant(procName[0]) + procName[1..]
        };
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
