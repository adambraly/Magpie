# Magpie 1.9.8

Download the Windows x64 ZIP and extract the entire folder before opening **Magpie.exe**. Keep the **ffmpeg**, **libvlc** and **webp** folders alongside it. If an older version is open, let its encoding queue finish before closing it. Magpie reuses the existing catalog, tags, saved folders, recovery records and settings. A custom display name stays in place. To restore the default, clear **Settings → Appearance → App name** and save.

For a new library, choose **Add a folder** or drag one onto the window. Magpie includes subfolders and reads files in place.

The app name and icon appear in the Windows title bar. The sidebar starts with **Library**. **Add** and the paste button stay beside **Folders** as you scroll. **Library tools** shows how much space each file type uses and provides access to recovery and keyboard shortcuts.

Use **← Folders** to return to where you left off after browsing Tagged, Favorites or another library shortcut. During this session Magpie remembers the open folder, search, sort order, filters, gallery page or viewed file, thumbnail strip position, and playback position for an open video. Clicking the same folder in the tree also returns you to that spot. Opening a different folder starts a new visit.

## Settings

Choose **Settings** at the bottom left. Switch sections freely, then choose **Save changes** to apply all edits or **Cancel** to discard them. An invalid entry takes you to the field that needs attention.

- **Appearance** lets you choose Light or Dark and change the app name.
- **Library** controls live folder monitoring and the startup check.
- **Playback** controls video autoplay, looping and the slideshow interval.
- **Quick tags** assigns each number key its own tag. Leave a key empty to skip it without shifting the others.
- **Encoding** controls the codec and encoder for Auto, the parallel job limit, hardware decoding and the FFmpeg folder.

## Network folders

Drag a shared folder from File Explorer onto the welcome screen, or use **Paste folder path** on the welcome screen or in the sidebar. Enter a full address such as `\\server\share\Photos` or a mapped drive path such as `Z:\Photos`. A server name by itself is insufficient. Include the share name. Magpie reads Windows file shares through your existing Windows connection.

If Windows needs credentials, open the same folder in File Explorer first and sign in there. After reconnecting a saved share, press **F5**. If a network provider only exposes a web link or a virtual folder, use its accessible Windows filesystem path. Run the app under the same Windows account as Explorer.

### Large libraries and refresh

The first scan reads folder listings, file sizes and last-modified dates. The app stores that index locally in `%LOCALAPPDATA%\Magpie\file-list.v1`. File count and network latency affect listing time. Opening media, generating previews and comparing duplicates can read file contents.

- Leave **Watch added folders for changes** on for live updates. After two seconds without a new notification, the app updates changed paths. A newly added or renamed directory is read with its descendants. A deleted directory is removed from the index. Ordinary file notifications no longer trigger a full walk of unrelated folders.
- By default the saved list opens first and the app checks all roots at startup. To skip this full check on a slow share, turn off **Settings → Library → Check all folders at startup** after the initial scan. When the saved list is missing or invalid, the app rebuilds it.
- Press **F5** or use the refresh button to check every root. Do this after reconnecting, after changes made while the app was closed with startup checking disabled, or if the network server misses notifications. A refresh does not run duplicate detection.

## Browse

The library shortcuts stay at the top of the sidebar as you scroll through folders, smart folders and tags. Use **+ Add** beside **Folders** to add a folder, or the clipboard button to paste a folder path. **Review copies** and **Recently deleted** also stay at the top when available.

