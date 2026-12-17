# Streamlabs Desktop audio bridge

The supported development path is the .NET 8 companion in this folder. It receives authenticated audio from the standalone Geometry Dash Geode capture mod, aligns the music and effects streams using the mod's clock-sync packets, mixes them into 48 kHz stereo PCM, and serves the result to a normal Streamlabs Desktop Browser Source.

## Requirements

- Windows 10 or 11 (x64)
- .NET 8 SDK
- Geometry Dash with this branch's standalone Geode capture mod installed and enabled
- Streamlabs Desktop

## Run from the repository

From the repository root:

```powershell
dotnet run --project streamlabs-bridge/StreamlabsBridge.csproj
```

Keep the console window open while streaming. The companion listens only on loopback:
- HTTP/browser page: `http://127.0.0.1:39023/`
- WebSocket audio: `ws://127.0.0.1:39023/audio`
- Geometry Dash UDP: `127.0.0.1:39022`

In Streamlabs Desktop, add a **Browser Source** and set its URL to `http://127.0.0.1:39023/`. Set its dimensions to fit your scene; the page is transparent. To show diagnostic status, append `?debug=1` to the URL.

## Audio and security

- Authenticates the mod's song, clock-sync, and audio packets with the per-user HMAC-SHA256 link key.
- Keeps the UDP listener and HTTP/WebSocket server bound to `127.0.0.1`; it is not exposed to the LAN.
- Checks the WebSocket Origin against the bundled browser page's loopback origin to block unrelated websites from opening the audio socket.
- Uses clock probes to translate the game's monotonic timestamps to the companion's clock.
- Mixes the independent music and sound-effects buses on a shared 48 kHz timeline.
- Sends 10 ms stereo float32 PCM blocks to an AudioWorklet in the browser source.
- The browser source prebuffers audio and bounds its queue to limit latency.

The key is created by the Geode mod at `%LOCALAPPDATA%\OBS Jukebox\link-key`. The folder name is retained for compatibility with the capture mod.

## Build

```powershell
dotnet build streamlabs-bridge/StreamlabsBridge.csproj -c Release
dotnet publish streamlabs-bridge/StreamlabsBridge.csproj -c Release -r win-x64 --self-contained true
```

This is still a development build. It has not yet been verified in a live Streamlabs Desktop / Geometry Dash session, and no signed installer is available yet.
