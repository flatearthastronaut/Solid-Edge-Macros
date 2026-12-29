$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$assets = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'Assets')).FullName
$name = Join-Path $assets 'Fixture Circuit Checker'
$sizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
$frames = [Collections.Generic.List[byte[]]]::new()

# Work in a 256-unit design space. Every frame is rendered independently so
# the small caption icons can use thicker strokes and simpler machined edges.
function Get-IconColor([string]$hex) {
    return [Drawing.ColorTranslator]::FromHtml('#' + $hex)
}
function New-IconStroke([string]$hex, [single]$width) {
    $pen = [Drawing.Pen]::new((Get-IconColor $hex), $width)
    $pen.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
    $pen.StartCap = $pen.EndCap = [Drawing.Drawing2D.LineCap]::Round
    return $pen
}
function New-IconGradient([int]$top, [int]$bottom, [string]$light, [string]$dark) {
    return [Drawing.Drawing2D.LinearGradientBrush]::new(
        [Drawing.Point]::new(0, $top), [Drawing.Point]::new(0, $bottom),
        (Get-IconColor $light), (Get-IconColor $dark))
}
function Get-IconPoints([int[]]$xy) {
    for ($i = 0; $i -lt $xy.Length; $i += 2) {
        [Drawing.Point]::new($xy[$i], $xy[$i+1])
    }
}
function Write-PlateIcon([Drawing.Graphics]$g, [int]$size) {
    $small = $size -le 24
    $ink = '10273F'
    $outline = New-IconStroke $ink $(if ($small) { 13 } else { 8 })
    $rim = New-IconStroke $ink $(if ($small) { 10 } else { 6 })
    $tick = New-IconStroke 'FFFFFF' $(if ($small) { 21 } else { 17 })
    $glint = New-IconStroke 'FFFFFF' 4
    $cap = New-IconGradient 13 61 'CBDDEC' 'F7FBFE'
    $steel = New-IconGradient 61 201 'F7FCFF' '9CB6CB'
    $side = New-IconGradient 14 198 '96AFC7' '486784'
    $green = New-IconGradient 126 255 '22D479' '008646'
    $greenBore = New-IconGradient 75 153 '00833C' '49E956'
    $red = New-IconGradient 75 153 'D51A46' 'FF693B'
    $bore = [Drawing.SolidBrush]::new((Get-IconColor $ink))
    try {
        [Drawing.Point[]]$edge = Get-IconPoints @(9,60, 53,15, 245,15, 245,150, 201,195, 9,195)
        [Drawing.Point[]]$top = Get-IconPoints @(9,60, 53,15, 245,15, 201,60)
        $g.FillPolygon($side, $edge)
        $g.FillPolygon($cap, $top)
        $g.FillRectangle($steel, 9,60,192,135)
        if (!$small) {
            $g.DrawLine($glint, 15,66,194,66)
            $g.DrawLine($glint, 207,63,239,30)
            $g.FillRectangle($side, 12,182,150,13)
        }
        $g.DrawPolygon($outline, $edge)
        $g.DrawLines($outline, [Drawing.Point[]](Get-IconPoints @(9,60, 201,60, 245,15)))
        $g.DrawLine($outline, 201,60,201,180)

        # Two contrasting annular walls remain legible even at 16 px.
        foreach ($x in @(61, 147)) {
            $paint = if ($x -eq 61) { $greenBore } else { $red }
            if (!$small) {
                $g.DrawArc($glint, $x-35,81,70,70,25,130)
                $g.DrawArc($glint, $x+4,30,36,19,10,160)
                $g.FillEllipse($bore, $x+5,29,34,17)
            }
            $g.FillEllipse($paint, $x-33,81,66,66)
            $g.DrawEllipse($rim, $x-33,81,66,66)
            $g.FillEllipse($bore, $x-14,96,28,28)
            if (!$small) { $g.DrawArc($glint, $x-25,89,50,50,136,48) }
        }

        # The check overlaps the plate. A dark rim separates it from both
        # the reflective metal of the block and a light Windows background.
        $g.FillEllipse($green, 132,132,116,116)
        $g.DrawEllipse($outline, 132,132,116,116)
        $g.DrawLines($tick, [Drawing.Point[]](Get-IconPoints @(159,190, 181,211, 222,167)))
    }
    finally {
        foreach ($tool in @($outline,$rim,$tick,$glint,$cap,$steel,$side,$green,$greenBore,$red,$bore)) {
            $tool.Dispose()
        }
    }
}

foreach ($size in $sizes) {
    $hi = [Drawing.Bitmap]::new(4*$size, 4*$size)
    $frame = [Drawing.Bitmap]::new($size, $size)
    $buffer = [IO.MemoryStream]::new()
    try {
        $g = [Drawing.Graphics]::FromImage($hi)
        try {
            $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $g.ScaleTransform($hi.Width/256.0, $hi.Height/256.0)
            Write-PlateIcon $g $size
        }
        finally { $g.Dispose() }
        $g = [Drawing.Graphics]::FromImage($frame)
        try {
            $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.DrawImage($hi, [Drawing.Rectangle]::new(0,0,$size,$size))
        }
        finally { $g.Dispose() }
        $frame.Save($buffer, [Drawing.Imaging.ImageFormat]::Png)
        $frames.Add($buffer.ToArray())
        if ($size -eq 256) { [IO.File]::WriteAllBytes("$name.png", $buffer.ToArray()) }
    }
    finally { $buffer.Dispose(); $frame.Dispose(); $hi.Dispose() }
}

# ICO directory entries point to transparent 32-bit PNG frames. Windows
# selects the nearest frame at the current monitor's display scaling.
$writer = [IO.BinaryWriter]::new([IO.File]::Create("$name.ico"))
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16*$sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dim = [byte]($sizes[$i] % 256)
        $writer.Write($dim); $writer.Write($dim)
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$i].Length); $writer.Write([uint32]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
}
finally { $writer.Dispose() }
Write-Output ('Created Fixture Circuit Checker.ico and .png at ' + ($sizes -join ', ') + ' pixels.')
