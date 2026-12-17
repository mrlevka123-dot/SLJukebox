# Local audio bridge (prototype)

This Windows helper forwards authenticated Geometry Dash audio packets to the Streamlabs browser source. It is a prototype and is not yet packaged as a standalone installer.

## Requirements

- Windows 10 or 11
- Python 3.10 or newer
- The standalone Geometry Dash capture mod built from this branch
- Streamlabs Desktop with the local Geometry Dash Audio browser source loaded

## Start

1. Install Python 3 if it is not already installed.
2. Double-click `start.bat`. It installs the pinned WebSocket dependency and starts the bridge.
3. Keep the console window open while streaming.
4. In the Streamlabs Geometry Dash Audio source, click **Enable audio** once.
5. Start Geometry Dash. The bridge should report accepted audio blocks.

The helper reads the per-user key created by the Geode mod from:

`%LOCALAPPDATA%\OBS Jukebox\link-key`

It binds both UDP and WebSocket listeners to `127.0.0.1` only. It accepts authenticated GDSFX3 stream 0 (sound effects) and stream 1 (background music), and sends stereo Float32 PCM blocks to the browser source.

## Security and limitations

- The helper checks the sender address, packet structure, stream ID, sample rate, sequence, session ID and HMAC-SHA256 tag before relaying.
- It never listens on the LAN or internet.
- This is a local development helper, not an installer. It currently needs Python and an internet connection the first time to install its pinned dependency.
- It forwards audio blocks in arrival order. A later iteration should use packet timestamps to align the independent music and effects streams more precisely.
- The link-key path and packet format must stay in sync with `src/LinkKey.hpp` and `src/LinkPacket.hpp`.
