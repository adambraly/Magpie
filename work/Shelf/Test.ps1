param([switch]$LoopbackShare,[switch]$Interface)
$ErrorActionPreference = 'Stop'
$dir = New-Item -ItemType Directory -Path (Join-Path ([System.IO.Path]::GetTempPath()) ('MediaShelfTest-'+[guid]::NewGuid().ToString('N')))
Write-Output $dir.FullName
$inputDir = Join-Path $dir.FullName 'in'
New-Item -ItemType Directory -Path "$inputDir/Places/Mountains","$inputDir/Places/Sea","$inputDir/Clips" -Force | Out-Null
$testBuild = Join-Path $dir.FullName 'testbuild'
dotnet publish "$PSScriptRoot/Shelf.csproj" -c Release --self-contained false -p:DefineConstants=SELFTEST -o $testBuild
if ($LASTEXITCODE) {throw 'Test build failed.'}
ffmpeg -loglevel error -n -f lavfi -i "testsrc2=size=480x270:rate=24:duration=14" -an -c:v libx264 -preset ultrafast -crf 5 "$inputDir/Clips/03 motion.mp4"
ffmpeg -loglevel error -n -f lavfi -i "testsrc2=size=320x180:rate=25:duration=4" -an -c:v libvpx-vp9 -cpu-used 6 -b:v 400k "$inputDir/Clips/04 road.webm"
ffmpeg -loglevel error -n -f lavfi -i "smptebars=size=540x320" -frames:v 1 -update 1 "$inputDir/Places/Mountains/02 Day.jpg"
Copy-Item -LiteralPath "$inputDir/Places/Mountains/02 Day.jpg" -Destination "$inputDir/Places/Sea/05 copy.jpg"
ffmpeg -loglevel error -n -f lavfi -i "gradients=size=720x400:c0=0x114953:c1=0xffb578" -frames:v 1 -update 1 "$inputDir/Places/Sea/01 Dusk.png"
$before = $env:MEDIA_SHELF_FIXTURE
$beforeShare = $env:MEDIA_SHELF_UNC_TEST
try {
  $env:MEDIA_SHELF_FIXTURE = $dir.FullName
  $env:MEDIA_SHELF_UNC_TEST = $null
  if ($LoopbackShare) {
    if ($inputDir -notmatch '^[A-Za-z]:\\') {throw 'This test requires a local temporary directory.'}
    $env:MEDIA_SHELF_UNC_TEST = '\\localhost\' + $inputDir.Substring(0,1) + '$' + $inputDir.Substring(2)
    if (!(Test-Path -LiteralPath $env:MEDIA_SHELF_UNC_TEST)) {throw 'This test needs read access to the fixture over the existing local drive share.'}
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut((Join-Path $dir.FullName 'Network folder.lnk'))
    $shortcut.TargetPath = $env:MEDIA_SHELF_UNC_TEST
    $shortcut.Save()
  }
    $p = Start-Process -FilePath "$testBuild/Magpie.exe" -ArgumentList '--self-test' -WindowStyle Hidden -PassThru -Wait
  Get-Content -Path (Join-Path $dir.FullName '*.txt')
  if($p.ExitCode -ne 0){throw 'Test run failed.'}
  if ($Interface) {
    $ui = New-Item -ItemType Directory -Path (Join-Path $dir.FullName 'interface')
    $art = New-Item -ItemType Directory -Path (Join-Path $ui.FullName 'images')
    $env:MEDIA_SHELF_FIXTURE = $ui.FullName
    for ($i=0;$i -lt 8;$i++) {
      $pattern = 'gradients=size=720x400:seed=' + (31+$i)
      ffmpeg -loglevel error -n -f lavfi -i $pattern -vf "noise=alls=12:allf=u" -frames:v 1 -update 1 (Join-Path $art.FullName "$i.png")
      if($LASTEXITCODE){throw 'Test image creation failed.'}
    }
    Copy-Item -LiteralPath "$inputDir/Clips/03 motion.mp4" -Destination (Join-Path $ui.FullName 'source.mp4')
    Copy-Item -LiteralPath (Join-Path $dir.FullName 'encoded/03 motion.mkv') -Destination (Join-Path $ui.FullName 'compact.mkv')
        $p = Start-Process -FilePath "$testBuild/Magpie.exe" -ArgumentList '--self-test','--interface' -WindowStyle Hidden -PassThru -Wait
    Get-Content -Path (Join-Path $ui.FullName '*.txt')
    if($p.ExitCode -ne 0){throw 'Interface checks failed.'}
  }
} finally {
  $env:MEDIA_SHELF_FIXTURE = $before
  $env:MEDIA_SHELF_UNC_TEST = $beforeShare
}
