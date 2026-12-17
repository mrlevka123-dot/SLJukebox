# Streamlabs Desktop port notes

This file tracks the Streamlabs Desktop compatibility work on the `streamlabs-desktop-port` branch. The existing `main` branch and upstream OBSJukebox repository are not being changed.

## Target and current findings

- Target application: Streamlabs Desktop 1.22.6 on Windows 10/11.
- Streamlabs' official patch notes say Streamlabs Desktop 1.22.6 is in the 1.22 release line. The precise OBS/libobs build bundled in 1.22.6 still needs to be confirmed on the target installation.
- The repository already pins OBS Studio 32.0.4 source/SDK inputs for its Windows plugin build. This is a promising starting point, but it does not prove binary compatibility with Streamlabs Desktop.
- The current Windows installer is OBS-specific: it detects `obs64.exe`/the OBS Studio uninstall registry entry, defaults to OBS's ProgramData plugin folder, and uses OBS scene-collection paths. These assumptions must not be reused blindly for Streamlabs.
- The existing receiver is a native libobs source module (`separate-song.dll`). It consumes the Jukebox mod's loopback UDP packets and registers an OBS source.
- **A second, Streamlabs-native integration route is now documented:** Streamlabs Platform apps can be developed as HTML/JavaScript apps with a `manifest.json`, loaded locally through Streamlabs Desktop's Developer settings, and exposed as browser sources in scenes. This is a real Desktop app extension route and does not depend on Streamlabs loading a third-party OBS DLL.
- The likely architecture to investigate is a small Windows companion/bridge that receives the existing local UDP protocol and relays it to a Streamlabs Platform app/browser source, which can display the Jukebox information and play the received audio. This depends on confirming how the current UDP audio packets are framed and whether the Streamlabs app/browser source can receive the bridge connection reliably.
- The native libobs route remains an alternative, but its ABI and plugin search path in Streamlabs Desktop 1.22.6 are unverified. Do not assume OBS Studio plugin compatibility.
- Streamlabs requires developer approval for a published App Store listing. Local app development/testing is documented separately and is the appropriate first target; public App Store distribution is not required for an initial private test.

## Work checklist

- [ ] Inspect the existing UDP protocol and identify exactly how audio and metadata are sent.
- [ ] Build a minimal Streamlabs Platform app and validate local loading in Streamlabs Desktop 1.22.6.
- [ ] Prototype a Windows companion bridge from the existing UDP protocol to the Streamlabs app/browser source.
- [ ] Verify audio playback, metadata display, latency, and reconnect behavior in Streamlabs Desktop.
- [ ] Decide whether a native libobs module is still needed; if so, confirm the exact ABI and plugin search path.
- [ ] Create a Streamlabs-specific Windows installer for the app and companion bridge; do not modify OBS Studio.
- [ ] Test install, update, and uninstall behavior on Windows 10/11.
- [ ] Consider Streamlabs App Store submission only after the private build works; developer application/approval is required.

## References

- Streamlabs Platform getting started: https://slobs-platform.readme.io/docs/getting-started
- Streamlabs App Store and developer application: https://streamlabs.com/app-store
- Streamlabs Desktop source repository: https://github.com/streamlabs/desktop
- Streamlabs Desktop patch notes: https://streamlabs.com/content-hub/post/streamlabs-desktop-patch-notes
- OBS plugin installation guidance (OBS Studio only; not evidence of Streamlabs Desktop support): https://obsproject.com/kb/plugins-guide


## Geometry Dash capture investigation (2026-12-17)

