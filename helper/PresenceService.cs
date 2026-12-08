using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ThreeDsDiscordPresence;

public sealed record PresenceSnapshot(
    bool DiscordConnected,
    string DiscordStatus,
    bool UdpListening,
    string? TitleId,
    string? GameName,
    DateTime? LastPacketUtc,
    bool PresenceActive,
    bool IsTest,
    string ApplicationId,
    int UdpPort,
    string LastSource,
    IReadOnlyList<string> Log);

public sealed class PresenceService
{
    private static readonly Regex TitleIdPattern = new("^[0-9A-F]{16}$", RegexOptions.Compiled);
    private const int MaxLogLines = 500;

    private readonly object _gate = new();
    private readonly TitleDatabase _titles;
    private readonly string? _pipeNameOverride;
    private readonly List<string> _log = new();

    private Settings _settings;
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _udpCts;
    private Task? _udpTask;
    private Task? _discordTask;
    private Task? _watchdogTask;
    private UdpClient? _udp;
    private bool _started;
    private bool _stopped;

    private bool _udpListening;
    private bool _discordConnected;
    private string _discordStatus;
    private string? _currentTitleId;
    private string? _currentGame;
    private string _lastSource = "";
    private DateTime _lastPacketUtc;
    private DateTime _sessionStartUtc;
    private bool _isTest;
    private DateTime? _testUntilUtc;
    private int _discordGeneration;

    public PresenceService(Settings settings, TitleDatabase titles)
        : this(settings, titles, null)
    {
    }