- Drag the divider on the right edge of the sidebar to change its width. The width is saved. Double-click the divider to reset it. Hover over a folder to see its full path.
- **Folders** shows the folders you added in the order you added them. Expand a folder to see its indexed subfolders alphabetically. **Recents** lists the last 12 library folders you opened or moved files into. Right-click a shortcut to remove it or choose **Clear recents**. These shortcuts leave your library and files unchanged.
- Expand a folder using its arrow. Turn **Include subfolders** off to see only files in that folder. Right-click a library root to remove it from the library without deleting its files.
- **Viewer** and **Gallery** at the top show which view is active. Click any thumbnail to open it in Viewer. Press **Esc** to see that file highlighted in Gallery. In fullscreen, press **Esc** once to exit fullscreen and again for Gallery.
- **Gallery** fits complete rows to your window. Thumbnails keep the whole picture in view. Hold **Shift** and scroll up over the grid for larger thumbnails or down for more files per page. **Ctrl** works too. You can zoom from eight thumbnails across at the old limit to four or even three in the same window. Larger previews load as needed and may take a moment the first time on a network share. Use **−** and **+** at the bottom right or drag the slider between them. Double-click the slider to reset. Scroll without a modifier to change pages. The media type filter and **Sort by** apply across all pages. Choosing a different sort order opens the first result in Viewer or the first page in Gallery. **Select** sits in the filter row beside Save view.
- In **Viewer**, drag the handle above the thumbnail strip up to see more rows or down for a bigger picture. Double-click to reset. Scroll over the strip to browse one row at a time or drag its scrollbar. The thumbnail range shows **Top** or **Bottom** at either end. Click **↑ Top** to return to the first thumbnails while keeping your current file open. Magpie remembers your thumbnail size and strip height.
- Click the page number or press **Ctrl+G**, type a page and press **Enter**. Use **Page Up** and **Page Down** between pages. The outer buttons take you to the first and last pages.
- Hover over a video to sample several frames. Use **Autoplay videos** beside the filters to start videos when you open them. It shares the preference in Settings → Playback. Changing it leaves the current video alone.
- Scroll the mouse wheel to zoom photos, drag to pan, and choose **Fit** to reset. Rotation is a viewing preference saved in your catalog.
- Still WebP files open as photos. Animated WebP files and GIFs start playing on a loop. Press **Space** to pause or resume, **.** to advance one frame, or **L** to toggle looping. Use the timeline or speed list to inspect motion. Zoom and pan as you would for a photo.
- The three dots by the filename open bookmarks, clip export, frame capture and the file location. The player remembers your position in longer videos.
- **Library tools** shows storage by format and finds large videos.

## Find duplicates

Open **Find duplicates** in the sidebar. The scan uses indexed, nonempty media. Refresh with **F5** first if a drive was offline or its contents have changed.

1. **Entire library** covers every added root, including nested folders by default. **Current results** uses the browser filters across all pages. **Chosen folders** restricts the scan to your selection within the library.
2. Set exclusions, file types, extensions or size limits. To compare a curated collection with an incoming folder, include both and choose the curated folder as your reference. You will see only files that appear both inside and outside that folder. Reference rows are protected in the results. This does not change how other library views work.
3. Read the file count and size before starting. The scanner groups files by size, samples the beginning and end of larger candidates and compares full SHA-256 hashes for the remaining candidates. Similar images or videos saved with a different encoding will generally not match.
4. **Hide** lets the comparison continue while you browse. Click **Find duplicates** again to check progress or cancel. A canceled scan leaves the previous results available.
5. **Review copies** reopens the last results from the sidebar. Each divider collects paths to identical content. If you see three copies of a video, keeping one leaves two extra copies.

### Review and remove copies

Click a row for a preview. Click **Compare** or double-click a row to inspect two files side by side. Use the shared slider to compare video frames. Previewing leaves the checkboxes alone. A checked box means the file is marked for deletion.

**Select largest** and **Select smallest** each check one extra copy by default. Change **Copies** to select more in one click. The buttons replace the checks in the displayed results. Hidden checks stay as they were. You can adjust individual rows afterward.

Identical copies always have the same size. For example, if a 4 GB video has three copies and a 10 MB photo has two, **Select largest** with **Copies** set to 2 checks two video copies. **Select smallest** with **Copies** set to 1 checks one photo. Size selection keeps the newest copy of each file, or the protected copies in a reference folder.

Under **More selection rules**, **Select all largest** and **Select all smallest** work on each visible set separately and ignore **Copies**. Exact copies tie in size, so either rule checks all extras in every set. In the example above, both rules check two video copies and one photo copy. Magpie keeps the newest copy of each file or all protected reference copies. Checks hidden by filters stay unchanged.

Hover over a rule to see what it does.

