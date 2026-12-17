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

## Early Windows audio-routing test

The CI build also produces `sljukebox_audio_test.exe`. This is a deliberately small
transport test, **not** the finished Geometry Dash receiver: it opens a local audio
file with the existing decoder and sends it to the Windows default Multimedia
playback endpoint through WASAPI.

1. Install a virtual audio cable (for example, VB-CABLE).
2. In Windows sound settings, set the cable's playback/render endpoint as the
   default Multimedia output device.
3. In Streamlabs Desktop, add the matching cable recording/capture endpoint as
   an **Audio Input Capture** source.
4. Download the `sljukebox-windows-audio-test` artifact from the latest successful
   **Streamlabs Windows audio helper** workflow run and extract the EXE.
5. Run it from PowerShell with a local audio file:

   ```powershell
   .\sljukebox_audio_test.exe "C:\path\to\test-song.mp3"
   ```

You should hear the file through the virtual cable's monitoring path (if enabled)
and see the Streamlabs audio meter move. The program uses the default Multimedia
endpoint, so do not run it until that endpoint is set correctly. It currently
requires a 48 kHz, stereo, 32-bit float endpoint mix format.

This only tests decoder-to-WASAPI output and Streamlabs capture routing. It does
**not** test Geometry Dash packet reception, song synchronization, game effects,
or the finished helper. Do not use it as a replacement for the OBS Jukebox plugin.


## Geode-integrated Streamlabs preview (Windows)

The Geode mod now contains an early direct WASAPI music-output path; it no longer needs OBS Studio for this path.

1. Install a virtual audio cable such as VB-CABLE.
2. In Windows Sound settings, set the cable's **playback/render** endpoint as the default **Multimedia** output device.
3. In Streamlabs Desktop, add the matching cable **recording/capture** endpoint as an **Audio Input Capture** source.
4. Install the Windows `local.separate_song.geode` artifact from the latest successful **Native builds** workflow.
5. In Geometry Dash, open the SL Jukebox mod settings and enable **Streamlabs audio output**.
6. In Jukebox, choose a replacement song and start a level.

If you do not want the game's normal audio mixed into the cable, route Geometry Dash itself to a different Windows output in **Settings > System > Sound > Volume mixer**.

This is an early integration test, not feature-complete: it currently renders the primary music voice only. Effects audio, secondary music voices, pitch-shifter parity, and device selection/format conversion are not yet integrated. The output currently requires the selected Windows endpoint to expose 48 kHz stereo 32-bit float. Keep the existing OBS setup unchanged if you still use the OBS plugin.
