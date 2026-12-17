using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => {
    e.Cancel = true;
    stop.Cancel();
};

using var timerResolution = new TimerResolution();
var bridge = new LocalBridge();
await bridge.RunAsync(stop.Token);

sealed class TimerResolution : IDisposable {
    public TimerResolution() {
        try { timeBeginPeriod(1); } catch { }
    }
    public void Dispose() {
        try { timeEndPeriod(1); } catch { }
    }
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint period);
}

sealed class AudioPacket {
    public required int Stream { get; init; }
    public required long Timestamp { get; init; }
    public required uint Sequence { get; init; }
    public required uint SampleRate { get; init; }
    public required int Frames { get; init; }
    public required float[] Samples { get; init; }

    public AudioPacket WithTimestamp(long timestamp) => new() {
        Stream = this.Stream,
        Timestamp = timestamp,
        Sequence = this.Sequence,
        SampleRate = this.SampleRate,
        Frames = this.Frames,
        Samples = this.Samples
    };
}

sealed class AudioClient(WebSocket socket) {
    public WebSocket Socket { get; } = socket;
    public SemaphoreSlim SendLock { get; } = new(1, 1);
}

sealed class LocalBridge {
    private const int UdpPort = 39022;
    private const int HttpPort = 39023;
    private const int FramesPerBlock = 480;
    private const int SampleRate = 48000;
    private const long BlockNs = 10_000_000;
    private const long BufferNs = 40_000_000;
    private static readonly IComparer<AudioPacket> PacketComparer =
        Comparer<AudioPacket>.Create((a, b) => a.Timestamp.CompareTo(b.Timestamp));

