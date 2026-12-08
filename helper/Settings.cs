using System.Text.Json;
using System.Text.RegularExpressions;

namespace ThreeDsDiscordPresence;

public sealed class Settings
{
    private static readonly Regex ApplicationIdPattern = new("^\\d{17,20}$", RegexOptions.Compiled);

    public string ApplicationId { get; set; } = "";
    public int UdpPort { get; set; } = 5005;
    public int TimeoutSeconds { get; set; } = 25;
    public bool StartWithWindows { get; set; }

    public bool HasValidApplicationId => ApplicationIdPattern.IsMatch(ApplicationId ?? "");

    public static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "3DSDiscordPresence");

    public static string FilePath => Path.Combine(DataDirectory, "settings.json");
    public static string LogPath => Path.Combine(DataDirectory, "helper.log");

    public static Settings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new Settings();

            var json = File.ReadAllText(FilePath);
            var loaded = JsonSerializer.Deserialize<Settings>(json) ?? new Settings();
            loaded.Normalize();
            return loaded;
        }
        catch (Exception ex)
        {
            try
            {
                Directory.CreateDirectory(DataDirectory);
                File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} Impossibile leggere le impostazioni: {ex.Message}{Environment.NewLine}");
            }
            catch { }

            return new Settings();
        }
    }

    public void Normalize()
    {
        ApplicationId = (ApplicationId ?? "").Trim();
        if (UdpPort < 1 || UdpPort > 65535)
            UdpPort = 5005;
        if (TimeoutSeconds < 5 || TimeoutSeconds > 300)
            TimeoutSeconds = 25;
    }

    public void Save()
    {
        Normalize();
        Directory.CreateDirectory(DataDirectory);
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, FilePath, true);
    }

    public Settings Clone() => (Settings)MemberwiseClone();
}
