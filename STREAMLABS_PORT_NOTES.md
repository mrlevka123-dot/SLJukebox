# Streamlabs Desktop port notes

This file tracks the Streamlabs Desktop compatibility work on the `streamlabs-desktop-port` branch. The existing `main` branch and upstream OBSJukebox repository are not being changed.

## Compatibility checks

- [ ] Verify the target Streamlabs Desktop version and plugin loading support on Windows 10/11.
- [ ] Confirm the OBS source plugin ABI and installation directory expected by that Streamlabs version.
- [ ] Adapt the Windows installer to detect Streamlabs Desktop and install to the correct plugin location.
- [ ] Test metadata, music, and sound-effect playback in Streamlabs Desktop.
