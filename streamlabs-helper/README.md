# SLJukebox Windows audio output

The Geode mod includes an early Windows WASAPI output path for Streamlabs Desktop. The intended setup needs **only the `.geode` mod plus Streamlabs Desktop you already use**—no OBS Studio, VB-CABLE, virtual audio cable, or separate helper EXE.

## Geode-integrated Streamlabs output (Windows)

1. Install the Windows `local.separate_song.geode` artifact from the latest successful **Native builds** workflow.
2. Open Streamlabs Desktop and add **Application Audio Capture** as a source.
3. In that source's properties, select **Geometry Dash**.
4. In Streamlabs audio settings, disable the global **Desktop Audio** source if it would duplicate the game audio.
5. In Geometry Dash, open SL Jukebox settings and enable **Streamlabs audio output**.
6. Choose a replacement song in Jukebox and start a level. Check the Streamlabs mixer meter.

The mod sends its replacement-music audio through Windows shared-mode WASAPI using the normal Windows Multimedia output. Streamlabs' built-in Application Audio Capture is intended to capture the Geometry Dash process, so the sound should not require a separate virtual device. This path has not yet had a user-side acceptance test; if Streamlabs does not show the audio meter, report that before installing any extra software.

Streamlabs' official guide for this source: https://streamlabs.com/content-hub/post/how-to-use-application-audio-capture

## Current limitations

- This first integrated pass renders the primary music voice only.
- Secondary music voices, effects audio, and exact pitch-shifter parity are not yet integrated.
- The output currently requires the Windows default Multimedia endpoint to expose 48 kHz stereo 32-bit float.
- No user-side Streamlabs/Geometry Dash acceptance test has been performed yet.

## Developer-only helper tests

The `streamlabs-helper/` CMake project and `sljukebox_audio_test.exe` are development/CI tools for testing WASAPI and decoder output. They are **not required to install or use the Geode mod**.

Build on Windows with CMake and Visual Studio:

```powershell
cmake -S streamlabs-helper -B build/streamlabs-helper -A x64
cmake --build build/streamlabs-helper --config Release
```

The CI workflow `Streamlabs Windows audio helper` builds the helper and runs the protocol smoke test. The standalone EXE only tests local file decoding to the default Windows audio endpoint; it does not test Geometry Dash packet reception or song synchronization.

The existing OBS transport/plugin path remains available for users who still use OBS Studio.
