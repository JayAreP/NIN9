<#
.SYNOPSIS
    Builds nin9.ico, the exe and installer icon.

.DESCRIPTION
    Draws the same little mouse the tray uses (TrayApp.MakeIcon) at every size and packs
    it into one multi-size .ico. 32bpp DIB frames, the 256 one png compressed - same
    layout as ThumbRat's New-Icon.ps1.

    Only needs re-running if the glyph changes. Build.ps1 calls it if the .ico is missing.
#>

[CmdletBinding()]
param(
    [int[]]$Sizes = @(16, 20, 24, 32, 48, 64, 128, 256),
    [string]$Out = ''
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

if (-not $Out) { $Out = Join-Path $PSScriptRoot 'nin9.ico' }

$box    = [System.Drawing.Color]::FromArgb(0x0D, 0x0F, 0x13)
$edge   = [System.Drawing.Color]::FromArgb(0x2B, 0x31, 0x3A)
$orange = [System.Drawing.Color]::FromArgb(0xFF, 0x6B, 0x1A)

# the tray glyph, drawn on a 32 unit grid and scaled
function New-Glyph {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap $Size, $Size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode   = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.ScaleTransform($Size / 32.0, $Size / 32.0)

        # black rounded box like the other smol apps
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $path.AddArc(0.5, 0.5, 14, 14, 180, 90)
        $path.AddArc(17.5, 0.5, 14, 14, 270, 90)
        $path.AddArc(17.5, 17.5, 14, 14, 0, 90)
        $path.AddArc(0.5, 17.5, 14, 14, 90, 90)
        $path.CloseFigure()
        $fill = New-Object System.Drawing.SolidBrush $box
        $line = New-Object System.Drawing.Pen $edge, 1
        $g.FillPath($fill, $path)
        $g.DrawPath($line, $path)

        # mouse outline, wheel and the split between the buttons
        $pen = New-Object System.Drawing.Pen $orange, 2.2
        $body = New-Object System.Drawing.Drawing2D.GraphicsPath
        $body.AddArc(9, 5.5, 14, 14, 180, 180)
        $body.AddArc(9, 12.5, 14, 14, 0, 180)
        $body.CloseFigure()
        $g.DrawPath($pen, $body)
        $g.DrawLine($pen, 16, 9.5, 16, 14)

        $path.Dispose(); $body.Dispose(); $fill.Dispose(); $line.Dispose(); $pen.Dispose()
    }
    finally { $g.Dispose() }

    $bmp
}

# one 32bpp bottom-up BGRA frame plus its empty AND mask
function Get-DibBytes {
    param([System.Drawing.Bitmap]$Bitmap)

    $w = $Bitmap.Width
    $h = $Bitmap.Height
    $stride = $w * 4
    $maskStride = [int][math]::Floor(($w + 31) / 32) * 4
    $buf = New-Object byte[] (40 + $stride * $h + $maskStride * $h)

    # BITMAPINFOHEADER, height covers colour + mask rows
    [BitConverter]::GetBytes([int]40).CopyTo($buf, 0)
    [BitConverter]::GetBytes([int]$w).CopyTo($buf, 4)
    [BitConverter]::GetBytes([int]($h * 2)).CopyTo($buf, 8)
    [BitConverter]::GetBytes([uint16]1).CopyTo($buf, 12)
    [BitConverter]::GetBytes([uint16]32).CopyTo($buf, 14)

    $rect = New-Object System.Drawing.Rectangle 0, 0, $w, $h
    $bits = $Bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        for ($y = 0; $y -lt $h; $y++) {
            $row = [IntPtr]::Add($bits.Scan0, ($h - 1 - $y) * $bits.Stride)
            [Runtime.InteropServices.Marshal]::Copy($row, $buf, 40 + $y * $stride, $stride)
        }
    }
    finally { $Bitmap.UnlockBits($bits) }

    ,$buf
}

$frames = @()
$blobs  = @()

try {
    foreach ($size in $Sizes) {
        $bmp = New-Glyph -Size $size
        $frames += $bmp

        if ($size -ge 256) {
            # 256 has to be png in the ico or readers skip it
            $ms = New-Object IO.MemoryStream
            try {
                $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
                $blobs += , $ms.ToArray()
            }
            finally { $ms.Dispose() }
        }
        else {
            $blobs += , (Get-DibBytes -Bitmap $bmp)
        }
    }

    $fs = [IO.File]::Create($Out)
    $w  = New-Object IO.BinaryWriter $fs
    try {
        $w.Write([uint16]0)
        $w.Write([uint16]1)
        $w.Write([uint16]$frames.Count)

        $offset = 6 + $frames.Count * 16
        for ($i = 0; $i -lt $frames.Count; $i++) {
            # 0 means 256, the field is one byte
            $w.Write([byte]$(if ($frames[$i].Width  -ge 256) { 0 } else { $frames[$i].Width }))
            $w.Write([byte]$(if ($frames[$i].Height -ge 256) { 0 } else { $frames[$i].Height }))
            $w.Write([byte]0)
            $w.Write([byte]0)
            $w.Write([uint16]1)
            $w.Write([uint16]32)
            $w.Write([int]$blobs[$i].Length)
            $w.Write([int]$offset)
            $offset += $blobs[$i].Length
        }

        foreach ($b in $blobs) { $w.Write($b, 0, $b.Length) }
    }
    finally {
        $w.Dispose()
        $fs.Dispose()
    }
}
finally {
    foreach ($f in $frames) { if ($f) { $f.Dispose() } }
}

$item = Get-Item $Out
Write-Host "OK - $($item.FullName)" -ForegroundColor Green
Write-Host "     $([math]::Round($item.Length / 1KB, 1)) KB, sizes: $($Sizes -join ', ')" -ForegroundColor Gray
