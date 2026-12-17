# Streamlabs Desktop port notes

Work is confined to the `streamlabs-desktop-port` branch of this fork. The original OBSJukebox repository and this fork's `main` branch are not being changed.

## Target

- Streamlabs Desktop 1.22.6
- Windows 10/11 x64
- Geometry Dash 2.2091 with Geode 6.1.x
- Normal Geometry Dash music and sound effects
- No Fleeym Jukebox or Node IDs dependency in the standalone capture mod

## Current design

The supported Streamlabs route is a local .NET companion plus a normal Streamlabs Desktop Browser Source. A native OBS plugin is not required for this route.

### Geometry Dash capture mod

The root Geode target builds only:

- `src/CaptureOnly.cpp` — publishes minimal session/clock metadata and schedules FMOD taps.
- `src/Bridge.cpp` — authenticated loopback session and clock synchronization.
- `src/AudioTap.cpp` — captures the global effects bus (stream 0) and background-music bus (stream 1).

The mod sends authenticated packets to UDP port 39022 on loopback. The standalone mod metadata does not declare Fleeym Jukebox or Node IDs dependencies. The link key is written to `%LOCALAPPDATA%\OBS Jukebox\link-key`; the legacy folder name is retained for compatibility.

### Windows companion

`streamlabs-bridge/Program.cs` is a .NET 8 local receiver:

- Receives and authenticates GDSONG1 session heartbeats, GDCLK1 clock probes/replies, and GDSFX3 audio packets.
- Synchronizes the game's monotonic clock to the companion clock.
- Maintains timestamp-ordered queues for music and effects separately, then mixes both on a shared 48 kHz timeline.
- Serves the browser source and WebSocket on `127.0.0.1:39023`.
- Binds the UDP listener to `127.0.0.1:39022`.
- Checks the WebSocket Origin against the bundled local page's origin.

### Streamlabs source

`streamlabs-source/index.html` and `pcm-worklet.js` are served by the companion. Add a Browser Source in Streamlabs Desktop with this URL:

`http://127.0.0.1:39023/`

The page plays 48 kHz stereo float32 PCM in 10 ms blocks using an AudioWorklet. Append `?debug=1` to show diagnostic status.

## Build and run the receiver

Install the .NET 8 SDK, then from the repository root:

```powershell
dotnet build streamlabs-bridge/StreamlabsBridge.csproj -c Release
dotnet run --project streamlabs-bridge/StreamlabsBridge.csproj
```

To publish a self-contained Windows x64 build:

```powershell
dotnet publish streamlabs-bridge/StreamlabsBridge.csproj -c Release -r win-x64 --self-contained true -o artifacts/streamlabs-bridge
```

The GitHub Actions workflow `.github/workflows/streamlabs-bridge.yml` performs the build and publish and uploads a short-lived artifact when successful.

## Status and remaining work

**Experimental — not release-ready**

Implemented in source:
- Standalone dual-bus FMOD capture mod.
- Authenticated loopback UDP protocol and clock synchronization.
- .NET 8 receiver with timestamp-based music/effects mixing.
- Streamlabs Browser Source and AudioWorklet.
- CI workflow for a self-contained Windows x64 companion artifact.

Not yet verified:
- A successful Geode mod build and install on the target Geometry Dash/Geode versions.
- A successful .NET build/publish artifact from GitHub Actions.
- Live playback in Streamlabs Desktop 1.22.6.
- Audio behavior through menu music, level transitions, editor/playtest, pause/resume, and long sessions.

Next steps:
1. Confirm CI builds and inspect logs for any compiler or publish errors.
2. Build the Geode mod and test it without Fleeym Jukebox installed.
3. Run the .NET companion and add the Browser Source in Streamlabs Desktop 1.22.6.
4. Verify music and effects overlap correctly, stay synchronized, and do not drift or clip.
5. Replace the obsolete OBS-only installer with a Streamlabs-specific setup once the runtime test passes.

## Compatibility caution

The old OBS native plugin and installer remain in the repository for the original OBS path. They are not the Streamlabs integration and should not be installed as part of this test. Streamlabs Desktop's native third-party libobs plugin ABI/search path has not been verified; the Browser Source route avoids depending on that assumption.


## Playback recovery and CI queue (2026-12-17)

- The AudioWorklet now returns to its 50 ms prebuffer state whenever its PCM queue empties. After a short browser/WebSocket/CPU stall, it waits for fresh buffered audio before resuming instead of immediately playing the first arriving packet and risking repeated tiny dropouts.
- The Streamlabs bridge workflow now uses a concurrency group with cancellation of superseded runs, to avoid accumulating redundant builds after rapid branch updates.
- The newest Windows bridge workflow is still queued in GitHub Actions. Its job has not started, so there is no compiler or publish result to report yet.


## Standalone Geode build (2026-12-17)

- Added `.github/workflows/streamlabs-mod.yml` to build the Windows Geode package independently of the legacy OBS installer workflow.
- The workflow uses the repository's pinned Geode Docker image and dependency lock, then uploads `local.separate_song.geode` as a 14-day artifact.
- This separates the key mod-compilation check from OBS-specific packaging. It does not replace installing the artifact and testing it in Geometry Dash.
