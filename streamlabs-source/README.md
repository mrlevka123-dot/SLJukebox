# Streamlabs browser audio source prototype

This folder contains the browser-side audio output for the planned Streamlabs Desktop receiver.

## Local bridge contract

The future companion process should serve this folder over HTTP and accept a WebSocket upgrade at the same origin's `/audio` path.

- Browser source URL: `http://127.0.0.1:39023/`
- WebSocket URL: `ws://127.0.0.1:39023/audio`
- Audio format: 48,000 Hz, stereo, interleaved little-endian float32 PCM
- Packet size: exactly 480 stereo frames (10 ms; 3,840 bytes) per binary WebSocket message
- Optional status message: JSON text, for example `{"type":"status","connected":true,"message":"Connected"}`

The page buffers five blocks before playback and caps its queue at 400 ms to prevent runaway latency. It reconnects automatically if the local bridge closes.

## Current limitation

The WebSocket/UDP companion is not implemented yet, so this page is only the browser-source side of the prototype. It is not a usable source until the receiver serves it and sends correctly timed PCM blocks.
