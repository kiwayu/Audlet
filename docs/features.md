# Features

## Library

- Reads books from any number of root folders. A folder of audio files is a book, and so is a single M4B file.
- Add folders or audio files by dropping them on the window, or with **Browse** in Settings.
- Tracks each book as New, Started, or Finished, with sort, search, and a queue of what to play next.
- Groups the library by author (filed by surname), by series in reading order, or by narrator.
- Shows the library as cards or as a compact list.
- Renames books, creates folders for genres or authors, and moves books between them.
- Finds a cover and blurb on Audible, Apple Books, Open Library, or Google Books when you ask for one.
- Detects series from tags or folder names, shows "Dune 3 of 6" on the card, and offers the next book when one finishes.
- Reads the narrator from the tags and matches it in search.
- Keeps a character list for each book.
- Has smart shelves for recently added books, books nearly done, and books paused for a month.
- Keeps the place and bookmarks of a book whose files go missing, such as on an unplugged drive. **Remove from library** takes it out and leaves the files on disk.

## Playback

- Big and small rewind and forward, chapters, and chapter ticks on the seek bar.
- Shows the position in the file or in the whole book, and the time the book ends at the current speed.
- Speed with pitch preserved, pitch shift, a five-band equalizer, volume boost, and skip silence.
- Optional loudness levelling, which raises quiet speech and lowers loud speech without raising the noise in pauses.
- Auto-rewind after a pause, and skipping of the start and end of every file.
- A sleep timer with fade-out and a daily schedule. The next play offers to rewind to where you fell asleep.
- Bookmarks with notes, and a playback history that undoes an accidental jump.
- Pauses when the audio device goes away, such as when headphones are unplugged.
- Opens text, PDF, and subtitle files kept beside a book. A subtitle file shows its current line during playback.

## Windows

- Media keys, the Windows media overlay, and global hotkeys that you can rebind.
- Keeps playing from the tray when you close the window.
- A mini player that stays on top of other windows. Open it with Ctrl+M.
- Taskbar controls, and a jump list with the five books played last.
- **Open with Audlet** in Explorer. The installer never makes Audlet the default app for any file type.
- Optional start at sign-in. Audlet waits in the tray and plays nothing until you ask.
- Follows Windows high contrast colours.

## Your data

- Backs up the library, settings, statistics, and covers to a zip file. Audlet also keeps a copy of its data files from each of the last seven days.
- Listening statistics per day and per month, books finished, and your current streak.
- Writes unhandled errors to `errors.log` in the data folder.
- Checks GitHub for a newer version at startup, and checks the downloaded installer's size and SHA-256 before running it. You can switch off the check, and the cover search, in Settings.

## Themes

Dark and light glass that follow Windows, plus Catppuccin Mocha and Latte, Nord, Dracula, Tokyo Night, Rose Pine, Gruvbox Dark, and Solarized Dark.

## Keyboard

You can change every shortcut under **Settings** > **Keyboard**. These are the defaults:

| Key | Action |
|---|---|
| Space | Play or pause |
| Left, Right | Small rewind, forward |
| Shift+Left, Shift+Right | Big rewind, forward |
| Ctrl+Left | Start of the chapter, or the previous chapter when already at the start |
| Ctrl+Right | Next chapter |
| Up, Down | Speed up or down by 0.05 |
| B | Add a bookmark |
| Ctrl+L | Lock or unlock the buttons |
| Ctrl+M | Mini player, or back to the full window |
| Esc | Back to the library |
| Ctrl+Alt+Space | Play or pause from any app |
| Ctrl+Alt+Left, Ctrl+Alt+Right | Small rewind, forward from any app |
| Ctrl+Alt+Shift+Left, Ctrl+Alt+Shift+Right | Big rewind, forward from any app |
