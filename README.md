# Overtone

A visual equalizer and offline music player for Windows 10/11 (64-bit). Overtone drives [Equalizer APO](https://sourceforge.net/projects/equalizerapo/), so the EQ applies to all sound on the computer.

*Tiếng Việt: [README.vi.md](README.vi.md)*

![Overtone](docs/overtone.png)

## Install

1. Install Equalizer APO, tick your headphones or speakers in the list it shows, then restart Windows.
2. Download `Overtone.exe` from [Releases](../../releases) and put it in a folder of its own, for example `D:\Overtone`. Overtone keeps presets and settings in a `Data` folder next to it.
3. Open `Overtone.exe` and click **Use Overtone**.

To get an EQ for your headphones, open the headphone collection, find yours, pick a target and press **Sync**. The Moondrop Para is in there with both sets of pads (perforated leather and hybrid).

Windows may say "Windows protected your PC", because the app is not signed. If you would rather not trust it, build it yourself as described below.

The interface is in English and Vietnamese. It follows the language of Windows on the first start.

## Features

**EQ**
- Double-click the graph to add a band and drag it to shape the sound. Bass / Vocal / Treble sliders make quick changes.
- Clipping protection, and an option to keep the volume steady between presets.
- Level-matched A/B comparison, with a blind mode.
- Target matching: hear a target at once, click again to go back to your own EQ.
- More than 3,900 headphones and IEMs to choose from: pick yours, pick a target, and one click makes the EQ for it. You can also import a measurement file.
- Treble finder, EQs per song, and soloing of frequency ranges.
- Double-click the preset you are editing to go back to the saved version.
- Imports Peace presets (`.peace`) and text files from Equalizer APO, REW and AutoEq.

**Music**
- FLAC, MP3, M4A, WAV, AIFF, DSF, DFF and `.cue`, with gapless playback.
- Choose a music folder or a whole drive. Folders of Windows and of programs are left out, and so are short sounds without an artist or album when a whole drive is chosen.
- Exclusive mode sends music to the DAC at its own sample rate, with the EQ still working.
- Playlists, favourites, queue, sleep timer, and import from m3u and foobar2000.
- Shuffle by mood (happy, sad, energetic, chill) or by genre. The app sorts songs by listening to the files on your computer, nothing is sent anywhere.
- Copies of the same song are shown once and the best one is played. Music files are only read. The app deletes one only when you tell it to, and the file goes to the Recycle Bin.

**Looks**
- Dark and light, switched with one button: the new look opens in a circle from it. Menus and small panels are frosted glass.
- Optional background colours that follow the cover of the current song and move with the music.
- No title bar: the background reaches the top edge of the window. Dragging and Windows snap layouts work as usual.
- An optional colour border around the graph, taken from the cover.
- Click the small cover to enlarge it beside the library.
- A slider sets how clearly the preference bounds are drawn. Labels on the graph turn light or dark to suit the picture behind them.
- A small map of the window hides or shows each panel: click the part you want. It takes its colour from the cover.
- The side buttons of the mouse go back and forward, as in File Explorer.
- Full screen with Alt+Enter or F11.
- Five spectrum styles, and a full-screen Now playing view with synced lyrics. Japanese, Korean and Chinese lyrics can show an English line below each line (machine translation).
- An optional VU meter with two needles, under the cover in Now playing or in place of the output level bar. It has a dark and a classic face, and the 0 VU level can be set. For music from other apps the needles are an estimate, because Windows reports only their peak level.
- Power saving limits motion to about 60 frames a second and draws less. It is on by default on battery-powered PCs.

## Privacy

Overtone collects nothing. These features send something to other services, and all of them are **off by default**:
- **Sharp covers** sends the title, artist and album of the current song to Apple, YouTube and YouTube Music to find a large cover.
- **Lyrics** sends the same details to [LRCLIB](https://lrclib.net).
- **English** in the Now playing view sends Japanese, Korean and Chinese lyrics to Google Translate.

**Get cover and tags online** sends the title, artist and album of the songs you picked to Apple and Deezer, only when you click it. The **headphone collection** downloads a measurement from GitHub when you press Sync.

The **spectrum**, also off by default, listens to what your speakers are playing when the music comes from another app. It never opens the microphone and stores nothing, but antivirus software may ask about it.

## Build

No Visual Studio needed. The C# compiler is part of Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

`Overtone.exe` appears next to `build.ps1`.

## Measurements and targets

The **Moondrop Cosmo and Para** have their measurements and preference bounds built in. Other headphones come from the collection: the app holds only their names, and downloads the measurement from the public [AutoEq](https://github.com/jaakkopasanen/AutoEq) repository (MIT license) when you press Sync. It always names who measured it. The targets for the collection come from AutoEq too. The bounds are shown only for headphones measured on a B&K 5128.

The preference bounds and the Cosmo response were read from the public graph at [Headphones.com](https://graph.headphones.com). The Para, the pads and the targets come from public measurements by Super* Review, VSG, boizoff, Unheard Lab and others in the community. Measurements belong to the people who made them. The MIT license covers Overtone's source code only.

## License

[MIT](LICENSE). Overtone is not affiliated with Equalizer APO, Peace or any headphone maker mentioned here.
