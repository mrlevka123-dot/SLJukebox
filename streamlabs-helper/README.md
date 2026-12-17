# SLJukebox Windows audio output foundation

This directory contains the first Windows-only output component intended for a future standalone Streamlabs Desktop helper. It does **not** yet receive Geometry Dash packets or play Jukebox songs.

## Current component

- `WasapiOutput` sends interleaved 48 kHz stereo IEEE-float PCM to a Windows shared-mode render endpoint.
- `sljukebox_decoder` compiles the existing local-song decoder (including its Windows Media Foundation fallback) as a separate static library without OBS headers or libraries. It is not yet connected to a packet receiver or playback worker.
- `sljukebox_protocol_smoke` compiles the existing authenticated packet/key and clock-sync code without OBS and checks packet-tag tampering is rejected. CTest runs it in Windows CI.
- Pass a Windows MMDevice endpoint ID to `start()` to select a device, or pass an empty ID to use the default Multimedia playback endpoint.
- `write()` copies frames into a bounded two-second single-producer/single-consumer queue. The WASAPI render thread consumes it without a mutex; call `write()` from only one playback-producer thread. If the queue is full, it returns `false`.
- When the queue underruns, the render worker outputs silence.
- The selected endpoint must currently have a 48 kHz, stereo, 32-bit float mix format. Format conversion and device enumeration are not implemented yet.

## Streamlabs routing concept

For a virtual audio cable, select its **playback/render** endpoint for this helper. In Streamlabs Desktop, add the matching **recording/capture** endpoint as an Audio Input Capture source. This is only the intended routing design; the full helper and end-to-end integration are still in progress.

## Build

On Windows with CMake and Visual Studio:

```powershell
cmake -S streamlabs-helper -B build/streamlabs-helper -A x64
cmake --build build/streamlabs-helper --config Release
```

The GitHub Actions workflow `Streamlabs Windows audio helper` runs the same build on `windows-latest`.
