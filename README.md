<p align="center">
  <img src="logo.png" width="92" height="92" alt="SkaffaCast">
</p>

# SkaffaCast PS3 Edition

Stream movies and music from a Windows PC to a PlayStation 3 over your home network. Choose files or folders on the PC, start the server, then play them from the PS3's **Video** or **Music** menu.

**Made By SkaffaWilly** · Developed with assistance from **OpenAI Codex**.

**[Download v1.4.1 for Windows x64](https://github.com/WillemPlenter/SkaffaCast-PS3-Edition/releases/download/v1.4.1/SkaffaCast-PS3-Edition-v1.4.1-Windows-x64.zip)** · [Release notes](https://github.com/WillemPlenter/SkaffaCast-PS3-Edition/releases/tag/v1.4.1) · [English guide](docs/Guide.en.txt) · [Nederlandse handleiding](docs/Guide.nl.txt)

![SkaffaCast library with the included test movie](docs/images/library.png)

## Play your first movie

1. Extract the Windows ZIP into its own folder. Keep `SkaffaCast.exe`, `ffmpeg.exe` and `ffprobe.exe` together. The portable build runs on 64-bit Windows 10 and 11 with .NET Framework 4.8.
2. Open **SkaffaCast.exe**. Choose the interface language and your preferred audio and subtitle languages. You can change them later in **Settings**.
3. Add a movie or try the silent 20-second MKV in **Testfilm**. Wait for the track scan to finish.
4. Connect the PC and PS3 to the same trusted network. Click **Start server** and allow private network access if Windows asks.
5. On the PS3 enable **Settings → Network Settings → Media Server Connection**. Open **Video → SkaffaCast PS3 Edition → Movies**. If the server is missing, choose **Search for Media Servers**.

Keep the PC awake while streaming. By default, devices on the selected local subnet can read and copy shared media while the server is running. To restrict access to your console, enter its IPv4 address in **Settings**.

## Pick audio and subtitles independently

For example, choose Japanese audio and Dutch subtitles. If a movie contains Japanese audio and only English subtitles, SkaffaCast keeps the Japanese audio and selects English subtitles. If neither language is available for a track, the usual audio plays or subtitles stay off.

| What you can change | How it works |
| --- | --- |
| [Automatic selection](docs/images/settings.png) | Separate switches for audio and subtitles. Each uses the preferred language first and English as a fallback. |
| [Audio](docs/images/audio.png) | Pick an embedded track for a specific movie. Saved choices take priority over automatic selection. |
| [Subtitles](docs/images/subtitles.png) | Choose embedded text or Blu-ray PGS, or load SRT, VTT, ASS or SSA files. Adjust size and timing for text subtitles. |
| [Interface](docs/images/first-run.png) | English, Dutch, German, French, Spanish, Simplified Chinese and Japanese. |

Track recognition depends on the language tags and titles in the file. The app adds selected subtitles to the video frames. To change tracks, choose them on the PC and restart playback on the PS3.

## Playback tips

- Compatible files can play directly. For local, unprotected MKV files, the included FFmpeg tools convert video during playback. Blu-ray menus, discs, ISO images and protected media are unsupported.
- Start with 720p. For 1080p, use a fast PC and a wired connection. If playback stutters or you want to seek, use **Make PS3 copy** to save a separate file with the selected tracks.
- To check subtitle fallback, enable automatic subtitles and choose a language other than Dutch or English. Play the included test movie and look for the English subtitles.
- If an old taskbar shortcut shows a generic icon, unpin it, start version 1.4.1 from the new folder and pin the running app.

## Build and test

From the project directory on 64-bit Windows with the .NET Framework 4.8 compiler and WPF installed, run the following command in PowerShell.

```powershell
.\build.ps1
```

The script produces `SkaffaCast.exe`. Put `ffmpeg.exe` and `ffprobe.exe` from the Windows download beside it for track detection and conversion. The source archive includes the logo, icons, translations and test fixtures.

See [Bouwen.txt](Bouwen.txt) for the local integration tests. Run them in a clean working copy. Tests use loopback networking and synthetic media. Generated screenshots may include local paths or network details.

## Third-party tools

The Windows ZIP includes separate FFmpeg and FFprobe executables from the [Gyan Essentials build](https://www.gyan.dev/ffmpeg/builds/). The [build information](docs/ffmpeg/README.txt), [GPL v3 license](docs/ffmpeg/GPL-3.txt) and [FFmpeg source for the referenced revision](https://github.com/FFmpeg/FFmpeg/tree/74e4393595) are available separately.

SkaffaCast is an independent project by SkaffaWilly and is unaffiliated with Sony Interactive Entertainment.
