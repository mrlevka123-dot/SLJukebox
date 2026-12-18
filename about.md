# SL Jukebox

Play one song in Geometry Dash and send a different replacement song to Streamlabs Desktop. The Streamlabs output is built into the Geode mod on Windows and uses a separate Windows playback device.

## Setup

1. Install the **`local.separate_song.geode`** file with Geode's **Install from file** option. Also install Jukebox 3.9.x and Node IDs.
2. Enable **Streamlabs audio output** in SL Jukebox's Geode settings.
3. Choose a Windows playback device for the Streamlabs output.
4. In Streamlabs Desktop, add an **Audio Input Capture** source for the matching recording device.

For VB-AUDIO Virtual Cable, SL Jukebox plays to **CABLE Input** and Streamlabs captures **CABLE Output**. The cable is optional; another suitable separate playback/recording device can be used.

## Using it

- In a level's Jukebox list, select **Game** for the song Geometry Dash plays and **Streamlabs** for the replacement song sent to Streamlabs Desktop.
- In the pause menu, the **Game / Streamlabs** button switches the volume sliders between those outputs.
- The **Streamlabs audio output device** setting selects the Windows playback endpoint. Leave it empty to use the default Multimedia device.

The integrated Streamlabs output currently sends replacement music only; secondary music voices and sound effects are not mixed into it.

## Requirements

- Windows, Geometry Dash 2.2091, and Geode 6.1.0 or newer in the 6.x series.
- Jukebox 3.9.x and Node IDs.
- Streamlabs Desktop and a separate playback/recording endpoint.

Source code and bug reports: https://github.com/mrlevka123-dot/SLJukebox
