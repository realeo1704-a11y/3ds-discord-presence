using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace ThreeDsDiscordPresence;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly PresenceService _service;
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _gameItem;
    private readonly System.Windows.Forms.Timer _timer;
    private Settings _settings;
    private StatusForm? _statusForm;
    private SettingsForm? _settingsForm;
    private System.Windows.Forms.Timer? _startupTimer;
    private bool _exiting;
    private bool _discordWasConnected;

    public TrayApplicationContext(Settings settings, bool startMinimized)
    {
        _settings = settings.Clone();
        _service = new PresenceService(_settings, new TitleDatabase());
        _service.Start();

        _statusItem = new ToolStripMenuItem("Discord: avvio...") { Enabled = false };
        _gameItem = new ToolStripMenuItem("3DS: in attesa") { Enabled = false };

        _tray = new NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = "3DS Discord Presence",
            Visible = true,
            ContextMenuStrip = BuildMenu()
        };
        _tray.DoubleClick += (_, _) => ShowStatus();

        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => UpdateTray();
        _timer.Start();
        UpdateTray();

        if (!startMinimized && !_settings.HasValidApplicationId)
        {
            _startupTimer = new System.Windows.Forms.Timer { Interval = 350 };
            _startupTimer.Tick += (_, _) =>
            {
                _startupTimer?.Stop();
                _startupTimer?.Dispose();
                _startupTimer = null;
                ShowSettings(firstRun: true);
            };
            _startupTimer.Start();
        }
        else if (!startMinimized)
        {
            ShowBalloon("3DS Discord Presence", "In esecuzione nella tray. Apri il menu per lo stato.");
        }
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();

        var title = new ToolStripMenuItem("3DS Discord Presence")
        {
            Enabled = false,
            Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold)
        };
        menu.Items.Add(title);
        menu.Items.Add(_statusItem);
        menu.Items.Add(_gameItem);
        menu.Items.Add(new ToolStripSeparator());

        var status = new ToolStripMenuItem("Stato e log...");
        status.Click += (_, _) => ShowStatus();
        menu.Items.Add(status);

        var settings = new ToolStripMenuItem("Impostazioni...");
        settings.Click += (_, _) => ShowSettings(firstRun: false);
        menu.Items.Add(settings);

        var simulate = new ToolStripMenuItem("Simula 3DS");
        simulate.DropDownItems.Add(CreateSimulationItem("Minecraft: New 3DS Edition", "00040000001B8700"));
        simulate.DropDownItems.Add(CreateSimulationItem("Pokémon X", "0004000000055D00"));
        simulate.DropDownItems.Add(CreateSimulationItem("Super Mario 3D Land", "0004000000053F00"));
        simulate.DropDownItems.Add(new ToolStripSeparator());
        simulate.DropDownItems.Add(CreateSimulationItem("Nessun gioco", null));
        menu.Items.Add(simulate);

        var reconnect = new ToolStripMenuItem("Riconnetti Discord");
        reconnect.Click += (_, _) =>
        {
            _service.RequestDiscordReconnect();
            ShowBalloon("3DS Discord Presence", "Riconnessione a Discord in corso...");
        };
        menu.Items.Add(reconnect);

        var openLog = new ToolStripMenuItem("Apri cartella log");
        openLog.Click += (_, _) => OpenLogFolder();
        menu.Items.Add(openLog);

        menu.Items.Add(new ToolStripSeparator());
        var exit = new ToolStripMenuItem("Esci");
        exit.Click += (_, _) => ExitApplication();
        menu.Items.Add(exit);

        menu.Opening += (_, _) => UpdateTray();
        return menu;
    }

    private ToolStripMenuItem CreateSimulationItem(string label, string? titleId)
    {
        var item = new ToolStripMenuItem(label);
        item.Click += (_, _) =>
        {
            _service.Simulate(titleId);
            ShowBalloon(
                "3DS Discord Presence",
                titleId is null ? "Test terminato." : $"Test avviato: {label} (30 secondi).");
        };
        return item;
    }

    private void UpdateTray()
    {
        PresenceSnapshot snapshot;
        try
        {
            snapshot = _service.GetSnapshot();
        }
        catch
        {
            return;
        }

        _statusItem.Text = snapshot.DiscordConnected
            ? "Discord: connesso"
            : $"Discord: {Shorten(snapshot.DiscordStatus, 55)}";

        _gameItem.Text = snapshot.PresenceActive
            ? $"3DS: {Shorten(snapshot.GameName ?? "gioco", 45)}{(snapshot.IsTest ? " (test)" : "")}"
            : "3DS: in attesa";

        var tooltip = snapshot.PresenceActive
            ? $"3DS: {snapshot.GameName}"
            : "3DS Discord Presence";
        if (tooltip.Length > 62)
            tooltip = tooltip[..62];
        _tray.Text = tooltip;

        if (snapshot.DiscordConnected && !_discordWasConnected)
        {
            _discordWasConnected = true;
            ShowBalloon("3DS Discord Presence", "Discord connesso.");
        }
        else if (!snapshot.DiscordConnected)
        {
            _discordWasConnected = false;
        }
    }

    private void ShowSettings(bool firstRun)
    {
        if (_settingsForm is { IsDisposed: false })
        {
            _settingsForm.Activate();
            return;
        }

        using var form = new SettingsForm(_settings, firstRun);
        _settingsForm = form;
        var result = form.ShowDialog();
        _settingsForm = null;

        if (result != DialogResult.OK)
        {
            if (firstRun)
                ShowBalloon("3DS Discord Presence", "Puoi configurare l'Application ID dal menu della tray.");
            return;
        }

        _settings = form.Settings.Clone();
        try
        {
            _settings.Save();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Impossibile salvare le impostazioni: {ex.Message}",
                "3DS Discord Presence",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        Autostart.SetEnabled(_settings.StartWithWindows);
        _service.UpdateSettings(_settings);
        UpdateTray();
        ShowBalloon("3DS Discord Presence", "Impostazioni salvate.");
    }

    private void ShowStatus()
    {
        if (_statusForm is { IsDisposed: false })
        {
            if (!_statusForm.Visible)
                _statusForm.Show();
            if (_statusForm.WindowState == FormWindowState.Minimized)
                _statusForm.WindowState = FormWindowState.Normal;
            _statusForm.Activate();
            return;
        }

        _statusForm = new StatusForm(_service);
        _statusForm.SettingsRequested += (_, _) => ShowSettings(firstRun: false);
        _statusForm.FormClosed += (_, _) => _statusForm = null;
        _statusForm.Show();
        _statusForm.Activate();
    }

    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(Settings.DataDirectory);
            if (!File.Exists(Settings.LogPath))
                File.WriteAllText(Settings.LogPath, string.Empty);

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{Settings.LogPath}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Impossibile aprire la cartella del log: {ex.Message}",
                "3DS Discord Presence",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void ShowBalloon(string title, string text)
    {
        try { _tray.ShowBalloonTip(2500, title, text, ToolTipIcon.Info); } catch { }
    }

    private static string Shorten(string value, int maxLength)
    {
        var singleLine = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length <= maxLength ? singleLine : singleLine[..maxLength];
    }

    private static Icon LoadTrayIcon()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("ThreeDsDiscordPresence.Assets.app.ico");
            if (stream is not null)
                return new Icon(stream);
        }
        catch
        {
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    private void ExitApplication()
    {
        if (_exiting)
            return;
        _exiting = true;
        _timer.Stop();
        _tray.Visible = false;
        _statusForm?.CloseForExit();
        _service.Stop();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Stop();
            _timer.Dispose();
            _startupTimer?.Stop();
            _startupTimer?.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            _statusForm?.CloseForExit();
            _service.Stop();
        }

        base.Dispose(disposing);
    }
}
