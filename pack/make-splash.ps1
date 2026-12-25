#requires -Version 7
<#
.SYNOPSIS
  Заставка установщика Velopack (vpk pack --splashImage, R0.2b): PNG со значком rharness, именем и версией — не «стоковый» установщик.

.DESCRIPTION
  Окно заставки Setup.exe = размер картинки × DPI (Velopack splash.rs: декодирует PNG, масштабирует по DPI монитора, зажимает до 70 %
  экрана), поэтому 640×360 при 150 % → 960×540 px. Фон прозрачный, внутри — скруглённый квадрат «Стекло» #0f1217 (как окно), значок
  docs/ui/review/icon-256.png, имя «rharness» (Inter SemiBold — тот же ассет, что в оболочке, src/Rharness.Desktop/Assets/Fonts),
  версия тусклым. Рисует System.Drawing (pwsh 7 на Windows). Вызывает pack/release.ps1; вручную — для просмотра.

.EXAMPLE
  pwsh pack/make-splash.ps1 -Version 0.2.1
.EXAMPLE
  pwsh pack/make-splash.ps1 -Version 0.2.1 -Out artifacts/velopack/splash.png
#>
param(
  [Parameter(Mandatory)][string]$Version,
  [string]$Out = 'artifacts/velopack/splash.png'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$repo = Split-Path $PSScriptRoot -Parent
if (-not [IO.Path]::IsPathRooted($Out)) { $Out = Join-Path $repo $Out }
$iconPath = Join-Path $repo 'docs/ui/review/icon-256.png'
$fontDir = Join-Path $repo 'src/Rharness.Desktop/Assets/Fonts'
foreach ($f in @($iconPath, "$fontDir/Inter-SemiBold.ttf", "$fontDir/Inter-Regular.ttf")) {
  if (-not (Test-Path $f)) { throw "Не найден: $f" }
}

# Скруглённый прямоугольник (System.Drawing без FillRoundedRectangle — через GraphicsPath с дугами)
function New-RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
  $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
  $d = $r * 2
  $path.AddArc($x, $y, $d, $d, 180, 90)
  $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
  $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $path.CloseFigure()
  return $path
}

$w, $h = 640, 360
$bmp = [System.Drawing.Bitmap]::new($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.Clear([System.Drawing.Color]::Transparent)
$fonts = [System.Drawing.Text.PrivateFontCollection]::new()
$fonts.AddFontFile("$fontDir/Inter-SemiBold.ttf")
$fonts.AddFontFile("$fontDir/Inter-Regular.ttf")
try {
  # плита «Стекло» на весь кадр (окно заставки прозрачное по периметру)
  $tile = New-RoundedRect 0 0 $w $h 40
  $g.FillPath([System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 15, 18, 23)), $tile)
  # рамка белое 10 % — как у карточек «Стекла»
  $g.DrawPath([System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(40, 255, 255, 255), 2), $tile)

  # значок 128 px по центру, имя и версия под ним
  $icon = [System.Drawing.Image]::FromFile($iconPath)
  try {
    $g.DrawImage($icon, [System.Drawing.Rectangle]::new(($w - 128) / 2, 56, 128, 128))
  }
  finally { $icon.Dispose() }

  $sf = [System.Drawing.StringFormat]::new()
  $sf.Alignment = [System.Drawing.StringAlignment]::Center
  $nameFont = [System.Drawing.Font]::new($fonts.Families[0], 40, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
  $versionFont = [System.Drawing.Font]::new($fonts.Families[1], 20, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
  try {
    $g.DrawString('rharness', $nameFont, [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 245, 245, 247)), [System.Drawing.RectangleF]::new(0, 196, $w, 56), $sf)
    $g.DrawString($Version, $versionFont, [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 161, 161, 166)), [System.Drawing.RectangleF]::new(0, 258, $w, 32), $sf)
  }
  finally { $nameFont.Dispose(); $versionFont.Dispose(); $sf.Dispose() }

  New-Item (Split-Path $Out -Parent) -ItemType Directory -Force | Out-Null
  $bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
  Write-Host "► заставка: $Out ($w×$h, версия $Version)"
}
finally {
  $g.Dispose()
  $bmp.Dispose()
  $fonts.Dispose()
}
