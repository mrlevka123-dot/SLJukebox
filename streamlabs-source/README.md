# Streamlabs Browser Source

This page is served by the local .NET companion in `streamlabs-bridge/`.

## Add it to Streamlabs Desktop

1. Start Geometry Dash with the standalone Streamlabs Jukebox Geode mod enabled.
2. Run `dotnet run --project streamlabs-bridge/StreamlabsBridge.csproj` from the repository root.
3. Add a Browser Source in Streamlabs Desktop.
4. Set its URL to `http://127.0.0.1:39023/`.

The page is transparent and hides its diagnostic status by default. Add `?debug=1` to the URL to show connection status while testing.

## Local bridge contract

The companion accepts the Geode mod's authenticated UDP packets on port 39022 and sends mixed PCM to this page over a same-origin WebSocket at `/audio`.

- Audio format: 48,000 Hz, stereo, interleaved little-endian float32 PCM
- Packet size: exactly 480 stereo frames (10 ms; 3,840 bytes) per binary WebSocket message
- Optional status message: JSON text, for example `{"type":"status","connected":true,"message":"Connected"}`

The page prebuffers five blocks (50 ms), caps its queue at 400 ms, and reconnects automatically if the local bridge closes.

This is an experimental path. It still needs build verification and an in-game test in Streamlabs Desktop.
