using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ThreeDsDiscordPresence;

internal sealed class SettingsForm : Form
{
    private static readonly Regex ApplicationIdPattern = new("^\\d{17,20}$", RegexOptions.Compiled);

    private readonly TextBox _applicationId;
    private readonly NumericUpDown _udpPort;
    private readonly NumericUpDown _timeout;
    private readonly CheckBox _autostart;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Settings Settings { get; private set; }

    public SettingsForm(Settings settings, bool firstRun)
    {
        Settings = settings.Clone();

        Text = firstRun ? "Benvenuto - 3DS Discord Presence" : "Impostazioni - 3DS Discord Presence";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9F);
        BackColor = SystemColors.Window;
        ClientSize = new Size(660, firstRun ? 700 : 560);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(22),
            ColumnCount = 1,
            GrowStyle = TableLayoutPanelGrowStyle.AddRows
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var header = new Label
        {
            Text = "3DS Discord Presence",
            Font = new Font("Segoe UI Semibold", 18F),
            ForeColor = Color.FromArgb(88, 101, 242),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2)
        };
        root.Controls.Add(header);

        var subtitle = CreateWrappingLabel(
            "Mostra su Discord il gioco che stai giocando sulla tua Nintendo 3DS.",
            9.5F,
            SystemColors.GrayText);
        subtitle.Margin = new Padding(0, 0, 0, 14);
        root.Controls.Add(subtitle);

        if (firstRun)
        {
            var intro = CreateWrappingLabel(
                "Per funzionare serve una piccola app Discord gratuita, creata da te.\n\n" +
                "1. Apri il Discord Developer Portal.\n" +
                "2. Clicca New Application e chiamala \"Nintendo 3DS\" (o il nome che preferisci).\n" +
                "3. Copia l'Application ID e incollalo qui sotto.\n\n" +
                "Non serve un bot e non devi inserire password o token del tuo account. " +
                "La 3DS non può impostare la presenza da sola: questo programma fa da ponte tra la console e Discord.",
                9F,
                SystemColors.ControlText);
            intro.Margin = new Padding(0, 0, 0, 12);
            root.Controls.Add(intro);
        }

        var applicationLabel = new Label
        {
            Text = "Application ID Discord",
            Font = new Font("Segoe UI Semibold", 9.5F),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 5)
        };
        root.Controls.Add(applicationLabel);

        _applicationId = new TextBox
        {
            Text = Settings.ApplicationId,
            Width = 400,
            Font = new Font("Consolas", 10F),
            Margin = new Padding(0, 0, 0, 5)
        };
        root.Controls.Add(_applicationId);

        var portalLink = new LinkLabel
        {
            Text = "Apri il Discord Developer Portal",
            AutoSize = true,
            LinkColor = Color.FromArgb(88, 101, 242),
            Margin = new Padding(0, 0, 0, 5)
        };
        portalLink.LinkClicked += (_, _) => OpenDeveloperPortal();
        root.Controls.Add(portalLink);

        var applicationHelp = CreateWrappingLabel(
            "Consiglio: chiama l'app \"Nintendo 3DS\". Il nome dell'app è quello che i tuoi amici vedranno nella riga \"Playing ...\"; il gioco compare nei dettagli.",
            8.5F,
            SystemColors.GrayText);
        applicationHelp.Margin = new Padding(0, 0, 0, 16);
        root.Controls.Add(applicationHelp);

        var networkLabel = new Label
        {
            Text = "Rete e tempi",
            Font = new Font("Segoe UI Semibold", 9.5F),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8)
        };
        root.Controls.Add(networkLabel);

        var numbers = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 6)
        };

        numbers.Controls.Add(new Label
        {
            Text = "Porta UDP:",
            AutoSize = true,
            Margin = new Padding(0, 6, 6, 0)
        });

        _udpPort = new NumericUpDown
        {
            Minimum = 1024,
            Maximum = 65535,
            Value = Math.Clamp(Settings.UdpPort, 1024, 65535),
            Width = 90,
            Margin = new Padding(0, 2, 22, 0)
        };
        numbers.Controls.Add(_udpPort);

        numbers.Controls.Add(new Label
        {
            Text = "Timeout 3DS (secondi):",
            AutoSize = true,
            Margin = new Padding(0, 6, 6, 0)
        });

        _timeout = new NumericUpDown
        {
            Minimum = 5,
            Maximum = 300,
            Value = Math.Clamp(Settings.TimeoutSeconds, 5, 300),
            Width = 70,
            Margin = new Padding(0, 2, 0, 0)
        };
        numbers.Controls.Add(_timeout);
        root.Controls.Add(numbers);

        var numbersHelp = CreateWrappingLabel(
            "Lascia la porta 5005 se non hai motivi per cambiarla. Il timeout è il tempo dopo il quale, se la 3DS non invia più dati, la presenza viene rimossa.",
            8.5F,
            SystemColors.GrayText);
        numbersHelp.Margin = new Padding(0, 0, 0, 12);
        root.Controls.Add(numbersHelp);

        _autostart = new CheckBox
        {
            Text = "Avvia automaticamente con Windows (nella tray)",
            Checked = Settings.StartWithWindows,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        };
        root.Controls.Add(_autostart);

        var note = CreateWrappingLabel(
            "La 3DS e questo PC devono essere sulla stessa rete Wi-Fi. Tieni Discord desktop aperto. " +
            "Se Windows chiede il permesso per la rete, consenti l'accesso alle reti private.",
            8.5F,
            SystemColors.GrayText);
        note.Margin = new Padding(0, 0, 0, 16);
        root.Controls.Add(note);

        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Dock = DockStyle.Top,
            Margin = new Padding(0, 4, 0, 0)
        };

        var save = new Button
        {
            Text = "Salva",
            Width = 110,
            Height = 32,
            BackColor = Color.FromArgb(88, 101, 242),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        save.FlatAppearance.BorderSize = 0;
        save.Click += (_, _) => SaveAndClose();

        var cancel = new Button
        {
            Text = "Annulla",
            Width = 110,
            Height = 32,
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(0, 0, 10, 0)
        };

        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        root.Controls.Add(buttons);

        AcceptButton = save;
        CancelButton = cancel;
        Controls.Add(root);
    }

    private static Label CreateWrappingLabel(string text, float size, Color color)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(600, 0),
            Font = new Font("Segoe UI", size),
            ForeColor = color
        };
    }

    private void SaveAndClose()
    {
        var applicationId = _applicationId.Text.Trim();
        if (applicationId.Length == 0)
        {
            var result = MessageBox.Show(
                "Senza Application ID la presenza su Discord non può funzionare. Vuoi salvare comunque?",
                "Application ID mancante",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (result != DialogResult.Yes)
            {
                _applicationId.Focus();
                return;
            }
        }
        else if (!ApplicationIdPattern.IsMatch(applicationId))
        {
            MessageBox.Show(
                "L'Application ID deve essere un numero di 17-20 cifre. Copialo dal Discord Developer Portal.",
                "Application ID non valido",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            _applicationId.Focus();
            _applicationId.SelectAll();
            return;
        }

        Settings = new Settings
        {
            ApplicationId = applicationId,
            UdpPort = (int)_udpPort.Value,
            TimeoutSeconds = (int)_timeout.Value,
            StartWithWindows = _autostart.Checked
        };

        DialogResult = DialogResult.OK;
        Close();
    }

    private void OpenDeveloperPortal()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://discord.com/developers/applications",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Impossibile aprire il browser: {ex.Message}",
                "3DS Discord Presence",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }
}
