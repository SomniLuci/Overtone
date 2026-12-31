# Overtone

A visual equalizer and offline music player for Windows 10/11 (64-bit). Overtone drives [Equalizer APO](https://sourceforge.net/projects/equalizerapo/), so the EQ applies to all sound on the computer.

*Tiếng Việt: [README.vi.md](README.vi.md)*

![Overtone](docs/overtone.png)

## Install

1. Install Equalizer APO, tick your headphones or speakers in the list it shows, then restart Windows.
2. Download `Overtone.exe` from [Releases](../../releases) and put it in a folder of its own, for example `D:\Overtone`. Overtone keeps presets and settings in a `Data` folder next to it.
3. Open `Overtone.exe` and click **Use Overtone**.

**Moondrop Para owners:** download `Overtone-Para.zip` instead. It has the app and ready-made EQs for both sets of pads. It opens in Vietnamese: to change that, click **Giao diện**, then **English**.

Windows may say "Windows protected your PC", because the app is not signed. If you would rather not trust it, build it yourself as described below.

The interface is in English and Vietnamese. It follows the language of Windows on the first start.

## Features

**EQ**
- Double-click the graph to add a band and drag it to shape the sound. Bass / Vocal / Treble sliders make quick changes.
- Clipping protection, and an option to keep the volume steady between presets.
- Level-matched A/B comparison, with a blind mode.
- Target matching: hear a target at once, click again to go back to your own EQ.
- Treble finder, EQs per song, and soloing of frequency ranges.
- Imports Peace presets (`.peace`) and text files from Equalizer APO, REW and AutoEq.

**Music**
- FLAC, MP3, M4A, WAV, AIFF, DSF, DFF and `.cue`, with gapless playback.
- Exclusive mode sends music to the DAC at its own sample rate, with the EQ still working.
- Playlists, favourites, queue, sleep timer, and import from m3u and foobar2000.
- Copies of the same song are shown once and the best one is played. Music files are only read. The app deletes one only when you tell it to, and the file goes to the Recycle Bin.

**Looks**
- Background colours and optional glass panels that follow the cover of the current song.
- Five spectrum styles, and a full-screen cover view with synced lyrics.

## Privacy

Overtone collects nothing. Two features send the title and artist of the current song to other services, and both are **off by default**:
- **Sharp covers** asks Apple, YouTube and YouTube Music for a large cover.
- **Lyrics** asks [LRCLIB](https://lrclib.net).

The **spectrum**, also off by default, listens to what your speakers are playing when the music comes from another app. It never opens the microphone and stores nothing, but antivirus software may ask about it.

## Build

No Visual Studio needed. The C# compiler is part of Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

`Overtone.exe` appears next to `build.ps1`.

## Measurements and targets

The preference bounds and targets are worked out for the **Moondrop Cosmo and Para** only. On other headphones they are wrong, so untick "Show bounds".

The preference bounds and the Cosmo response were read from the public graph at [Headphones.com](https://graph.headphones.com). The Para, the pads and the targets come from public measurements by Super* Review, VSG, boizoff, Unheard Lab and others in the community. Measurements belong to the people who made them. The MIT license covers Overtone's source code only.

## License

[MIT](LICENSE). Overtone is not affiliated with Equalizer APO, Peace or any headphone maker mentioned here.
