using System.Buffers;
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
using System.Windows.Forms;

internal static class Program {
    [STAThread]
    private static void Main() {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var stop = new CancellationTokenSource();
        using var timerResolution = new TimerResolution();
        var window = new BridgeWindow();
        _ = window.Handle;
        window.FormClosed += (_, _) => stop.Cancel();

        var bridgeTask = Task.Run(async () => {
            try {
                var bridge = new LocalBridge();
                await bridge.RunAsync(stop.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception) {
                window.ShowBridgeError(exception);
            }
        });

        Application.Run(window);
        stop.Cancel();
        try {
            bridgeTask.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) { }
    }
}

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
    public required long Timestamp { get; set; }
    public required uint Sequence { get; init; }
    public required uint SampleRate { get; init; }
    public required int Frames { get; init; }
    public required float[] Samples { get; init; }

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
    private readonly object songLock = new();
    private readonly Dictionary<int, SongTrack> songs = [];
    private float effectsVolume = 1f;

    private sealed class SongTrack {
        public string Path = "";
        public string Name = "";
        public int Epoch;
        public bool Active, Playing, Looping;
        public double Position, Rate = 1, Offset, LoopStart, LoopEnd;
        public float Gain, Volume;
        public long LastBroadcast;
        public long LastFileCheck;
    }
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
    private long voicePacketsReceived;
    private long lastVoicePacket;
    private long lastProbe;
    private long lastAudioReceived;
    private volatile bool connected;
    private volatile bool audioSeen;
    private volatile bool captureEnabled = true;
    private volatile string status = "Waiting for Geometry Dash";

