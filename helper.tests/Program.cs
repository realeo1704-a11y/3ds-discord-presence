using System.Buffers.Binary;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ThreeDsDiscordPresence;

internal static class Program
{
    private static int _failures;

    private static async Task<int> Main()
    {
        TestTitleDatabase();
        await TestUdpPresenceAsync();
        await TestDiscordIpcAsync();
        await TestPresenceServiceWithMockDiscordAsync();

        Console.WriteLine(_failures == 0 ? "ALL TESTS PASSED" : $"{_failures} TEST(S) FAILED");
        return _failures == 0 ? 0 : 1;
    }

    private static void TestTitleDatabase()
    {
        Console.WriteLine("Test: database titoli");
        var database = new TitleDatabase();
        Check(database.Count > 8000, $"titoli caricati: {database.Count}");
        Check(database.GetName("00040000001B8700").Contains("Minecraft", StringComparison.OrdinalIgnoreCase), database.GetName("00040000001B8700"));
        Check(database.GetName("0004000000055D00").Contains("Pok", StringComparison.OrdinalIgnoreCase), database.GetName("0004000000055D00"));
        Check(database.GetName("0004000000053F00").Contains("Mario", StringComparison.OrdinalIgnoreCase), database.GetName("0004000000053F00"));
    }

    private static async Task TestUdpPresenceAsync()
    {
        Console.WriteLine("Test: UDP + watchdog");
        var port = GetFreeUdpPort();
        var settings = new Settings
        {
            ApplicationId = "",
            UdpPort = port,
            TimeoutSeconds = 5
        };

        var service = new PresenceService(settings, new TitleDatabase());
        service.Start();

        try
        {
            await Task.Delay(500);
            using var udp = new UdpClient();
            var payload = Encoding.UTF8.GetBytes("{\"v\":1,\"t\":\"start\",\"id\":\"00040000001B8700\"}");
            await udp.SendAsync(payload.AsMemory(), new IPEndPoint(IPAddress.Loopback, port), CancellationToken.None);
            await Task.Delay(500);

            var snapshot = service.GetSnapshot();
            Check(snapshot.UdpListening, "listener UDP attivo");
            Check(snapshot.TitleId == "00040000001B8700", $"title id: {snapshot.TitleId}");
            Check(snapshot.GameName?.Contains("Minecraft", StringComparison.OrdinalIgnoreCase) == true, $"nome: {snapshot.GameName}");
            Check(snapshot.PresenceActive, "presenza attiva");

            await Task.Delay(6500);
            snapshot = service.GetSnapshot();
            Check(!snapshot.PresenceActive, "presenza rimossa dopo il timeout");
        }
        finally
        {
            service.Stop();
        }
    }

