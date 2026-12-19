# Streamlabs Jukebox (development branch)

This branch ports the original Jukebox song-routing controls to Streamlabs Desktop.

## What this branch is intended to do

- Keep the selected **Game** song playing through Geometry Dash as usual.
- Let you choose a separate **Streamlabs** song in the Fleeym Jukebox song list for Streamlabs.
- Restore the Game / Streamlabs target switch in Geometry Dash's level pause menu, so the two volume sliders edit either game's volume or Streamlabs' output volume.
- Send Geometry Dash sound effects to the local .NET companion as authenticated PCM.
- Send selected music files through the local .NET companion to the Streamlabs Browser Source, without duplicating the game's original music bus.
- Use a normal Streamlabs Browser Source; a native OBS plugin is not required.

## Requirements

- Windows 10/11 x64
- No separate .NET installation is needed when using the prebuilt Windows bridge
- Geometry Dash 2.2091
- Geode 6.1.x
- Fleeym Jukebox 3.9.x
- Node IDs 1.23.x

The Geode package declares the Jukebox and Node IDs dependencies. Install/enable them in Geode before testing the Streamlabs mod.

## Setup

1. Install the Streamlabs Jukebox .geode package built from this branch.
2. Start Geometry Dash and make sure the local bridge key is created.
3. Extract the Windows x64 audio bridge ZIP and run `StreamlabsBridge.exe`. Keep its app window open while streaming. You do not need to install .NET separately.

4. In Streamlabs Desktop, add a Browser Source with this URL:

   `http://127.0.0.1:39023/`

5. In Fleeym Jukebox, keep your normal Game selection. Right-click a song row to choose the separate Streamlabs song for that level.
6. In a level's pause menu, use the Game / Streamlabs switch between the two slider targets.

The companion listens only on localhost. It receives authenticated UDP packets on port 39022 and serves the browser source and selected local song files on port 39023.

The Windows bridge opens a small desktop window with live connection/audio/song status and buttons for opening the Browser Source, opening the health dashboard, and copying the Browser Source URL. The visual health dashboard is at `http://127.0.0.1:39023/health`; raw diagnostic JSON is at `http://127.0.0.1:39023/health.json`.

## Development status

**Experimental — not release-ready.** This feature branch restores per-song Streamlabs routing controls and the native bridge status window and adds file playback in the Browser Source. The Geode build, bridge build, audio synchronization, file-format compatibility, and live Streamlabs playback still need CI and manual verification before this should replace an installed working build.

The old OBS native plugin and legacy installer are not part of this Streamlabs route. Do not install them for this setup.

See [Streamlabs port notes](STREAMLABS_PORT_NOTES.md) for the architecture and remaining validation items.