- The original OBS Jukebox Geode mod is **not independent of Fleeym's Jukebox**. Its `mod.json` declares `fleym.nongd >= 3.9.0` and `geode.node-ids >= 1.23.0`; its CMake build vendors Jukebox 3.9.1 headers.
- The dependency is not only metadata: `src/JukeboxLink.cpp` includes Fleeym Jukebox UI/event headers, reads its save directory and song manifest, and resolves the selected replacement/original song file. The main mod uses that integration to tell the receiver which music file to play.
- The existing `src/AudioTap.cpp` attaches a custom FMOD DSP to `FMODAudioEngine::m_globalChannel` and sends signed, timestamped stereo sample packets over loopback UDP. This is the sound-effects tap, not a complete capture of normal background music.
- The main mod's music path is separate: `src/main.cpp` samples Geometry Dash music channels and publishes song/file metadata; the native receiver opens/decodes the selected music file. Therefore, simply removing the Fleeym dependency would break the original music-selection/file-playback path.
- There is a promising starting point for an independent design: `AudioTap.cpp` contains a QA-only reference tap that can attach to `m_backgroundMusicChannel` (stream 1). This suggests testing a second live FMOD DSP tap for the normal background-music bus, while retaining the existing global-channel tap for effects. It is not yet proven that this group contains all desired music or behaves correctly across menus, levels, pause/resume, and GD versions.
- Proposed independent capture prototype: remove the Fleeym-specific song-selection/file-decoding path from the Geode mod; add a production music-bus DSP capture; send music and effects as distinct authenticated streams; have the Streamlabs receiver expose them as separate controllable audio sources. Keep the existing Geode/Node IDs requirements only if the independent capture mod still needs them; verify this rather than assuming.
- No implementation or build has been made for this prototype yet. The above is source-code inspection and an architectural hypothesis that needs a minimal proof-of-concept and in-game testing.


## Follow-up: receiver constraints for direct music capture (2026-12-17)

A closer read of the native receiver shows why promoting the QA tap alone would not produce a working build:

- The FMOD tap already assigns stream ID 1 to the background-music channel, and packets use the same authenticated GDSFX3 format as the effects stream.
- In non-QA builds, `parseEffectsPacket()` explicitly rejects stream 1. In QA builds, `handleEffects()` writes stream 1 to a reference file for analysis instead of sending it to the live audio output.
- The live source has a dedicated effects queue/mixer and a separate music decoder pipeline. The captured background-music stream therefore needs to be integrated into the source's live audio scheduling/mixing path; merely enabling stream 1 would still be silent.
- The receiver adopts a Geometry Dash session and synchronizes its clock from authenticated GDSONG1 metadata packets. Removing the Fleeym song-file integration must preserve a small independent session/clock metadata path, or replace it with a new capture-only handshake.

### Revised implementation order

1. Make the Geode mod publish a minimal capture-only session/clock packet without reading Fleeym's manifest, save directory, or song files.
2. Promote the background-music FMOD tap to a normal authenticated stream and make tap installation/reinstallation robust if either FMOD channel group changes.
3. Add a separate live music-capture queue to the receiver and mix it into the scheduled audio output, while keeping SFX in its existing queue.
4. Only then remove the Fleeym Jukebox dependency and its UI/file-selection integration from the Geode mod.
5. Build and test in Geometry Dash before starting the Streamlabs Desktop adapter.

No source code has been changed for this follow-up yet. This is a more precise implementation plan based on tracing the actual receiver path; it avoids committing a capture tap that the release receiver would reject or discard.


## Direct background-music capture prototype (2026-12-17)

Implemented the first prototype on this branch:

- `src/AudioTap.cpp` now installs a second authenticated FMOD DSP tap on `m_backgroundMusicChannel` as stream 1, alongside the existing global-channel SFX tap. Both taps are rechecked/reinstalled independently as FMOD channel groups become available or change. The music tap is placed after the channel-group fader, matching the SFX tap's volume-aware placement.
- `obs-plugin/separate-song.cpp` now accepts stream 1 in normal builds, validates it with the existing session key, pins its UDP source port independently, clock-translates it, and queues it separately from SFX.
- The output path prefers captured music while that stream is active, and falls back to the existing decoded-song path only before the direct stream starts or after it goes stale. It does not switch back and forth during short packet gaps, avoiding two copies of the same music.
- QA reference recording of stream 1 remains enabled under `OBS_JUKEBOX_QA`.

This is a proof-of-concept step, not a finished standalone build. The current Geode mod still sends its existing song/session metadata and still contains the Fleeym Jukebox integration. The native output is still an OBS/libobs source, not yet a Streamlabs Desktop integration. Geometry Dash runtime testing is still required to confirm that the background-music group contains the desired music consistently in menus, levels, editor, pause/resume, and song transitions.

