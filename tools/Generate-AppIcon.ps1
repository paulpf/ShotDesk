#requires -Version 5.1
<#
.SYNOPSIS
    Erzeugt das mehrstufige Anwendungssymbol (Assets/app.ico) ohne externe Werkzeuge.

.DESCRIPTION
    Das Symbol wird vektorähnlich mit System.Drawing gezeichnet: eine blaue
    Kachel mit weißen Viewfinder-Ecken und einem gelben Mittelpunkt. Für jede
    Zielgröße wird vierfach überabgetastet und anschließend herunterskaliert.
    Die PNG-kodierten Bilder werden in einen ICO-Container geschrieben.
#>
[CmdletBinding()]
param(
    [string]$OutputPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $PSScriptRoot '..\src\ShotDesk.App\Assets\app.ico'
}
Add-Type -AssemblyName System.Drawing

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$pngImages = New-Object 'System.Collections.Generic.List[byte[]]'

function New-RoundedRectanglePath {
    param(
        [single]$X,
        [single]$Y,
        [single]$Width,
        [single]$Height,
        [single]$Radius
    )

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = $Radius * 2
    $path.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $path.AddArc($X + $Width - $diameter, $Y, $diameter, $diameter, 270, 90)
    $path.AddArc($X + $Width - $diameter, $Y + $Height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($X, $Y + $Height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconBitmap {
    param([int]$Size)

    $scale = 4
    $canvasSize = $Size * $scale
    $unit = $canvasSize / 256.0

    $bitmap = New-Object System.Drawing.Bitmap($canvasSize, $canvasSize, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $graphics.Clear([System.Drawing.Color]::Transparent)

        # Hintergrundkachel mit Verlauf.
        $inset = [single](10 * $unit)
        $tileSize = [single]($canvasSize - (2 * $inset))
        $radius = [single](58 * $unit)
        $tilePath = New-RoundedRectanglePath -X $inset -Y $inset -Width $tileSize -Height $tileSize -Radius $radius
        try {
            $gradientStart = New-Object System.Drawing.PointF(0, 0)
            $gradientEnd = New-Object System.Drawing.PointF($canvasSize, $canvasSize)
            $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush($gradientStart, $gradientEnd, [System.Drawing.Color]::FromArgb(255, 37, 99, 235), [System.Drawing.Color]::FromArgb(255, 14, 165, 233))
            try {
                $graphics.FillPath($gradient, $tilePath)
            }
            finally {
                $gradient.Dispose()
            }
        }
        finally {
            $tilePath.Dispose()
        }

        # Dezente obere Glanzfläche für Tiefe.
        $glossPath = New-RoundedRectanglePath -X ([single](28 * $unit)) -Y ([single](24 * $unit)) -Width ([single](200 * $unit)) -Height ([single](92 * $unit)) -Radius ([single](40 * $unit))
        try {
            $glossBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(26, 255, 255, 255))
            try {
                $graphics.FillPath($glossBrush, $glossPath)
            }
            finally {
                $glossBrush.Dispose()
            }
        }
        finally {
            $glossPath.Dispose()
        }

        # Weiße Viewfinder-Ecken.
        $penWidth = [single][Math]::Max(17.0 * $unit, 2.1 * $scale)
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $penWidth)
        try {
            $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
            $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
            $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

            $corners = @(
                @{ A = @(76, 112); B = @(76, 76); C = @(112, 76) },
                @{ A = @(144, 76); B = @(180, 76); C = @(180, 112) },
                @{ A = @(180, 144); B = @(180, 180); C = @(144, 180) },
                @{ A = @(112, 180); B = @(76, 180); C = @(76, 144) }
            )

            foreach ($corner in $corners) {
                $points = [System.Drawing.PointF[]]@(
                    (New-Object System.Drawing.PointF([single]($corner.A[0] * $unit), [single]($corner.A[1] * $unit))),
                    (New-Object System.Drawing.PointF([single]($corner.B[0] * $unit), [single]($corner.B[1] * $unit))),
                    (New-Object System.Drawing.PointF([single]($corner.C[0] * $unit), [single]($corner.C[1] * $unit)))
                )
                $graphics.DrawLines($pen, $points)
            }
        }
        finally {
            $pen.Dispose()
        }

        # Gelber Fokuspunkt in der Mitte.
        $dotRadius = [single][Math]::Max(20 * $unit, 1.35 * $scale)
        $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 253, 224, 71))
        try {
            $graphics.FillEllipse($dotBrush, [single](128 * $unit - $dotRadius), [single](128 * $unit - $dotRadius), [single]($dotRadius * 2), [single]($dotRadius * 2))
        }
        finally {
            $dotBrush.Dispose()
        }
    }
    finally {
        $graphics.Dispose()
    }

    $result = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $resultGraphics = [System.Drawing.Graphics]::FromImage($result)
    try {
        $resultGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $resultGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $resultGraphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $resultGraphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $resultGraphics.Clear([System.Drawing.Color]::Transparent)
        $resultGraphics.DrawImage($bitmap, 0, 0, $Size, $Size)
    }
    finally {
        $resultGraphics.Dispose()
        $bitmap.Dispose()
    }

    return $result
}

foreach ($size in $sizes) {
    $iconBitmap = New-IconBitmap -Size $size
    $stream = New-Object System.IO.MemoryStream
    try {
        $iconBitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngImages.Add($stream.ToArray())
    }
    finally {
        $stream.Dispose()
        $iconBitmap.Dispose()
    }
}

$outputFullPath = [System.IO.Path]::GetFullPath($OutputPath)
$outputDirectory = [System.IO.Path]::GetDirectoryName($outputFullPath)
if (-not (Test-Path -LiteralPath $outputDirectory)) {
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
}

$fileStream = [System.IO.File]::Open($outputFullPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$writer = New-Object System.IO.BinaryWriter($fileStream)
try {
    # ICONDIR: reserviert (0), Typ 1 = Symbol, Anzahl der Bilder.
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)

    $offset = 6 + (16 * $sizes.Count)
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $size = $sizes[$i]
        $data = $pngImages[$i]
        $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))  # Breite (0 bedeutet 256)
        $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))  # Höhe
        $writer.Write([byte]0)       # Farbpalette
        $writer.Write([byte]0)       # reserviert
        $writer.Write([uint16]1)     # Ebenen
        $writer.Write([uint16]32)    # Bits pro Pixel
        $writer.Write([uint32]$data.Length)
        $writer.Write([uint32]$offset)
        $offset += $data.Length
    }

    foreach ($data in $pngImages) {
        $writer.Write($data)
    }
}
finally {
    $writer.Dispose()
    $fileStream.Dispose()
}

Write-Host "Symbol erstellt: $outputFullPath ($($sizes.Count) Größen, $((Get-Item -LiteralPath $outputFullPath).Length) Bytes)"