- **Select all but the newest** keeps the most recently modified copy of each file and checks the rest. **Select only the newest** checks the most recent eligible copy itself. There are equivalent rules for the oldest. Alphabetical path order breaks ties.
- With a reference folder, **Select all outside the reference folder** checks every unprotected copy in the results.
- The path rules preserve the shortest or longest full path. **Keep favorites** preserves all favorites, or the newest copy if none are favorites.
- Select or deselect by name or path with wildcards such as `*\Downloads\*` or `*.webm`. **Invert selection** swaps checks while preserving at least one copy. Middle-click a row to invert just its matching copies.

Filtering by a name or folder shows matches together with their identical copies. **With selections** shows checked files alongside the copies you’re keeping. If nothing is checked, turn it off to see all matches again. The footer shows the count and size of checked copies in the current list. **Clear all** also clears checks hidden by filters.

Choose **Delete selected** in this same window, check the confirmation, then choose **Move to Recently deleted**. The app checks for a readable, unchanged copy to keep. If that check fails it skips the affected files. After removal, files that have only one copy left disappear from the duplicate list. Open **Recently deleted** to restore files or permanently free storage space. Hard links or overlapping network paths may make the sum of file sizes exceed actual disk savings.

## Organize

Press **T** to tag the current file or a selection. Click a recent tag, or start typing and press **Tab** to complete the highlighted suggestion. Separate tags with commas and press **Enter** to apply them. Magpie remembers up to eight recently applied tags, including those added with number keys. Set up those shortcuts under **Settings → Quick tags**. In Viewer, only the **×** on a tag removes it.

Choose **Tagged** to see all files with at least one tag. Check tags and switch between **Match all** and **Match any** without losing your selections.

- **Match all** requires every checked tag. With Travel and Beach checked, only files with both appear.
- **Match any** includes files with Travel, Beach, or both. Each file appears once.

Magpie remembers your last choice for Tagged. Each smart folder saves its own mode. Existing smart folders use **Match all**. **Find a tag** narrows the list of names and keeps your selections. **Clear** unchecks the tags and shows all tagged files that match your other filters. Choose **Folders** to return to all media and the folder tree.

- Sort the tag list by name or by the number of files using each tag across your library.
- Use **Sort by → Most tags** or **Fewest tags** above the media to order files by how many tags they have.

| Search | What it finds |
| --- | --- |
| `travel` | Names, folder paths and tags containing travel |
| `#road trip` | A single tag containing the phrase road trip |
| `#"road trip"` | The exact tag Road Trip, ignoring capitalization |
| `#travel #beach` | Both travel and beach in tags |
| `sunset #travel .webm >50 -#reviewed` | WebM files over 50 MB matching sunset, with a travel tag and no tag containing reviewed |

The **#** is part of the search syntax. Leave it off when creating tags. Put ordinary words before a tag filter, or use a quoted tag before ordinary words. Use `is:favorite` to include favorites. **Save view** keeps the selected tags, matching mode, query, media type and sort order together as a smart folder. Right-click a saved view to remove it.

Drag a thumbnail from the Gallery or the strip below the Viewer onto a folder under **Folders** or **Recents**. Releasing over a highlighted folder moves the file immediately. Hold over a folder to expand it, hover over either tab to switch lists, or move near the top or bottom of the list to scroll. Press **Esc** to cancel a drag. Dragging a selected thumbnail moves the selection, including other pages. Dragging an unselected thumbnail moves only that file. Files already in the target folder stay put.

A drop uses the existing folder tree. In **Move / copy**, destinations under a library folder show **Already in your library**. For an outside destination, **Add this folder to my library** controls whether it becomes a top-level folder. Magpie recognizes matching mapped drives and network paths when Windows can resolve the mapping.

Choose **Select** to work in batches. **Select all** includes every match across pages. **Move / copy** lets you choose or create a destination, separate file types into folders, and optionally rename the group. Review the preview before confirming. Name collisions receive a numbered suffix.

In **Viewer**, click the file name under the player or press **F2** to rename the current file. Press **Enter** or click the checkmark to save. **Esc** cancels the edit. The extension stays the same. Magpie keeps the file in its folder, preserves its tags and favorites, and refuses to overwrite an existing name. Separate subtitle files keep their original names.