    private readonly UdpClient udp = new(new IPEndPoint(IPAddress.Loopback, UdpPort));
    private readonly object queueLock = new();
    private readonly List<AudioPacket>[] queues = [new(), new()];
    private readonly Queue<AudioPacket> pending = new();
    private readonly object clientsLock = new();
    private readonly List<AudioClient> clients = [];
    private readonly long[] lastEffectsReceived = new long[2];
    private readonly int[] effectsPorts = new int[2];
    private readonly Dictionary<long, long> probes = [];
    private readonly LinkClock clock = new();
    private readonly string keyPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OBS Jukebox", "link-key"
    );
    private byte[]? key;
    private DateTime keyWriteTime;
    private IPEndPoint? gamePeer;
    private ulong session;
    private long lastSongReceived;
    private long lastProbe;
    private long lastAudioReceived;
    private volatile bool connected;
    private volatile bool audioSeen;
    private volatile string status = "Waiting for Geometry Dash";

    public async Task RunAsync(CancellationToken token) {
        RefreshKey();
        if (key is null)
            Console.WriteLine("Waiting for the Geometry Dash mod to create its local link key.");

        var builder = WebApplication.CreateBuilder(Array.Empty<string>());
        builder.WebHost.UseUrls($"http://127.0.0.1:{HttpPort}");
        var app = builder.Build();
        app.UseWebSockets();

        app.MapGet("/", async context => await ServeFile(context, "index.html"));
        app.MapGet("/pcm-worklet.js", async context => await ServeFile(context, "pcm-worklet.js"));
        app.MapGet("/health", () => Results.Ok(new { ok = true, status }));

        app.Map("/audio", async (HttpContext context) => {
            if (!context.WebSockets.IsWebSocketRequest) {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            // Prevent unrelated websites from opening a browser socket to the local audio relay.
            // The bundled Streamlabs source is served from this exact loopback origin.
            var origin = context.Request.Headers.Origin.ToString();
            if (!string.IsNullOrEmpty(origin) &&
                !string.Equals(origin, $"http://127.0.0.1:{HttpPort}", StringComparison.OrdinalIgnoreCase)) {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            var client = new AudioClient(socket);
            lock (clientsLock) clients.Add(client);
            await SendStatusAsync(client, token);
            try {
                while (!context.RequestAborted.IsCancellationRequested &&
                       socket.State == WebSocketState.Open)
                    await Task.Delay(500, context.RequestAborted);
            }
            catch (OperationCanceledException) { }
            finally {
                lock (clientsLock) clients.Remove(client);
                try {
                    if (socket.State == WebSocketState.Open)
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Source closed", CancellationToken.None);
                } catch { }
            }
        });

        await app.StartAsync(token);
        Console.WriteLine($"Streamlabs Jukebox audio bridge: http://127.0.0.1:{HttpPort}/");
        Console.WriteLine("Add that address as a Browser Source in Streamlabs Desktop.");
        Console.WriteLine($"Listening for Geometry Dash audio on UDP 127.0.0.1:{UdpPort}.");

        var receiveTask = ReceiveLoopAsync(token);
        var outputTask = OutputLoopAsync(token);
        try {
            await Task.WhenAll(receiveTask, outputTask, app.WaitForShutdownAsync(token));
        }
        catch (OperationCanceledException) { }
        finally {
            await app.StopAsync();
            udp.Dispose();
        }
    }

    private static async Task ServeFile(HttpContext context, string fileName) {
        var path = Path.Combine(AppContext.BaseDirectory, "streamlabs-source", fileName);
        if (!File.Exists(path)) {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        context.Response.ContentType = fileName.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
            ? "text/javascript; charset=utf-8"
            : "text/html; charset=utf-8";
        context.Response.Headers["Cache-Control"] = "no-store";
        await context.Response.SendFileAsync(path);
    }

    private async Task ReceiveLoopAsync(CancellationToken token) {
        while (!token.IsCancellationRequested) {
            UdpReceiveResult received;
            try {
                received = await udp.ReceiveAsync(token);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            var data = received.Buffer;
            var now = NowNs();

            if (data.Length == 64 && HasMagic(data, "GDCLK1\0\0")) {
                HandleClockReply(data, received.RemoteEndPoint, now);
            }
            else if (data.Length == 1712 && HasMagic(data, "GDSONG1\0")) {
                await HandleSongAsync(data, received.RemoteEndPoint, now, token);
            }
            else if (data.Length >= 60 && HasMagic(data, "GDSFX3\0\0")) {
                HandleEffects(data, received.RemoteEndPoint, now);
            }
        }
    }

    private async Task HandleSongAsync(byte[] data, IPEndPoint from, long now, CancellationToken token) {
        RefreshKey();
        if (key is null || ReadU32(data, 8) != 7 || ReadI32(data, 1312) != -1 ||
            !ReadTag(data, data.Length, 1696))
            return;

        var newSession = ReadU64(data, 1304);
        if (newSession == 0) return;
        var newGameSession = session != newSession || gamePeer is null || gamePeer.Port != from.Port;
        var wasConnected = connected;
        if (newGameSession) {
            session = newSession;
            gamePeer = new IPEndPoint(from.Address, from.Port);
            clock.Reset();
            probes.Clear();
            lock (queueLock) {
                queues[0].Clear();
                queues[1].Clear();
                pending.Clear();
                Array.Clear(effectsPorts, 0, effectsPorts.Length);
                Array.Clear(lastEffectsReceived, 0, lastEffectsReceived.Length);
            }
            audioSeen = false;
        }

        Interlocked.Exchange(ref lastSongReceived, now);
        connected = true;
        if (newGameSession || !wasConnected)
            await SetStatusAsync(true, "Geometry Dash connected — synchronizing audio", token);
        if (now - lastProbe >= 250_000_000)
            await SendProbeAsync(now, token);
    }

    private void HandleClockReply(byte[] data, IPEndPoint from, long now) {
        RefreshKey();
        if (key is null || gamePeer is null || from.Port != gamePeer.Port ||
            ReadU32(data, 8) != 2 || ReadU32(data, 12) != 2 ||
            ReadU64(data, 16) != session || !ReadTag(data, data.Length, 48))
            return;

        var t1 = ToLong(ReadU64(data, 24));
        var t2 = ToLong(ReadU64(data, 32));
        var t3 = ToLong(ReadU64(data, 40));
        if (!probes.Remove(t1) || !clock.Observe(t1, t2, t3, now, out var clockJump)) return;

        lock (queueLock) {
            if (clockJump) {
                queues[0].Clear();
                queues[1].Clear();
                pending.Clear();
            }
            while (pending.Count > 0) {
                var waiting = pending.Dequeue();
                var translated = waiting.Timestamp;
                if (clock.Translate(ref translated) && IsCurrent(translated, now))
                    QueuePacket(waiting.WithTimestamp(translated));
            }
        }
    }

    private void HandleEffects(byte[] data, IPEndPoint from, long now) {
        RefreshKey();
        if (key is null) return;
        var version = ReadU32(data, 8);
        var sequence = ReadU32(data, 12);
        var sampleRate = ReadU32(data, 16);
        var frames = ReadU32(data, 20);
        var timestampRaw = ReadU64(data, 24);
        var stream = ReadU32(data, 32);
        var packetSession = ReadU64(data, 36);
        if (version != 3 || frames is < 1 or > 512 || sampleRate is < 8000 or > 192000 ||
            stream > 1 || packetSession != session ||
            data.Length != 60 + (int)frames * 8 || timestampRaw > long.MaxValue ||
            !ReadTag(data, data.Length, 44))
            return;

        var samples = new float[(int)frames * 2];
        for (var i = 0; i < samples.Length; i++) {
            samples[i] = BitConverter.Int32BitsToSingle(ReadI32(data, 60 + i * 4));
            if (!float.IsFinite(samples[i])) return;
        }

        var packet = new AudioPacket {
            Stream = (int)stream,
            Timestamp = (long)timestampRaw,
            Sequence = sequence,
            SampleRate = sampleRate,
            Frames = (int)frames,
            Samples = samples
        };

        lock (queueLock) {
            var index = (int)stream;
            if (effectsPorts[index] != 0 && effectsPorts[index] != from.Port &&
                now - lastEffectsReceived[index] <= 2_000_000_000)
                return;
            effectsPorts[index] = from.Port;
            lastEffectsReceived[index] = now;

            if (!clock.Valid) {
                pending.Enqueue(packet);
                while (pending.Count > 256) pending.Dequeue();
                return;
            }
            var translated = packet.Timestamp;
            if (!clock.Translate(ref translated) || !IsCurrent(translated, now)) return;
            QueuePacket(packet.WithTimestamp(translated));
        }

        Interlocked.Exchange(ref lastAudioReceived, now);
        if (!audioSeen) {
            audioSeen = true;
            _ = SetStatusAsync(true, "Capturing Geometry Dash music and sound effects", CancellationToken.None);
        }
    }

    private async Task SendProbeAsync(long now, CancellationToken token) {
        if (gamePeer is null || key is null || session == 0) return;
        var packet = new byte[64];
        Encoding.ASCII.GetBytes("GDCLK1\0\0").CopyTo(packet, 0);
        WriteU32(packet, 8, 2);
        WriteU32(packet, 12, 1);
        WriteU64(packet, 16, session);
        WriteU64(packet, 24, (ulong)now);
        Sign(packet, 64, 48);
        probes[now] = now;
        while (probes.Count > 8) probes.Remove(probes.Keys.Min());
        lastProbe = now;
        try { await udp.SendAsync(packet, gamePeer, token); }
        catch (SocketException) { }
    }

    private void QueuePacket(AudioPacket packet) {
        var queue = queues[packetStream(packet)];
        var index = queue.BinarySearch(packet, PacketComparer);
        if (index < 0) index = ~index;
        if (index == queue.Count || queue[index].Timestamp != packet.Timestamp)
            queue.Insert(index, packet);
        while (queue.Count > 128) queue.RemoveAt(0);
    }

    private static int packetStream(AudioPacket packet) => packet.Stream;

    private float[] MixBlock(long timestamp) {
        var output = new float[FramesPerBlock * 2];
        MixStream(1, timestamp, output);
        MixStream(0, timestamp, output);
        return output;
    }

    private void MixStream(int stream, long timestamp, float[] output) {
        lock (queueLock) {
            var queue = queues[stream];
            for (var frame = 0; frame < FramesPerBlock; frame++) {
                var sampleTime = timestamp + (long)frame * 1_000_000_000 / SampleRate;
                foreach (var packet in queue) {
                    if (sampleTime < packet.Timestamp) break;
                    var duration = (long)packet.Frames * 1_000_000_000 / packet.SampleRate;
                    if (sampleTime >= packet.Timestamp + duration) continue;

                    var position = (sampleTime - packet.Timestamp) * (double)packet.SampleRate / 1_000_000_000;
                    var a = Math.Clamp((int)position, 0, packet.Frames - 1);
                    var b = Math.Min(a + 1, packet.Frames - 1);
                    var blend = Math.Clamp(position - a, 0, 1);
                    for (var channel = 0; channel < 2; channel++) {
                        var from = packet.Samples[a * 2 + channel];
                        var to = packet.Samples[b * 2 + channel];
                        output[frame * 2 + channel] += (float)(from + (to - from) * blend);
                    }
                    break;
                }
            }

            var staleBefore = timestamp - 200_000_000;
            queue.RemoveAll(packet =>
                packet.Timestamp + (long)packet.Frames * 1_000_000_000 / packet.SampleRate < staleBefore);
        }
    }

    private async Task OutputLoopAsync(CancellationToken token) {
        var blockStart = NowNs() - BufferNs;
        var nextTick = Stopwatch.GetTimestamp();
        while (!token.IsCancellationRequested) {
            var samples = MixBlock(blockStart);
            var bytes = new byte[samples.Length * sizeof(float)];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
            await BroadcastAsync(bytes, WebSocketMessageType.Binary, token);

            blockStart += BlockNs;
            nextTick += Math.Max(1, Stopwatch.Frequency / 100);
            while (Stopwatch.GetTimestamp() < nextTick && !token.IsCancellationRequested)
                await Task.Delay(1, token);

            var now = NowNs();
            if (blockStart + BufferNs < now - 100_000_000) {
                blockStart = now - BufferNs;
                nextTick = Stopwatch.GetTimestamp();
            }
            if (connected && now - Interlocked.Read(ref lastSongReceived) > 1_000_000_000) {
                connected = false;
                audioSeen = false;
                await SetStatusAsync(false, "Waiting for Geometry Dash", token);
            }
            else if (audioSeen && now - Interlocked.Read(ref lastAudioReceived) > 500_000_000) {
                audioSeen = false;
                await SetStatusAsync(true, "Geometry Dash connected — waiting for audio", token);
            }
        }
    }

    private async Task SetStatusAsync(bool isConnected, string message, CancellationToken token) {
        status = message;
        await BroadcastAsync(
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {
                type = "status", connected = isConnected, message
            })),
            WebSocketMessageType.Text, token
        );
    }

    private async Task SendStatusAsync(AudioClient client, CancellationToken token) {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {
            type = "status", connected, message = status
        }));
        await SendAsync(client, bytes, WebSocketMessageType.Text, token);
    }

    private async Task BroadcastAsync(byte[] data, WebSocketMessageType type, CancellationToken token) {
        AudioClient[] snapshot;
        lock (clientsLock) snapshot = clients.ToArray();
        if (snapshot.Length == 0) return;
        await Task.WhenAll(snapshot.Select(client => SendAsync(client, data, type, token)));
    }

    private async Task SendAsync(AudioClient client, byte[] data, WebSocketMessageType type, CancellationToken token) {
        await client.SendLock.WaitAsync(token);
        try {
            if (client.Socket.State == WebSocketState.Open)
                await client.Socket.SendAsync(new ArraySegment<byte>(data), type, true, token);
        }
        catch {
            lock (clientsLock) clients.Remove(client);
            try { client.Socket.Abort(); } catch { }
        }
        finally { client.SendLock.Release(); }
    }

    private void RefreshKey() {
        try {
            if (!File.Exists(keyPath)) return;
            var writeTime = File.GetLastWriteTimeUtc(keyPath);
            if (key is not null && writeTime == keyWriteTime) return;
            var text = File.ReadAllText(keyPath).Trim();
            var next = Convert.FromHexString(text);
            if (next.Length != 32) return;
            key = next;
            keyWriteTime = writeTime;
        }
        catch { key = null; }
    }

    private bool ReadTag(byte[] data, int size, int tagOffset) {
        if (key is null || size < tagOffset + 16) return false;
        var body = new byte[size - 16];
        Buffer.BlockCopy(data, 0, body, 0, tagOffset);
        var tail = size - tagOffset - 16;
        if (tail > 0) Buffer.BlockCopy(data, tagOffset + 16, body, tagOffset, tail);
        var digest = HMACSHA256.HashData(key, body);
        return CryptographicOperations.FixedTimeEquals(digest.AsSpan(0, 16), data.AsSpan(tagOffset, 16));
    }

    private void Sign(byte[] data, int size, int tagOffset) {
        if (key is null) return;
        var body = new byte[size - 16];
        Buffer.BlockCopy(data, 0, body, 0, tagOffset);
        var tail = size - tagOffset - 16;
        if (tail > 0) Buffer.BlockCopy(data, tagOffset + 16, body, tagOffset, tail);
        var digest = HMACSHA256.HashData(key, body);
        digest.AsSpan(0, 16).CopyTo(data.AsSpan(tagOffset, 16));
    }

    private static bool IsCurrent(long timestamp, long now) =>
        timestamp <= now + 1_000_000_000 && timestamp + 1_000_000_000 >= now;

    private static bool HasMagic(byte[] data, string magic) =>
        data.Length >= 8 && Encoding.ASCII.GetBytes(magic).AsSpan().SequenceEqual(data.AsSpan(0, 8));

    private static uint ReadU32(byte[] data, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
    private static int ReadI32(byte[] data, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4));
    private static ulong ReadU64(byte[] data, int offset) =>
        BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(offset, 8));
    private static void WriteU32(byte[] data, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset, 4), value);
    private static void WriteU64(byte[] data, int offset, ulong value) =>
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(offset, 8), value);
    private static long ToLong(ulong value) => value > long.MaxValue ? -1 : (long)value;

    private static long NowNs() =>
        (long)(Stopwatch.GetTimestamp() * (1_000_000_000.0 / Stopwatch.Frequency));

    private sealed class LinkClock {
        private long offset, targetOffset, adjustmentAt;
        private long bestRtt = long.MaxValue, bestAt;
        public bool Valid { get; private set; }

        public void Reset() {
            Valid = false;
            bestRtt = long.MaxValue;
            bestAt = 0;
            offset = targetOffset = adjustmentAt = 0;
        }

        private long OffsetAt(long timestamp) {
            var elapsed = Math.Max(0, timestamp - adjustmentAt);
            var limit = elapsed / 10_000;
            var difference = targetOffset - offset;
            return offset + Math.Clamp(difference, -limit, limit);
        }

        public bool Observe(long t1, long t2, long t3, long t4, out bool changed) {
            changed = false;
            if (t1 < 0 || t2 < 0 || t3 < t2 || t4 < t1 ||
                t4 - t1 > 100_000_000 || t3 - t2 > t4 - t1)
                return false;
            var rtt = (t4 - t1) - (t3 - t2);
            var candidate = ((t1 - t2) / 2) + ((t4 - t3) / 2);
            var jump = Valid && Math.Abs((double)candidate - OffsetAt(t3)) > 50_000_000;
            if (!Valid || jump || rtt <= bestRtt + (t4 - bestAt) / 1000) {
                changed = jump;
                offset = !Valid || jump ? candidate : OffsetAt(t3);
                targetOffset = candidate;
                adjustmentAt = t3;
                bestRtt = rtt;
                bestAt = t4;
                Valid = true;
            }
            return true;
        }

        public bool Translate(ref long timestamp) {
            if (!Valid) return false;
            var correction = OffsetAt(timestamp);
            if ((correction < 0 && timestamp < -correction) ||
                (correction > 0 && timestamp > long.MaxValue - correction))
                return false;
            timestamp += correction;
            return true;
        }
    }
}

