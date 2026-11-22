<#
.SYNOPSIS
  Повна перевірка проєкту однією командою: збірка без попереджень, формат коду, юніт-тести,
  сценарні автотести в Godot без вікна, детермінізм симуляції.

.EXAMPLE
  powershell -File tools/check.ps1          # усе
  powershell -File tools/check.ps1 -Quick   # без місій кампанії
  powershell -File tools/check.ps1 -Quick -Screenshots   # ще й знімки екрана у вікні: ПК і телефон (--phone)
  powershell -File tools/check.ps1 -Jobs 1  # сценарії по одному (за замовчуванням — кілька водночас)

  Шлях до Godot — змінна GODOT_BIN або шлях за замовчуванням нижче.
  Логи кожного кроку — у build/check/.
#>
param([switch]$Quick, [switch]$Screenshots, [int]$Jobs = 0)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$total = [Diagnostics.Stopwatch]::StartNew()

if (-not $env:GODOT_BIN) {
	$env:GODOT_BIN = "$env:ProgramFiles\Godot\Godot_v4.7.2-stable_mono_win64_console.exe"
}
if (-not (Test-Path $env:GODOT_BIN)) { throw "Не знайдено Godot: $env:GODOT_BIN. Вкажи шлях у змінній GODOT_BIN." }
if ($Jobs -le 0) { $Jobs = [Math]::Max(1, [Environment]::ProcessorCount - 1) }

$logDir = Join-Path $root 'build/check'
New-Item -ItemType Directory -Force $logDir | Out-Null
# Теки user:// сценаріїв — щоразу порожні.
$userRoot = Join-Path $logDir 'user'
if (Test-Path $userRoot) { Remove-Item -Recurse -Force $userRoot }
$results = [System.Collections.Generic.List[object]]::new()

