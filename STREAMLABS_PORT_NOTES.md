# Streamlabs Desktop port notes

Work is confined to the streamlabs-routing-controls branch. The supported destination is Streamlabs Desktop using a local .NET companion and Browser Source; the native OBS plugin is not used.

## Target

- Streamlabs Desktop 1.22.6
- Windows 10/11 x64
- Geometry Dash 2.2091 with Geode 6.1.x
- Fleeym Jukebox 3.9.x and Node IDs 1.23.x
- Separate Game and Streamlabs song selections

## Geometry Dash mod

The Geode target now uses the original song-tracking and Jukebox UI sources:

- src/main.cpp — samples every active FMOD music channel, resolves the selected Streamlabs song through Jukebox, and publishes per-channel timing/path metadata.
- src/JukeboxLink.cpp — restores the additional Streamlabs checkbox in the Jukebox list and right-click selection behavior.
- src/PauseVolume.cpp — restores the Game / Streamlabs target button in the level pause menu and routes the existing sliders to game volume or the saved Streamlabs output volumes.
- src/AudioTap.cpp and src/EffectsPlayback.cpp — capture the SFX bus and preserve capture when the in-game SFX volume is muted but the Streamlabs SFX volume is nonzero.
- src/Bridge.cpp — sends authenticated per-channel song metadata and audio-clock packets to the local companion.

The package depends on Fleeym Jukebox 3.9.x and Node IDs 1.23.x. Jukebox's Game selection continues to determine what Geometry Dash plays; the added Streamlabs selection determines which file is served to Streamlabs.

## Local .NET companion

streamlabs-bridge/Program.cs:

- Receives authenticated GDSONG1 per-channel metadata, clock-sync packets, and GDSFX3 audio packets.
- Serves selected local song files through a loopback-only HTTP endpoint with byte-range support.
- Ignores the raw mixed music bus so the original Game song is not doubled in Streamlabs.
- Applies the Streamlabs SFX volume to captured stream 0.
- Continues mixing captured sound effects into 48 kHz stereo PCM blocks.

## Streamlabs Browser Source

Add a Browser Source with:

http://127.0.0.1:39023/

The source plays each selected song file in its own synchronized HTML audio track and receives sound effects as 10 ms stereo float32 PCM blocks through an AudioWorklet. Append ?debug=1 to show diagnostic status. The visual bridge dashboard is served at http://127.0.0.1:39023/health and the raw JSON diagnostics remain at http://127.0.0.1:39023/health.json.

## Windows desktop bridge

The published Windows x64 bridge is a self-contained desktop application. Double-click `StreamlabsBridge.exe` and keep its window open while streaming. The window shows live connection, audio, and replacement-song status, and provides buttons to open the Browser Source or health dashboard and copy the Browser Source URL. No separate .NET runtime installation is needed for the published app.

## Build the companion

```powershell
dotnet build streamlabs-bridge/StreamlabsBridge.csproj -c Release
dotnet run --project streamlabs-bridge/StreamlabsBridge.csproj
```

The companion listens on UDP 127.0.0.1:39022 and HTTP/WebSocket 127.0.0.1:39023. Its local link key is created by the Geode mod at %LOCALAPPDATA%\OBS Jukebox\link-key; the legacy directory name is retained for compatibility.

## Validation status

**Experimental — not release-ready.** The source changes on this branch have not yet been confirmed by the Geode CI build, the .NET build, or an end-to-end Geometry Dash / Streamlabs session.

Manual validation still needed:

1. Build/install the updated Geode package with Fleeym Jukebox and Node IDs.
2. Confirm the Game and Streamlabs checkboxes appear in the Jukebox song list.
3. Confirm the Game / Streamlabs switch appears in the level pause menu and each slider changes the intended target.
4. Select different Game and OBS songs and confirm only the Streamlabs selection plays through the Streamlabs Browser Source.
5. Check offsets, pauses, restarts, level transitions, song channels/triggers, and SFX mixing for drift, clipping, or audio gaps.

The browser-based song player currently relies on formats supported by the embedded Chromium media decoder (MP3, Ogg, WAV, M4A/MP4, AAC). Pitch-shift stages from other mods and more complex FMOD fades have not yet been fully reproduced in the browser path.
