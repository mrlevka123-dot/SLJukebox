# Streamlabs Desktop browser-source prototype

This is the Streamlabs Platform browser-source component for the Streamlabs Desktop port. It is separate from the existing OBS native module.

## Current behavior

- Declares a browser source named **Geometry Dash Audio**.
- Connects to `ws://127.0.0.1:39023/audio`.
- Plays stereo Float32 audio through Web Audio.
- Keeps effects (stream 0) and background music (stream 1) on independent playback timelines.
- Shows connection status and requires a user click to enable audio, respecting browser autoplay restrictions.

## Local bridge protocol

The companion helper is in `streamlabs-bridge/`. It listens only on loopback and authenticates Geometry Dash UDP packets using the per-user link key created by the capture mod.

Each binary WebSocket message is one interleaved stereo PCM block:

| Offset | Type | Meaning |
| --- | --- | --- |
| 0–7 | 8 bytes | ASCII `GDAUD1\0\0` |
| 8–11 | uint32 LE | Sample rate |
| 12–15 | uint32 LE | Number of frames |
| 16–19 | uint32 LE | Stream ID: 0 effects, 1 background music |
| 20 onward | float32 LE | Interleaved left/right samples |

The app accepts sample rates from 8 kHz to 192 kHz and blocks up to 8192 frames. Each stream has its own playback schedule.

Optional text messages may be JSON such as:
`{"type":"status","message":"Geometry Dash connected"}`.

The bridge rejects non-loopback clients and does not expose game audio to the network.

## Load it in Streamlabs Desktop

Streamlabs Platform's local development flow requires an app token from the Streamlabs Platform developer site:

1. Create a local app in the Streamlabs Platform developer portal and copy its test token.
2. In Streamlabs Desktop, open **Settings → Developer**.
3. Browse to this `streamlabs-app` folder, paste the app token, and select **Load App**.
4. Add **Geometry Dash Audio** from the Apps section of Sources.

The browser source and Python relay are development prototypes. They have not yet been verified in a live Streamlabs Desktop / Geometry Dash session and are not a finished installer.

Official references:
- https://slobs-platform.readme.io/docs/getting-started
- https://slobs-platform.readme.io/docs/the-application-manifest
