# Build Magpie

## Windows release

Use Windows x64, PowerShell 7.4 or later, and the .NET 10 SDK with desktop support. From the repository root, run `./scripts/Publish-Windows.ps1`. The script downloads pinned packages to `artifacts/cache`, verifies SHA-256, and creates a ZIP and checksum under `artifacts/release`. Each build uses a new staging directory. Choose a fresh `-OutputDirectory` if the target ZIP already exists. The runtime is self-contained. Windows extracts its native libraries at launch.

## Development build

In `src/Magpie`, run the following command.

```powershell
dotnet publish Magpie.csproj -c Release --self-contained false -o publish
```

Run `publish\Magpie.exe`. This smaller build uses the installed desktop runtime and Windows SQLite. Restore downloads the pinned PhotoSauce package. The build copies only the two native WebP libraries to the adjacent `webp` folder and their notices to `licenses`. It loads libVLC from an adjacent `libvlc` folder or the standard VLC 3 x64 installation. A custom FFmpeg folder in Settings takes precedence over the adjacent `ffmpeg` folder, the executable directory and PATH.

The source includes the Windows icon. After editing the MagpieMark drawing in App.xaml, run `pwsh -STA -File ./RenderIcon.ps1` to rebuild it before publishing. Existing installations retain their profile folder, shared lock and original recovery paths for compatibility.

## Code map

- `App.xaml` and `Shell.xaml` define window layout, colors and styles.
- `Shell.xaml.cs` manages navigation, filtering, folder watching and gallery tiles.
- `BrowseOrder.cs` keeps filtered results in order and locates the nearest surviving file after deletion. `Browser.cs` manages navigation, keyboard and mouse input, the viewer strip and sidebar sizing. `GalleryLayout.cs` calculates page capacity and thumbnail rows.
- `DuplicateTools.cs` and `DuplicateScanner.cs` handle exact matching. `DuplicateReview.xaml`, `CopySelection.cs` and `RemovalSet.cs` provide review, selection and survivor checks. `ReviewPreview.cs` handles preview cancellation and restores review controls when removal finishes or fails.
- `IndexChanges.cs` coalesces file notifications and schedules refreshes. `IndexModel.cs` loads the local index and applies path changes.
- `FolderImport.cs` handles Explorer drops, filesystem shortcuts, pasted paths and asynchronous folder checks. `MediaDrag.cs` handles drags within Magpie. `FolderMove.cs` matches drive aliases, manages recent folders, collects selected files and performs transfers.
- `Library.cs` scans files and handles the SQLite catalog.
- `Playback.cs`, `Viewer.cs` and `Previews.cs` implement VLC playback, image decoding, controls and comparisons.
- `GifAnimation.cs` handles GIF compositing and the shared animation clock. `WebpAnimation.cs` uses the x64 libwebp decoder and demuxer. `GifViewer.cs` plays both formats on a cancellable worker. `GifChecks.cs` and `WebpChecks.cs` test partial frames, transparency, timing and seeking.
- `PreferencesPanel.xaml` and its code-behind provide five settings pages and validate the full set of staged preferences before committing. Quick tag slots correspond to the number keys, including any gaps.
- `Organize.cs` hosts Settings and handles library tools, keyboard shortcuts, metadata edits and filesystem operations.
- `Engine.cs` handles FFmpeg and FFprobe. `Acceleration.cs` probes available encoders, chooses decode paths and parses progress. `EncodeOptions.xaml` and its code-behind handle encoder settings. `Queue.cs` and `EncodingPool.cs` manage scheduling, cancellation and the live queue.
- `Sampling.cs` generates matched HEVC and AV1 scenes and estimates size. `NativePreview.cs` decodes full-resolution frames and presents them on a shared timeline using timestamps from FFmpeg. `SampleDialog.xaml` and its code-behind handle the comparison, temporary files and handoff to Manual.
- `Recovery.cs` handles pending reviews, same-folder backups, recoverable deletion and restore operations.

## Regression check

From the repository root, run `dotnet run --project tests/Magpie.Tests/Magpie.Tests.csproj` to exercise the selection and index logic without either desktop application. The scratch runner creates temporary fixture files in a unique subdirectory of the current directory. The desktop project lives under `src/Magpie`.

The checks include gallery sizing, scheduling, fallback, FFmpeg arguments, progress parsing, filename collisions, quality mapping and sample projections. To exercise real software encodes with generated silent clips, run `dotnet run --project tests/Magpie.Tests/Magpie.Tests.csproj -- --codec-tests "C:\path\to\ffmpeg\bin"` from the archive root. This also encodes 18 test segments, checks 1080p60, portrait and variable-rate playback, and verifies cleanup. The suite does not require an NVIDIA device. The desktop app tests hardware on demand using a generated frame.

Run `./src/Magpie/Test.ps1` from PowerShell to compile a separate test build, create an isolated temporary fixture and run the GUI checks. It requires the same runtime dependencies. Test videos are generated locally without audio. Results and rendered windows are kept in the test directory printed at startup. Production builds exclude the self-test code.

Add `-Interface` for additional tests of large page counts, pinned shortcuts, folder scrolling, sidebar resizing, duplicate groups, replacement and deletion. These checks use disposable fixture files and a separate test database.

To exercise the network checks as well, run `./src/Magpie/Test.ps1 -LoopbackShare` on a PC where the existing localhost drive share can read your temporary folder. The test creates a shortcut in its fixture and reads that fixture via SMB. It does not create a share or change access permissions.
