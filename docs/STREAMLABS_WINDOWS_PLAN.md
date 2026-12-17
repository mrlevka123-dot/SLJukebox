# Streamlabs Desktop support (Windows) — implementation plan

## Goal

Support the existing Geometry Dash / Geode mod in Streamlabs Desktop on Windows without requiring OBS Studio or its plugin runtime.

## What the current code does

- The Geode mod publishes authenticated song-state packets over loopback UDP (port 39022).
- It publishes captured game effects as authenticated `EffectsPacketV3` datagrams.
- The current `obs-plugin/separate-song.cpp` receives those packets, synchronizes the game clock, decodes the selected local song, applies playback transforms, and exposes the result as OBS audio sources.
- The current Windows build script explicitly requires an OBS installation and links against its exported symbols. Renaming the plugin cannot make it load in Streamlabs.

## Proposed Windows-only architecture

Add a standalone `SLJukeboxAudio.exe` receiver. It must not include or link the OBS SDK/import library.

1. Reuse the existing packet definitions, link-key verification, clock synchronization, decoder, and playback/DSP implementation rather than inventing a second wire protocol.
2. Extract the playback/receiver core from `obs-plugin/separate-song.cpp` behind a small output-sink interface. Keep the existing OBS source as one sink so OBS support can remain available in the upstream project.
3. Implement a Windows WASAPI output sink. The user selects a Windows playback endpoint (for example, a virtual audio cable's playback endpoint) for the separate song and effects mix.
4. In Streamlabs Desktop, the user adds the corresponding virtual cable recording endpoint as an Audio Input Capture source. This is ordinary Windows audio capture; no OBS Studio plugin is involved.
5. Provide a tray/console controller for device selection, connection state, and diagnostics. Do not silently change the system default audio device.
6. Package the helper and mod separately from any OBS binaries. The Streamlabs instructions must state that a virtual audio device is required unless a later implementation supplies a signed virtual endpoint driver.

## Important implementation constraints

- Preserve packet authentication and loopback-only networking.
- Preserve clock synchronization, seek/loop behavior, channel handling, effects capture, pitch stages, fades, and stale-session handling.
- Audio rendering must not allocate, block on file I/O, or take contended locks on the WASAPI real-time callback.
- Device removal, sample-rate changes, and helper shutdown must be handled without crashing Geometry Dash.
- Never claim Streamlabs compatibility until the helper has been built and tested with Streamlabs Desktop on Windows.

## Milestones

- [ ] Extract the receiver/playback core from the OBS module into a host-independent library.
- [x] Add a standalone Windows protocol smoke-test executable that compiles the existing packet authentication and clock-sync code without OBS; verify valid HMAC tags and reject tampered song/effects packets. Windows CI runs it through CTest.
- [x] Add a standalone build target for the existing local-song decoder, including its Windows Media Foundation fallback, without OBS headers/libraries. This is a compile-time extraction seam only; the decoder is not yet wired to the helper.
- [x] Add an initial standalone WASAPI output library (48 kHz stereo float endpoint; explicit endpoint ID or Windows default). A GitHub Actions Windows x64 configure/build completed successfully. This is an output foundation only: it is not yet connected to the song receiver/playback core and has not been tested against a physical or virtual endpoint.
- [ ] Add device enumeration/selection, broader endpoint-format support, and tests for endpoint changes.
- [ ] Add the standalone helper executable and lifecycle/diagnostics.
- [ ] Update the Windows packaging workflow so it does not fetch or link OBS SDK files.
- [ ] Add setup documentation for routing the virtual cable into Streamlabs Desktop.
- [ ] Build on Windows and run protocol, audio, device hot-plug, and end-to-end Streamlabs tests.

## Acceptance test

On a clean Windows machine with Geometry Dash, Geode, Streamlabs Desktop, and a supported virtual audio device installed—but no OBS Studio installed—the player can hear normal game audio, Streamlabs captures the separate song, and song changes/seeks/pauses remain synchronized. The helper must shut down cleanly and must not require OBS DLLs.