GitHub Actions runs were triggered for the branch. At the time of this note, the Linux, native-build, and audio-regression runs were queued; no successful build result has been confirmed yet.


## Standalone Geometry Dash capture prototype added (2026-12-17)

A first standalone Geode sender has now been added on this branch:

- `src/CaptureOnly.cpp` starts the authenticated loopback bridge, schedules FMOD tap installation, and publishes a minimal global session/clock packet every 100 ms.
- The global packet is deliberately metadata-only. The receiver uses it to adopt the game session and synchronize packet timestamps; actual music and effects arrive through the two existing FMOD taps.
- `CMakeLists.txt` now builds only `CaptureOnly.cpp`, `Bridge.cpp`, and `AudioTap.cpp` for the Geode mod. The compiled target no longer includes `JukeboxLink.cpp`, the Jukebox UI, song manifest/file reading, or Node IDs.
- `mod.json` no longer declares Fleeym Jukebox or Node IDs as dependencies. It has a single capture enable setting.
- README and Geode about text now describe this as an experimental capture prototype, not a finished Streamlabs release.

### What is not finished

- The desktop receiver is still the OBS Studio native plugin. The Streamlabs Desktop receiver/source has not been implemented.
- The old Windows/macOS packaging scripts still contain OBS-specific installer logic and references to bundling Fleeym's Jukebox. They are not valid Streamlabs release installers and need a separate rewrite.
- GitHub Actions builds were triggered by the branch commits but were still queued at the time of this note. No successful compile result is claimed.
- The capture still needs an in-game test for normal music (menu, level, editor/playtest, pause/resume) and sound effects.

### Next verification

1. Confirm the Windows and macOS Geode build jobs pass with the new three-file target.
2. Install the generated Geode package without Fleeym's Jukebox and confirm the mod loads.
3. Test the two FMOD streams against a receiver and verify music/effects remain separate.
4. Implement a Streamlabs Desktop-compatible receiver, likely as a local companion plus a Streamlabs browser source if the native libobs plugin route is not supported.


## Current branch state (verified after the earlier investigation notes)

The earlier sections above describe intermediate states and are superseded by this current code inspection:

- `mod.json` no longer declares `fleym.nongd` or `geode.node-ids`.
- The root `CMakeLists.txt` builds only `src/CaptureOnly.cpp`, `src/Bridge.cpp`, and `src/AudioTap.cpp`. It does not compile the old `src/JukeboxLink.cpp` or the old song-selection `src/main.cpp`.
- `src/CaptureOnly.cpp` publishes a minimal global session/clock packet every 100 ms. It reads only the mod's own enable setting.
- `src/AudioTap.cpp` installs two authenticated FMOD taps: stream 0 on the global effects channel and stream 1 on the background-music channel.
- `obs-plugin/separate-song.cpp` accepts both streams, keeps separate packet queues, and mixes the direct music stream into the live output. The old file-decoder path remains as a temporary fallback.
- This is a standalone Geode capture-mod prototype in source, but it has not yet been confirmed by a successful build and in-game test.

### New Streamlabs browser-source prototype

Added `streamlabs-app/manifest.json`, `streamlabs-app/index.html`, and `streamlabs-app/README.md`.

- The manifest declares a Streamlabs Platform browser source.
- The page connects to `ws://127.0.0.1:39023/audio` and uses Web Audio to play interleaved stereo Float32 blocks.
- The local WebSocket companion is **not implemented yet**. The browser source therefore shows a waiting/error status and will not produce audio until that bridge exists.
- The page expects a 16-byte `GDAUD1\0\0` header followed by little-endian sample-rate/frame-count fields and stereo Float32 samples. The companion must bind only to loopback and validate the Geode link-key authentication before forwarding audio.

### Immediate remaining work

