using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace ThreeDsDiscordPresence;

internal sealed class StatusForm : Form
{
    private readonly PresenceService _service;
    private readonly Label _discordValue;
    private readonly Label _threeDsValue;
    private readonly Label _gameValue;
    private readonly Label _titleIdValue;
    private readonly Label _sourceValue;
    private readonly Label _networkValue;
    private readonly TextBox _logBox;
    private readonly System.Windows.Forms.Timer _timer;
    private string _lastLog = "";
    private bool _allowClose;

    public event EventHandler? SettingsRequested;

    public StatusForm(PresenceService service)
    {
        _service = service;

        Text = "3DS Discord Presence - Stato";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(680, 640);
        MinimumSize = new Size(620, 520);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9F);
        BackColor = SystemColors.Window;
        ShowInTaskbar = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18),
            ColumnCount = 1,
            RowCount = 5
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var header = new Label
        {
            Text = "3DS Discord Presence",
            Font = new Font("Segoe UI Semibold", 18F),
            ForeColor = Color.FromArgb(88, 101, 242),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 0)
        };
        root.Controls.Add(header, 0, 0);

        var statusGroup = new GroupBox
        {
            Text = "Stato",
            AutoSize = true,
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            Margin = new Padding(0, 8, 0, 10)
        };

        var statusGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 6,
            Padding = new Padding(4, 4, 4, 4)
        };
        statusGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        statusGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        _discordValue = AddStatusRow(statusGrid, 0, "Discord");
        _threeDsValue = AddStatusRow(statusGrid, 1, "Nintendo 3DS");
        _gameValue = AddStatusRow(statusGrid, 2, "Gioco");
        _titleIdValue = AddStatusRow(statusGrid, 3, "Title ID");
        _sourceValue = AddStatusRow(statusGrid, 4, "Ultimo pacchetto da");
        _networkValue = AddStatusRow(statusGrid, 5, "Rete");

        statusGroup.Controls.Add(statusGrid);
        root.Controls.Add(statusGroup, 0, 1);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 8)
        };

        var settingsButton = new Button
        {
            Text = "Impostazioni",
            Width = 115,
            Height = 31,
            BackColor = Color.FromArgb(88, 101, 242),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 0, 8, 0)
        };
        settingsButton.FlatAppearance.BorderSize = 0;
        settingsButton.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        buttons.Controls.Add(settingsButton);

        var reconnectButton = new Button
        {
            Text = "Riconnetti Discord",
            Width = 145,
            Height = 31,
            Margin = new Padding(0, 0, 8, 0)
        };
        reconnectButton.Click += (_, _) => _service.RequestDiscordReconnect();
        buttons.Controls.Add(reconnectButton);

        var testButton = new Button
        {
            Text = "Test Minecraft (30 s)",
            Width = 155,
            Height = 31,
            Margin = new Padding(0, 0, 8, 0)
        };
        testButton.Click += (_, _) => _service.Simulate("00040000001B8700");
        buttons.Controls.Add(testButton);

        var logButton = new Button
        {
            Text = "Apri log",
            Width = 95,
            Height = 31,
            Margin = new Padding(0, 0, 8, 0)
        };
        logButton.Click += (_, _) => OpenLog();
        buttons.Controls.Add(logButton);

        var hideButton = new Button
        {
            Text = "Nascondi",
            Width = 95,
            Height = 31,
            DialogResult = DialogResult.Cancel
        };
        hideButton.Click += (_, _) => Hide();
        buttons.Controls.Add(hideButton);

        root.Controls.Add(buttons, 0, 2);

        var logLabel = new Label
        {
            Text = "Log",
            Font = new Font("Segoe UI Semibold", 9.5F),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };
        root.Controls.Add(logLabel, 0, 3);

        _logBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Dock = DockStyle.Fill,
            Font = new Font("Consolas", 8.5F),
            BackColor = Color.FromArgb(247, 247, 247),
            Margin = new Padding(0)
        };
        root.Controls.Add(_logBox, 0, 4);

        Controls.Add(root);

        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => RefreshStatus();
        Shown += (_, _) =>
        {
            RefreshStatus();
            _timer.Start();
        };
        FormClosed += (_, _) => _timer.Stop();
        FormClosing += OnFormClosing;
    }

    private static Label AddStatusRow(TableLayoutPanel grid, int row, string caption)
    {
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var captionLabel = new Label
        {
            Text = caption,
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(0, 4, 14, 4)
        };
        grid.Controls.Add(captionLabel, 0, row);

        var valueLabel = new Label
        {
            Text = "-",
            AutoSize = true,
            Margin = new Padding(0, 4, 0, 4)
        };
        grid.Controls.Add(valueLabel, 1, row);
        return valueLabel;
    }

    private void RefreshStatus()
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

        _discordValue.Text = snapshot.DiscordConnected
            ? "Connesso"
            : snapshot.DiscordStatus;
        _discordValue.ForeColor = snapshot.DiscordConnected
            ? Color.FromArgb(35, 165, 90)
            : Color.FromArgb(200, 100, 0);

        _threeDsValue.Text = snapshot.LastPacketUtc is { } lastPacket
            ? $"Connessa (ultimo pacchetto {lastPacket.ToLocalTime():HH:mm:ss})"
            : snapshot.UdpListening
                ? "In attesa di pacchetti..."
                : "Listener UDP non attivo";
        _threeDsValue.ForeColor = snapshot.LastPacketUtc is not null
            ? Color.FromArgb(35, 165, 90)
            : SystemColors.ControlText;

        _gameValue.Text = snapshot.PresenceActive
            ? $"{snapshot.GameName}{(snapshot.IsTest ? " (test)" : "")}"
            : "Nessun gioco rilevato";
        _titleIdValue.Text = snapshot.TitleId ?? "-";
        _sourceValue.Text = string.IsNullOrWhiteSpace(snapshot.LastSource) ? "-" : snapshot.LastSource;
        _networkValue.Text = $"UDP {snapshot.UdpPort} - Application ID: {(string.IsNullOrWhiteSpace(snapshot.ApplicationId) ? "non configurato" : snapshot.ApplicationId)}";

        var logText = string.Join(Environment.NewLine, snapshot.Log);
        if (!string.Equals(logText, _lastLog, StringComparison.Ordinal))
        {
            _lastLog = logText;
            _logBox.Text = logText;
            if (_logBox.TextLength > 0)
            {
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.ScrollToCaret();
            }
        }
    }

    private void OpenLog()
    {
        try
        {
            Directory.CreateDirectory(Settings.DataDirectory);
            if (!File.Exists(Settings.LogPath))
                File.WriteAllText(Settings.LogPath, string.Empty);

            Process.Start(new ProcessStartInfo(Settings.LogPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Impossibile aprire il log: {ex.Message}",
                "3DS Discord Presence",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose)
            return;

        e.Cancel = true;
        Hide();
    }

    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }
}
