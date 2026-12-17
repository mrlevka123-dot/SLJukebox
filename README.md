# Streamlabs Jukebox (development branch)

This branch is an experimental standalone Geometry Dash audio-capture prototype.

## What this branch changes

- Captures Geometry Dash background music directly from its FMOD background-music channel.
- Captures Geometry Dash sound effects directly from its FMOD global channel.
- Does not require Fleeym's Jukebox Geode mod or Node IDs.
- Sends the captured streams over a local loopback connection.

## Important status

The standalone Geometry Dash capture mod is now separated from Fleeym's Jukebox code. The desktop receiver is **not yet ported to Streamlabs Desktop**; the existing native receiver is still an OBS Studio plugin. The old OBS installer scripts are not a Streamlabs installer and should not be used as one.

This is development code, not a finished Streamlabs release. The Geode build and in-game audio capture still need verification.

## Requirements for the capture prototype

- Geometry Dash 2.2091
- Geode 6.1.x
- Windows x64 or macOS Apple Silicon for the current Geode build targets

## Development

The Geode target now compiles only:

- `src/CaptureOnly.cpp` — session/clock heartbeat and FMOD tap scheduling
- `src/Bridge.cpp` — authenticated local session and clock synchronization
- `src/AudioTap.cpp` — direct FMOD capture of music and sound effects

The old Jukebox-based song selection code remains in the repository as reference material, but is no longer compiled into this standalone capture target.

See [Streamlabs port notes](STREAMLABS_PORT_NOTES.md) for architecture and current testing status.