1. Implement and test the Windows UDP-to-WebSocket companion, including link-key verification, stream separation, packet ordering, and clean reconnects.
2. Build the Geode capture mod and native receiver in CI; fix any compile/test failures before asking for in-game testing.
3. Confirm whether the native receiver can be loaded by Streamlabs Desktop 1.22.6. The browser-source path is the fallback integration and still needs the companion.
4. Replace the old OBS-only installer/workflow. The current `scripts/build-windows.ps1`, `.github/workflows/native.yml`, and Windows installer still package/install an OBS module and contain obsolete Fleeym Jukebox installation checks. They are not a Streamlabs installer yet.
5. Test the capture mod and Streamlabs source together in Geometry Dash.

The Streamlabs browser source is a scaffold, not a finished integration. No release binary is being claimed.


## Streamlabs browser-source playback prototype (2026-12-17)

Added `streamlabs-source/index.html` and `streamlabs-source/pcm-worklet.js`:

- The page opens a same-origin WebSocket at `/audio`.
- It accepts one 3,840-byte binary message per 10 ms block: 480 stereo frames of 48 kHz float32 PCM.
- An AudioWorklet outputs the PCM, prebuffers five blocks (50 ms), and caps its queue at 400 ms so browser stalls do not create unbounded delay.
- It reconnects when the local bridge disconnects and displays a small connection status.

This is only the browser playback endpoint. It currently has no server behind it and cannot play the captured game audio yet.

### Streamlabs integration choice

