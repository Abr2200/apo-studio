# APO Studio

A friendlier editor for [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) on Windows, with a soundboard, app mixer and mic tools.

**[Download APO Studio](https://github.com/Abr2200/apo-studio/releases/latest/download/APO-Studio.exe)** · Windows 10 (version 2004 or newer) or 11, 64-bit

![Mixer](docs/mixer.png)

## What it does

- **Equalizer:** edits the same config files as Equalizer APO, with a live graph, up to 30 dB of tone control, presets and VST2 plugins
- **Mixer:** a dB fader, mute, EQ and speakers for each app, plus a mini mixer on top of your game
- **Soundboard:** play clips, your own songs, Spotify and text to speech into your mic, with folders, a queue, pictures, trimming and a key for each sound (goes straight into your normal mic; the free [Voicemeeter](https://vb-audio.com/Voicemeeter/) also works)
- **Record:** record your voice, or save the last seconds you heard as a new sound
- **Pictures:** give apps, games and sounds their own picture or moving GIF
- **Game profiles:** each game gets its own sound, volumes and keys
- **Phone remote:** play sounds, change volumes and control your mic from a phone on the same Wi-Fi. Scan a QR code to connect, in its browser or with the [Android app](docs/APO-Studio-Remote.apk) (off until you turn it on)
- **Share packs:** send sounds, keys and themes to friends as one file
- **Mic tools:** podcast voice faders (bass, closeness, clarity, volume) that you can save as your own voices with a key each, a light that shows when you are too loud, a before and after recording, a one-click setup for the Blue Yeti, voice changer keys, a mic check that suggests settings, effects, a noise canceler with a slider, noise gate and a panic key
- **Your layout:** right-click almost anything for its options, arrange cards, tabs and pages in any order, and pick the folder your clips are saved to
- **Looks:** 20 themes, clear and frosted glass, pictures, GIFs and live backgrounds
- **FPS counter** for DirectX games

## Install

1. Download the file and open it. The first time, it installs itself and puts a shortcut on your desktop and in the Start menu. No administrator rights needed, and you can remove it under Windows Settings, Apps.
2. Open it. Windows may show "Windows protected your PC", because the file isn't signed with a paid certificate. Choose **More info**, then **Run anyway** if you trust it, or build it yourself.
3. For the equalizer and mic effects, install Equalizer APO and choose your devices in its setup.

## Updates

APO Studio asks GitHub for a new version when it starts and every six hours. It downloads it, compares it with GitHub's checksum and uses it the next time you open the app. You can turn this off under **Settings → Setup and general → Updates**.

## Build it yourself

Nothing to install. It uses the C# compiler that comes with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

To release a new version, raise `AssemblyVersion` in `src/App.cs` and push to `main`. GitHub builds and publishes it.

APO Studio is unofficial and is not connected to Equalizer APO, Voicemeeter or Spotify.
