$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = 16,20,24,32,40,48,64,96,128,256
$assets = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'Assets')).FullName
$name = Join-Path $assets 'Fixture Circuit Inspector'

# Draw independently at each size, with extra stroke weight for the smallest
# caption and toolbar frames. The white centers keep the ports recognizable.
function Get-Paint([string]$hex) {
    [Drawing.ColorTranslator]::FromHtml('#' + $hex)
}
function New-Fill([string]$hex) {
    $b = [Drawing.SolidBrush]::new((Get-Paint $hex))
    $tools.Add($b)
    $b
}
function Get-Vertices([int[]]$points) {
    for ($i=0; $i -lt $points.Length; $i+=2) { [Drawing.Point]::new($points[$i],$points[$i+1]) }
}
function Write-Line([string]$color,[int]$weight,[int[]]$points) {
    $pen = [Drawing.Pen]::new((Get-Paint $color),$weight)
    try {
        $pen.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
        $pen.StartCap = $pen.EndCap = [Drawing.Drawing2D.LineCap]::Round
        $g.DrawLines($pen, [Drawing.Point[]](Get-Vertices $points))
    } finally { $pen.Dispose() }
}
function Write-Circle([int]$x,[int]$y,[int]$r,$brush) {
    $g.FillEllipse($brush, $x-$r, $y-$r, 2*$r, 2*$r)
}
function Write-CircuitIcon([Drawing.Graphics]$g,[int]$size) {
    $small = $size -le 24
    $tools = [Collections.Generic.List[IDisposable]]::new()
    try {
        $ink = '0C2440'
        $dark = New-Fill $ink
        $white = New-Fill 'FFFFFF'
        # A pair of routed branches and a large independent check.
        $weight = if ($small) {34} else {28}
        foreach ($trace in @(
            @{stroke='0788F7';points=@(38,149,38,38,143,38)},
            @{stroke='F13B53';points=@(106,106,217,106,217,38)})) {
            $p = $trace.points
            Write-Line $ink 50 $p
            Write-Line $trace.stroke $weight $p
            foreach ($i in @(0,4)) {
                $x = $p[$i]; $y = $p[$i+1]
                Write-Circle $x $y 34 $dark
                Write-Circle $x $y $(if ($small) {28} else {24}) (New-Fill $trace.stroke)
                Write-Circle $x $y $(if ($small) {14} else {11}) $white
            }
        }
        Write-Line $ink 58 @(66,184,107,223,208,130)
        Write-Line '17CB79' $(if ($small) {41} else {36}) @(66,184,107,223,208,130)
        if (!$small) { Write-Line 'ADFFBD' 5 @(65,173,107,212,202,125) }
    } finally { foreach ($tool in $tools) { $tool.Dispose() } }
}
function New-Frame([int]$size) {
    $hi = [Drawing.Bitmap]::new(4*$size,4*$size)
    $frame = [Drawing.Bitmap]::new($size,$size)
    try {
        $g = [Drawing.Graphics]::FromImage($hi)
        try {
            $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $g.ScaleTransform($hi.Width/256.0,$hi.Height/256.0)
            Write-CircuitIcon $g $size
        } finally { $g.Dispose() }
        $g = [Drawing.Graphics]::FromImage($frame)
        try {
            $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.DrawImage($hi, [Drawing.Rectangle]::new(0,0,$size,$size))
        } finally { $g.Dispose() }
        $frame
    } finally { $hi.Dispose() }
}

function Write-Icon([string]$path,$frames) {
    $writer = [IO.BinaryWriter]::new([IO.File]::Create("$path.ico"))
    try {
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
        $offset = 6 + 16*$sizes.Count
        foreach ($size in $sizes) {
            $dim = [byte]($size % 256)
            $writer.Write($dim); $writer.Write($dim)
            $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]32)
            $writer.Write([uint32]$frames[$size].Length); $writer.Write([uint32]$offset)
            $offset += $frames[$size].Length
        }
        foreach ($size in $sizes) { $writer.Write([byte[]]$frames[$size]) }
    } finally { $writer.Dispose() }
    [IO.File]::WriteAllBytes("$path.png", $frames[256])
}

$frames = @{}
foreach ($size in $sizes) {
    $frame = New-Frame $size
    $buffer = [IO.MemoryStream]::new()
    try {
        $frame.Save($buffer,[Drawing.Imaging.ImageFormat]::Png)
        $frames[$size] = $buffer.ToArray()
    } finally { $frame.Dispose(); $buffer.Dispose() }
}
Write-Icon $name $frames
