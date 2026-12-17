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
