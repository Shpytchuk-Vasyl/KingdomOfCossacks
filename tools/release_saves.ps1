<#
.SYNOPSIS
  Знімає збереження поточної версії гри для ReleasedSavesTest: по одному на кожну місію кампанії й одне вільної гри.
  Бот грає кілька днів, автозбереження кінця доби лягає в tests/campaign/saves/<версія>/.

.EXAMPLE
  powershell -File tools/release_saves.ps1            # версія з project.godot, бот грає 2 дні
  powershell -File tools/release_saves.ps1 -Days 4

  Запускати, коли код уже зібрано (check.ps1 чи dotnet build). Поки версію не випущено, файли можна знімати заново;
  після випуску їх не міняють: це те, що лежить на пристроях гравців (__docs/architecture/saves.md, «Оновлення гри»).
#>
param([string]$Version = '', [int]$Days = 2)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

if (-not $env:GODOT_BIN) {
	$env:GODOT_BIN = "$env:ProgramFiles\Godot\Godot_v4.7.2-stable_mono_win64_console.exe"
}
if (-not (Test-Path $env:GODOT_BIN)) { throw "Не знайдено Godot: $env:GODOT_BIN. Вкажи шлях у змінній GODOT_BIN." }
if (-not $Version) {
	$Version = (Select-String -Path 'project.godot' -Pattern '^config/version="([^"]+)"').Matches[0].Groups[1].Value
}
$out = Join-Path $root "tests/campaign/saves/$Version"
New-Item -ItemType Directory -Force $out | Out-Null

# Що знімати: кожна місія кампанії (карта з її власними рисами) і вільна гра (випадкова карта із зерна).
$runs = [ordered]@{}
$missions = Select-String -Path 'data/campaign/campaign.json' -Pattern '^\s*"id":\s*"([a-z_]+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value }
foreach ($id in $missions) { $runs["mission_$id"] = "--mission=$id" }
$runs['free_play'] = '--seed=1648'

# Окрема тека user:// (Godot бере її з APPDATA), щоб не зачепити збережень гравця на цьому ПК.
$userData = Join-Path $root 'build/release_saves'
$log = Join-Path $root 'build/release_saves.log'
$file = Join-Path $userData 'kingdom_of_cossacks/release_save.json'

# Повертає, чи лишилось збереження: виграна чи програна місія своє збереження стирає.
function Invoke-Game([string]$extra) {
	if (Test-Path $userData) { Remove-Item -Recurse -Force $userData }
	New-Item -ItemType Directory -Force $userData | Out-Null
	$arguments = @('--headless', '--path', '.', '--fixed-fps', '60', '--quit-after', '200000', 'res://scenes/game.tscn',
		'--', '--autotest', "--days=$Days", '--save-file=user://release_save.json', $extra)
	$saved = $env:APPDATA
	$env:APPDATA = $userData
	try { & cmd /c "`"$env:GODOT_BIN`" $($arguments -join ' ') > `"$log`" 2>&1" }
	finally { $env:APPDATA = $saved }
	return (Test-Path $file)
}

foreach ($name in $runs.Keys) {
	# Бот з багатим стартом виконує деякі цілі вже першого дня (Умань: золото) — тоді бот-новачок (--plain).
	if (-not (Invoke-Game $runs[$name]) -and -not (Invoke-Game "$($runs[$name]) --plain")) {
		throw "${name}: гра не записала збереження — див. $log"
	}
	Copy-Item $file (Join-Path $out "$name.json") -Force
	Write-Host "$name.json"
}
Remove-Item -Recurse -Force $userData

# Прогрес кампанії бот не пише (грає з тимчасовим) — копія з попередньої версії; мінявся формат — переписати руками.
$campaign = Join-Path $out 'campaign.json'
if (-not (Test-Path $campaign)) {
	$previous = Get-ChildItem (Split-Path $out -Parent) -Directory | Where-Object { $_.Name -ne $Version -and (Test-Path (Join-Path $_.FullName 'campaign.json')) } |
		Sort-Object { try { [version]$_.Name } catch { [version]'0.0' } } | Select-Object -Last 1
	if ($previous) {
		Copy-Item (Join-Path $previous.FullName 'campaign.json') $campaign
		Write-Host "campaign.json — копія з $($previous.Name)"
	}
	else { Write-Warning 'campaign.json немає ні тут, ні в попередніх версіях — напиши руками' }
}
Write-Host "Готово: $out"