    private static async Task TestDiscordIpcAsync()
    {
        Console.WriteLine("Test: Discord IPC");
        const string applicationId = "123456789012345678";
        var pipeName = $"3ds-discord-presence-test-{Environment.ProcessId}";

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var server = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        var handshakeSeen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clearSeen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var activitySeen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pongSeen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var serverTask = Task.Run(async () =>
        {
            await server.WaitForConnectionAsync(timeout.Token);

            var handshake = await ReadFrameAsync(server, timeout.Token);
            handshakeSeen.TrySetResult(handshake.Json);
            await WriteFrameAsync(server, 1, "{\"cmd\":\"DISPATCH\",\"evt\":\"READY\",\"data\":{}}", timeout.Token);

            var pingSent = false;
            while (!timeout.IsCancellationRequested)
            {
                var frame = await ReadFrameAsync(server, timeout.Token);
                if (frame.Opcode == 1)
                {
                    using var document = JsonDocument.Parse(frame.Json);
                    if (!document.RootElement.TryGetProperty("cmd", out var command)
                        || command.GetString() != "SET_ACTIVITY")
                        continue;

                    var activity = document.RootElement
                        .GetProperty("args")
                        .GetProperty("activity");

                    if (activity.ValueKind == JsonValueKind.Null)
                    {
                        clearSeen.TrySetResult(true);
                    }
                    else
                    {
                        activitySeen.TrySetResult(frame.Json);
                        if (!pingSent)
                        {
                            pingSent = true;
                            await WriteFrameAsync(server, 3, "{\"ping\":1}", timeout.Token);
                        }
                    }
                }
                else if (frame.Opcode == 4)
                {
                    pongSeen.TrySetResult(true);
                    break;
                }
            }
        }, timeout.Token);

        try
        {
            await using var client = await DiscordIpcClient.ConnectToPipeAsync(applicationId, pipeName, timeout.Token);
            using var readerCts = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            var readerTask = client.ReadLoopAsync(readerCts.Token);

            var handshakeJson = await handshakeSeen.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var handshakeDocument = JsonDocument.Parse(handshakeJson);
            Check(handshakeDocument.RootElement.GetProperty("v").GetInt32() == 1, "versione handshake");
            Check(handshakeDocument.RootElement.GetProperty("client_id").GetString() == applicationId, "client id handshake");

            await client.SetActivityAsync(Environment.ProcessId, null, timeout.Token);
            await clearSeen.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var activity = new Dictionary<string, object?>
            {
                ["details"] = "Minecraft: New Nintendo 3DS Edition",
                ["state"] = "Su Nintendo 3DS",
                ["timestamps"] = new Dictionary<string, object?>
                {
                    ["start"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                },
                ["instance"] = false
            };

            await client.SetActivityAsync(Environment.ProcessId, activity, timeout.Token);
            var activityJson = await activitySeen.Task.WaitAsync(TimeSpan.FromSeconds(5));

            using var activityDocument = JsonDocument.Parse(activityJson);
            var receivedActivity = activityDocument.RootElement
                .GetProperty("args")
                .GetProperty("activity");
            Check(receivedActivity.GetProperty("details").GetString()?.Contains("Minecraft") == true, "dettagli attività");
            Check(receivedActivity.GetProperty("state").GetString() == "Su Nintendo 3DS", "stato attività");
            var receivedStart = receivedActivity.GetProperty("timestamps").GetProperty("start").GetInt64();
            Check(receivedStart > 1_600_000_000 && receivedStart < 2_000_000_000, "timestamp attività in secondi");

            await pongSeen.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Check(clearSeen.Task.IsCompleted, "attività cancellata");

            readerCts.Cancel();
            try { await readerTask; } catch { }
        }
        catch (Exception ex)
        {
            Fail($"IPC: {ex.Message}");
        }
        finally
        {
            timeout.Cancel();
            try { await serverTask; } catch { }
        }
    }

    private static async Task TestPresenceServiceWithMockDiscordAsync()
    {
        Console.WriteLine("Test: servizio completo con Discord simulato");
        const string applicationId = "123456789012345678";
        var port = GetFreeUdpPort();
        var pipeName = $"3ds-presence-service-test-{Environment.ProcessId}";

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var server = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        var handshakeSeen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clearSeen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var activitySeen = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        var serverTask = Task.Run(async () =>
        {
            await server.WaitForConnectionAsync(timeout.Token);
            var handshake = await ReadFrameAsync(server, timeout.Token);
            handshakeSeen.TrySetResult(handshake.Opcode == 0);
            await WriteFrameAsync(server, 1, "{\"cmd\":\"DISPATCH\",\"evt\":\"READY\",\"data\":{}}", timeout.Token);

            while (!timeout.IsCancellationRequested)
            {
                var frame = await ReadFrameAsync(server, timeout.Token);
                if (frame.Opcode != 1)
                    continue;

                using var document = JsonDocument.Parse(frame.Json);
                if (!document.RootElement.TryGetProperty("cmd", out var command)
                    || command.GetString() != "SET_ACTIVITY")
                    continue;

                var activity = document.RootElement
                    .GetProperty("args")
                    .GetProperty("activity");
                if (activity.ValueKind == JsonValueKind.Null)
                    clearSeen.TrySetResult(true);
                else
                    activitySeen.TrySetResult(frame.Json);
            }
        }, timeout.Token);

        var settings = new Settings
        {
            ApplicationId = applicationId,
            UdpPort = port,
            TimeoutSeconds = 5
        };

        var service = new PresenceService(settings, new TitleDatabase(), pipeName);
        service.Start();

        try
        {
            await handshakeSeen.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await clearSeen.Task.WaitAsync(TimeSpan.FromSeconds(5));

            using var udp = new UdpClient();
            var payload = Encoding.UTF8.GetBytes("{\"v\":1,\"t\":\"start\",\"id\":\"00040000001B8700\"}");
            await udp.SendAsync(payload.AsMemory(), new IPEndPoint(IPAddress.Loopback, port), CancellationToken.None);

            var activityJson = await activitySeen.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var document = JsonDocument.Parse(activityJson);
            var activity = document.RootElement.GetProperty("args").GetProperty("activity");
            Check(activity.GetProperty("details").GetString()?.Contains("Minecraft") == true, "servizio: dettagli Minecraft");
            Check(activity.GetProperty("state").GetString() == "Su Nintendo 3DS", "servizio: stato");
            var serviceStart = activity.GetProperty("timestamps").GetProperty("start").GetInt64();
            Check(serviceStart > 1_600_000_000 && serviceStart < 2_000_000_000, "servizio: timestamp in secondi");
        }
        catch (Exception ex)
        {
            Fail($"servizio: {ex.Message}");
        }
        finally
        {
            service.Stop();
            timeout.Cancel();
            try { await serverTask; } catch { }
        }
    }

    private static int GetFreeUdpPort()
    {
        using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
    }

    private static async Task<(int Opcode, string Json)> ReadFrameAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[8];
        await ReadExactAsync(stream, header, cancellationToken);
        var opcode = BinaryPrimitives.ReadInt32LittleEndian(header);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
        if (length < 0 || length > 1_000_000)
            throw new IOException($"Frame non valido: {length}");

        var payload = new byte[length];
        await ReadExactAsync(stream, payload, cancellationToken);
        return (opcode, Encoding.UTF8.GetString(payload));
    }

    private static async Task WriteFrameAsync(Stream stream, int opcode, string json, CancellationToken cancellationToken)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var header = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(header, opcode);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), payload.Length);
        await stream.WriteAsync(header.AsMemory(), cancellationToken);
        await stream.WriteAsync(payload.AsMemory(), cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    private static async Task ReadExactAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(read, buffer.Length - read), cancellationToken);
            if (count == 0)
                throw new EndOfStreamException("Pipe chiusa");
            read += count;
        }
    }

    private static void Check(bool condition, string description)
    {
        if (condition)
        {
            Console.WriteLine($"  OK: {description}");
        }
        else
        {
            _failures++;
            Console.WriteLine($"  FAIL: {description}");
        }
    }

    private static void Fail(string description)
    {
        _failures++;
        Console.WriteLine($"  FAIL: {description}");
    }
}
