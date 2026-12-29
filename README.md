# Magpie

A Windows media viewer and organizer for photos, animated GIF and WebP files, and video. Browse nested folders and network shares in place, tag files, review exact duplicates, and compare video compression settings.

**[Download Magpie for Windows x64](https://github.com/adambraly/Magpie/releases/latest)** · [User guide](GUIDE.md) · [Build and test](src/Magpie/BUILD.md)

![Magpie Viewer with a landscape video, playback controls and a resizable filmstrip](docs/screenshots/viewer.png)

## Get started

1. Download the **win-x64.zip** asset from the [latest release](https://github.com/adambraly/Magpie/releases/latest) and extract the entire ZIP.
2. Open **Magpie.exe** inside the extracted folder. Keep the `libvlc`, `webp` and `ffmpeg` folders beside it. The Windows build includes the .NET Desktop runtime, libVLC, libwebp, FFmpeg and FFprobe.
3. Drop a folder into the window or select **Add** beside Folders. You can also paste a network path.

The download is unsigned. Windows may ask for confirmation. GPU encoding is optional and requires compatible hardware and drivers.

## Browse a library

Shift + wheel changes thumbnail size. Open a file to switch to Viewer, drag the divider above the filmstrip to reveal more rows, or press Esc to return to Gallery. Use the sidebar and search together to narrow a large collection. Change **Sort by** to start at the first result. **Autoplay videos** and **Select** are in the filter row.

![Gallery showing sample files and nested folders](docs/screenshots/gallery.png)

## Organize and compress

- **Move files** by dragging thumbnails from the Gallery or Viewer strip onto a folder. **Recents** keeps shortcuts to the last 12 library folders opened or moved into. Press Ctrl+Z to undo the last move.
- **Tag files** with T, pick recent tags, or press Tab to complete a suggested name. In **Tagged**, choose **Match all** to require every checked tag or **Match any** to include files with at least one. Search with `#road trip` to match tag text only.
- **Review duplicates** with previews, selection rules and protected reference folders.
- **Delete from Viewer** with Delete, then Enter. Esc cancels. The next file opens in the current order, or the preceding file at the end of the list.
- **Choose audio and subtitles** per video. MKV keeps selected tracks and can embed matching subtitle files from the same folder.
- **Compare HEVC and AV1** at full resolution and check estimated output sizes before adding a video to the encoding queue.

| Encoding queue | Appearance settings |
| --- | --- |
| ![Queued video encodes with progress and file size estimates](docs/screenshots/queue.png) | ![Settings with theme previews and category navigation](docs/screenshots/settings.png) |

Screenshots use sample artwork and simulated library and queue data. Recoverable deletion keeps a backup beside the original. To reclaim space, review and permanently remove unwanted backups under **Recently deleted**.

## Build from source

Use Windows x64, PowerShell 7.4 or later and the .NET 10 SDK with desktop support. Run these commands from the repository root.

```powershell
dotnet run --project tests/Magpie.Tests/Magpie.Tests.csproj -c Release
./scripts/Publish-Windows.ps1
```

The packaging script checks dependency hashes and creates a self-contained ZIP under `artifacts/release`. See the [build notes](src/Magpie/BUILD.md) for the smaller development build and additional tests.

## License

Magpie is [MIT licensed](LICENSE). The bundled tools and runtime have [separate licenses and source downloads](THIRD-PARTY-NOTICES.md).
