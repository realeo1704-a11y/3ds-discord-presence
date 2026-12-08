using System.Windows.Forms;

namespace ThreeDsDiscordPresence;

internal static class Program
{
    private const string MutexName = @"Local\3DSDiscordPresence";

    [STAThread]
    private static void Main(string[] args)
    {
        var minimized = args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);

        using var mutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            if (!minimized)
            {
                MessageBox.Show(
                    "3DS Discord Presence è già in esecuzione nella tray.",
                    "3DS Discord Presence",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }

            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += OnThreadException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

        var settings = Settings.Load();
        using var context = new TrayApplicationContext(settings, minimized);
        Application.Run(context);
    }

    private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
    {
        LogCrash(e.Exception);
        MessageBox.Show(
            "Si è verificato un errore imprevisto. I dettagli sono nel file helper.log.",
            "3DS Discord Presence",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
            LogCrash(exception);
    }

    private static void LogCrash(Exception exception)
    {
        try
        {
            Directory.CreateDirectory(Settings.DataDirectory);
            File.AppendAllText(
                Settings.LogPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} ERRORE: {exception}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
