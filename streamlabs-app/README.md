# Streamlabs Desktop browser-source prototype

This is the first Streamlabs Platform app component for the Streamlabs Desktop port. It is intentionally separate from the existing OBS native module.

## What it does now

- Declares a local Streamlabs Platform browser source named **Geometry Dash Audio**.
- Connects to a local WebSocket endpoint at `ws://127.0.0.1:39023/audio`.
- Plays validated stereo Float32 audio packets through the browser source using the Web Audio API.
- Shows connection status and asks for a user click to enable audio, respecting browser autoplay restrictions.

## Local bridge protocol

The companion bridge is the next component to implement. It must listen only on loopback and serve the WebSocket endpoint above.

Each binary WebSocket message is one interleaved stereo PCM block:

| Offset | Type | Meaning |
| --- | --- | --- |
| 0–7 | 8 bytes | ASCII `GDAUD1\0\0` |
| 8–11 | uint32 LE | Sample rate |
| 12–15 | uint32 LE | Number of frames |
| 16 onward | float32 LE | Interleaved left/right samples |

The app accepts sample rates from 8 kHz to 192 kHz and blocks up to 8192 frames. Send blocks in capture order. The app schedules them with a small buffer and resets the schedule if it falls too far behind.

Optional text messages may be JSON such as:
`{"type":"status","message":"Geometry Dash connected"}`.

The WebSocket server should reject non-loopback clients. It should not expose the game's audio to the network.

## Load it in Streamlabs Desktop

Streamlabs Platform's local development flow requires an app token from the Streamlabs Platform developer site:

1. Create a local app in the Streamlabs Platform developer portal and copy its test token.
2. In Streamlabs Desktop, open **Settings → Developer**.
3. Browse to this `streamlabs-app` folder, paste the app token, and select **Load App**.
4. Add **Geometry Dash Audio** from the Apps section of Sources.

The browser source is only a receiver UI at this stage. It will show that the bridge is unavailable until the companion WebSocket bridge is implemented and running. This prototype does not yet produce audio by itself.

Official references:
- https://slobs-platform.readme.io/docs/getting-started
- https://slobs-platform.readme.io/docs/the-application-manifest
