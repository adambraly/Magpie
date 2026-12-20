param([string]$PreviewDirectory)
# Render the Magpie drawing into the Windows icon, without opening a window.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
[xml]$app=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'App.xaml')
$node=$app.SelectSingleNode('//*[@*[local-name()="Key" and .="MagpieMark"]]')
$node.RemoveAttribute('Key','http://schemas.microsoft.com/winfx/2006/xaml')
$drawing=[Windows.Markup.XamlReader]::Parse($node.OuterXml)
$sizes=16,20,24,32,40,48,64,96,128,256
$offset=6+16*$sizes.Count
$layers=[System.Collections.Generic.List[byte[]]]::new()
foreach($size in $sizes){
    $visual=[Windows.Media.DrawingVisual]::new()
    $context=$visual.RenderOpen()
    $context.DrawImage($drawing,[Windows.Rect]::new(0,0,$size,$size))
    $context.Close()
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $stream=[IO.MemoryStream]::new()
    $png.Save($stream)
    $layers.Add($stream.ToArray())
    $stream.Dispose()
    if($PreviewDirectory){
        [IO.File]::WriteAllBytes((Join-Path $PreviewDirectory "magpie-$size.png"),$layers[-1])
    }
}
$writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'Magpie.ico')))
try{
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    for($i=0;$i -lt $sizes.Count;$i++){
        $dimension=[byte]($sizes[$i] % 256)
        $writer.Write($dimension)
        $writer.Write($dimension)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$layers[$i].Length)
        $writer.Write([uint32]$offset)
        $offset+=$layers[$i].Length
    }
    foreach($bytes in $layers){$writer.Write($bytes)}
}finally{$writer.Dispose()}
