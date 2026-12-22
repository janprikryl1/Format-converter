# AnyFormat

A lightweight cross-platform converter for video, audio and images. A native-looking desktop
app with no ads or bloatware – a Format Factory replacement that also handles batch music
processing in the spirit of **dBpoweramp**.

---

## Architecture

| Layer | Technology |
| --- | --- |
| Backend | C# / .NET 8 – files, processes and the conversion queue |
| Interface | HTML + CSS + JavaScript in the system WebView (WebView2 on Windows, WebKit on macOS and Linux) |
| Window | [Photino.NET](https://www.tryphotino.io/) – a native window without a bundled Chromium |
| Engine | FFmpeg + ffprobe |

The resulting binary is on the order of hundreds of kilobytes, and memory usage is a fraction of
Electron's. The interface adapts to the system – Fluent on Windows 11, Aqua on macOS,
Adwaita on Linux – including light and dark mode.

---

## Features

### Conversions

* **Video:** MP4 (H.264), MKV, WebM (VP9), MOV, AVI, animated GIF with a two-pass palette.
* **Audio:** MP3, FLAC, WAV, M4A, AAC, Opus, OGG.
* **Images:** PNG, JPG, WebP, BMP, ICO (256×256, aspect ratio preserved).
* **Audio extraction from video** – just pick an audio target format for a video.
* **Video snapshot** – pick an image format for a video and its first frame is saved.
* Combinations that make no sense (image → MP3) are rejected before the engine even starts.

### dBpoweramp-style features

* **Multi-core batch processing** – optionally up to 8 files at once.
* **Tag transfer and editing** – artist, album, title, year, genre… The tag dialog (`F2`)
  can also edit several selected files at once.
* **Album art transfer** for MP3, M4A and FLAC.
* **Naming scheme** with placeholders – turns a pile of files straight into
  an organized library:
  `[artist]`, `[albumartist]`, `[album]`, `[title]`, `[track]`, `[disc]`, `[year]`, `[genre]`, `[filename]`, `[format]`.
  For example, `[artist]/[year] [album]/[track] [title]` also creates the matching subfolders.
* **DSP:** EBU R128 loudness normalization (−14 to −23 LUFS), resampling,
  bit depth conversion (16/24-bit), mono or stereo downmix.
* **Codec settings:** VBR and CBR for lossy formats, FLAC compression level 0–8.
* **File properties** – ffprobe reads duration, resolution, codec, sample rate,
  bit depth and bitrate; double-click a row to see everything in detail.
* **Adding a whole folder**, including subfolders.

**Not** included: CD ripping and AccurateRip – these require access to the drive
and the database, which is beyond the scope of this tool.

### Engine setup

If FFmpeg is missing from the system on Windows, the app downloads it to `%LOCALAPPDATA%\AnyFormat\tools`
(a pinned version; the downloaded package is verified against its SHA-256 checksum). On macOS and
Linux, install it with `brew install ffmpeg` or `sudo apt install ffmpeg`. A portable
build can also ship the engine in a `tools/` subfolder next to the app. In the meantime you can
add files and configure the conversion as usual; once you start the conversion, the batch runs
automatically as soon as the setup finishes. In the FFmpeg engine dialog (click the status
in the toolbar) you can also enter the path to your own binary.

---

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl`/`Cmd` + `O` | Add files |
| `Ctrl`/`Cmd` + `Shift` + `O` | Add folder |
| `Ctrl`/`Cmd` + `Enter` | Start conversion |
| `Ctrl`/`Cmd` + `A` | Select all |
| `Delete` | Remove selected from the queue |
| `F2` | Edit tags of the selected files |
| `Esc` | Stop the running conversion |
| Up/down arrows | Move through the queue |

---

## Running in development

```bash
dotnet run
```

## Building an executable

Dependent on .NET 8 (smallest size):

```bash
dotnet publish -c Release -r win-x64 --self-contained false -o ./publish
```

Standalone package that does not require .NET to be installed:

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./publish-standalone
```

## Releasing via GitHub Actions

The [`.github/workflows/release.yml`](.github/workflows/release.yml) workflow builds packages for
Windows x64, Linux x64 and macOS (Apple Silicon and Intel) and creates a GitHub Release.

```bash
git tag v1.1.0
git push origin v1.1.0
```

You can also run it manually from **Actions → Release AnyFormat → Run workflow**.

---

## Project structure

```
Program.cs                      App startup and window configuration
Ipc/IpcBridge.cs                Message serialization between C# and JavaScript
Ipc/AppController.cs            Handling of actions from the interface
Models/                         Data classes shared with the interface
Services/FFmpegManager.cs       Finding, verifying and automatically downloading the engine
Services/MediaProbe.cs          Reading properties and tags via ffprobe
Services/FFmpegArguments.cs     Building conversion arguments
Services/ConversionService.cs   Running FFmpeg and reading progress
Services/ConversionQueue.cs     Concurrent processing of the whole batch
Services/OutputNaming.cs        Naming scheme and name collisions
Services/FileCollector.cs       Walking folders and creating queue items
wwwroot/css/                    Platform theme, controls, layout
wwwroot/js/                     Backend bridge, queue, inspector and UI wiring
```
