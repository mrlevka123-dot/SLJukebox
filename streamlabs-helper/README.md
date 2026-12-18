# SL Jukebox Windows audio output

The Geode mod contains the Streamlabs output path. The Windows setup uses the mod's WASAPI playback output and Streamlabs Desktop's regular **Audio Input Capture** source. The helper executable in this folder is for developer tests only.

## Setup

1. Install the Windows `local.separate_song.geode` file with Geode's **Install from file** option.
2. In SL Jukebox settings, enable **Streamlabs audio output**.
3. Select the Windows playback endpoint for the output. For VB-AUDIO Virtual Cable, choose **CABLE Input**.
4. In Streamlabs Desktop, add **Audio Input Capture** and select the matching recording endpoint. For VB-AUDIO Virtual Cable, choose **CABLE Output**.
5. In Jukebox, select a Game song for Geometry Dash and a Streamlabs song for the captured output.

The path sends replacement music to the selected Windows playback device using shared-mode WASAPI. It does not require Streamlabs Application Audio Capture or a standalone helper executable.

## Current limitations

- The integrated output is Windows-only.
- It currently streams the selected replacement music voice; secondary music voices and sound effects are not mixed into this output.
- Exact pitch-shifter parity with every other Geometry Dash mod is not yet guaranteed.
- User-side acceptance testing is still required for each supported Windows audio device.

## Developer-only helper tests

The `streamlabs-helper/` CMake project and `sljukebox_audio_test.exe` are development/CI tools for testing WASAPI and decoder output. They are **not required to install or use the Geode mod**.

Build on Windows with CMake and Visual Studio:

```powershell
cmake -S streamlabs-helper -B build/streamlabs-helper -A x64
cmake --build build/streamlabs-helper --config Release
```