function Invoke-Logged([string]$name, [string]$exe, [string[]]$arguments) {
	$log = Join-Path $logDir "$name.log"
	$lines = & cmd /c "`"$exe`" $($arguments -join ' ') 2>&1"
	$code = $LASTEXITCODE
	$lines | Out-File -Encoding utf8 $log
	return @{ Lines = @($lines); Code = $code; Log = $log }
}

# userData: окрема тека user:// для Godot (він бере її з APPDATA) — свої налаштування, журнали й збереження.
function Start-Logged([string]$name, [string]$exe, [string[]]$arguments, [string]$userData = '') {
	$log = Join-Path $logDir "$name.log"
	$saved = $env:APPDATA
	if ($userData) {
		New-Item -ItemType Directory -Force $userData | Out-Null
		$env:APPDATA = $userData
	}
	try {
		$command = "`"`"$exe`" $($arguments -join ' ') > `"$log`" 2>&1`""
		$process = Start-Process -FilePath 'cmd.exe' -ArgumentList '/s', '/c', $command -NoNewWindow -PassThru
		# Без звернення до Handle одразу після запуску PowerShell 5 потім не віддає ExitCode.
		$null = $process.Handle
	}
	finally { $env:APPDATA = $saved }
	return @{ Process = $process; Log = $log; Clock = [Diagnostics.Stopwatch]::StartNew() }
}

function Wait-Logged($run) {
	$run.Process.WaitForExit()
	$run.Clock.Stop()
	return @{ Lines = @(Get-Content -Encoding UTF8 $run.Log); Code = $run.Process.ExitCode; Log = $run.Log; Time = $run.Clock.Elapsed }
}

function Add-Result([string]$name, [bool]$ok, [string]$detail, [TimeSpan]$time) {
	$results.Add([pscustomobject]@{ Крок = $name; Результат = $(if ($ok) { 'OK' } else { 'ВПАЛО' }); Секунд = [int]$time.TotalSeconds; Деталі = $detail })
	$color = if ($ok) { 'Green' } else { 'Red' }
	Write-Host ("{0,-28} {1} {2,4} с  {3}" -f $name, $(if ($ok) { 'OK   ' } else { 'ВПАЛО' }), [int]$time.TotalSeconds, $detail) -ForegroundColor $color
}

# 1. Збірка
$sw = [Diagnostics.Stopwatch]::StartNew()
$r = Invoke-Logged 'build' 'dotnet' @('build', 'kingdom_of_cossacks.csproj', '-nologo', '-clp:NoSummary')
$warnings = @($r.Lines | Select-String ': warning ' | ForEach-Object { $_.Line } | Sort-Object -Unique)
$errors = @($r.Lines | Select-String ': error ' | ForEach-Object { $_.Line } | Sort-Object -Unique)
Add-Result 'Збірка' ($r.Code -eq 0 -and $warnings.Count -eq 0) "помилок $($errors.Count), попереджень $($warnings.Count)" $sw.Elapsed
if ($r.Code -ne 0) { $errors | Select-Object -First 10 | Write-Host; exit 1 }
$warnings | Select-Object -First 10 | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }

# 2. Формат коду (.editorconfig)
$self = [Diagnostics.Process]::GetCurrentProcess()
$self.PriorityClass = 'BelowNormal'
try { $format = Start-Logged 'format' 'dotnet' @('format', 'kingdom_of_cossacks.csproj', '--verify-no-changes', '--no-restore') }
finally { $self.PriorityClass = 'Normal' }

# 3. Імпорт ресурсів Godot
$sw.Restart()
$r = Invoke-Logged 'import' $env:GODOT_BIN @('--headless', '--path', '.', '--import')
# Android-плагін редактора в режимі --import завжди скаржиться на ще не завантажені налаштування — це не про наш проєкт.
$importErrors = @($r.Lines | Select-String '^(ERROR|SCRIPT ERROR):' | Where-Object { $_.Line -notmatch 'EditorSettings not instantiated yet' } | ForEach-Object { $_.Line })
Add-Result 'Імпорт ресурсів' ($importErrors.Count -eq 0) $(if ($importErrors) { $importErrors[0] } else { '' }) $sw.Elapsed

# 4. Переклади
$sw.Restart()
$r = Invoke-Logged 'locale' 'python' @('-E', '-P', 'tools/locale/update_po.py', '--check')
Add-Result 'Переклади' ($r.Code -eq 0) $(if ($r.Code -eq 0) { '' } else { 'locale/*.po застаріли — запусти python -E -P tools/locale/update_po.py' }) $sw.Elapsed

# 5. Юніт-тести gdUnit4Net
# --blame-hang-timeout: якщо Godot у тестах зависне, крок впаде за 2 хв, а не чекатиме вічно (таке буває).
$tests = Start-Logged 'tests' 'dotnet' @('test', 'kingdom_of_cossacks.csproj', '--no-build', '--settings', '.runsettings', '--blame-hang-timeout', '120s')
$wait = [Diagnostics.Stopwatch]::StartNew()
$runnerQuery = "Name LIKE 'Godot%' AND CommandLine LIKE '%GdUnit4TestRunnerScene%' AND CreationDate > '$([Management.ManagementDateTimeConverter]::ToDmtfDateTime((Get-Date)))'"
while (-not $tests.Process.HasExited -and $wait.Elapsed.TotalSeconds -lt 120 -and -not (Get-CimInstance Win32_Process -Filter $runnerQuery)) {
	Start-Sleep -Milliseconds 500
}
if (-not $tests.Process.HasExited) { Start-Sleep -Seconds 5 }

# 6. Сценарії в Godot без вікна. Зерно фіксоване, щоб карта й бої були однакові щоразу
$scenarios = [System.Collections.Generic.List[object]]::new()
if (-not $Quick) {
	$missions = Select-String -Path 'data/campaign/campaign.json' -Pattern '^\s*"id":\s*"([a-z_]+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value }
	foreach ($id in $missions) {
		$scenarios.Add(@{ Name = "Місія $id"; Scene = 'res://scenes/game.tscn'; Args = "--autotest --mission=$id"; Frames = 120000; Expect = '\[місія\]|\[вердикт\]' })
	}
}
# Економіка
$scenarios.Add(@{ Name = 'Економіка'; Scene = 'res://scenes/game.tscn'; Args = '--autotest --seed=1648 --classic-map'; Frames = 120000; Expect = '\[вердикт\] пройшло' })
# Військо
$scenarios.Add(@{ Name = 'Військо'; Scene = 'res://scenes/game.tscn'; Args = '--autotest --military --seed=1648 --friendly-fire=off'; Frames = 120000; Expect = '\[вердикт\] пройшло' })
# Мережева гра
$scenarios.Add(@{ Name = 'Економіка через мережу'; Scene = 'res://scenes/game.tscn'; Args = '--autotest --seed=1648 --classic-map --net-loopback'; Frames = 120000; Expect = '\[вердикт\] пройшло' })
# Детермінізм
$hashArgs = '--rivals=2 --seed=7 --sim-hash=3000'
$hashTicks = 36000
$scenarios.Add(@{ Name = 'Детермінізм, 1 такт/кадр'; Scene = 'res://scenes/game.tscn'; Args = $hashArgs; Frames = $hashTicks + 60; Fps = 60; Expect = '\[хеш\]' })
$scenarios.Add(@{ Name = 'Детермінізм, 3 такти/кадр'; Scene = 'res://scenes/game.tscn'; Args = $hashArgs; Frames = $hashTicks / 3 + 20; Fps = 20; Expect = '\[хеш\]' })
$testMaps = Select-String -Path 'data/test_maps/test_maps.json' -Pattern '^\s*"id":\s*"([a-z_]+)"' | ForEach-Object { $_.Matches[0].Groups[1].Value }
foreach ($id in $testMaps) {
	$scenarios.Add(@{ Name = "Тест-карта $id"; Scene = 'res://scenes/game.tscn'; Args = "--autotest --testmap=$id"; Frames = 60000; Expect = "\[тест-карта\] ${id}: пройшло" })
}
$scenarios.Add(@{ Name = 'Сенсорне керування'; Scene = 'res://scenes/battle_prototype.tscn'; Args = '--touch --touch-test'; Frames = 3000; Expect = 'постріл після відпускання: OK' })
$scenarios.Add(@{ Name = 'Головне меню'; Scene = 'res://scenes/main_menu.tscn'; Args = ''; Frames = 120; Expect = '' })
$scenarios.Add(@{ Name = 'Карта кампанії'; Scene = 'res://scenes/campaign_map.tscn'; Args = ''; Frames = 120; Expect = '' })

function Complete-Scenario($s, $run) {
	$r = Wait-Logged $run
	$problems = @()
	$errorLines = @($r.Lines | Select-String '^(ERROR|SCRIPT ERROR|USER ERROR):|Unhandled exception' | ForEach-Object { $_.Line })
	if ($errorLines.Count -gt 0) { $problems += "помилок у лозі: $($errorLines.Count) ($($errorLines[0]))" }
	if ($s.Expect -and -not ($r.Lines | Select-String $s.Expect)) {
		$verdict = ($r.Lines | Select-String '\[вердикт\]|\[тест-карта\]|ПОМИЛКА' | Select-Object -First 1).Line
		$problems += $(if ($verdict) { $verdict } else { "немає маркера '$($s.Expect)'" })
	}
	if ($r.Code -ne 0 -and $problems.Count -eq 0) { $problems += "код виходу $($r.Code)" }
	$detail = $(if ($problems) { $problems -join '; ' } else { ($r.Lines | Select-String '\[вердикт\]|\[місія\]|\[тест-карта\]' | Select-Object -Last 1).Line })
	Add-Result $s.Name ($problems.Count -eq 0) "$detail".Trim() $r.Time
	return $r
}

# Найдовші - першими, щоб наприкінці не чекати одного довгого.
$queue = [System.Collections.Generic.Queue[object]]::new($scenarios)
$running = [System.Collections.Generic.List[object]]::new()
$hashLogs = @{}
while ($queue.Count -gt 0 -or $running.Count -gt 0) {
	while ($queue.Count -gt 0 -and $running.Count -lt $Jobs) {
		$s = $queue.Dequeue()
		$fps = $(if ($s.Fps) { $s.Fps } else { 60 })
		$arguments = @('--headless', '--path', '.', '--fixed-fps', $fps, '--quit-after', $s.Frames, $s.Scene)
		if ($s.Args) { $arguments += @('--') + ($s.Args -split ' ') }
		$logName = 'scenario-' + ($s.Name -replace '[^\w]+', '_')
		$running.Add(@{ Scenario = $s; Run = (Start-Logged $logName $env:GODOT_BIN $arguments (Join-Path $userRoot $logName)) })
	}
	$done = @($running | Where-Object { $_.Run.Process.HasExited })
	if ($done.Count -eq 0) { Start-Sleep -Milliseconds 200; continue }
	foreach ($item in $done) {
		$running.Remove($item) | Out-Null
		$r = Complete-Scenario $item.Scenario $item.Run
		if ($item.Scenario.Fps) { $hashLogs[$item.Scenario.Fps] = $r.Lines }
	}
}

# Обидва запуски мусять дати ті самі суми на тих самих тактах, і їх має бути стільки, скільки тактів пройшло.
$sw.Restart()
$hashes = @{}
foreach ($fps in 60, 20) { $hashes[$fps] = @($hashLogs[$fps] | Where-Object { $_ -match '^\[хеш\] ' }) }
$expected = [int]($hashTicks / 3000)
$firstDiff = for ($i = 0; $i -lt [Math]::Min($hashes[60].Count, $hashes[20].Count); $i++) { if ($hashes[60][$i] -ne $hashes[20][$i]) { $i; break } }
$hashOk = $hashes[60].Count -eq $expected -and $hashes[20].Count -eq $expected -and $null -eq $firstDiff
$hashDetail = $(if ($null -ne $firstDiff) { "розійшлося: $($hashes[60][$firstDiff]) ≠ $($hashes[20][$firstDiff])" }
	elseif (-not $hashOk) { "сум $($hashes[60].Count) і $($hashes[20].Count), а мало бути по $expected" }
	else { "$expected сум збіглися" })
Add-Result 'Детермінізм' $hashOk $hashDetail $sw.Elapsed

$r = Wait-Logged $tests
$summary = ($r.Lines | Select-String 'Passed!|Failed!' | Select-Object -Last 1).Line
Add-Result 'Юніт-тести' ($r.Code -eq 0) "$summary".Trim() $r.Time
if ($r.Code -ne 0) { $r.Lines | Select-String 'Failed |Expecting|but is|Aborting' | Select-Object -First 15 | ForEach-Object { Write-Host "  $($_.Line)" -ForegroundColor Red } }

$r = Wait-Logged $format
Add-Result 'Формат коду' ($r.Code -eq 0) $(if ($r.Code -eq 0) { '' } else { "розходжень: $(@($r.Lines | Select-String 'error').Count) — запусти dotnet format kingdom_of_cossacks.csproj" }) $r.Time

# 7. Знімки екрана у вікні
if ($Screenshots) {
	$shots = Join-Path $logDir 'shots'
	New-Item -ItemType Directory -Force $shots | Out-Null
	$snaps = @(
		@{ Name = 'menu_phone'; Engine = @(); Scene = 'res://scenes/main_menu.tscn'; Args = "--phone --snap=$shots/menu_phone.png" },
		@{ Name = 'campaign_phone'; Engine = @(); Scene = 'res://scenes/campaign_map.tscn'; Args = "--phone --snap=$shots/campaign_phone.png" },
		@{ Name = 'crowded_phone'; Engine = @(); Scene = 'res://scenes/game.tscn'; Args = "--phone --autotest --testmap=crowded --screenshot=$shots/crowded_phone --screenshot-after=6" },
		@{ Name = 'crowded_pc'; Engine = @('--resolution', '1280x720'); Scene = 'res://scenes/game.tscn'; Args = "--autotest --testmap=crowded --screenshot=$shots/crowded_pc --screenshot-after=6" }
	)
	foreach ($s in $snaps) {
		$sw.Restart()
		$arguments = @('--path', '.') + $s.Engine + @($s.Scene, '--') + ($s.Args -split ' ')
		$r = Invoke-Logged "shot-$($s.Name)" $env:GODOT_BIN $arguments
		$saved = @($r.Lines | Select-String '\[(snap|screenshot)\] .*: (Ok|0)$').Count
		Add-Result "Знімок $($s.Name)" ($saved -gt 0) "build/check/shots" $sw.Elapsed
	}
}

$failed = @($results | Where-Object { $_.Результат -ne 'OK' }).Count
$minutes = '{0}:{1:00}' -f [int][Math]::Floor($total.Elapsed.TotalMinutes), $total.Elapsed.Seconds
Write-Host ''
if ($failed -eq 0) { Write-Host "Усе гаразд: $($results.Count) кроків за $minutes." -ForegroundColor Green }
else {
	# Копія логів
	$keep = Join-Path $root 'build/check-last-failure'
	if (Test-Path $keep) { Remove-Item -Recurse -Force $keep }
	Copy-Item -Recurse $logDir $keep
	$results | Where-Object { $_.Результат -ne 'OK' } | ForEach-Object { "$($_.Крок): $($_.Деталі)" } | Out-File -Encoding utf8 (Join-Path $keep 'failed.txt')
	Write-Host "Впало кроків: $failed з $($results.Count) за $minutes. Логи — у build/check/, копія — у build/check-last-failure/." -ForegroundColor Red
}
exit $failed