    public async Task RunAsync(CancellationToken token) {
        RefreshKey();
        if (key is null)
            Console.WriteLine("Waiting for the Geometry Dash mod to create its local link key.");

        // Slim hosting avoids registering the full default ASP.NET Core feature set;
        // this companion only needs minimal endpoints, static files and WebSockets.
        var builder = WebApplication.CreateSlimBuilder(Array.Empty<string>());
        builder.WebHost.UseUrls($"http://127.0.0.1:{HttpPort}");
        var app = builder.Build();
        app.UseWebSockets();

        app.MapGet("/", async context => await ServeFile(context, "index.html"));
        app.MapGet("/pcm-worklet.js", async context => await ServeFile(context, "pcm-worklet.js"));
        app.MapGet("/health", async context => await ServeFile(context, "health.html"));
        app.MapGet("/health.json", (HttpRequest request) => HealthResult(request));
        app.MapGet("/api/health", (HttpRequest request) => HealthResult(request));
        app.MapGet("/song/{channel:int}", (int channel) => SongFileResult(channel));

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

    private IResult HealthResult(HttpRequest request) {
        // Absolute local paths are returned only when the user explicitly turns Safe Mode off.
        var includePaths = request.Query.TryGetValue("details", out var detailFlag) && detailFlag == "1";
        object[] tracks;
        lock (songLock) {
            tracks = songs.OrderBy(pair => pair.Key).Select(pair => includePaths
                ? (object)new {
                    channel = pair.Key,
                    name = pair.Value.Name,
                    active = pair.Value.Active,
                    playing = pair.Value.Playing,
                    file = Path.GetFileName(pair.Value.Path),
                    filePath = pair.Value.Path,
                    fileSupported = IsSupportedAudioPath(pair.Value.Path),
                    fileExists = !string.IsNullOrEmpty(pair.Value.Path) && File.Exists(pair.Value.Path)
                }
                : new {
                    channel = pair.Key,
                    name = pair.Value.Name,
                    active = pair.Value.Active,
                    playing = pair.Value.Playing,
                    file = Path.GetFileName(pair.Value.Path),
                    fileSupported = IsSupportedAudioPath(pair.Value.Path),
                    fileExists = !string.IsNullOrEmpty(pair.Value.Path) && File.Exists(pair.Value.Path)
                }).ToArray();
        }
        var lastVoice = Interlocked.Read(ref lastVoicePacket);
        var lastGlobal = Interlocked.Read(ref lastSongReceived);
        return Results.Ok(new {
            ok = true, status, connected, audioSeen, captureEnabled,
            linkKeyPresent = key is not null,
            voicePacketsReceived = Interlocked.Read(ref voicePacketsReceived),
            lastVoicePacketAgeMs = lastVoice == 0 ? (long?)null : Math.Max(0, (NowNs() - lastVoice) / 1_000_000),
            lastGlobalPacketAgeMs = lastGlobal == 0 ? (long?)null : Math.Max(0, (NowNs() - lastGlobal) / 1_000_000),
            songTracks = tracks
        });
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
        if (key is null || ReadU32(data, 8) != 7 || !ReadTag(data, data.Length, 1696))
            return;

        var channel = ReadI32(data, 1312);
        if (channel < -1 || channel >= 64) return;
        var newSession = ReadU64(data, 1304);
        if (newSession == 0) return;

        if (channel == -1) {
            var newGameSession = session != newSession || gamePeer is null || gamePeer.Port != from.Port;
            var wasConnected = connected;
            if (newGameSession) {
                session = newSession;
                gamePeer = new IPEndPoint(from.Address, from.Port);
                clock.Reset();
                probes.Clear();
                lock (queueLock) {
                    ClearAudioQueuesUnsafe();
                    Array.Clear(effectsPorts, 0, effectsPorts.Length);
                    Array.Clear(lastEffectsReceived, 0, lastEffectsReceived.Length);
                }
                lock (songLock) songs.Clear();
                audioSeen = false;
                await BroadcastJsonAsync(new { type = "songs-reset" }, token);
            }

            Interlocked.Exchange(ref lastSongReceived, now);
            connected = true;
            var enabled = (ReadU32(data, 12) & 1) != 0;
            var captureChanged = newGameSession || enabled != captureEnabled;
            captureEnabled = enabled;
            effectsVolume = enabled ? SafeVolume(ReadSingle(data, 1292)) : 0f;
            if (captureChanged)
                await BroadcastJsonAsync(new { type = "capture", enabled }, token);

            if (newGameSession || !wasConnected)
                await SetStatusAsync(true, "Geometry Dash connected — synchronizing audio", token);
            if (now - lastProbe >= 250_000_000)
                await SendProbeAsync(now, token);
            return;
        }

        // Voice packets are accepted only after the authenticated global heartbeat establishes
        // this Geometry Dash process and its UDP source port.
        if (session != newSession || gamePeer is null || gamePeer.Port != from.Port)
            return;

        Interlocked.Increment(ref voicePacketsReceived);
        Interlocked.Exchange(ref lastVoicePacket, now);
        var flags = ReadU32(data, 12);
        var path = ReadText(data, 264, 1024);
        var name = ReadText(data, 168, 96);
        var supported = IsSupportedAudioPath(path);
        var epoch = unchecked((int)ReadU32(data, 16));
        var position = SafeDouble(ReadDouble(data, 24), 0);
        var rate = Math.Clamp(SafeDouble(ReadDouble(data, 32), 1), 0.05, 8.0);
        var offset = SafeDouble(ReadDouble(data, 40), 0);
        var gain = SafeVolume(ReadSingle(data, 1316));
        var volume = SafeVolume(ReadSingle(data, 1288));
        var looping = (flags & 4) != 0;
        var loopStart = Math.Max(0, SafeDouble(ReadDouble(data, 1420), 0));
        var loopEnd = Math.Max(0, SafeDouble(ReadDouble(data, 1428), 0));
        var shouldBroadcast = false;
        var available = false;
        var playing = false;

        lock (songLock) {
            if (!songs.TryGetValue(channel, out var track)) {
                track = new SongTrack();
                songs[channel] = track;
            }

            var pathChanged = track.Path != path || track.Epoch != epoch;
            var previousAvailable = track.Active;
            if (pathChanged || now - track.LastFileCheck >= 1_000_000_000) {
                track.Active = supported && File.Exists(path);
                track.LastFileCheck = now;
            }

            available = track.Active;
            playing = available && (flags & 1) != 0 && (flags & 2) != 0;
            shouldBroadcast = pathChanged || track.Name != name ||
                previousAvailable != available || track.Playing != playing ||
                track.Looping != looping || Math.Abs(track.Gain - gain) > 0.01f ||
                Math.Abs(track.Volume - volume) > 0.01f ||
                now - track.LastBroadcast >= 150_000_000;

            track.Path = path;
            track.Name = name;
            track.Epoch = epoch;
            track.Playing = playing;
            track.Looping = looping;
            track.Position = position;
            track.Rate = rate;
            track.Offset = offset;
            track.Gain = gain;
            track.Volume = volume;
            track.LoopStart = loopStart;
            track.LoopEnd = loopEnd;
            if (shouldBroadcast) track.LastBroadcast = now;
        }

        if (shouldBroadcast) {
            await BroadcastJsonAsync(new {
                type = "song",
                channel,
                epoch,
                active = available,
                playing,
                url = available ? $"/song/{channel}?v={epoch}" : "",
                position,
                rate,
                offset,
                gain,
                volume,
                looping,
                loopStart,
                loopEnd,
                name
            }, token);
        }
    }

    private IResult SongFileResult(int channel) {
        string path;
        lock (songLock) {
            if (!songs.TryGetValue(channel, out var track) || !track.Active ||
                string.IsNullOrEmpty(track.Path))
                return Results.NotFound();
            path = track.Path;
        }
        if (!Path.IsPathRooted(path) || !File.Exists(path)) return Results.NotFound();
        var contentType = Path.GetExtension(path).ToLowerInvariant() switch {
            ".mp3" => "audio/mpeg",
            ".ogg" or ".oga" => "audio/ogg",
            ".wav" => "audio/wav",
            ".m4a" or ".mp4" => "audio/mp4",
            ".aac" => "audio/aac",
            ".flac" => "audio/flac",
            _ => "application/octet-stream"
        };
        return Results.File(path, contentType, enableRangeProcessing: true);
    }

    private Task BroadcastJsonAsync(object message, CancellationToken token) =>
        BroadcastAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, token);