**Ctrl+Z** attempts to reverse the last move or rename. It skips conflicting destinations and files whose size or modification time has changed. Copies and tag changes are outside move undo. Moving files with this app keeps their metadata together. External moves or renames can break the path association.

## Delete and recover files

In Viewer, press **Delete** or click the trash icon. **Enter** confirms **Move to Recently deleted** for the single file on screen. **Esc** cancels. The next file opens in the current folder, filter and sort order, including Shuffle. At the end of the list, the previous file opens. If the list is empty, Magpie stays in your current view.

In Gallery, choose **Select**, check the thumbnails and choose **Delete**. The confirmation counts files on all pages, including any duplicates you have selected. Without a reference folder, selecting every match may include all copies of the same file.

Magpie renames confirmed deletions to `.magpie-deleted-…bak` files in their existing folders. **Recently deleted** in the sidebar or **Library tools** lets you restore or permanently delete these files. They still use storage until permanently deleted. Use **Previous** and **Next** in the fixed footer to move between pages. Each page opens at the top. **Empty Recently deleted…** stays beside **Close** when there are multiple files and asks for confirmation before deleting files across all pages. Recovery depends on the local catalog and access to the original folder. It does not depend on a network share supporting the Windows Recycle Bin.

## Make a smaller copy

### Choose audio and subtitles

Open **Make smaller → Audio & subtitles** to see the tracks for each video. Check the languages and versions you want to keep. The picker distinguishes tracks inside the video from external subtitle files. It shows the source format, flags and approximate track size when available. Select a different video in the dropdown to edit another file in a batch. **Apply** keeps the choices for this encode. Cancel discards edits.

