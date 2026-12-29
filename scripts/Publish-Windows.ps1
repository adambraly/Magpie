#requires -Version 7.4
[CmdletBinding()]
param(
    [string]$CacheRoot,
    [string]$OutputDirectory
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$CacheRoot){$CacheRoot=Join-Path $root 'artifacts/cache'}
if(!$OutputDirectory){$OutputDirectory=Join-Path $root 'artifacts/release'}
$CacheRoot=[IO.Path]::GetFullPath($CacheRoot)
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
$project=Join-Path $root 'src/Magpie/Magpie.csproj'
$version=([xml](Get-Content -Raw -LiteralPath $project)).Project.PropertyGroup.Version
$name="Magpie-$version-win-x64"
$runtime='10.0.16'
$feed=Join-Path $CacheRoot 'packages'
$downloads=Join-Path $CacheRoot 'downloads'
$stage=Join-Path $CacheRoot ("stage-"+[Guid]::NewGuid().ToString('N'))
$bundle=Join-Path $stage 'Magpie'
$licenses=Join-Path $bundle 'licenses'
foreach($d in $OutputDirectory,$feed,$downloads,$bundle,$licenses,"$bundle/ffmpeg","$bundle/libvlc"){
    [IO.Directory]::CreateDirectory($d)|Out-Null
}

function Get-PinnedFile([string]$Url,[string]$Destination,[string]$Hash){
    if(!(Test-Path -LiteralPath $Destination)){
        $temp=$Destination+'.'+[guid]::NewGuid().ToString('N')+'.part'
        Invoke-WebRequest -Uri $Url -OutFile $temp
        if((Get-FileHash -LiteralPath $temp).Hash -ne $Hash){throw "Download failed SHA-256 verification for $Url"}
        Move-Item -LiteralPath $temp -Destination $Destination
    }
    if((Get-FileHash -LiteralPath $Destination).Hash -ne $Hash){throw "Unexpected file at $Destination"}
}
function Copy-ArchiveFile($Archive,[string]$Member,[string]$Path){
    $entry=$Archive.GetEntry($Member)
    if(!$entry){throw "Missing $Member"}
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))|Out-Null
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$Path,$false)
}

