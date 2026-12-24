$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.Drawing
# Keep the full square logo on DLNA. Windows icons use the S at small sizes.
$art=[Drawing.Bitmap]::new((Join-Path $PSScriptRoot 'SkaffaCast.png'))
$region=[Drawing.Rectangle]::new(0,0,$art.Width,$art.Height)
function Get-IconData([int]$pixels){
    $frame=[Drawing.Bitmap]::new($pixels,$pixels,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $surface=[Drawing.Graphics]::FromImage($frame)
    $memory=[IO.MemoryStream]::new()
    try {
        $surface.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $surface.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $surface.DrawImage($art,[Drawing.Rectangle]::new(0,0,$pixels,$pixels),$region,[Drawing.GraphicsUnit]::Pixel)
        $frame.Save($memory,[Drawing.Imaging.ImageFormat]::Png)
        return ,$memory.ToArray()
    } finally { $memory.Dispose(); $surface.Dispose(); $frame.Dispose() }
}
try {
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'logo.png'),(Get-IconData 120))
    $region=[Drawing.Rectangle]::new(239,126,738,738)
    $sizes=16,20,24,32,40,48,64,96,128,256
    $writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'SkaffaCast.ico')))
    try{
        $writer.Write([int16]0); $writer.Write([int16]1); $writer.Write([int16]$sizes.Count)
        $pos=6+16*$sizes.Count
        $frames=@()
        foreach($size in $sizes){
            $data=Get-IconData $size
            $frames+=,$data
            $writer.Write([byte]($size%256)); $writer.Write([byte]($size%256)); $writer.Write([int16]0)
            $writer.Write([int16]1); $writer.Write([int16]32)
            $writer.Write([int]$data.Length); $writer.Write([int]$pos)
            $pos+=$data.Length
        }
        foreach($data in $frames){$writer.Write([byte[]]$data)}
    }finally{$writer.Dispose()}
}finally{$art.Dispose()}
