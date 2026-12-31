# What Audlet writes to Windows

## The installer

The installer is per user and needs no administrator rights. It writes these entries under `HKEY_CURRENT_USER`, and uninstalling removes them:

- `Software\Classes\Audlet.AudioFile.1`, the file type that Audlet opens audio files as, with its icon and open command.
- An `Audlet.AudioFile.1` value under `Software\Classes\<type>\OpenWithProgids` for each supported type. These values put Audlet in Explorer's **Open with** list.
- `Software\Audlet\Capabilities` and an `Audlet` value under `Software\RegisteredApplications`. These list Audlet on the **Default apps** page in Windows settings.

The installer never makes Audlet the default app for a file type. Each type keeps its default.

## Start with Windows

When you tick **Start when you sign in to Windows** in Settings, Audlet writes an `Audlet` value under `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`.

If Task Manager or **Settings** > **Apps** > **Startup** turned that entry off, ticking the box also clears the record of that under `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run`.

Unticking the box removes both values, and so does uninstalling. A second copy of Audlet, such as an unzipped one, leaves the entry pointing at the copy that wrote it.

## The jump list

Windows stores the titles and file paths of the jump list's recent books in `%AppData%\Microsoft\Windows\Recent`. Uninstalling Audlet does not remove them.

## Network

Audlet makes two kinds of request, and you can switch off each one in Settings:

- At each start, it asks the GitHub API for the latest release. With **Start with Windows** on, that happens at every sign-in.
- When you ask for a cover, it searches Audible, Apple Books, Open Library, and Google Books.

Audlet sends no usage data.
