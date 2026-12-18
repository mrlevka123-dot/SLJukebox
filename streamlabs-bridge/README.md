# Streamlabs Desktop audio bridge

The .NET 8 companion receives authenticated Geometry Dash song metadata, clock synchronization, and sound-effects PCM from the Geode mod. It serves selected song files to the Streamlabs Browser Source and mixes the captured SFX bus into 48 kHz stereo PCM.

## Requirements

- Windows 10 or 11 (x64)
- .NET 8 SDK
- Geometry Dash 2.2091 with Geode 6.1.x
- This branch's Streamlabs Jukebox mod, Fleeym Jukebox 3.9.x, and Node IDs 1.23.x
- Streamlabs Desktop

## Run from the repository

```powershell
dotnet run --project streamlabs-bridge/StreamlabsBridge.csproj
```

Keep the console window open while streaming. The companion listens only on loopback:
- HTTP/browser page and selected song files: http://127.0.0.1:39023/
- WebSocket audio and song updates: ws://127.0.0.1:39023/audio
- Geometry Dash UDP: 127.0.0.1:39022

In Streamlabs Desktop, add a **Browser Source** and set its URL to http://127.0.0.1:39023/. To show diagnostic status, append ?debug=1.

## Routing

- Geometry Dash continues playing the Game-selected song locally.
- The additional OBS checkbox in the Jukebox list selects the separate song that the Browser Source plays.
- Each active FMOD music channel is synchronized using its song path, playback position, rate, offset, volume, and loop metadata.
- The raw mixed music bus is not mixed into Streamlabs, preventing the Game song from being doubled.
- Sound effects remain captured from the FMOD global bus and are mixed by the companion.

The companion only serves local file paths received in authenticated packets from the loopback Geode mod. It is not exposed to the LAN. The link key is created at %LOCALAPPDATA%\OBS Jukebox\link-key; the directory name is retained for compatibility.

## Build

```powershell
dotnet build streamlabs-bridge/StreamlabsBridge.csproj -c Release
dotnet publish streamlabs-bridge/StreamlabsBridge.csproj -c Release -r win-x64 --self-contained true
```

This is still an experimental development build. Validate song formats, file seeking, audio synchronization, pause/resume, level changes, SFX volume, and long sessions before relying on it live.
