<#
.SYNOPSIS
  Desenha o ícone do Qrztweaks em vetor e gera todos os arquivos derivados.

.DESCRIPTION
  O ícone é um "Q" geométrico claro cuja perna é um corte diagonal na cor de destaque, sobre um bloco quase preto.
  Tudo em cor chapada, sem brilho nem degradê. Cada tamanho é desenhado direto na resolução final (sem reduzir uma
  imagem grande); até 48 px as medidas são arredondadas para pixels inteiros e o bloco ocupa o quadro todo, para o
  anel, a perna e o fio de borda continuarem nítidos na barra de tarefas.

  Para trocar a cor, mude só $accent, logo abaixo, e rode o script de novo.

  Saídas:
    PQueirozOptimizer\Assets\app.png      1024 px (janela, splash, ativação)
    PQueirozOptimizer\Assets\app.ico      16, 20, 24, 32, 40, 48, 64, 128 e 256 px
    site\favicon.ico                      mesmos tamanhos do app.ico
    site\assets\favicon-32.png            32 px
    site\assets\apple-touch-icon.png      180 px, bloco ocupando o quadro inteiro (o iOS arredonda sozinho)
    site\assets\logo.png                  256 px (o site mostra em 24-30 px)
    tools\logo\qrztweaks-icon.svg         a mesma arte em SVG, para referência e edição

  Depois rode tools\Create-InstallerArt.ps1 para atualizar as imagens do instalador.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

$root = Split-Path $PSScriptRoot -Parent

# ---------- Cores ----------
$accent = '#5CCBD6'  # ÚNICO ponto da cor de destaque do ícone: igual à cor de destaque do app (ThemeService)
$tileColor = '#000000'; $borderColor = '#3A3A3A'; $ringColor = '#F5F5F5'

# ---------- Arte (grade de 512) ----------
function Brush($hex) { $b = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($hex)); $b.Freeze(); $b }

<#
  Medidas do ícone num tamanho, na grade de 512. Até 48 px cada medida vale um número inteiro de pixels.
  A perna é um paralelogramo a 45 graus com topo e base horizontais, centrado na diagonal do anel.
#>
function Get-Layout([int]$size) {
    $px = 512 / $size
    if ($size -le 48) {
        $snap = { param($value, $min) [math]::Max($min, [math]::Floor($value / $px + 0.5)) * $px }
        $start = & $snap 66 2; $stroke = & $snap 62 2; $end = & $snap 388 1; $gap = & $snap 34 1; $leg = & $snap 90 3
        $layout = @{ Pad = 0; Corner = 108; Border = $px; Start = $start; End = $end; Stroke = $stroke; Gap = $gap; Leg = $leg; LegEnd = 512 - $start - $px }
        $layout.LegTop = & $snap 290 1
    } else {
        $layout = @{ Pad = 24; Corner = 108; Border = [math]::Max(4, $px); Start = 102; End = 382; Stroke = 60; Gap = 34; Leg = 88; LegEnd = 400; LegTop = 290 }
    }
    $layout.Center = ($layout.Start + $layout.End) / 2
    $layout.Radius = ($layout.End - $layout.Start - $layout.Stroke) / 2
    $layout
}

# Pontos do paralelogramo entre duas alturas; -Extra alarga os lados (vão entre o anel e a perna)
function Get-LegPoints($layout, [double]$top, [double]$bottom, [double]$extra = 0) {
    $half = $layout.Leg / 2 + $extra
    $points = ($top - $half), $top, ($top + $half), $top, ($bottom + $half), $bottom, ($bottom - $half), $bottom
    $text = $points | ForEach-Object { $_.ToString('0.###', [Globalization.CultureInfo]::InvariantCulture) }
    '{0},{1} {2},{3} {4},{5} {6},{7}' -f $text
}

# O vão começa no centro do anel e passa da borda de fora: corta o anel inteiro, dos dois lados da perna
function Get-GapPoints($layout) { Get-LegPoints $layout $layout.Center 480 $layout.Gap }

function Get-Polygon([string]$points) { [Windows.Media.Geometry]::Parse("M $($points.Replace(' ', ' L ')) Z") }

