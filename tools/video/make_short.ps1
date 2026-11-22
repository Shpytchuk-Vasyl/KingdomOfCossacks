<#
.SYNOPSIS
  Короткий вертикальний ролик (TikTok, YouTube Shorts, Reels) з одного запису гри однією командою: відрізок за
  часом, кадрування в 9:16, текст-хук зверху шрифтом гри, 1080×1920, 30 fps, H.264 + AAC.

.EXAMPLE
  powershell -File tools/video/make_short.ps1 -In build/video/siege.mp4 -Start 00:01:12 -Length 22 -Hook "Ніхто не робить ігри про Хмельниччину" -Out build/video/short_siege.mp4
  powershell -File tools/video/make_short.ps1 -In build/video/siege.mp4 -Start 72 -Length 22 -Hook "День 236" -Music assets_tmp/track.mp3 -Out build/video/short_236.mp4
  powershell -File tools/video/make_short.ps1 -In build/video/short_siege.mp4 -Thumbnail -Hook "Козаки" -Out build/video/cover.png

  Потрібен ffmpeg у PATH: winget install Gyan.FFmpeg (або choco install ffmpeg).

  Горизонтальний запис (16:9) кадрується по центру; -Focus зміщує вікно кадрування: 0 — лівий край, 0.5 — центр,
  1 — правий. Вертикальний запис (вікно гри 1080×1920 через --resolution) лише масштабується.
#>
param(
	[Parameter(Mandatory)] [string]$In,
	[Parameter(Mandatory)] [string]$Out,
	[string]$Start = '0',
	[double]$Length = 20,
	[string]$Hook = '',
	[double]$Focus = 0.5,
	[string]$Music = '',
	[switch]$Thumbnail
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent

if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) {
	throw 'Не знайдено ffmpeg. Постав: winget install Gyan.FFmpeg — і відкрий новий термінал.'
}
if (-not (Test-Path $In)) { throw "Немає файлу: $In" }
New-Item -ItemType Directory -Force (Split-Path $Out -Parent) | Out-Null

$font = (Join-Path $root 'assets/fonts/Kurale-Regular.ttf') -replace '\\', '/' -replace ':', '\:'
$text = $Hook -replace "'", "’" -replace ':', '\:' -replace '%', '%%'

# 1) кадрування у 9:16 від висоти вихідника, 2) масштаб до 1080×1920, 3) підпис у верхній чверті з темною плашкою.
$crop = "crop=ih*9/16:ih:(iw-ih*9/16)*$Focus`:0"
$scale = 'scale=1080:1920:flags=lanczos'
$filters = @($crop, $scale)
if ($Hook -ne '') {
	$filters += "drawtext=fontfile='$font':text='$text':fontsize=84:fontcolor=white:borderw=6:bordercolor=black@0.9:" +
		'x=(w-text_w)/2:y=h*0.14:line_spacing=12:box=1:boxcolor=black@0.35:boxborderw=28'
}
$vf = $filters -join ','

if ($Thumbnail) {
	& ffmpeg -y -hide_banner -loglevel error -ss $Start -i $In -frames:v 1 -vf $vf $Out
	Write-Host "Обкладинка: $Out"
	exit 0
}

$inputs = @('-ss', $Start, '-t', $Length, '-i', $In)
$audio = @('-c:a', 'aac', '-b:a', '160k')
$map = @()
if ($Music -ne '') {
	if (-not (Test-Path $Music)) { throw "Немає музики: $Music" }
	$inputs += @('-i', $Music)
	$map = @('-filter_complex', "[0:a]volume=0.5[g];[1:a]volume=0.8[m];[g][m]amix=inputs=2:duration=first[a]", '-map', '0:v', '-map', '[a]')
}

& ffmpeg -y -hide_banner -loglevel error @inputs @map -vf $vf -r 30 -c:v libx264 -preset slow -crf 20 -pix_fmt yuv420p -movflags +faststart @audio -shortest $Out
if ($LASTEXITCODE -ne 0) { throw "ffmpeg завершився з кодом $LASTEXITCODE" }
Write-Host "Ролик: $Out ($Length с, 1080×1920, 30 fps)"
