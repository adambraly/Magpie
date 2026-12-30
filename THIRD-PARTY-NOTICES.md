# Third-party software in Magpie 1.9.8 for Windows x64

The [MIT license](LICENSE) applies to Magpie. The following components retain their own copyrights and licenses. The ZIP includes license texts in the `licenses` directory. For the unchanged FFmpeg and VLC components, download the matching source archives from the [v1.7.0 release](https://github.com/adambraly/Magpie/releases/tag/v1.7.0).

## Microsoft .NET Desktop Runtime 10.0.16

The Windows executable includes Microsoft's .NET runtime, desktop components and application host. See the Microsoft license and third-party notices in `licenses`. Source repositories include [.NET runtime](https://github.com/dotnet/runtime/tree/v10.0.16), [WPF](https://github.com/dotnet/wpf/tree/v10.0.16) and [Windows Forms](https://github.com/dotnet/winforms/tree/v10.0.16).

## WebP

Magpie loads the Windows x64 `webp.dll` and `webpdemux.dll` from [PhotoSauce.NativeCodecs.Libwebp 1.6.0-preview1](https://www.nuget.org/packages/PhotoSauce.NativeCodecs.Libwebp/1.6.0-preview1). The ZIP includes the libwebp BSD license, patent grant and author list in `licenses/libwebp-*.txt`, along with the PhotoSauce license and notices. Sources are available from [libwebp 1.6.0](https://github.com/webmproject/libwebp/tree/v1.6.0) and [PhotoSauce](https://github.com/saucecontrol/PhotoSauce/tree/3f419c14390c3c2e7cd29a271450ed1ce2daafac).

## VideoLAN libVLC 3.0.24

Magpie dynamically loads the x64 [VideoLAN.LibVLC.Windows package](https://www.nuget.org/packages/VideoLAN.LibVLC.Windows/3.0.24) from `libvlc`. The library is distributed under LGPL 2.1 or later. The plugin collection includes components under the GPL and other licenses. See `VLC-COPYING.LIB.txt`, `VLC-COPYING.txt`, the VideoLAN author list and acknowledgments in `licenses`. You may replace the library with a compatible build and modify and debug it under its license.

The matching [VLC source archive](https://download.videolan.org/pub/videolan/vlc/3.0.24/vlc-3.0.24.tar.xz) includes the source, build instructions, patches, and contrib recipes. See also [VideoLAN's packaging project](https://code.videolan.org/videolan/libvlc-nuget) and the [VideoLAN contrib archive](https://download.videolan.org/pub/videolan/contrib/). A copy of the VLC source is in the **Media sources** ZIP on the release page.

## FFmpeg and FFprobe

Magpie runs these as separate command-line programs from the `ffmpeg` directory. The Windows GPL build is **n8.1.4-43-gfc652537fd-20261219**, from [FFmpeg-Builds](https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/tag/autobuild-2026-12-19-13-21), variant `win64-gpl-8.1`. It includes GPL components and uses GPL version 3. See `licenses/FFmpeg-GPL-3.0.txt` and the accompanying dependency notices. For the configuration, run `ffmpeg/ffmpeg.exe -buildconf`.

The release includes a snapshot of [FFmpeg source](https://github.com/FFmpeg/FFmpeg/tree/fc652537fd46691a7f29c9dcd2de4aaca45cec6f) and the [matching build scripts](https://github.com/FFmpeg-Builds/FFmpeg-Builds/tree/0b392d468c422feddf541738819e53fcc5a857c4). The scripts include dependency revisions, download locations, checksums and patches in `scripts.d` and `patches`. See the upstream README for the Docker build instructions.

The **Media sources** ZIP includes source trees from the upstream FFmpeg dependency cache for this build. The archives omit Git histories, prebuilt programs and unrelated sample media. Refer to the original build scripts for pinned downloads. See `licenses/FFmpeg-library-notices.txt` and the individual library sources for their respective terms.

FFmpeg, FFprobe and the VideoLAN libraries are unmodified. No Magpie license term restricts rights granted under the third-party licenses. The SQLite library is provided by Windows.
