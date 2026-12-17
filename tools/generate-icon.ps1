$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# Three blue tiles: one tall on the left, two stacked on the right. Each size is
# drawn on its own whole-pixel grid so the 16 and 24 pixel tray icons stay sharp.
function New-RoundedRectangle([single]$x, [single]$y, [single]$width, [single]$height, [single]$radius) {
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = [Math]::Min(2 * $radius, [Math]::Min($width, $height))
    $path.AddArc($x, $y, $diameter, $diameter, 180, 90)
    $path.AddArc($x + $width - $diameter, $y, $diameter, $diameter, 270, 90)
    $path.AddArc($x + $width - $diameter, $y + $height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($x, $y + $height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return ,$path
}

$colors = @(
    [Drawing.Color]::FromArgb(37, 99, 235),   # tall tile
    [Drawing.Color]::FromArgb(59, 130, 246),  # top right
    [Drawing.Color]::FromArgb(96, 165, 250)   # bottom right
)
$images = @()
foreach ($size in @(16, 20, 24, 32, 40, 48, 64, 128, 256)) {
    $pad = [Math]::Max(1, [Math]::Round($size / 16))
    $gap = [Math]::Max(1, [Math]::Round($size / 12))
    $inner = $size - 2 * $pad
    $right = [Math]::Floor(($inner - $gap) / 2)
    $left = $inner - $gap - $right
    $upper = [Math]::Floor(($inner - $gap) / 2)
    $lower = $inner - $gap - $upper
    $radius = [Math]::Max(1.5, $size * 0.12)
    $tiles = @(
        @($pad, $pad, $left, $inner),
        @(($pad + $left + $gap), $pad, $right, $upper),
        @(($pad + $left + $gap), ($pad + $upper + $gap), $right, $lower)
    )

    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $png = [IO.MemoryStream]::new()
    try {
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        for ($i = 0; $i -lt 3; $i++) {
            $t = $tiles[$i]
            $path = New-RoundedRectangle $t[0] $t[1] $t[2] $t[3] $radius
            $brush = [Drawing.SolidBrush]::new($colors[$i])
            try { $graphics.FillPath($brush, $path) }
            finally { $brush.Dispose(); $path.Dispose() }
        }
        $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
        $images += @{ Size = $size; Data = $png.ToArray() }
    }
    finally {
        $png.Dispose(); $graphics.Dispose(); $bitmap.Dispose()
    }
}

$assets = Join-Path $PSScriptRoot '..\src\TrayTile\Assets'
New-Item -ItemType Directory -Force -Path $assets | Out-Null
$output = Join-Path $assets 'app.ico'
$stream = [IO.File]::Create($output)
$writer = [IO.BinaryWriter]::new($stream)
try {
    $writer.Write([uint16]0) # Reserved
    $writer.Write([uint16]1) # ICO
    $writer.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($image in $images) {
        $dimension = if ($image.Size -eq 256) { 0 } else { $image.Size }
        $writer.Write([byte]$dimension)
        $writer.Write([byte]$dimension)
        $writer.Write([uint16]0) # Palette count and reserved byte
        $writer.Write([uint16]1) # Planes
        $writer.Write([uint16]32) # Bits per pixel
        $writer.Write([uint32]$image.Data.Length)
        $writer.Write([uint32]$offset)
        $offset += $image.Data.Length
    }
    foreach ($image in $images) { $writer.Write([byte[]]$image.Data) }
}
finally { $writer.Dispose() }
Write-Host "Icon: $([IO.Path]::GetFullPath($output))"