$packages=@{
    'microsoft.netcore.app.runtime.win-x64'='E5ECD16B22CC7E7268A7974845E343F893749E17D60A0C5AF3913401C534BCFC'
    'microsoft.windowsdesktop.app.runtime.win-x64'='78F2004AA778CD044CDCB0250B4D389FF12C5263EB3BE856DD2DB9991BD4ECB2'
    'microsoft.netcore.app.host.win-x64'='D62E00BBC67DCF36519F938FC36CDA246DA8DB8C06AC9DF98F31BAC9B3206555'
    'microsoft.aspnetcore.app.runtime.win-x64'='063A62B6B69C8C7BCBAF06CB3FDD3679A804724D00745C57DC624637EE88D97C'
    'microsoft.net.illink.tasks'='134764DCC75BF66AB8E69AC8326EEB580DF4ED6AC149A997DB5E94BF38C38E45'
}
foreach($id in $packages.Keys){
    $file="$id.$runtime.nupkg"
    Get-PinnedFile "https://api.nuget.org/v3-flatcontainer/$id/$runtime/$file" "$feed/$file" $packages[$id]
    if($id -like 'microsoft.netcore.*' -or $id -like 'microsoft.windowsdesktop.*'){
        $zip=[IO.Compression.ZipFile]::OpenRead("$feed/$file")
        try{
            foreach($entry in $zip.Entries|Where-Object FullName -match '^(LICENSE(\.TXT)?|THIRD-PARTY-NOTICES.TXT)$'){
                Copy-ArchiveFile $zip $entry.FullName "$licenses/$id-$($entry.Name)"
            }
        }finally{$zip.Dispose()}
    }
}
$props=([xml](Get-Content -Raw -LiteralPath $project)).Project.PropertyGroup
$webp=$props.WebpPackage
$webpVersion=$props.WebpVersion
$webpFile="$webp.$webpVersion.nupkg"
Get-PinnedFile "https://api.nuget.org/v3-flatcontainer/$webp/$webpVersion/$webpFile" "$feed/$webpFile" '4FB8FF5F5ABA32DE9D6C72E615E90841D44605C02D63BEC36A03810E70C56AC1'
dotnet publish $project -c Release -r win-x64 --self-contained true -o $bundle -p:DebugType=None -p:DebugSymbols=false `
    "-p:RuntimeFrameworkVersion=$runtime" "-p:RestoreSources=$feed" "-p:RestorePackagesPath=$CacheRoot/nuget" -p:UseSharedCompilation=false
if($LASTEXITCODE){throw 'Magpie publish failed'}
if((Get-Item -LiteralPath "$bundle/Magpie.exe").VersionInfo.FileVersion -ne "$version.0"){throw 'Unexpected app version'}

Get-PinnedFile 'https://api.nuget.org/v3-flatcontainer/videolan.libvlc.windows/3.0.24/videolan.libvlc.windows.3.0.24.nupkg' "$downloads/vlc.nupkg" '3DA3F37EE2B2B10E5C788D830A3B513658C36521EA1B0F966ED86EB69F41EF3C'
$zip=[IO.Compression.ZipFile]::OpenRead("$downloads/vlc.nupkg")
try{
    foreach($entry in $zip.Entries){
        if(!$entry.Name -or $entry.FullName -notmatch '^build/x64/(libvlc(core)?\.dll|plugins/.+|hrtfs/.+|lua/.+)$'){continue}
        $relative=$entry.FullName.Substring('build/x64/'.Length)
        if($relative -match '\.\.|:|\\'){throw "Invalid archive path $relative"}
        Copy-ArchiveFile $zip $entry.FullName "$bundle/libvlc/$relative"
    }
}finally{$zip.Dispose()}

$ffRelease='autobuild-2026-12-19-13-21'
$ffDir='ffmpeg-n8.1.4-43-gfc652537fd-win64-gpl-8.1'
$ffHash='d0369dcb8b6aa43ca2cc98f3410a4c2d8c239931ebc34127e86d6370a0526838'
# Daily upstream builds expire. The same three files are also in the verified Magpie release.
$path="$downloads/ffmpeg.zip"
try{
    Get-PinnedFile "https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/$ffRelease/$ffDir.zip" $path $ffHash
    $ffPrefix="$ffDir/bin"
    $ffLicense="$ffDir/LICENSE.txt"
}catch{
    if($_.Exception.Response.StatusCode -ne 404){throw}
    $path="$downloads/Magpie-1.7.0-win-x64.zip"
    if(!(Test-Path -LiteralPath $path)){
        Invoke-WebRequest -Uri 'https://github.com/adambraly/Magpie/releases/download/v1.7.0/Magpie-1.7.0-win-x64.zip' -OutFile $path
    }
    $ffPrefix='Magpie/ffmpeg'
    $ffLicense='Magpie/licenses/FFmpeg-GPL-3.0.txt'
}
$zip=[IO.Compression.ZipFile]::OpenRead($path)
try{
    Copy-ArchiveFile $zip "$ffPrefix/ffmpeg.exe" "$bundle/ffmpeg/ffmpeg.exe"
    Copy-ArchiveFile $zip "$ffPrefix/ffprobe.exe" "$bundle/ffmpeg/ffprobe.exe"
    Copy-ArchiveFile $zip $ffLicense "$licenses/FFmpeg-GPL-3.0.txt"
}finally{$zip.Dispose()}
$expected=@{
    'webp/webp.dll'='188ACFF0CE3DF371CC665ACEB5DB12A76AB26C5BAD717977A96E38C9BFEAC141'
    'webp/webpdemux.dll'='F83719BBADE12A1FC80118085B695A5DC75F2E27EB8497EAE868929DCD18DC0C'
    'ffmpeg/ffmpeg.exe'='639A0E6ACD74CB423631AE2ACFC7E6BB16AE9FDF817689DC0B6C01782C327F36'
    'ffmpeg/ffprobe.exe'='917F38DC9A94B53387D63E220C17365462026FB9C6691A70617803FEBC518527'
    'licenses/FFmpeg-GPL-3.0.txt'='8CEB4B9EE5ADEDDE47B31E975C1D90C73AD27B6B165A1DCD80C7C545EB65B903'
}
foreach($file in $expected.Keys){
    if((Get-FileHash -LiteralPath "$bundle/$file").Hash -ne $expected[$file]){throw "Unexpected $file"}
}
foreach($file in 'libvlc/libvlc.dll','libvlc/libvlccore.dll','libvlc/plugins/codec/libavcodec_plugin.dll','libvlc/plugins/demux/libmp4_plugin.dll'){
    if(!(Test-Path -LiteralPath "$bundle/$file")){throw "Missing $file"}
}
Copy-Item -Path "$root/docs/licenses/*.txt" -Destination $licenses
Copy-Item -LiteralPath "$root/LICENSE","$root/GUIDE.md","$root/THIRD-PARTY-NOTICES.md" -Destination $bundle
$archive=Join-Path $OutputDirectory "$name.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($bundle,$archive,[IO.Compression.CompressionLevel]::Optimal,$true)
$sha=(Get-FileHash -LiteralPath $archive).Hash.ToLowerInvariant()
"$sha  $name.zip"|Set-Content -LiteralPath "$archive.sha256" -Encoding ascii
Write-Output "Published $archive"
Write-Output "SHA-256 $sha"
