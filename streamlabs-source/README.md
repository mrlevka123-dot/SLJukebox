# Streamlabs Desktop Browser Source

The page in this folder is served by the .NET companion in `streamlabs-bridge/`.

## Add it to Streamlabs Desktop

1. Build and start the companion:
   `dotnet run --project streamlabs-bridge/StreamlabsBridge.csproj`
2. In Streamlabs Desktop, add a **Browser Source**.
3. Set its URL to `http://127.0.0.1:39023/`.
4. Keep the companion running while streaming.

The page is transparent and hides its diagnostic status by default. Add `?debug=1` to the URL to show connection and audio status.

## Local bridge contract

The companion accepts the Geode mod's authenticated UDP packets on port 39022 and sends mixed PCM to this page over a same-origin WebSocket at `/audio`.

- Audio format: 48,000 Hz, stereo, interleaved little-endian float32 PCM
- Packet size: exactly 480 stereo frames (10 ms; 3,840 bytes) per binary WebSocket message
- Optional status message: JSON text, for example `{"type":"status","connected":true,"message":"Connected"}`

The page uses an AudioWorklet, prebuffers five blocks (50 ms), caps its queue at 400 ms, and reconnects automatically if the local bridge closes. It attempts autoplay; if Streamlabs' browser environment blocks audio until a user gesture, use the Browser Source's **Interact** command and click **Enable audio**.

This is an experimental path. It still needs build verification and an in-game test in Streamlabs Desktop.