    internal PresenceService(Settings settings, TitleDatabase titles, string? pipeNameOverride)
    {
        _settings = settings.Clone();
        _titles = titles;
        _pipeNameOverride = pipeNameOverride;
        _discordStatus = _settings.HasValidApplicationId
            ? "In attesa di Discord"
            : "Application ID non configurato";
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_started || _stopped)
                return;
            _started = true;
            _cts = new CancellationTokenSource();
        }

        Log("Servizio avviato.");
        StartUdpLoop();
        _discordTask = Task.Run(() => DiscordLoopAsync(_cts!.Token));
        _watchdogTask = Task.Run(() => WatchdogLoopAsync(_cts!.Token));
    }

    public void UpdateSettings(Settings settings)
    {
        bool portChanged;
        bool appIdChanged;

        lock (_gate)
        {
            portChanged = settings.UdpPort != _settings.UdpPort;
            appIdChanged = !string.Equals(settings.ApplicationId, _settings.ApplicationId, StringComparison.Ordinal);
            _settings = settings.Clone();

            if (appIdChanged)
                _discordGeneration++;

            if (!_settings.HasValidApplicationId)
            {
                _discordConnected = false;
                _discordStatus = "Application ID non configurato";
            }
        }

        if (portChanged && _started && !_stopped)
            _ = RestartUdpAsync();
    }

    public void RequestDiscordReconnect()
    {
        lock (_gate)
        {
            _discordGeneration++;
            _discordStatus = "Riconnessione a Discord...";
        }
    }

    public void Simulate(string? titleId)
    {
        var active = false;
        var changed = false;
        string? displayName = null;

        lock (_gate)
        {
            if (string.IsNullOrWhiteSpace(titleId))
            {
                changed = _currentTitleId is not null;
                ClearLocked();
            }
            else
            {
                var id = titleId.Trim().ToUpperInvariant();
                if (!TitleIdPattern.IsMatch(id))
                    return;

                _currentTitleId = id;
                _currentGame = _titles.GetName(id);
                _lastPacketUtc = DateTime.UtcNow;
                _sessionStartUtc = DateTime.UtcNow;
                _lastSource = "test locale";
                _isTest = true;
                _testUntilUtc = DateTime.UtcNow.AddSeconds(30);
                active = true;
                changed = true;
                displayName = _currentGame;
            }
        }

        if (active)
            Log($"Test locale: {displayName} per 30 secondi.");
        else if (changed)
            Log("Test locale terminato.");
    }

    public PresenceSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return new PresenceSnapshot(
                _discordConnected,
                _discordStatus,
                _udpListening,
                _currentTitleId,
                _currentGame,
                _lastPacketUtc == default ? null : _lastPacketUtc,
                _currentTitleId is not null,
                _isTest,
                _settings.ApplicationId,
                _settings.UdpPort,
                _lastSource,
                _log.ToArray());
        }
    }

    public void Stop()
    {
        CancellationTokenSource? cts;

        lock (_gate)
        {
            if (_stopped)
                return;
            _stopped = true;
            cts = _cts;
        }

        try { cts?.Cancel(); } catch { }
        try { _udp?.Close(); } catch { }
        try { _udpCts?.Cancel(); } catch { }

        var tasks = new[] { _udpTask, _discordTask, _watchdogTask }
            .Where(task => task is not null)
            .Cast<Task>()
            .ToArray();

        try { Task.WaitAll(tasks, 3000); } catch { }
        try { cts?.Dispose(); } catch { }
        try { _udpCts?.Dispose(); } catch { }
    }

    private void StartUdpLoop()
    {
        var parent = _cts;
        if (parent is null)
            return;

        var cts = CancellationTokenSource.CreateLinkedTokenSource(parent.Token);
        _udpCts = cts;
        _udpTask = Task.Run(() => UdpLoopAsync(cts.Token));
    }

    private async Task RestartUdpAsync()
    {
        var oldCts = _udpCts;
        _udpCts = null;
        try { oldCts?.Cancel(); } catch { }
        try { _udp?.Close(); } catch { }

        await Task.Delay(200).ConfigureAwait(false);
        if (_cts is { IsCancellationRequested: false })
            StartUdpLoop();
    }

    private async Task UdpLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            UdpClient? client = null;
            try
            {
                int port;
                lock (_gate)
                    port = _settings.UdpPort;

                client = new UdpClient(new IPEndPoint(IPAddress.Any, port));
                client.Client.ReceiveBufferSize = 16 * 1024;

                lock (_gate)
                {
                    _udp = client;
                    _udpListening = true;
                }

                Log($"In ascolto su UDP {port}.");

                while (!cancellationToken.IsCancellationRequested)
                {
                    var result = await client.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                    HandlePacket(result.Buffer, result.RemoteEndPoint);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                lock (_gate)
                    _udpListening = false;
                Log($"UDP: {ex.Message}");

                try { await Task.Delay(3000, cancellationToken).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
            finally
            {
                lock (_gate)
                {
                    if (ReferenceEquals(_udp, client))
                    {
                        _udp = null;
                        _udpListening = false;
                    }
                }

                client?.Dispose();
            }
        }
    }

    private void HandlePacket(byte[] buffer, IPEndPoint remote)
    {
        try
        {
            if (buffer.Length == 0 || buffer.Length > 8192)
                return;

            using var document = JsonDocument.Parse(buffer);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return;

            if (!root.TryGetProperty("v", out var version) || version.ValueKind != JsonValueKind.Number || version.GetInt32() != 1)
                return;
            if (!root.TryGetProperty("t", out var typeElement) || typeElement.ValueKind != JsonValueKind.String)
                return;

            var type = typeElement.GetString() ?? "";
            if (type == "stop")
            {
                ClearGame("stop ricevuto");
                return;
            }

            if (type != "start" && type != "hb")
                return;
            if (!root.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.String)
                return;

            var titleId = (idElement.GetString() ?? "").Trim().ToUpperInvariant();
            if (!TitleIdPattern.IsMatch(titleId))
                return;

            var now = DateTime.UtcNow;
            var firstForTitle = false;
            var timedOut = false;
            string game;

            lock (_gate)
            {
                timedOut = _lastPacketUtc != default
                    && (now - _lastPacketUtc).TotalSeconds > _settings.TimeoutSeconds;
                firstForTitle = !string.Equals(_currentTitleId, titleId, StringComparison.Ordinal);

                if (firstForTitle || timedOut || _lastPacketUtc == default)
                {
                    _currentTitleId = titleId;
                    _currentGame = _titles.GetName(titleId);
                    _sessionStartUtc = now;
                }

                _lastPacketUtc = now;
                _lastSource = remote.ToString();
                _isTest = false;
                _testUntilUtc = null;
                game = _currentGame ?? _titles.GetName(titleId);
            }

            if (firstForTitle || timedOut)
                Log($"3DS: {game} ({titleId}) da {remote}.");
        }
        catch (JsonException)
        {
        }
        catch (Exception ex)
        {
            Log($"Pacchetto UDP ignorato: {ex.Message}");
        }
    }

    private async Task WatchdogLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try { await Task.Delay(2000, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }

            var changed = false;
            var reason = "";

            lock (_gate)
            {
                var now = DateTime.UtcNow;
                if (_isTest && _testUntilUtc is { } until && now >= until)
                {
                    ClearLocked();
                    changed = true;
                    reason = "test terminato";
                }
                else if (!_isTest
                    && _currentTitleId is not null
                    && _lastPacketUtc != default
                    && (now - _lastPacketUtc).TotalSeconds > _settings.TimeoutSeconds)
                {
                    ClearLocked();
                    changed = true;
                    reason = "timeout 3DS";
                }
            }

            if (changed)
                Log($"Presenza rimossa ({reason}).");
        }
    }

    private async Task DiscordLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Settings settings;
            int generation;

            lock (_gate)
            {
                settings = _settings.Clone();
                generation = _discordGeneration;
            }

            if (!settings.HasValidApplicationId)
            {
                SetDiscord(false, "Application ID non configurato");
                await DelaySafe(2000, cancellationToken).ConfigureAwait(false);
                continue;
            }

            try
            {
                SetDiscord(false, "Connessione a Discord...");
                var client = _pipeNameOverride is null
                    ? await DiscordIpcClient.ConnectAsync(settings.ApplicationId, cancellationToken).ConfigureAwait(false)
                    : await DiscordIpcClient.ConnectToPipeAsync(settings.ApplicationId, _pipeNameOverride, cancellationToken).ConfigureAwait(false);
                await using var clientScope = client;

                SetDiscord(true, "Discord connesso");
                Log("Discord connesso.");

                using var readerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var readerTask = client.ReadLoopAsync(readerCts.Token);
                _ = readerTask.ContinueWith(
                    task => { _ = task.Exception; },
                    TaskContinuationOptions.OnlyOnFaulted);

                var lastPayload = "\0initial";

                try
                {
                    while (!cancellationToken.IsCancellationRequested)
                    {
                        lock (_gate)
                        {
                            if (_discordGeneration != generation)
                                break;
                        }

                        var activity = BuildActivity(out var game, out var titleId);
                        var payload = activity is null ? null : JsonSerializer.Serialize(activity);

                        if (!string.Equals(payload, lastPayload, StringComparison.Ordinal))
                        {
                            await client.SetActivityAsync(Environment.ProcessId, activity, cancellationToken).ConfigureAwait(false);
                            lastPayload = payload;

                            if (activity is null)
                                Log("Presenza rimossa da Discord.");
                            else
                                Log($"Presenza inviata: {game} ({titleId}).");
                        }

                        if (readerTask.IsCompleted)
                        {
                            await readerTask.ConfigureAwait(false);
                            throw new IOException("Discord ha chiuso la connessione.");
                        }

                        await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    readerCts.Cancel();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                SetDiscord(false, ex.Message);
                await DelaySafe(5000, cancellationToken).ConfigureAwait(false);
            }
        }

        SetDiscord(false, "Servizio fermato");
    }

    private Dictionary<string, object?>? BuildActivity(out string? game, out string? titleId)
    {
        lock (_gate)
        {
            game = _currentGame;
            titleId = _currentTitleId;

            if (_currentTitleId is null)
                return null;

            game ??= _titles.GetName(_currentTitleId);
            var start = _sessionStartUtc == default ? DateTime.UtcNow : _sessionStartUtc;
            var startUnix = new DateTimeOffset(DateTime.SpecifyKind(start, DateTimeKind.Utc))
                .ToUnixTimeSeconds();

            return new Dictionary<string, object?>
            {
                ["details"] = Truncate(game, 128),
                ["state"] = "Su Nintendo 3DS",
                ["timestamps"] = new Dictionary<string, object?> { ["start"] = startUnix },
                ["instance"] = false
            };
        }
    }

    private void SetDiscord(bool connected, string status)
    {
        var changed = false;
        lock (_gate)
        {
            changed = _discordConnected != connected
                || !string.Equals(_discordStatus, status, StringComparison.Ordinal);
            _discordConnected = connected;
            _discordStatus = status;
        }

        if (changed)
            Log($"Discord: {status}");
    }

    private void ClearGame(string reason)
    {
        var changed = false;
        lock (_gate)
        {
            changed = _currentTitleId is not null;
            ClearLocked();
        }

        if (changed)
            Log($"Presenza rimossa ({reason}).");
    }

    private void ClearLocked()
    {
        _currentTitleId = null;
        _currentGame = null;
        _lastPacketUtc = default;
        _sessionStartUtc = default;
        _lastSource = "";
        _isTest = false;
        _testUntilUtc = null;
    }

    private void Log(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss} {message}";

        lock (_gate)
        {
            _log.Add(line);
            if (_log.Count > MaxLogLines)
                _log.RemoveRange(0, _log.Count - MaxLogLines);
        }

        try
        {
            Directory.CreateDirectory(Settings.DataDirectory);
            var info = new FileInfo(Settings.LogPath);
            if (info.Exists && info.Length > 2_000_000)
                File.WriteAllText(Settings.LogPath, string.Empty);
            File.AppendAllText(Settings.LogPath, line + Environment.NewLine);
        }
        catch
        {
        }
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength];

    private static async Task DelaySafe(int milliseconds, CancellationToken cancellationToken)
    {
        try { await Task.Delay(milliseconds, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
    }
}
