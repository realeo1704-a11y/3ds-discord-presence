using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ThreeDsDiscordPresence;

public sealed class TitleDatabase
{
    private static readonly Regex MultiSpace = new("\\s+", RegexOptions.Compiled);
    private readonly Dictionary<string, string> _titles = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _titles.Count;

    public TitleDatabase()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(name => name.EndsWith("titles.json", StringComparison.OrdinalIgnoreCase));
            if (resourceName is null)
                return;

            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
                return;

            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            if (data is null)
                return;

            foreach (var entry in data)
            {
                var id = entry.Key.Trim().ToUpperInvariant();
                if (id.Length == 16)
                    _titles[id] = Clean(entry.Value);
            }
        }
        catch
        {
            // The helper still works with a generic title if the database cannot be loaded.
        }
    }

    public string GetName(string titleId)
    {
        var id = (titleId ?? "").Trim().ToUpperInvariant();
        if (_titles.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name))
            return name;
        return $"Gioco 3DS ({id})";
    }

    public static string Clean(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";

        var cleaned = name
            .Replace("\u2122", "")
            .Replace("\u00AE", "")
            .Replace("\u00A9", "");
        return MultiSpace.Replace(cleaned, " ").Trim();
    }
}