![Audio and subtitle choices for a video with embedded audio and a separate forced subtitle file](https://raw.githubusercontent.com/adambraly/Magpie/v1.8.0/docs/screenshots/tracks.png)

- Both Auto and Manual start with **MKV**. All audio and subtitle tracks are selected by default. Auto copies the selected audio. Manual can compress, copy or remove audio.
- For `Movie.mkv`, Magpie looks beside the video for names such as `Movie.srt`, `Movie.en.forced.srt` and `Movie.ja.ass`. It recognizes common language labels, regional variants and flags such as forced, default, SDH and CC. Use **Add subtitles** to pick files with different names or locations. Check the list if multiple files have similar names.
- Selected subtitles become switchable tracks inside the MKV. Magpie leaves external files in place. It copies compatible tracks, including ASS and PGS, and embedded attachments such as fonts. MP4 timed text and some other text formats are converted to SubRip. Styling can change during conversion. Captions already drawn on the image stay part of the picture.
- To make **MP4** or **WebM**, explicitly uncheck subtitles for each affected video. Magpie stops the job if subtitles are still selected, unreadable or unsupported. It checks the saved track counts and verifies MKV languages, titles and key flags before offering the output. Check timing and appearance in your player before approving a replacement.

### Compare samples before committing to a full encode

Open **Make smaller → Compare samples**. Magpie reads the original codec, dimensions, frame rate, duration and average total bitrate. The window reports elapsed time and completed scenes. Video tests can run while the audio estimate finishes. If copied tracks have no bitrate metadata, the optional audio check uses at most the first 16 MiB and waits up to five seconds. The limit applies only to that audio estimate. Opening the file and seeking video scenes can still take longer on a network drive. You can stop at any point and still inspect completed results. No full-length video is queued from this window.

1. **Quick** tests up to three matching five-second scenes spread across the video. Choose **Extended** for up to five eight-second scenes. Short videos use fewer or shorter scenes. Both codecs use the same source times. To change coverage or the sample video while tests are running, select **Stop tests** first.
2. Each row shows the actual encoder, quality setting, estimated full size and percentage change. **High**, **Balanced** and **Smaller file** correspond to the three Manual settings shown below. Quality numbers are specific to each encoder and codec.

| Codec | High | Balanced | Smaller file |
|---|---:|---:|---:|
| HEVC | 20 | 23 | 28 |
| AV1 | 28 | 31 | 36 |

3. Select a finished result for the right pane. The left pane starts with **Original**. Use its dropdown to compare against another finished result, such as HEVC Balanced versus AV1 Balanced. Change scenes below the preview.
4. Press **Play** to watch both sides together without audio. Magpie decodes each side at its own resolution and follows its frame timestamps, including intentional changes you made in Manual. **Fit** scales each image to its pane. Choose **1:1 pixels** for one screen pixel per video pixel, then drag either side to pan both. Pause to hold the displayed frames or scrub the timeline. Playing two full-resolution streams can run slower than real time on demanding files.
5. Choose **Use in Manual** to load the tested settings. This clears any target size because a target overrides quality. Manual mode does not enforce Auto’s minimum savings. Check the output destination, then explicitly choose **Queue** when ready. For a batch, the estimates cover only the video selected in the comparison window. The chosen settings apply to all queued videos.

Estimates use the measured sizes and durations of the encoded samples, plus audio at the original or selected bitrate. The displayed range shows how much individual scenes varied. Scene changes, extra keyframes, subtitle tracks, attachments and container overhead can affect the final size. If copied audio cannot be measured, the window flags video-only estimates. The original is never changed by testing.

Test clips contain video alone. Size estimates account for the selected audio, and the full encode uses your track choices. Both codecs use MKV when starting from Auto or WebM. Manual MP4 stays MP4. Each result identifies the encoder that actually succeeded, including any CPU fallback. Sample files live temporarily in the local preview cache. Closing or rerunning cleans them up. Clip export and sources that require special color handling are excluded from these comparisons.

### Queue and review

1. Open a video, or select several files, then choose **Make smaller**. Photos and already queued files are excluded.
2. **Auto** starts with HEVC in MKV. Choose **AV1** for an alternative. Auto keeps the resolution and frame rate, copies selected audio, and retains selected subtitles and embedded attachments. For videos longer than 12 seconds it tests three short sections before committing to the full encode. Short videos go straight to the full encode. The default minimum saving is 10%. Magpie also checks the final size and discards copies below the threshold. Some HDR and high-bit-depth sources are skipped for manual review.
3. **Manual** lets you choose the codec, container, encoder, quality, resolution, frame rate, audio and optional approximate size. A size target overrides quality. Use MKV to retain supported subtitle streams. Some audio formats cannot be copied into MP4. Manual encodes may increase file size.
4. **Beside original** is the default. The output uses the original base name with the extension for its new format. For example, `Lake.mp4` becomes `Lake.mkv` in Auto. If the name is taken, the copy gets a number. Check **Add “ - compressed”** if you want a suffix. You can still choose a **Compressed subfolder** or a custom folder. Clip exports always get separate names.
5. Choose **Replace after preview** to review each successful output before promoting it. The original and a separate copy stay in the original folder. Click **Queue**. The app checks stream counts, duration and a sample decode. Keep the app open until encoding completes. You can cancel a job or pause between files.
6. In **Encoding queue** or **Review encodes**, choose **Review replacement**. Scrub the matching frames. Close to decide later, choose **Keep both**, or choose **Replace original** and confirm the paths. The replacement button becomes available after the preview loads. Pending reviews survive restarts. Ordinary job history lasts only for the session.

An approved replacement uses the original base name and new container extension unless you requested the suffix. Tags, favorites, bookmarks and resume position follow it. A filename collision with an unrelated file stops the replacement. If a source or copy changes in size or modification time, repeat the review with a fresh encode.

### GPU acceleration

Leave **Encoder** on **Automatic · Prefer GPU** to try the hardware encoders available to the configured FFmpeg installation. Magpie tests a generated frame before using a hardware encoder. With a working NVIDIA driver and a compatible FFmpeg build, the badge shows **NVIDIA NVENC**. You can select **CPU** explicitly. For H.264 and HEVC, Magpie also supports Intel Quick Sync and AMD AMF. AV1 uses NVENC or the CPU. VP9 uses the CPU.

With **Use NVIDIA hardware decoding when compatible** on, supported videos can stay on the GPU through decoding and encoding. The queue shows **NVENC + NVDEC** for this path. Resizing, odd dimensions and some formats require software decoding. If accelerated decoding fails, Magpie retries GPU encoding with software decoding. Encoder failures can trigger a CPU retry with the same codec. Canceling a job stops retries.

### Run a batch

**Parallel jobs** applies to the whole queue and persists between sessions. Automatic chooses three slots on a detected desktop RTX 5090 and one on other models. Pick a limit from one to four in **Make smaller**, **Encoding queue** or **Settings → Encoding**. Lowering the limit allows active jobs to finish. If your network share is busy, try one or two jobs. CPU encoding runs one file at a time.

- Active rows show the encoder, progress, frames per second, playback speed multiplier, time remaining and projected file size as measurements become available. At 4×, a minute of video takes about 15 seconds to encode. Estimates can change as scene complexity changes.
- The time at the top covers active encodes. Waiting videos start when a slot opens. **Pause after active** stops new starts. **Stop active** cancels active work and pauses any waiting jobs. **Cancel** on a row affects only that job.
- **Size reduction** is the difference between source and completed full-copy sizes in this queue. It excludes clips. Actual disk usage includes both originals and copies until you manage your backups.
- Review at least one typical file before running a large batch. Different encoders can produce different quality and sizes. If playback software cannot open AV1, try HEVC or manual H.264.

**Reclaiming space** requires a separate step. Magpie keeps a recoverable `.magpie-original-…bak` beside each approved replacement. Go to **Library tools → Manage original backups** to restore an original or permanently remove its backup. A restore keeps the encoded copy under a numbered name if needed. Keep the catalog and recovery files together when backing up a library.

Encoding can lose detail or change color, audio and metadata. Check playback and important tracks before relying on a copy. Frame comparisons do not verify audio or subtitles. The app never automatically replaces the original.

## Keyboard shortcuts

| Keys | Action |
|---|---|
| Ctrl+O / Ctrl+F / F5 | Add folders / search / refresh |
| Left / Right | Previous / next file |
| Space / period | Play or pause / advance one frame |
| Enter or F11 / Esc | Toggle fullscreen / exit fullscreen or return to the grid |
| Ctrl+G / Page Up / Page Down | Go to a page / previous page / next page |
| Shift or Ctrl + mouse wheel over Gallery | Enlarge thumbnails by scrolling up or shrink them by scrolling down |
| Up / Down / Home with the strip handle focused | Add a row / remove a row / reset the strip |
| F / T / 1–9 | Favorite / tag / toggle a quick tag |
| F2 | Rename the current file in Viewer |
| Ctrl+A / M / Ctrl+Z | Select all / move or copy the current file / undo the last move or rename |
| Delete | Open the confirmation to move files to Recently deleted |
| Enter / Esc in the single-file Viewer confirmation | Confirm the move / cancel |
| S / R | Slideshow / rotate a photo |
| L / A then B | Loop a video / loop a section. Press B again to clear the section. |
| K / P / C | Bookmark / save a PNG frame / compress |

## Local storage and requirements

The Windows x64 release contains the .NET 10 Desktop runtime, libVLC, libwebp, FFmpeg and FFprobe. No separate runtime, VLC or FFmpeg installation is required. Leave the FFmpeg bin folder blank in **Settings → Encoding** to use the bundled tools. A valid custom path takes precedence. Hardware acceleration depends on your GPU and driver. WebP playback uses the bundled decoder. The viewer accepts WebP files up to 512 MiB, with a 40-megapixel canvas limit for animations and 180 megapixels for stills. Uncommon camera formats may need an installed decoder.

To find the active profile, use **Library tools → Open local data folder**. Upgrades keep earlier profile directories and recovery files in place. On a new installation, metadata is kept in `%LOCALAPPDATA%\Magpie\catalog.sqlite`. Close the app before copying or restoring this file. **Library tools → Export tags and bookmarks** writes a readable JSON copy of saved file metadata. Keep the SQLite file for a full backup, including settings and saved searches. Thumbnails live in the adjacent `Previews` folder and can be regenerated. Removing a library folder leaves its tags and cached previews in local storage.

Scanning skips hidden, system and reparse-point entries. Use **F5** to refresh a drive that was disconnected. The application has no account or cloud sync.
