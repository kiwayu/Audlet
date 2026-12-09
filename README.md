# Audlet

A desktop audiobook player for Windows 11 with a frosted-glass interface. Point it at the folders where you keep your books and it tracks your position, chapters, bookmarks, and listening time per book.

## Features

- Library from any number of root folders; a folder of audio files is a book, a lone M4B is a book
- Drop folders or audio files onto the window to add them, or pick the folder with Browse in Settings
- Open with Audlet from Explorer: a file of a book in the library opens that book where you left it, any other audio file joins the library and plays, and an Audlet already running takes it. The installer lists Audlet for the supported types without making it the default
- New / Started / Finished states, sort, search, and a queue for what to play next
- Group the library by author, filed by surname, by series in reading order, or by narrator, on every shelf and in search
- See the library as cards or as a compact list, a row for each book with its cover, title, author, narrator, progress or state, and length
- Rename books, create folders for genres or authors, and move books between them from the library
- Find a cover and blurb online from Audible, Apple Books, Open Library, or Google Books and pick the one you want
- Big and small rewind and forward, chapters, position in file or in book
- How long the rest of the book takes at the current speed, and the time it finishes
- Speed with pitch preserved, pitch shift, five-band equalizer, volume boost, skip silence
- Even out loud and quiet passages, ticked in Settings: quiet speech comes up and loud speech comes down to one level as you listen, pauses stay quiet, and the volume boost no longer clips. The level learnt carries from file to file of a book
- Auto-rewind after a pause, skip the start and end of every file, lock buttons
- Sleep timer with fadeout and a daily schedule
- Bookmarks with notes, playback history to undo an accidental jump, listening statistics, a character list per book
- Windows media overlay and media keys, plus global hotkeys that work while another app has focus
- Closing the window keeps playing from the tray, with play, rewind, and forward in the tray menu
- A mini player in place of the window: the cover, title and progress with rewind, play and forward in a small window that stays on top of other windows and drags anywhere. Open it with the button beside Minimize, Mini player in the tray menu, or Ctrl + M; its corner button, the taskbar button, the tray icon or Ctrl + M bring the window back as it was, and closing it does too, or goes to the tray when closing goes there. It keeps its place, and comes back on screen when that screen is gone or rescaled
- Start with Windows, ticked in Settings: at sign-in Audlet waits in the tray, or minimised when closing quits, and plays nothing until asked. The box shows what Windows will do, so an entry turned off in Task Manager or in Settings > Apps > Startup shows as off, and ticking it turns it back on. Uninstalling removes the entry
- Hover the taskbar button for rewind, play or pause, and forward, with book progress shown on the button
- Right-click the taskbar button, or Audlet pinned to the taskbar, for Play or pause and the five books played last, each opening where you left off, whether Audlet is open, in the tray or closed. Windows leaves the books out while showing recently opened items is turned off in its settings
- Sleep timer fades out, and the next play asks whether to rewind to where you dozed off
- Pauses by itself when the audio device disappears, such as headphones being unplugged
- One-click speed presets on the player bar
- Chapter ticks on the seek bar with the chapter name on hover
- Series detection from tags or folder names, "Dune 3 of 6" on the card, and the next book offered when one finishes
- The narrator from the tags, under the author on the card and on Now Playing, and found by search
- Checks GitHub for a newer version on startup, downloads the installer in the app and verifies its size and checksum before starting it. The check, and the online cover lookup, can each be switched off in Settings
- Back up the library, settings, statistics and covers to a zip and restore them later; a copy of the data files from each of the last seven days is kept automatically
- Unhandled errors are written to `errors.log` in the data folder, which Settings can open
- Smart shelves: recently added, nearly done, and books paused for a month
- Statistics: listening per day and per month, books finished, your current streak, the average listening day and the author you listen to most
- Text, PDF and subtitle files kept beside a book open from Now Playing; a subtitle file shows its current line while the book plays
- Global hotkeys can be rebound under Settings, each needing Ctrl, Alt or Win
- Removing a library folder or a dropped audio file from Settings drops its books, after asking when any of them has a saved place or bookmarks; a folder that is merely unplugged keeps them as missing, and a book folder moved elsewhere in the library keeps its place
- A book whose files are missing keeps its place and bookmarks through a rescan; right-click its card and choose Remove from library to take it out, and the files stay on disk
- Themes: dark and light glass that follow Windows, plus Catppuccin Mocha and Latte, Nord, Dracula, Tokyo Night, Rose Pine, Gruvbox Dark, and Solarized Dark

## Building

Requires the .NET 10 SDK.

