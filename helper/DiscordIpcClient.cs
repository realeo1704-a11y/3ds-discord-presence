using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace ThreeDsDiscordPresence;

internal sealed class DiscordIpcClient : IAsyncDisposable
{
    private const int MaxPayloadLength = 1_000_000;
    private readonly NamedPipeClientStream _pipe;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private DiscordIpcClient(NamedPipeClientStream pipe)
    {
        _pipe = pipe;
    }

    public static Task<DiscordIpcClient> ConnectAsync(string applicationId, CancellationToken cancellationToken)
        => ConnectCoreAsync(applicationId, null, cancellationToken);

    internal static Task<DiscordIpcClient> ConnectToPipeAsync(string applicationId, string pipeName, CancellationToken cancellationToken)
        => ConnectCoreAsync(applicationId, pipeName, cancellationToken);

    private static async Task<DiscordIpcClient> ConnectCoreAsync(
        string applicationId,
        string? explicitPipeName,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(explicitPipeName))
        {
            var namedPipe = new NamedPipeClientStream(
                ".",
                explicitPipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);

            try
            {
                await namedPipe.ConnectAsync(2000, cancellationToken).ConfigureAwait(false);
                var namedClient = new DiscordIpcClient(namedPipe);
                await namedClient.HandshakeAsync(applicationId, cancellationToken).ConfigureAwait(false);
                return namedClient;
            }
            catch
            {
                namedPipe.Dispose();
                throw;
            }
        }

        Exception? lastError = null;

        for (var index = 0; index < 10; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pipe = new NamedPipeClientStream(
                ".",
                $"discord-ipc-{index}",
                PipeDirection.InOut,
                PipeOptions.Asynchronous);

            try
            {
                await pipe.ConnectAsync(200, cancellationToken).ConfigureAwait(false);
                var client = new DiscordIpcClient(pipe);
                await client.HandshakeAsync(applicationId, cancellationToken).ConfigureAwait(false);
                return client;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                pipe.Dispose();
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                pipe.Dispose();
            }
        }

        throw new IOException(
            "Discord non è in esecuzione oppure l'IPC non è disponibile.",
            lastError);
    }

    private async Task HandshakeAsync(string applicationId, CancellationToken cancellationToken)
    {
        var handshake = JsonSerializer.Serialize(new { v = 1, client_id = applicationId });
        await WriteFrameAsync(0, handshake, cancellationToken).ConfigureAwait(false);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        while (true)
        {
            var (opcode, json) = await ReadFrameAsync(timeout.Token).ConfigureAwait(false);
            if (opcode == 2)
                throw new IOException(ParseDiscordError(json));
            if (opcode == 3)
            {
                await WriteFrameAsync(4, json, cancellationToken).ConfigureAwait(false);
                continue;
            }
            if (opcode == 1 && IsReady(json))
                return;
        }
    }

    public async Task SetActivityAsync(int processId, object? activity, CancellationToken cancellationToken)
    {
        var payload = new Dictionary<string, object?>
        {
            ["cmd"] = "SET_ACTIVITY",
            ["args"] = new Dictionary<string, object?>
            {
                ["pid"] = processId,
                ["activity"] = activity
            },
            ["nonce"] = Guid.NewGuid().ToString()
        };

        await WriteFrameAsync(1, JsonSerializer.Serialize(payload), cancellationToken).ConfigureAwait(false);
    }

    public async Task ReadLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var (opcode, json) = await ReadFrameAsync(cancellationToken).ConfigureAwait(false);
                if (opcode == 3)
                    await WriteFrameAsync(4, json, cancellationToken).ConfigureAwait(false);
                else if (opcode == 2)
                    throw new IOException(ParseDiscordError(json));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task WriteFrameAsync(int opcode, string json, CancellationToken cancellationToken)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var header = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(header, opcode);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), payload.Length);

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _pipe.WriteAsync(header.AsMemory(0, header.Length), cancellationToken).ConfigureAwait(false);
            await _pipe.WriteAsync(payload.AsMemory(0, payload.Length), cancellationToken).ConfigureAwait(false);
            await _pipe.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task<(int Opcode, string Json)> ReadFrameAsync(CancellationToken cancellationToken)
    {
        var header = new byte[8];
        await ReadExactAsync(header, cancellationToken).ConfigureAwait(false);

        var opcode = BinaryPrimitives.ReadInt32LittleEndian(header);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
        if (length < 0 || length > MaxPayloadLength)
            throw new IOException("Frame Discord IPC non valido.");

        var payload = new byte[length];
        await ReadExactAsync(payload, cancellationToken).ConfigureAwait(false);
        return (opcode, Encoding.UTF8.GetString(payload));
    }

    private async Task ReadExactAsync(byte[] buffer, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var count = await _pipe.ReadAsync(
                buffer.AsMemory(read, buffer.Length - read),
                cancellationToken).ConfigureAwait(false);
            if (count == 0)
                throw new EndOfStreamException("Discord ha chiuso la connessione.");
            read += count;
        }
    }

    private static bool IsReady(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("evt", out var evt)
                && string.Equals(evt.GetString(), "READY", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string ParseDiscordError(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var message = document.RootElement.TryGetProperty("message", out var messageElement)
                ? messageElement.GetString()
                : null;
            var code = document.RootElement.TryGetProperty("code", out var codeElement)
                ? codeElement.GetInt32()
                : 0;
            var suffix = code != 0 ? $" ({code})" : "";
            return $"Discord ha rifiutato la connessione{suffix}: {message ?? "errore sconosciuto"}";
        }
        catch
        {
            return "Discord ha chiuso la connessione.";
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _pipe.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
        }

        _writeLock.Dispose();
    }
}