The [Streamlabs Platform API documentation](https://slobs-platform.readme.io/docs/streamlabs-obs-api) states that the Desktop API is exposed to app pages, not browser-source widgets. The [developer debugging guide](https://slobs-platform.readme.io/docs/development-debugging) documents local app testing. The first implementation will therefore use a local companion that serves the browser page and its WebSocket, with the page added to Streamlabs Desktop as a Browser Source. This avoids depending on a native libobs plugin loader or App Store approval for the initial local test.

The companion still needs to:
1. Receive and authenticate the existing Geometry Dash UDP packets on port 39022.
2. Adopt the session and perform the existing GDCLK1 clock-sync handshake.
3. Resample/mix the music and effects streams into 48 kHz stereo 10 ms blocks.
4. Broadcast those blocks to connected browser sources on `/audio`.


## Local audio relay prototype (2026-12-17)

Added `streamlabs-bridge/`:

- `bridge.py` listens for the Geode mod's authenticated GDSFX3 UDP packets on 127.0.0.1:39022.
- It validates packet size, version, stream ID, sample rate, frame count, session ID, sequence and HMAC-SHA256 using the same per-user link key as the mod.
- It relays both stream 0 (effects) and stream 1 (background music) to the Streamlabs browser source over WebSocket at 127.0.0.1:39023/audio.
- It sends the browser source's expected GDAUD1 header and stereo Float32 samples.
- Both listeners bind to loopback only. The helper is currently a Python prototype; it is not yet a signed standalone Windows executable.

Added packet validation unit tests and a Windows GitHub Actions workflow at `.github/workflows/streamlabs-bridge.yml`. The workflow was queued at the time these notes were updated; no passing result has been confirmed yet.

A code review caught and fixed an important asynchronous-send issue before testing: WebSocket sends are now awaited in scheduled tasks instead of silently creating unused coroutine objects.

### Remaining bridge work

- Wait for and inspect the Windows CI test result; fix any failures.
- Add a real end-to-end loopback test that sends a signed packet through UDP and confirms a connected WebSocket client receives the expected audio bytes.
- Package the helper with a supported Python runtime or compile it into a Windows executable.
- Align the two streams by their monotonic timestamps rather than forwarding in UDP arrival order; the current prototype is functional transport scaffolding, not yet a polished low-latency mixer.
- Build the Geode mod and perform an in-game test; no user-side test is ready until a working artifact exists.


## Independent audio playback correction (2026-12-17)

A review of the capture packet layout confirmed that the Geode mod sends variable-length authenticated GDSFX3 datagrams with a 60-byte header and only the active stereo frames. The relay's UDP packet size and HMAC offsets match that layout.

The first browser relay format did not carry the stream ID, and the page used one shared playback clock. That would serialize effects and music instead of allowing them to overlap. Corrected the browser protocol to a 20-byte header (`GDAUD1\0\0`, sample rate, frame count, stream ID) and gave stream 0 and stream 1 separate Web Audio scheduling timelines.

Also replaced concurrent fire-and-forget WebSocket sends with one ordered writer per browser client and a bounded queue. If a browser cannot keep up, oldest queued packets are discarded to prevent unbounded latency.

Added a unit test verifying that stream ID survives relay framing. Updated both component READMEs. CI runs for the bridge and native builds were still queued at the time of this note; there is no verified green build or live Streamlabs test yet.

Remaining audio quality work: align the independent streams more precisely using their monotonic timestamps and verify drift/latency in a real Geometry Dash session.


## Local Streamlabs companion receiver added (2026-12-17)

Added a Windows/.NET 8 companion under `streamlabs-bridge/`:

- Binds UDP `127.0.0.1:39022` to receive the Geode mod's session and FMOD audio packets.
- Reads the per-user link key created by the mod and verifies packet HMACs before accepting audio.
- Adopts the global Geometry Dash session packet and performs the existing signed `GDCLK1` clock-sync exchange.
- Separates stream 1 (background music) from stream 0 (sound effects), translates their timestamps, resamples both to 48 kHz stereo, and mixes 10 ms output blocks.
- Serves the browser source over HTTP on `127.0.0.1:39023` and broadcasts PCM over WebSocket `/audio`.

The browser source now hides its debug label by default; add `?debug=1` to show status while testing. The README contains the development launch command and Browser Source URL.

### Current verification status

- Source files are committed to the development branch.
- A GitHub Actions build workflow was added for the .NET companion.
- CI jobs have been created but are still queued; no successful build is claimed yet.
- No in-game audio test has been performed. The packet receiver, timestamp synchronization, resampling, and browser playback all need end-to-end verification.
- The old OBS plugin/installer code remains in the repository as legacy material; the new Streamlabs route does not use it. Close any process already bound to UDP port 39022 before running the companion.

### Next test

Build the companion and standalone Geode mod, install the Geode package without Fleeym's Jukebox, run the companion, add `http://127.0.0.1:39023/` as a Streamlabs Browser Source, then verify menu music, level music, editor/playtest music, pause/resume, and sound effects.


## Current Streamlabs receiver implementation (2026-12-17)

The supported receiver path is now the .NET 8 companion plus a normal Streamlabs Desktop Browser Source. This supersedes the earlier Platform-app/manifest experiment and the short-lived Python UDP-to-WebSocket prototype; those obsolete files have been removed to avoid conflicting setup instructions.

- `streamlabs-bridge/Program.cs` receives the capture mod's authenticated GDSONG1 session heartbeat, GDCLK1 clock probes/replies, and GDSFX3 audio datagrams.
- The companion verifies HMAC-SHA256 tags using the same per-user key written by the Geode mod.
- It synchronizes the game's monotonic clock to the companion clock, maintains separate timestamp-ordered queues for music and effects, and mixes them into 48 kHz stereo blocks.
- `streamlabs-source/index.html` and `pcm-worklet.js` are served by the companion and play 10 ms PCM blocks through an AudioWorklet. The browser source URL to add in Streamlabs Desktop is `http://127.0.0.1:39023/`.
- HTTP and UDP listeners bind to loopback only. The WebSocket endpoint also checks the browser Origin against the bundled local page.
- The old Python relay and Platform-app prototype were removed. The C# bridge is the single supported development path.

The Streamlabs GitHub Actions workflow now builds the .NET 8 project and publishes a self-contained Windows x64 artifact. The latest workflow was queued when this note was written; no successful build or downloadable artifact has yet been confirmed.

### Remaining work

1. Confirm the Windows CI build and self-contained publish succeed; inspect logs if they fail.
2. Package the Geode mod and companion into a simple install/run experience (the existing OBS installer remains obsolete).
3. Test on Streamlabs Desktop 1.22.6 with Geometry Dash: menu music, level music, sound effects, editor/playtest, pause/resume, level changes, and game restart.
4. Tune buffering and verify no drift, clipping, or duplicated audio during long sessions.
5. Keep the receiver loopback-only and ensure it shuts down cleanly when Streamlabs closes.