    // Kept synchronous so the span-based extension check remains C# 12/.NET 8 compatible.
    private static bool IsSupportedAudioPath(string path) {
        if (!Path.IsPathRooted(path)) return false;
        var extension = Path.GetExtension(path.AsSpan());
        return extension.Equals(".mp3".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".ogg".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".oga".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".wav".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".m4a".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".mp4".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".aac".AsSpan(), StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".flac".AsSpan(), StringComparison.OrdinalIgnoreCase);
    }

    private static float SafeVolume(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f;

    private static double SafeDouble(double value, double fallback) =>
        double.IsFinite(value) ? value : fallback;

    private static float ReadSingle(byte[] data, int offset) =>
        BitConverter.Int32BitsToSingle(ReadI32(data, offset));

    private static double ReadDouble(byte[] data, int offset) =>
        BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(offset, 8)));

    private static string ReadText(byte[] data, int offset, int length) {
        var bytes = data.AsSpan(offset, length);
        var end = bytes.IndexOf((byte)0);
        if (end >= 0) bytes = bytes[..end];
        return Encoding.UTF8.GetString(bytes);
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
            if (clockJump)
                ClearAudioQueuesUnsafe();

            while (pending.Count > 0) {
                var waiting = pending.Dequeue();
                var translated = waiting.Timestamp;
                if (clock.Translate(ref translated) && IsCurrent(translated, now))
                    { waiting.Timestamp = translated; QueuePacket(waiting); }
                else
                    ArrayPool<float>.Shared.Return(waiting.Samples, clearArray: false);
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

        // Music is reconstructed from authenticated per-channel file selections below.
        // Ignore the raw mixed music bus so the original in-game song is not doubled in Streamlabs.
        if (stream == 1) return;

        var sampleCount = (int)frames * 2;
        var samples = ArrayPool<float>.Shared.Rent(sampleCount);
        for (var i = 0; i < sampleCount; i++) {
            samples[i] = BitConverter.Int32BitsToSingle(ReadI32(data, 60 + i * 4));
            if (!float.IsFinite(samples[i])) {
                ArrayPool<float>.Shared.Return(samples, clearArray: false);
                return;
            }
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
                now - lastEffectsReceived[index] <= 2_000_000_000) {
                ArrayPool<float>.Shared.Return(packet.Samples, clearArray: false);
                return;
            }
            effectsPorts[index] = from.Port;
            lastEffectsReceived[index] = now;

            if (!clock.Valid) {
                pending.Enqueue(packet);
                while (pending.Count > 256) {
                    var dropped = pending.Dequeue();
                    ArrayPool<float>.Shared.Return(dropped.Samples, clearArray: false);
                }
                return;
            }
            var translated = packet.Timestamp;
            if (!clock.Translate(ref translated) || !IsCurrent(translated, now)) {
                ArrayPool<float>.Shared.Return(packet.Samples, clearArray: false);
                return;
            }
            packet.Timestamp = translated;
            QueuePacket(packet);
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

    // Must be called while holding queueLock.
    private void ClearAudioQueuesUnsafe() {
        foreach (var queue in queues) {
            foreach (var packet in queue)
                ArrayPool<float>.Shared.Return(packet.Samples, clearArray: false);
            queue.Clear();
        }
        while (pending.Count > 0) {
            var packet = pending.Dequeue();
            ArrayPool<float>.Shared.Return(packet.Samples, clearArray: false);
        }
    }

    private void QueuePacket(AudioPacket packet) {
        var queue = queues[packetStream(packet)];
        var index = queue.BinarySearch(packet, PacketComparer);
        if (index < 0) index = ~index;
        if (index < queue.Count && queue[index].Timestamp == packet.Timestamp) {
            ArrayPool<float>.Shared.Return(packet.Samples, clearArray: false);
            return;
        }

        queue.Insert(index, packet);
        while (queue.Count > 128) {
            var dropped = queue[0];
            queue.RemoveAt(0);
            ArrayPool<float>.Shared.Return(dropped.Samples, clearArray: false);
        }
    }

    private static int packetStream(AudioPacket packet) => packet.Stream;

    private void MixBlock(long timestamp, float[] output) {
        Array.Clear(output, 0, FramesPerBlock * 2);
        // Keep the existing per-channel music design; only stream 0 carries captured SFX.
        MixStream(0, timestamp, output);
    }

    private void MixStream(int stream, long timestamp, float[] output) {
        var gain = stream == 0 ? SafeVolume(Volatile.Read(ref effectsVolume)) : 0f;
        if (gain <= 0f) return;

        lock (queueLock) {
            var queue = queues[stream];
            var packetIndex = 0;
            AudioPacket? packet = null;
            long packetEnd = 0;

            for (var frame = 0; frame < FramesPerBlock; frame++) {
                var sampleTime = timestamp + (long)frame * 1_000_000_000 / SampleRate;

                while (packetIndex < queue.Count) {
                    var candidate = queue[packetIndex];
                    if (sampleTime < candidate.Timestamp) {
                        packet = null;
                        break;
                    }

                    packetEnd = candidate.Timestamp +
                        (long)candidate.Frames * 1_000_000_000 / candidate.SampleRate;
                    if (sampleTime >= packetEnd) {
                        packetIndex++;
                        continue;
                    }

                    packet = candidate;
                    break;
                }

                if (packet is null || sampleTime < packet.Timestamp || sampleTime >= packetEnd)
                    continue;

                var position = (sampleTime - packet.Timestamp) *
                    (double)packet.SampleRate / 1_000_000_000;
                var a = Math.Clamp((int)position, 0, packet.Frames - 1);
                var b = Math.Min(a + 1, packet.Frames - 1);
                var blend = Math.Clamp(position - a, 0, 1);
                var outputIndex = frame * 2;
                var sampleIndex = a * 2;
                var nextIndex = b * 2;

                output[outputIndex] +=
                    (float)(packet.Samples[sampleIndex] +
                    (packet.Samples[nextIndex] - packet.Samples[sampleIndex]) * blend) * gain;
                output[outputIndex + 1] +=
                    (float)(packet.Samples[sampleIndex + 1] +
                    (packet.Samples[nextIndex + 1] - packet.Samples[sampleIndex + 1]) * blend) * gain;
            }

            var staleBefore = timestamp - 200_000_000;
            while (queue.Count > 0 &&
                   queue[0].Timestamp + (long)queue[0].Frames * 1_000_000_000 / queue[0].SampleRate < staleBefore) {
                var expired = queue[0];
                queue.RemoveAt(0);
                ArrayPool<float>.Shared.Return(expired.Samples, clearArray: false);
            }
        }
    }

    private bool HasAudioClients() {
        lock (clientsLock) return clients.Count > 0;
    }

    private async Task OutputLoopAsync(CancellationToken token) {
        var blockStart = NowNs() - BufferNs;
        var nextTick = Stopwatch.GetTimestamp();
        const int sampleCount = FramesPerBlock * 2;
        const int byteCount = sampleCount * sizeof(float);

        while (!token.IsCancellationRequested) {
            var shouldStream = captureEnabled && audioSeen && HasAudioClients();

            if (shouldStream) {
                var samples = ArrayPool<float>.Shared.Rent(sampleCount);
                var bytes = ArrayPool<byte>.Shared.Rent(byteCount);
                try {
                    MixBlock(blockStart, samples);
                    Buffer.BlockCopy(samples, 0, bytes, 0, byteCount);
                    await BroadcastAsync(bytes, byteCount, token);
                }
                finally {
                    ArrayPool<float>.Shared.Return(samples, clearArray: false);
                    ArrayPool<byte>.Shared.Return(bytes, clearArray: false);
                }

                blockStart += BlockNs;
                nextTick += Math.Max(1, Stopwatch.Frequency / 100);
            }
            else {
                // No listener or no game audio: avoid mixing, allocating, and waking 100x/sec.
                nextTick = Stopwatch.GetTimestamp() + Math.Max(1, Stopwatch.Frequency / 10);
            }

            var remainingTicks = nextTick - Stopwatch.GetTimestamp();
            if (remainingTicks > 0) {
                var delayMs = (int)Math.Max(1,
                    Math.Ceiling(remainingTicks * 1000.0 / Stopwatch.Frequency));
                await Task.Delay(delayMs, token);
            }

            var now = NowNs();
            if (!shouldStream || blockStart + BufferNs < now - 100_000_000) {
                blockStart = now - BufferNs;
                nextTick = Stopwatch.GetTimestamp();
            }

            if (connected && now - Interlocked.Read(ref lastSongReceived) > 1_000_000_000) {
                connected = false;
                audioSeen = false;
                lock (songLock) songs.Clear();
                lock (queueLock) ClearAudioQueuesUnsafe();
                await BroadcastJsonAsync(new { type = "songs-reset" }, token);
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

    private Task BroadcastAsync(byte[] data, WebSocketMessageType type, CancellationToken token) =>
        BroadcastSegmentAsync(new ArraySegment<byte>(data), type, token);

    private Task BroadcastAsync(byte[] data, int length, CancellationToken token) =>
        BroadcastSegmentAsync(new ArraySegment<byte>(data, 0, length), WebSocketMessageType.Binary, token);

    private async Task BroadcastSegmentAsync(ArraySegment<byte> data, WebSocketMessageType type, CancellationToken token) {
        AudioClient? single = null;
        AudioClient[]? multiple = null;
        lock (clientsLock) {
            if (clients.Count == 1) single = clients[0];
            else if (clients.Count > 1) multiple = clients.ToArray();
        }

        if (single is not null) {
            await SendAsync(single, data, type, token);
            return;
        }
        if (multiple is null) return;
        await Task.WhenAll(multiple.Select(client => SendAsync(client, data, type, token)));
    }

    private Task SendAsync(AudioClient client, byte[] data, WebSocketMessageType type, CancellationToken token) =>
        SendAsync(client, new ArraySegment<byte>(data), type, token);

    private async Task SendAsync(AudioClient client, ArraySegment<byte> data, WebSocketMessageType type, CancellationToken token) {
        await client.SendLock.WaitAsync(token);
        try {
            if (client.Socket.State == WebSocketState.Open)
                await client.Socket.SendAsync(data, type, true, token);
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
        var localKey = key;
        // Largest supported datagram is the fixed-size v3 effects packet (4156 bytes).
        if (localKey is null || size > 4156 || size < 16 || tagOffset < 0 || tagOffset > size - 16)
            return false;

        Span<byte> body = stackalloc byte[size - 16];
        Span<byte> digest = stackalloc byte[32];
        data.AsSpan(0, tagOffset).CopyTo(body);
        var tail = size - tagOffset - 16;
        if (tail > 0) data.AsSpan(tagOffset + 16, tail).CopyTo(body[tagOffset..]);
        HMACSHA256.HashData(localKey, body, digest);
        return CryptographicOperations.FixedTimeEquals(digest[..16], data.AsSpan(tagOffset, 16));
    }

    private void Sign(byte[] data, int size, int tagOffset) {
        var localKey = key;
        if (localKey is null || size > 4156 || size < 16 || tagOffset < 0 || tagOffset > size - 16)
            return;

        Span<byte> body = stackalloc byte[size - 16];
        Span<byte> digest = stackalloc byte[32];
        data.AsSpan(0, tagOffset).CopyTo(body);
        var tail = size - tagOffset - 16;
        if (tail > 0) data.AsSpan(tagOffset + 16, tail).CopyTo(body[tagOffset..]);
        HMACSHA256.HashData(localKey, body, digest);
        digest[..16].CopyTo(data.AsSpan(tagOffset, 16));
    }

        private static bool IsCurrent(long timestamp, long now) =>
        timestamp <= now + 1_000_000_000 && timestamp + 1_000_000_000 >= now;

    private static bool HasMagic(byte[] data, string magic) {
        if (data.Length < 8 || magic.Length != 8) return false;
        Span<byte> expected = stackalloc byte[8];
        Encoding.ASCII.GetBytes(magic.AsSpan(), expected);
        return expected.SequenceEqual(data.AsSpan(0, 8));
    }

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

