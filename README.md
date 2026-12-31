# Audlet

A desktop audiobook player for Windows 11 with a frosted-glass interface. Point it at the folders where you keep your books and it tracks your position, chapters, bookmarks, and listening time per book.

![Audlet's Now Playing view](site/img/now-playing-light.png)

**[Download the latest release](https://github.com/kiwayu/Audlet/releases/latest)** · [Website](https://audlet.pages.dev)

Audlet runs on 64-bit Windows 11 and needs no .NET install. The installer is per user, needs no administrator rights, and is not code-signed. Each release lists its SHA-256 checksum.

## Getting started

1. Download `Audlet-Setup-<version>.exe` from the [latest release](https://github.com/kiwayu/Audlet/releases/latest) and run it.
2. If Windows shows **Windows protected your PC**, select **More info**, then **Run anyway**. Windows shows this for installers that are not code-signed.
3. Start Audlet and drop the folder that holds your audiobooks on its window. You can also add the folder with **Browse** in Settings.

Each folder of audio files becomes a book, and so does each M4B file. Audlet remembers your place in every book, and checks for new versions when it starts.

## Features

- Builds a library from your folders, with series, narrators, covers, and a queue.
- Remembers your place in every book, with chapters, bookmarks, and an undo for accidental jumps.
- Plays at any speed with the pitch kept, with an equalizer, skip silence, and optional loudness levelling.
- Has a sleep timer with fade-out and a daily schedule.
- Works with media keys, global hotkeys, the tray, a mini player, and the taskbar jump list.
- Plays mp3, m4a, m4b, aac, ogg, opus, flac, wav, wv, and wma files. It reads chapters from M4B files and ID3 chapter frames.
- Sends no usage data. It contacts GitHub to check for updates, and cover sites only when you search for a cover. You can switch off both in Settings.

See [all features and keyboard shortcuts](docs/features.md) and [what Audlet writes to Windows](docs/windows.md).

## Building

You need the .NET 10 SDK.

```
tools\get-bass.ps1
dotnet build
dotnet run --project Audlet
```

[Building, testing, and releasing](docs/building.md) has the details.

## Licence

Audlet is under the [MIT licence](LICENSE). Audio playback uses [BASS](https://www.un4seen.com/) from Un4seen Developments, under its free non-commercial terms, with [SoundTouch](https://www.surina.net/soundtouch/) for speed control. Tags are read with [Audio Tools Library](https://github.com/Zeugma440/atldotnet). The licences of all bundled software are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt), which the installer puts beside the app.
