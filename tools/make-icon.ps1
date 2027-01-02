# Renders assets/icon.svg (and icon-small.svg, the plainer drawing for 24 px and less) with headless Edge and packs assets/icon.ico (+ assets/icon-256.png).
# Run only when the icon design changes; the outputs are committed.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$assets = Resolve-Path "$PSScriptRoot\..\assets"
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
function Draw([string]$name) {
  $big = "$env:TEMP\pcengine-$name-512.png"
  $html = "$env:TEMP\pcengine-$name.html"
  "<html><body style='margin:0;background:transparent'><img src='file:///$($assets -replace '\\','/')/$name.svg' width=512 height=512></body></html>" | Set-Content $html
  Start-Process $edge -Wait -WindowStyle Hidden -ArgumentList "--headless=new", "--disable-gpu", "--hide-scrollbars",
    "--default-background-color=00000000", "--window-size=512,512", "--screenshot=`"$big`"", "`"file:///$html`""
  $b = [Drawing.Bitmap]::new([IO.MemoryStream]::new([IO.File]::ReadAllBytes($big))); Remove-Item $big, $html
  if ($b.Width -ne 512) { throw "unexpected render size $($b.Width)" }
  $b
}
$src = Draw "icon"; $small = Draw "icon-small"

function Resize([int]$n) {
  $b = [Drawing.Bitmap]::new($n, $n, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [Drawing.Graphics]::FromImage($b)
  $g.InterpolationMode = "HighQualityBicubic"; $g.PixelOffsetMode = "HighQuality"; $g.CompositingQuality = "HighQuality"
  $g.DrawImage($(if ($n -le 24) { $small } else { $src }), 0, 0, $n, $n); $g.Dispose(); $b
}
Resize 256 | % { $_.Save("$assets\icon-256.png"); $_.Dispose() }

# ICO: 32-bit DIB frames for small sizes (widest compatibility), PNG frame for 256.
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$frames = foreach ($n in $sizes) {
  $b = Resize $n; $ms = [IO.MemoryStream]::new()
  if ($n -eq 256) { $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png) }
  else {
    $w = [IO.BinaryWriter]::new($ms)
    $w.Write([int]40); $w.Write([int]$n); $w.Write([int]($n * 2)); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
    for ($y = $n - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $n; $x++) { $c = $b.GetPixel($x, $y); $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A) } }
    $maskRow = [Math]::Ceiling($n / 32) * 4
    $w.Write([byte[]]::new($maskRow * $n)) # AND mask unused with alpha
    $w.Flush()
  }
  $b.Dispose(); , @($n, $ms.ToArray())
}
$out = [IO.MemoryStream]::new(); $w = [IO.BinaryWriter]::new($out)
$w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
  $n = $f[0]; $d = $f[1]; $dim = if ($n -ge 256) { 0 } else { $n }
  $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
  $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$d.Length); $w.Write([int]$offset); $offset += $d.Length
}
foreach ($f in $frames) { $w.Write([byte[]]$f[1]) }
$w.Flush(); [IO.File]::WriteAllBytes("$assets\icon.ico", $out.ToArray())
$src.Dispose(); $small.Dispose()
"icon.ico: $($frames.Count) sizes, $($out.Length) bytes"
