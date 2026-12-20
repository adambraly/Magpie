# Build Magpie

Use Windows x64 and the .NET 10 SDK with the desktop targeting pack installed. In this directory run the following command.

```powershell
dotnet publish Shelf.csproj -c Release --self-contained false -o publish
```

Run `publish\Magpie.exe`. This project uses the Windows SQLite library, VLC 3 x64 in the standard Program Files location, and FFmpeg plus FFprobe on PATH. The project uses the installed desktop framework. It does not redistribute those applications or their libraries.

The source includes the Windows icon. After editing the MagpieMark drawing in App.xaml, run `pwsh -STA -File ./RenderIcon.ps1` to rebuild it before publishing. The internal Shelf namespace, MediaShelf profile folder and single-instance lock are shared with earlier releases for compatibility.

## Code map

- `App.xaml` and `Shell.xaml` define window layout, colors and styles.
- `Shell.xaml.cs` manages navigation, filtering, folder watching and gallery tiles.
- `BrowseOrder.cs` keeps filtered results in order and locates the nearest surviving file after deletion. `Browser.cs` manages navigation, keyboard and mouse input, the viewer strip and sidebar sizing. `GalleryLayout.cs` calculates page capacity and thumbnail rows.
- `DuplicateTools.cs` and `DuplicateScanner.cs` handle exact matching. `DuplicateReview.xaml`, `CopySelection.cs` and `RemovalSet.cs` provide review, selection and survivor checks. `ReviewPreview.cs` handles preview cancellation and restores review controls when removal finishes or fails.
- `IndexChanges.cs` coalesces file notifications and schedules refreshes. `IndexModel.cs` loads the local index and applies path changes.
- `FolderImport.cs` handles Explorer drops, filesystem shortcuts, pasted paths and asynchronous folder checks.
- `Library.cs` scans files and handles the SQLite catalog.
- `Playback.cs`, `Viewer.cs` and `Previews.cs` implement VLC playback, image decoding, controls and comparisons.
- `GifAnimation.cs` handles frame timing, compositing and disposal. `GifViewer.cs` updates the viewer from a cancellable decoder worker. `GifChecks.cs` supplies a four-frame test with unequal delays and partial frames.
- `PreferencesPanel.xaml` and its code-behind provide five settings pages and validate the full set of staged preferences before committing. Quick tag slots correspond to the number keys, including any gaps.
- `Organize.cs` hosts Settings and handles library tools, keyboard shortcuts, metadata edits and filesystem operations.
- `Engine.cs` handles FFmpeg and FFprobe. `Acceleration.cs` probes available encoders, chooses decode paths and parses progress. `EncodeOptions.xaml` and its code-behind handle encoder settings. `Queue.cs` and `EncodingPool.cs` manage scheduling, cancellation and the live queue.
- `Sampling.cs` generates matched HEVC and AV1 scenes and estimates size. `NativePreview.cs` decodes full-resolution frames and presents them on a shared timeline using timestamps from FFmpeg. `SampleDialog.xaml` and its code-behind handle the comparison, temporary files and handoff to Manual.
- `Recovery.cs` handles pending reviews, same-folder backups, recoverable deletion and restore operations.

## Regression check

From the source archive root or the repository’s `work` directory, run `dotnet run --project ModelChecks/ModelChecks.csproj` to exercise the selection and index logic without either desktop application. The scratch runner creates temporary fixture files in a unique subdirectory of the current directory. Run the desktop build commands above in the Shelf subdirectory.

The checks include gallery sizing, scheduling, fallback, FFmpeg arguments, progress parsing, filename collisions, quality mapping and sample projections. To exercise real software encodes with generated silent clips, run `dotnet run --project ModelChecks/ModelChecks.csproj -- --codec-tests "C:\path\to\ffmpeg\bin"` from the archive root. This also encodes 18 test segments, checks 1080p60, portrait and variable-rate playback, and verifies cleanup. The suite does not require an NVIDIA device. The desktop app tests hardware on demand using a generated frame.

Run `Test.ps1` from PowerShell to compile a separate test build, create an isolated temporary fixture and run the GUI checks. It requires the same runtime dependencies. Test videos are generated locally without audio. Results and rendered windows are kept in the test directory printed at startup. Production builds exclude the self-test code.

Add `-Interface` for additional tests of large page counts, pinned shortcuts, folder scrolling, sidebar resizing, duplicate groups, replacement and deletion. These checks use disposable fixture files and a separate test database.

To exercise the network checks as well, run `Test.ps1 -LoopbackShare` on a PC where the existing localhost drive share can read your temporary folder. The test creates a shortcut in its fixture and reads that fixture via SMB. It does not create a share or change access permissions.
