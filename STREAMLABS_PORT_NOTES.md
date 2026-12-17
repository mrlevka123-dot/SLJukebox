# Streamlabs Desktop port notes

This file tracks the Streamlabs Desktop compatibility work on the `streamlabs-desktop-port` branch. The existing `main` branch and upstream OBSJukebox repository are not being changed.

## Target and current findings

- Target application: Streamlabs Desktop 1.22.6 on Windows 10/11.
- Streamlabs' official patch notes say Streamlabs Desktop 1.22.0 included the OBS 32 update. Version 1.22.6 is a later bundle release in that 1.22 line. The precise OBS 32 patch/build bundled in 1.22.6 still needs to be confirmed on the target installation.
- The repository already pins OBS Studio 32.0.4 source/SDK inputs for its Windows plugin build. This is a promising starting point, but it does not prove binary compatibility with Streamlabs Desktop.
- The current Windows installer is OBS-specific: it detects `obs64.exe`/the OBS Studio uninstall registry entry, defaults to OBS's ProgramData plugin folder, and uses OBS scene-collection paths. These assumptions must not be reused blindly for Streamlabs.
- The plugin itself is a native libobs source module (`separate-song.dll`) and calls libobs APIs. The key unresolved issue is whether Streamlabs Desktop 1.22.6 loads third-party libobs modules from an accessible plugin directory and exposes a compatible ABI.
- Public Streamlabs documentation found so far describes the Streamlabs plugin for OBS Studio, not a supported third-party plugin installation procedure for Streamlabs Desktop. Do not treat those instructions as proof of Desktop plugin support.

## Work checklist

- [ ] Confirm the exact OBS/libobs build and exports bundled with Streamlabs Desktop 1.22.6.
- [ ] Confirm whether Streamlabs Desktop 1.22.6 loads third-party native libobs plugins, and identify its actual plugin search path.
- [ ] Adapt the Windows installer to detect Streamlabs Desktop and install to the verified plugin location without modifying OBS Studio.
- [ ] Review scene integration separately; Streamlabs scene/profile storage may not match OBS paths.
- [ ] Build against the verified ABI and test plugin loading.
- [ ] Test metadata, music, and sound-effect playback in Streamlabs Desktop.
- [ ] Test install, update, and uninstall behavior on Windows 10/11.

## References

- Streamlabs Desktop patch notes: https://streamlabs.com/content-hub/post/streamlabs-desktop-patch-notes
- OBS plugin installation guidance (OBS Studio only; not evidence of Streamlabs Desktop support): https://obsproject.com/kb/plugins-guide
