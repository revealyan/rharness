#requires -Version 7
<#
.SYNOPSIS
  Упаковка rharness (задача 12 docs/ROADMAP.md): self-contained win-x64 zip с rharness.exe + rharness-supervisor.exe.

.DESCRIPTION
  1. dotnet publish обоих приложений (-c Release -r win-x64 --self-contained true) в один каталог artifacts/rharness/win-x64/.
     Общие файлы двух публикаций (рантайм .NET, Rharness.Protocol.dll) байт-в-байт одинаковы — второй publish их лишь
     перезаписывает тем же содержимым; уникальные имена не пересекаются (проверено хэшами, 189 общих / 0 различных).
  2. Версия — из handshake опубликованного rharness-supervisor.exe (SupervisorInfo.Version → supervisorVersion);
     заодно это проверка, что self-contained exe запускается. Расхождение с файловой версией — предупреждение.
  3. README.txt (pack/README.txt, {{version}} → версия) кладётся в каталог и в zip.
  4. zip artifacts/rharness-<версия>-win-x64.zip с одной папкой rharness-<версия>-win-x64/ внутри.

  ReadyToRun включён по умолчанию (замеры 2026-12-25, Release): до окна 1,05 с вместо 1,65 с; цена — publish +8 с
  и +14 МБ на диске. -NoReadyToRun — выключить (нужен без сети, если пакета crossgen2 ещё нет в кэше NuGet).
  Нужен PowerShell 7 (pwsh): файл в UTF-8 без BOM, Windows PowerShell 5.1 читает его в ANSI и ломает кириллицу.

.EXAMPLE
  pwsh pack/pack.ps1
.EXAMPLE
  pwsh pack/pack.ps1 -NoReadyToRun
#>
param(
  [switch]$NoReadyToRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$outDir = Join-Path $repo 'artifacts/rharness/win-x64'

$publishArgs = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true')
if (-not $NoReadyToRun) { $publishArgs += '-p:PublishReadyToRun=true' }

function Publish-App([string]$Project, [string]$Label) {
  Write-Host "► dotnet publish: $Label ($Project)"
  $project = Join-Path $repo "src/$Project/$Project.csproj"
  dotnet publish $project @publishArgs -o $outDir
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

function New-Zip([string]$Source, [string]$ZipPath, [string]$TopFolder) {
  if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
  $archive = [IO.Compression.ZipFile]::Open($ZipPath, 'Create')
  try {
    Get-ChildItem $Source -Recurse -File | ForEach-Object {
      $entry = $TopFolder + '/' + $_.FullName.Substring($Source.Length + 1).Replace('\', '/')
      [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $entry, 'Optimal') | Out-Null
    }
  }
  finally { $archive.Dispose() }
}

# --- 1. publish ---------------------------------------------------------------------------------------------
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'dotnet SDK не найден в PATH' }
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item $outDir -ItemType Directory -Force | Out-Null
Publish-App 'Rharness.Supervisor' 'супервизор'
Publish-App 'Rharness.Desktop' 'оболочка'

# --- 2. версия -----------------------------------------------------------------------------------------------
$version = Get-SupervisorVersion (Join-Path $outDir 'rharness-supervisor.exe')
$fileVersion = (Get-Item (Join-Path $outDir 'rharness.dll')).VersionInfo.ProductVersion.Split('+')[0]
if ($fileVersion -ne $version) {
  Write-Warning "Файловая версия rharness.dll ($fileVersion) и SupervisorInfo.Version ($version) расходятся; в имени zip — $version."
}
Write-Host "► версия $version (handshake супервизора)"

# --- 3. README.txt -------------------------------------------------------------------------------------------
$readme = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'README.txt')
[IO.File]::WriteAllText((Join-Path $outDir 'README.txt'), $readme.Replace('{{version}}', $version), [Text.UTF8Encoding]::new($false))

# --- 4. zip --------------------------------------------------------------------------------------------------
$topFolder = "rharness-$version-win-x64"
$zipPath = Join-Path $repo "artifacts/$topFolder.zip"
New-Zip $outDir $zipPath $topFolder

# --- итоги ---------------------------------------------------------------------------------------------------
$files = Get-ChildItem $outDir -Recurse -File
$dirMB = [math]::Round(($files | Measure-Object Length -Sum).Sum / 1MB, 1)
$zipMB = [math]::Round((Get-Item $zipPath).Length / 1MB, 1)
$check = [IO.Compression.ZipFile]::OpenRead($zipPath)
try { $zipFiles = $check.Entries.Count } finally { $check.Dispose() }
Write-Host ''
Write-Host "Готово: $zipPath"
Write-Host "  версия $version, файлов $zipFiles, на диске $dirMB МБ, zip $zipMB МБ, ReadyToRun: $(-not $NoReadyToRun)"
Write-Host "  каталог публикации: $outDir"