1. Run `tools\get-bass.ps1` once. It downloads the BASS audio libraries into `lib\bass\`.
2. `dotnet build`
3. `dotnet run --project Audlet`

Tests: `dotnet test` runs everything. The end-to-end tests (`--filter Category=E2E`) launch the real executable against a throwaway data folder and a generated library of tone files, then drive it through Windows UI Automation; they need an audio device and take about half a minute. The keyboard tests (`--filter Category=E2E-Keys`) do the same but also press real keys and click, so they need the app in the foreground of an unlocked desktop that nobody is using. Skip both kinds with `--filter Category!~E2E`.

Release build: `tools\publish.ps1` produces a self-contained folder in `dist\Audlet` that runs on 64-bit Windows 11 without installing .NET. It is built for Windows 10 version 2004 and later as well, but is not tested on Windows 10. If [Inno Setup](https://jrsoftware.org/isinfo.php) is installed (`winget install JRSoftware.InnoSetup`), the same script also builds `dist\Audlet-Setup-<version>.exe`, a per-user installer with Start Menu and optional desktop shortcuts and an uninstaller, plus `Audlet-Setup-<version>.exe.sha256`. Upload both files to the GitHub release: the app checks the installer it downloads against that checksum, and the website shows it next to the download button. Every push to `main` is built and unit-tested by the workflow in `.github/workflows/build.yml`, which also fails on packages with known vulnerabilities.

## Supported files

mp3, m4a, m4b, aac, ogg, opus, flac, wav, wv, wma. Chapters are read from M4B files and ID3 chapter frames. Covers come from embedded art or a jpg, png, or webp file in the book folder.

## What Audlet writes to Windows

The installer is for your account only and needs no administrator rights. It writes these entries under `HKEY_CURRENT_USER` in the registry, and uninstalling removes them:

- `Software\Classes\Audlet.AudioFile.1`, the file type Audlet opens audio files as, with its icon and the command that opens a file in Audlet.
- An `Audlet.AudioFile.1` value under `Software\Classes\<type>\OpenWithProgids` for each of the ten types above, which puts Audlet in Explorer's Open with list.
- `Software\Audlet\Capabilities` and an `Audlet` value under `Software\RegisteredApplications`, which list Audlet on the Default apps page in Windows settings.

It never makes Audlet the default app for a file type. Each type keeps the default it had.

Ticking "Start when you sign in to Windows" in Settings writes an `Audlet` value under `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`, the command Windows runs at sign-in. If Task Manager or Settings > Apps > Startup had turned that entry off, ticking the box also clears the record Windows keeps of that under `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run`, so the entry is on again. Unticking the box removes both, and so does uninstalling. Another copy of Audlet, such as an unzipped one, leaves the entry naming the copy that wrote it for as long as that copy is there.

Windows itself stores the titles and file paths of the books on the taskbar's jump list, in its own list of recent items under `%AppData%\Microsoft\Windows\Recent`. Uninstalling Audlet does not remove them.

Audlet checks GitHub for a newer version each time it starts. With Start with Windows on, that is at every sign-in, unless "Check for new versions on startup" is switched off in Settings.

## Website

`site/` is the static homepage, served by Cloudflare Pages straight from this repo: production branch `main`, no build command, output directory `site`. The download button, the file size, the release date and the checksum link name one release directly, so `site/index.html` is updated by hand after each release.

## Keyboard

Every in-app shortcut can be changed under Settings > Keyboard. The defaults:

| Key | Action |
|---|---|
| Space | Play / pause |
| Left / Right | Small rewind / forward |
| Shift + Left / Right | Big rewind / forward |
| Ctrl + Left | Start of the chapter, or the previous chapter when already at the start |
| Ctrl + Right | Next chapter |
| Up / Down | Speed up / down by 0.05 |
| B | Add a bookmark |
| Ctrl + L | Lock / unlock the buttons |
| Ctrl + M | Mini player / back to the full window |
| Esc | Back to the library |
| Ctrl + Alt + Space | Play / pause from anywhere |
| Ctrl + Alt + Left / Right | Small rewind / forward from anywhere |
| Ctrl + Alt + Shift + Left / Right | Big rewind / forward from anywhere |

The Windows media keys and the media overlay also control playback.

## Credits

Audio playback uses [BASS](https://www.un4seen.com/) and its add-ons from Un4seen Developments, which are free for non-commercial use. Speed control uses BASS_FX, which includes the [SoundTouch](https://www.surina.net/soundtouch/) library by Olli Parviainen. Tags are read with [Audio Tools Library](https://github.com/Zeugma440/atldotnet).

Audlet itself is released under the MIT licence; see `LICENSE`.

The licences of the software Audlet uses are in `THIRD-PARTY-NOTICES.txt`, which the installer puts beside the app.
