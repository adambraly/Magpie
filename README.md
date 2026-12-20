# Magpie

Magpie is a Windows desktop viewer and organizer for photos, animated GIFs and video. Browse local folders and network shares in place, keep tags in a local catalog, and compare compression settings before committing to an encode.

## Browse and organize

- Drop a folder into the library or paste a network path. Search subfolders, filter by file type, and save searches as smart folders.
- Hold Shift and scroll to resize Gallery thumbnails. Open a file in Viewer and drag the divider above the filmstrip to see more rows. Esc returns to Gallery.
- Press T to tag a file or assign tags to the number keys in Settings. Review exact duplicates side by side before removing copies.
- Press Delete in Viewer, then Enter to move one file to Recently deleted. Magpie opens the next file in the current order, or the preceding file at the end of the list. Esc cancels the confirmation.
- Compare HEVC and AV1 samples at full resolution and check estimated output sizes before adding a video to the queue.

Recoverable deletion keeps a backup in the original folder. To reclaim disk space, review the backups under **Recently deleted** and permanently remove only the files you no longer need.

## Build on Windows

Use Windows x64 with the .NET 10 SDK and desktop runtime. Video playback uses 64-bit VLC 3 in its default Program Files location. Encoding and video thumbnails use FFmpeg and FFprobe on PATH or in the bin folder selected under **Settings → Encoding**.

From the repository root, build the desktop app with PowerShell.

```powershell
dotnet publish work/Shelf/Shelf.csproj -c Release --self-contained false -o work/Shelf/publish
```

Open `work/Shelf/publish/Magpie.exe`. To run the model tests without opening the app, use the following command.

```powershell
dotnet run --project work/ModelChecks/ModelChecks.csproj -c Release
```

See the [user guide](GUIDE.md) for keyboard shortcuts, library updates, recovery and encoding. The [build notes](work/Shelf/BUILD.md) cover the project layout and additional tests.
