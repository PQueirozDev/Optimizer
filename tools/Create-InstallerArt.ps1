# Gera as imagens do assistente de instalacao (Inno Setup) com a identidade visual do app:
# fundo preto chapado, logo do app, nome do produto e um fio na cor de destaque.
# Saida: installer\art\wizard-large*.bmp (painel lateral) e wizard-small*.bmp (canto superior).
param([string]$OutputDirectory = (Join-Path $PSScriptRoot "..\installer\art"))

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$logoPath = Join-Path $PSScriptRoot "..\PQueirozOptimizer\Assets\app.png"
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$logo = [System.Drawing.Image]::FromFile((Resolve-Path $logoPath))

# A cor de destaque vem do $accent de Create-AppIcon.ps1: um ponto so para o icone e o instalador
$match = [regex]::Match([IO.File]::ReadAllText((Join-Path $PSScriptRoot "Create-AppIcon.ps1")), '(?m)^\$accent = ''(#[0-9A-Fa-f]{6})''')
if (-not $match.Success) { throw "Cor de destaque nao encontrada em Create-AppIcon.ps1" }
$accent = [System.Drawing.ColorTranslator]::FromHtml($match.Groups[1].Value)
$background = [System.Drawing.Color]::Black

function Save-Bmp($bitmap, [string]$name) {
    # BMP de 24 bits: o formato aceito por todas as versoes do Inno Setup
    $flat = New-Object System.Drawing.Bitmap($bitmap.Width, $bitmap.Height, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [System.Drawing.Graphics]::FromImage($flat)
    $g.DrawImage($bitmap, 0, 0, $bitmap.Width, $bitmap.Height)
    $g.Dispose()
    $flat.Save((Join-Path $OutputDirectory $name), [System.Drawing.Imaging.ImageFormat]::Bmp)
    $flat.Dispose()
}

function New-LargeImage([int]$scale) {
    $w = 164 * $scale; $h = 314 * $scale
    $bitmap = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = "AntiAlias"; $g.InterpolationMode = "HighQualityBicubic"; $g.TextRenderingHint = "AntiAliasGridFit"
    $g.Clear($background)
    $tile = 64 * $scale
    $g.DrawImage($logo, [float](($w - $tile) / 2), [float](92 * $scale), [float]$tile, [float]$tile)

    $center = New-Object System.Drawing.StringFormat
    $center.Alignment = "Center"
    $title = New-Object System.Drawing.Font("Segoe UI", (17 * $scale), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $sub = New-Object System.Drawing.Font("Segoe UI", (9 * $scale), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $g.DrawString("Qrztweaks", $title, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF(0, (170 * $scale), $w, (26 * $scale))), $center)
    $muted = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(155, 155, 155))
    $g.DrawString("P C   O P T I M I Z E R", $sub, $muted, (New-Object System.Drawing.RectangleF(0, (196 * $scale), $w, (16 * $scale))), $center)

    # Fio de destaque embaixo do nome
    $lineY = 222 * $scale
    $line = New-Object System.Drawing.SolidBrush($accent)
    $g.FillRectangle($line, $w * 0.3, $lineY, $w * 0.4, 2 * $scale)

    $title.Dispose(); $sub.Dispose(); $muted.Dispose(); $line.Dispose(); $g.Dispose()
    Save-Bmp $bitmap ("wizard-large" + $(if ($scale -gt 1) { "-$($scale * 100)" } else { "" }) + ".bmp")
    $bitmap.Dispose()
}

function New-SmallImage([int]$scale) {
    $size = 55 * $scale
    $bitmap = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = "AntiAlias"; $g.InterpolationMode = "HighQualityBicubic"
    # O canto superior do assistente tem fundo branco
    $g.Clear([System.Drawing.Color]::White)
    $margin = 4 * $scale
    $g.DrawImage($logo, [float]$margin, [float]$margin, [float]($size - 2 * $margin), [float]($size - 2 * $margin))
    $g.Dispose()
    Save-Bmp $bitmap ("wizard-small" + $(if ($scale -gt 1) { "-$($scale * 100)" } else { "" }) + ".bmp")
    $bitmap.Dispose()
}

foreach ($scale in 1, 2) { New-LargeImage $scale; New-SmallImage $scale }
$logo.Dispose()
Get-ChildItem $OutputDirectory -Filter *.bmp | ForEach-Object { "{0} ({1:N0} KB)" -f $_.Name, ($_.Length / 1KB) }
