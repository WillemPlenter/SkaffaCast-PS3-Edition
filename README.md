<p align="center">
  <img src="logo.png" width="92" height="92" alt="SkaffaCast">
</p>

# SkaffaCast PS3 Edition

Stream movies and music from a Windows PC to a PlayStation 3 over your home network. Choose files or folders on the PC, start the server, then play them from the PS3's **Video** or **Music** menu.

**[Made By Skaffawilly.nl](https://skaffawilly.nl/)** · Developed with assistance from **OpenAI Codex**.

**Version v2.0.0** · [Changes and setup](docs/Guide.en.txt) · [Wijzigingen en installatie](docs/Guide.nl.txt)

**[Download v2.0.0 for Windows x64](https://github.com/WillemPlenter/SkaffaCast-PS3-Edition/releases/download/v2.0.0/SkaffaCast-PS3-Edition-v2.0.0-Windows-x64.zip)** · [Release notes](https://github.com/WillemPlenter/SkaffaCast-PS3-Edition/releases/tag/v2.0.0) · [English guide](docs/Guide.en.txt) · [Nederlandse handleiding](docs/Guide.nl.txt)

![SkaffaCast library with the included test movie](docs/images/library.png)

## New in v2.0.0

- Show or hide PC and PS3 addresses separately. They start hidden. Use **Settings → Advanced** for optional features.
- Try **Go To** in the PS3 video menu. Live conversions accept DLNA time seeking. Direct files preserve byte ranges. The receiver controls pause, resume and button availability.
- Choose a 0–60 s buffer, a video bitrate profile, source frame rates, GPU decoding or Smart Remux. See queue, encoding speed and estimated playback position under **Resources**.
- Optional PS3 track selection, chapters, resume, series grouping, music playlists, local covers and favorite or watched status.
- Watch only explicitly selected folders. Optional paired phone controls expose library information and favorite / watched actions over unencrypted HTTP on the same permitted network. Use a trusted network.
- **Updates** shows release notes from the GitHub response or the changes in the installed build.

## Play your first movie

1. Extract the Windows ZIP into its own folder. Keep `SkaffaCast.exe`, `ffmpeg.exe` and `ffprobe.exe` together. The portable build runs on 64-bit Windows 10 and 11 with .NET Framework 4.8.
2. Open **SkaffaCast.exe**. Choose the interface language and your preferred audio and subtitle languages. You can change them later in **Settings**.
3. Add a movie or try the silent 20-second MKV in **Testfilm**. Wait for the track scan to finish.
4. Connect the PC and PS3 to the same trusted network. Click **Start server** and allow private network access if Windows asks.
5. On the PS3 enable **Settings → Network Settings → Media Server Connection**. Open **Video → SkaffaCast PS3 Edition → Movies**. If the server is missing, choose **Search for Media Servers**.

Keep the PC awake while streaming. By default, devices on the selected local subnet can read and copy shared media while the server is running. To restrict access to your console, enter its IPv4 address in **Settings**.

## Updates and Windows startup

**On v1.5.0 or v1.6.0?** Open **Updates → Check for updates**, then choose **Install and restart**. A running app checks again when you ask or relaunch it.

**Moving from v1.4.1 or earlier?** Close SkaffaCast and extract [v1.6.1](https://github.com/WillemPlenter/SkaffaCast-PS3-Edition/releases/tag/v1.6.1) into a writable folder once. Your library and preferences stay in your Windows profile.

- **[Updates](docs/images/updates.png)** checks for a newer stable GitHub release each time SkaffaCast opens. The check runs in the background. You can also select **Check for updates** yourself. The app works offline.
- **Install and restart** downloads the Windows ZIP, checks the file size and GitHub's SHA-256 digest, updates the application in the same folder and reopens it. Choose **Later** to keep using your current version. Stop the server and let track scans finish before installing.
- **[Settings → Startup & appearance](docs/images/personal.png) → Open SkaffaCast when I sign in to Windows** starts the app for the current Windows user. Starting with Windows, starting the server and minimizing to the system tray are independent and off by default. Automatic sharing uses the saved network and client restriction. Click the tray icon to restore the window or right-click it for server controls and Exit. If you move the app, turn off startup before moving and enable it again in the new location.

The version check contacts the public GitHub Releases API with the app version. It sends no library entries, media files or settings. Only an installation request downloads the release.

## Pick audio and subtitles independently

For example, choose Japanese audio and Dutch subtitles. If a movie contains Japanese audio and only English subtitles, SkaffaCast keeps the Japanese audio and selects English subtitles. If neither language is available for a track, the usual audio plays or subtitles stay off.

| What you can change | How it works |
| --- | --- |
| [Automatic selection](docs/images/settings.png) | Separate switches for audio and subtitles. Each uses the preferred language first and English as a fallback. |
| [Audio](docs/images/audio.png) | Pick an embedded track for a specific movie. Saved choices take priority over automatic selection. |
| [Subtitles](docs/images/subtitles.png) | Choose embedded text or Blu-ray PGS, or load SRT, VTT, ASS or SSA files. Adjust size and timing for text subtitles. |
| [Interface](docs/images/first-run.png) | English, Dutch, German, French, Spanish, Simplified Chinese and Japanese. |

Track recognition depends on the language tags and titles in the file. The app adds selected subtitles to the video frames. To change tracks, choose them on the PC and restart playback on the PS3.

## Search, subtitles and playback

- Search by title or folder. Typing `blue shores` finds `Blue.Shores.S03E01`, even with dashes, underscores or different capitalization.
- Automatic subtitles include language-tagged SRT, VTT, ASS and SSA files alongside a movie or in subtitle directories such as `Subs`, `Subtitles` and `Captions`. Both `Blue.Shores.S03E01.en.srt` and `Subs/Blue.Shores.S03E01/2_English.srt` work. Episode names may also use `3x01` or `Season 3 Episode 1`. Re-add the folder or reopen SkaffaCast after changing subtitle files.
- Under **Startup & appearance**, enable **Show videos without matching subtitles after a scan** to see a [single report](docs/images/report.png) after automatic subtitle selection. Click **CC** to reopen it. The list excludes music and titles set to Off by hand. Unlabelled files can be selected manually.
- Choose an accent on the color wheel, adjust brightness or enter a hex color. **Back** discards your preview.
- During transfers the [library banner](docs/images/activity.png) shows the title, client and active encoder. **Resources** shows CPU and RAM for the app and its FFmpeg tools, current speed, and media bytes sent this session and across sessions. These are local network transfers, including retransmitted ranges. Buffering can finish before playback does.
### GPU encoding and sound

Both CPU and GPU video conversion now send **stereo AC-3 at 48 kHz**. When upgrading from v1.6.0, GPU encoding starts off again. Start playback at a low volume. Direct playback and music are unchanged.

1. Stop the server and open [Settings → Media & network](docs/images/gpu.png). Enable **Use GPU for live video conversion (beta)**.
2. Select **NVIDIA · NVENC** to try NVIDIA first. If it cannot start, SkaffaCast tries AMD and Intel before using the CPU. Picking another encoder moves it to the front of the list. Each stream retries your preference.
3. Click **Test GPU** for a silent local encoder check. Save, start the server and check the banner during playback. This test cannot check audio on the console.
4. If the PS3 still has trouble with H.264 in MPEG-TS, turn GPU encoding off and try the CPU path. GPU decoding is optional. Subtitle rendering and PS3 copies still use the CPU.

Keep both bundled FFmpeg tools when updating by hand. This build of the maintained FFmpeg 8.1 branch uses [NVENC SDK 13.0](https://github.com/FFmpeg-Builds/FFmpeg-Builds/blob/ffcad35d070bd4931eca7d11357d5bf17a106f5a/scripts.d/50-ffnvcodec.sh) for compatibility with NVIDIA cards on older driver branches.

## Playback tips

- Compatible files can play directly. For local, unprotected MKV files, the included FFmpeg tools convert video during playback. Blu-ray menus, discs, ISO images and protected media are unsupported.
- Start with 720p. For 1080p, use a fast PC and a wired connection. If playback stutters or you want to seek, use **Make PS3 copy** to save a separate file with the selected tracks.
- To check subtitle fallback, enable automatic subtitles and choose a language other than Dutch or English. Play the included test movie and look for the English subtitles.
- If an old taskbar shortcut shows a generic icon, unpin it, start the new version from the new folder and pin the running app.

## Build and test

From the project directory on 64-bit Windows with the .NET Framework 4.8 compiler and WPF installed, run the following command in PowerShell.

```powershell
.\build.ps1
```

The script produces `SkaffaCast.exe`. Put `ffmpeg.exe` and `ffprobe.exe` from the Windows download beside it for track detection and conversion. The source archive includes the logo, icons, translations and test fixtures.

See [Bouwen.txt](Bouwen.txt) for the local integration tests. Run them in a clean working copy. Tests use loopback networking and synthetic media. Generated screenshots may include local paths or network details.

## Third-party tools

The Windows ZIP includes separate FFmpeg and FFprobe executables from the [FFmpeg-Builds 8.1.4 release](https://github.com/FFmpeg-Builds/FFmpeg-Builds/tree/ffcad35d070bd4931eca7d11357d5bf17a106f5a). The [build information](docs/ffmpeg/README.txt), [GPL v3 license](docs/ffmpeg/GPL-3.txt) and [FFmpeg source for the referenced revision](https://github.com/FFmpeg/FFmpeg/tree/f8dfad36134d31b03ddeeae99437f158578bb4bd) are available separately.

SkaffaCast is an independent project by SkaffaWilly and is unaffiliated with Sony Interactive Entertainment.
