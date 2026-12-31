# Building Audlet

You need the .NET 10 SDK.

1. Run `tools\get-bass.ps1` once. It downloads the BASS audio libraries into `lib\bass\`.
2. Run `dotnet build`.
3. Run `dotnet run --project Audlet`.

## Tests

`dotnet test --filter Category!~E2E` runs the unit tests. They open no window. CI runs them on every push to `main` (`.github/workflows/build.yml`), and the build also fails on packages with known vulnerabilities.

The end-to-end tests launch the real executable against a throwaway data folder and a generated library of tone files. They drive it through Windows UI Automation and need an audio device.

- `--filter Category=E2E` runs them. They take about 30 seconds.
- `--filter Category=E2E-Keys` also presses real keys and clicks. It needs the app in the foreground of an unlocked desktop that nobody is using.

## Releases

`tools\publish.ps1` builds a self-contained `dist\Audlet` folder that runs on 64-bit Windows 11 without .NET installed. The build targets Windows 10 version 2004 and later, but nobody has tested it on Windows 10.

If [Inno Setup](https://jrsoftware.org/isinfo.php) is installed (`winget install JRSoftware.InnoSetup`), the script also builds a per-user installer, `dist\Audlet-Setup-<version>.exe`, and its `.sha256` file. Upload both files to the GitHub release. The app checks a downloaded installer against that checksum.

`tools\downloads.ps1` prints the download count of every release asset.

## Website

`site/` is the static homepage. Cloudflare Pages serves it from `main`, with no build command and `site` as the output folder. `site/index.html` names one release in its download link, file size, date, and checksum link, so you update it by hand after each release.
