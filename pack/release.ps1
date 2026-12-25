#requires -Version 7
<#
.SYNOPSIS
  Релиз rharness установщиком Velopack (задача 15 docs/ROADMAP.md): Setup.exe, полный пакет, дельты, RELEASES, releases.win.json, assets.win.json.

.DESCRIPTION
  1. vpk — локальный tool из .config/dotnet-tools.json (dotnet tool restore); версия tool = версии пакета Velopack (рекомендация Velopack).
  2. dotnet publish обоих приложений в один каталог (-c Release -r win-x64 --self-contained true, как pack/pack.ps1) + README.txt —
     если не задан -PackDir (CI передаёт каталог после pack.ps1, чтобы не публиковать дважды).
  3. Версия — из handshake опубликованного rharness-supervisor.exe (SupervisorInfo.Version → supervisorVersion); Velopack понимает
     только semver2 из трёх частей (0.1.0), четырёхчастные версии (0.1.0.0) отвергает.
  4. vpk pack --packId rharness --packVersion <версия> --packDir <каталог> --mainExe rharness.exe --packTitle rharness --outputDir <каталог>
     --shortcuts StartMenuRoot --noPortable:
       • ставится в %LOCALAPPDATA%\rharness\ (id rharness), ярлык в «Пуске»; на рабочий стол — -Shortcuts Desktop,StartMenuRoot;
       • --icon: Assets/rharness.ico оболочки (дизайн-волна, п.9 — тёмный скруглённый квадрат с «r»), его же получает Setup.exe и ярлык;
       • дельта: если в -ReleaseDir уже лежит предыдущий полный пакет, vpk соберёт <id>-<версия>-delta.nupkg; -NoDelta — выключить;
         -FetchPrevious — сначала подтянуть предыдущий релиз с GitHub (vpk download github) — так в CI получаются дельты;
       • portable-zip не собираем (не способ распространения; zip для ручной установки делает pack/pack.ps1).
  Артефакты выкладываются в релиз GitHub целиком (маска artifacts/velopack/*) — UpdateManager читает releases.win.json оттуда.
  Нужен PowerShell 7 (pwsh): файл в UTF-8 без BOM, Windows PowerShell 5.1 читает его в ANSI и ломает кириллицу.

.EXAMPLE
  pwsh pack/release.ps1
.EXAMPLE
  pwsh pack/release.ps1 -PackDir artifacts/rharness/win-x64
.EXAMPLE
  pwsh pack/release.ps1 -Shortcuts Desktop,StartMenuRoot
.EXAMPLE
  pwsh pack/release.ps1 -PackDir artifacts/rharness/win-x64 -FetchPrevious   # CI: дельта от предыдущего релиза GitHub
#>
param(
  [string]$PackDir,
  [string]$ReleaseDir = 'artifacts/velopack',
  [string]$Shortcuts = 'StartMenuRoot',
  [switch]$NoReadyToRun,
  [switch]$NoDelta,
  [switch]$FetchPrevious
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$packId = 'rharness'

function Resolve-RepoPath([string]$Path) {
  if ([IO.Path]::IsPathRooted($Path)) { return $Path }
  return Join-Path $repo $Path
}

function Publish-App([string]$Project, [string]$Label, [string]$OutDir, [string[]]$PublishArgs) {
  Write-Host "► dotnet publish: $Label ($Project)"
  $project = Join-Path $repo "src/$Project/$Project.csproj"
  dotnet publish $project @PublishArgs -o $OutDir
  if ($LASTEXITCODE -ne 0) { throw "dotnet publish ($Label) завершился с кодом $LASTEXITCODE" }
}

function Get-SupervisorVersion([string]$Exe) {
  # Тот же запрос, что делает оболочка (docs/protocol.md, раздел 2); в stdout — строка JSON, в stderr — строка лога.
  $request = '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"1","clientInfo":{"name":"pack","version":"0"}}}'
  $lines = $request | & $Exe 2>$null | Out-String -Stream
  $json = $lines | Where-Object { $_.TrimStart().StartsWith('{') } | Select-Object -Last 1
  if (-not $json) { throw "rharness-supervisor.exe не ответил на initialize (exe запускается?)" }
  return ($json | ConvertFrom-Json).result.supervisorVersion
}

# --- 0. vpk ---------------------------------------------------------------------------------------------------
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'dotnet SDK не найден в PATH' }
dotnet tool restore
if ($LASTEXITCODE -ne 0) { throw "dotnet tool restore завершился с кодом $LASTEXITCODE (нет .config/dotnet-tools.json?)" }

# --- 1. publish ---------------------------------------------------------------------------------------------
$ReleaseDir = Resolve-RepoPath $ReleaseDir
if (-not $PackDir) {
  $PackDir = Join-Path $repo 'artifacts/rharness/win-x64'
  $publishArgs = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true')
  if (-not $NoReadyToRun) { $publishArgs += '-p:PublishReadyToRun=true' }
  if (Test-Path $PackDir) { Remove-Item $PackDir -Recurse -Force }
  New-Item $PackDir -ItemType Directory -Force | Out-Null
  Publish-App 'Rharness.Supervisor' 'супервизор' $PackDir $publishArgs
  Publish-App 'Rharness.Desktop' 'оболочка' $PackDir $publishArgs
}
else {
  $PackDir = Resolve-RepoPath $PackDir
  if (-not (Test-Path (Join-Path $PackDir 'rharness.exe'))) { throw "В -PackDir нет rharness.exe: $PackDir" }
}
$version = Get-SupervisorVersion (Join-Path $PackDir 'rharness-supervisor.exe')
if ($version -notmatch '^\d+\.\d+\.\d+([-+][0-9A-Za-z.-]+)?$') { throw "Версия «$version» не semver2 (нужно 0.1.0) — Velopack её отвергнет." }
$readme = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'README.txt')
[IO.File]::WriteAllText((Join-Path $PackDir 'README.txt'), $readme.Replace('{{version}}', $version), [Text.UTF8Encoding]::new($false))
Write-Host "► версия $version (handshake супервизора), каталог публикации: $PackDir"

# --- 2. предыдущий релиз (для дельты) -------------------------------------------------------------------------
# vpk делает дельту от полного пакета, лежащего в -ReleaseDir. В CI каталог пустой — подтягиваем последний релиз GitHub
# (vpk download github; публичный репозиторий, токен не нужен). Первого релиза ещё нет — предупреждение, не ошибка.
New-Item $ReleaseDir -ItemType Directory -Force | Out-Null
if ($FetchPrevious -and -not $NoDelta) {
  Write-Host "► vpk download github: предыдущий релиз в $ReleaseDir (для дельты)"
  dotnet vpk download github --repoUrl https://github.com/revealyan/rharness --outputDir $ReleaseDir --legacyConsole --yes --skip-updates
  if ($LASTEXITCODE -ne 0) { Write-Warning "vpk download github завершился с кодом $LASTEXITCODE — дельты не будет, полный пакет соберётся." }
}

# --- 3. vpk pack ---------------------------------------------------------------------------------------------
$icon = Join-Path $repo 'src/Rharness.Desktop/Assets/rharness.ico'
if (-not (Test-Path $icon)) { throw "Иконка не найдена: $icon" }
$vpkArgs = @('vpk', 'pack', '--packId', $packId, '--packVersion', $version, '--packDir', $PackDir, '--mainExe', 'rharness.exe',
  '--packTitle', 'rharness', '--packAuthors', 'rharness', '--outputDir', $ReleaseDir, '--shortcuts', $Shortcuts, '--icon', $icon,
  '--noPortable', '--legacyConsole', '--yes', '--skip-updates')
if ($NoDelta) { $vpkArgs += @('--delta', 'None') }
Write-Host "► dotnet $($vpkArgs -join ' ')"
dotnet @vpkArgs
if ($LASTEXITCODE -ne 0) { throw "vpk pack завершился с кодом $LASTEXITCODE" }

# --- итоги ---------------------------------------------------------------------------------------------------
$files = Get-ChildItem $ReleaseDir -File | Sort-Object LastWriteTime -Descending
$totalMB = [math]::Round(($files | Measure-Object Length -Sum).Sum / 1MB, 1)
Write-Host ''
Write-Host "Готово: $ReleaseDir (файлов $($files.Count), $totalMB МБ)"
$files | ForEach-Object { Write-Host ("  {0,10:N1} МБ  {1}" -f ($_.Length / 1MB), $_.Name) }
Write-Host "  дельты: $(if ($NoDelta) { 'выключены' } else { 'если в каталоге был предыдущий полный пакет' }); ярлыки: $Shortcuts"