# -FullBleed: o bloco ocupa o quadro todo, sem cantos nem borda (ícone de toque da Apple).
function Render-Icon([int]$size, [switch]$FullBleed) {
    $layout = Get-Layout $size
    $visual = [Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($size / 512, $size / 512))

    if ($FullBleed) {
        $dc.DrawRectangle((Brush $tileColor), $null, [Windows.Rect]::new(0, 0, 512, 512))
    } else {
        # Fio de borda cinza: é ele que separa o bloco preto de uma barra de tarefas escura
        $side = 512 - 2 * $layout.Pad; $b = $layout.Border
        $dc.DrawRoundedRectangle((Brush $borderColor), $null, [Windows.Rect]::new($layout.Pad, $layout.Pad, $side, $side), $layout.Corner, $layout.Corner)
        $dc.DrawRoundedRectangle((Brush $tileColor), $null, [Windows.Rect]::new($layout.Pad + $b, $layout.Pad + $b, $side - 2 * $b, $side - 2 * $b), $layout.Corner - $b, $layout.Corner - $b)
    }

    $pen = [Windows.Media.Pen]::new([Windows.Media.Brushes]::Black, $layout.Stroke)
    $center = [Windows.Point]::new($layout.Center, $layout.Center)
    # Tolerância mínima (na grade de 512): a padrão, 0,25, troca as curvas por retas visíveis nos tamanhos grandes
    $tolerance = 0.002; $absolute = [Windows.Media.ToleranceType]::Absolute
    $ring = [Windows.Media.EllipseGeometry]::new($center, $layout.Radius, $layout.Radius).GetWidenedPathGeometry($pen, $tolerance, $absolute)
    $ring = [Windows.Media.Geometry]::Combine($ring, (Get-Polygon (Get-GapPoints $layout)), [Windows.Media.GeometryCombineMode]::Exclude, $null, $tolerance, $absolute)
    $dc.DrawGeometry((Brush $ringColor), $null, $ring)
    $dc.DrawGeometry((Brush $accent), $null, (Get-Polygon (Get-LegPoints $layout $layout.LegTop $layout.LegEnd)))
    $dc.Pop()
    $dc.Close()

    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $bitmap.Freeze()
    $bitmap
}

function Get-PngBytes($bitmap) {
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    $stream.ToArray()
}

function Save-Png($bitmap, $path) { [IO.File]::WriteAllBytes($path, (Get-PngBytes $bitmap)); Write-Host "  $path" }

function Save-Ico($path) {
    $sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
    $images = foreach ($s in $sizes) { , (Get-PngBytes (Render-Icon $s)) }
    $stream = [IO.File]::Create($path)
    $writer = [IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([int16]0); $writer.Write([int16]1); $writer.Write([int16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
            $writer.Write([byte]$dim); $writer.Write([byte]$dim); $writer.Write([byte]0); $writer.Write([byte]0)
            $writer.Write([int16]1); $writer.Write([int16]32)
            $writer.Write([int32]$images[$i].Length); $writer.Write([int32]$offset)
            $offset += $images[$i].Length
        }
        # Write(byte[], int, int): com só o array, o PowerShell escolhe Write(bool) e grava um byte por imagem
        foreach ($image in $images) { $writer.Write([byte[]]$image, 0, $image.Length) }
    } finally { $writer.Dispose(); $stream.Dispose() }
    Write-Host "  $path"
}

function Save-Svg($path) {
    $layout = Get-Layout 512
    $side = 512 - 2 * $layout.Pad; $b = $layout.Border
    $svg = @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="512" height="512">
  <!-- Ícone do Qrztweaks: "Q" geométrico cuja perna é um corte diagonal. Gerado por tools/Create-AppIcon.ps1 (versão grande). -->
  <mask id="gap" maskUnits="userSpaceOnUse" x="0" y="0" width="512" height="512"><rect width="512" height="512" fill="#fff"/><polygon points="$(Get-GapPoints $layout)" fill="#000"/></mask>
  <rect x="$($layout.Pad)" y="$($layout.Pad)" width="$side" height="$side" rx="$($layout.Corner)" fill="$borderColor"/>
  <rect x="$($layout.Pad + $b)" y="$($layout.Pad + $b)" width="$($side - 2 * $b)" height="$($side - 2 * $b)" rx="$($layout.Corner - $b)" fill="$tileColor"/>
  <circle cx="$($layout.Center)" cy="$($layout.Center)" r="$($layout.Radius)" fill="none" stroke="$ringColor" stroke-width="$($layout.Stroke)" mask="url(#gap)"/>
  <polygon points="$(Get-LegPoints $layout $layout.LegTop $layout.LegEnd)" fill="$accent"/>
</svg>
"@
    [IO.File]::WriteAllText($path, $svg, [Text.UTF8Encoding]::new($false))
    Write-Host "  $path"
}

Write-Host 'Gerando o ícone do Qrztweaks:'
Save-Png (Render-Icon 1024) (Join-Path $root 'PQueirozOptimizer\Assets\app.png')
Save-Ico (Join-Path $root 'PQueirozOptimizer\Assets\app.ico')
Save-Ico (Join-Path $root 'site\favicon.ico')
Save-Png (Render-Icon 32) (Join-Path $root 'site\assets\favicon-32.png')
Save-Png (Render-Icon 180 -FullBleed) (Join-Path $root 'site\assets\apple-touch-icon.png')
Save-Png (Render-Icon 256) (Join-Path $root 'site\assets\logo.png')
Save-Svg (Join-Path $root 'tools\logo\qrztweaks-icon.svg')
