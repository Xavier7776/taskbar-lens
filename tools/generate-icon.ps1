$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$iconRoot = Split-Path $PSScriptRoot -Parent
$assetRoot = Join-Path $iconRoot 'assets'
New-Item -ItemType Directory -Path $assetRoot -Force | Out-Null
$iconEntries = @()
foreach ($iconSize in @(16,32,48,256)) {
    $bitmap = New-Object System.Drawing.Bitmap($iconSize,$iconSize)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $scale = $iconSize / 32.0
    $graphics.ScaleTransform($scale,$scale)
    $background = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(245,247,250))
    $accent = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0,133,255))
    $graphics.FillEllipse($background,0,0,32,32)
    for ($column=0;$column -lt 4;$column++) {
        $height = 7 + $column * 4
        $graphics.FillRectangle($accent,6+$column*5,25-$height,3,$height)
    }
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream,[System.Drawing.Imaging.ImageFormat]::Png)
    $iconEntries += [pscustomobject]@{ Size=$iconSize; Data=$stream.ToArray() }
    $stream.Dispose();$accent.Dispose();$background.Dispose();$graphics.Dispose();$bitmap.Dispose()
}
$output = [System.IO.File]::Create((Join-Path $assetRoot 'Stats.ico'))
$writer = New-Object System.IO.BinaryWriter($output)
$writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$iconEntries.Count)
$offset=6+16*$iconEntries.Count
foreach($entry in $iconEntries) {
    $dimension=if($entry.Size -eq 256){0}else{$entry.Size}
    $writer.Write([byte]$dimension);$writer.Write([byte]$dimension);$writer.Write([byte]0);$writer.Write([byte]0)
    $writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([uint32]$entry.Data.Length);$writer.Write([uint32]$offset)
    $offset+=$entry.Data.Length
}
foreach($entry in $iconEntries){$writer.Write([byte[]]$entry.Data)}
$writer.Dispose();$output.Dispose()
