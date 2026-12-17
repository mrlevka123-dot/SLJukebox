# Streamlabs Jukebox (development branch)

This branch is an experimental standalone Geometry Dash audio-capture prototype.

## What is implemented

- Captures Geometry Dash background music directly from its FMOD background-music channel.
- Captures Geometry Dash sound effects directly from its FMOD global channel.
- Does not require Fleeym's Jukebox Geode mod or Node IDs.
- Sends the two streams over an authenticated local loopback connection.
- Includes an experimental .NET desktop companion and a Streamlabs Browser Source that can play 48 kHz stereo PCM over a local WebSocket.

## Try the current prototype

1. Build/install the Geode mod package from this branch in Geometry Dash.
2. Start Geometry Dash so the mod creates its local link key.
3. Run the desktop companion from this repository with .NET 8 installed:

   `dotnet run --project streamlabs-bridge/StreamlabsBridge.csproj`

4. In Streamlabs Desktop, add a Browser Source with this URL:

   `http://127.0.0.1:39023/`

The companion listens only on localhost. It receives the mod's authenticated UDP audio on port 39022 and serves the browser source on port 39023. If another receiver (including the old OBS plugin) is already using UDP port 39022, close it before starting this companion.

## Important status

This is **not a finished Streamlabs release**. The standalone Geode sender, local receiver, and browser playback page have been implemented in source, but the builds and end-to-end in-game audio path still need to pass automated and manual tests. The old OBS installer scripts are not a Streamlabs installer and should not be used.

## Requirements for the current prototype

- Windows x64 for the local .NET companion
- .NET 8 SDK/runtime for `dotnet run`
- Geometry Dash 2.2091
- Geode 6.1.x

## Development

The standalone Geode target compiles only:

- `src/CaptureOnly.cpp` — session/clock heartbeat and FMOD tap scheduling
- `src/Bridge.cpp` — authenticated local session and clock synchronization
- `src/AudioTap.cpp` — direct FMOD capture of music and sound effects

The desktop receiver is in `streamlabs-bridge/`; the Browser Source is in `streamlabs-source/`.

See [Streamlabs port notes](STREAMLABS_PORT_NOTES.md) for architecture and testing status.
