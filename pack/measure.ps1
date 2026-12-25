#requires -Version 7
<#
.SYNOPSIS
  Smoke-тест ресурсов (задача 13 docs/ROADMAP.md, бюджет АДР-004): запускает опубликованную оболочку, ждёт простой,
  меряет CPU и память оболочки и её супервизора за окно замера.

.DESCRIPTION
  1. Start-Process rharness.exe (каталог публикации по умолчанию — artifacts/rharness/win-x64); супервизор оболочка
     сама спавнит как потомка — находим его по ParentProcessId.
  2. Ждём -IdleSeconds (по умолчанию 30), чтобы старт, подключение и GC стихли.
  3. За -SampleSeconds (по умолчанию 10) берём дельту TotalProcessorTime → % одного ядра и всех ядер; выводим
     и само CPU-время в мс: «0 %» по счётчику может означать 15 мс тика таймера. Окна идут подряд (-Windows, по
     умолчанию 3) — видно, стихает ли остаток к концу простоя; бюджет проверяется по последнему окну.
  4. Память: рабочий набор (WorkingSet64, как в Process Explorer) и private bytes (commit). Диспетчер задач показывает
     private working set — между этими двумя числами.
  5. Бюджет: десктоп ≤150 МБ / CPU в простое ≈0 (порог -CpuBudgetPercent, по умолчанию 0.1 % ядра), супервизор ≤50 МБ.
     Не в бюджете → код выхода 1.

.EXAMPLE
  pwsh pack/measure.ps1
  pwsh pack/measure.ps1 -IdleSeconds 60 -SampleSeconds 10
#>
param(
  [string]$Exe = 'artifacts/rharness/win-x64/rharness.exe',
  [int]$IdleSeconds = 30,
  [int]$SampleSeconds = 10,
  [int]$Windows = 3,
  [double]$CpuBudgetPercent = 0.1,
  [double]$DesktopBudgetMB = 150,
  [double]$SupervisorBudgetMB = 50
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
if (-not [IO.Path]::IsPathRooted($Exe)) { $Exe = Join-Path $repo $Exe }
if (-not (Test-Path $Exe)) { throw "нет $Exe — собери через pwsh pack/pack.ps1" }

$shell = Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe -Parent) -PassThru
$supervisorId = $null
try {
  Write-Host "► запущен $(Split-Path $Exe -Leaf) (PID $($shell.Id)); простой $IdleSeconds с"
  Start-Sleep -Seconds $IdleSeconds

  $children = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($shell.Id)" -ErrorAction SilentlyContinue)
  $supervisorId = $children | Where-Object { $_.Name -eq 'rharness-supervisor.exe' } |
    Select-Object -ExpandProperty ProcessId | Select-Object -First 1
  $targets = [System.Collections.Generic.List[object]]::new()
  $targets.Add([pscustomobject]@{ Label = 'rharness (оболочка)'; Id = $shell.Id })
  if ($supervisorId) { $targets.Add([pscustomobject]@{ Label = 'rharness-supervisor'; Id = $supervisorId }) }

  # окна замера подряд: видно, стихает ли остаток CPU к концу простоя; бюджет проверяем по последнему окну
  $cores = [Environment]::ProcessorCount
  $rows = $null
  foreach ($window in 1..$Windows) {
    $before = @{}
    foreach ($t in $targets) { $before[$t.Id] = (Get-Process -Id $t.Id).TotalProcessorTime.TotalMilliseconds }
    Start-Sleep -Seconds $SampleSeconds
    $rows = foreach ($t in $targets) {
      $p = Get-Process -Id $t.Id
      $cpuMs = $p.TotalProcessorTime.TotalMilliseconds - $before[$t.Id]
      [pscustomobject]@{
        Процесс  = $t.Label
        'CPU мс за окно' = [math]::Round($cpuMs, 0)
        '% ядра' = [math]::Round($cpuMs / ($SampleSeconds * 1000) * 100, 3)
        '% все ядра' = [math]::Round($cpuMs / ($SampleSeconds * 1000) * 100 / $cores, 3)
        'WS МБ' = [math]::Round($p.WorkingSet64 / 1MB, 1)
        'Private МБ' = [math]::Round($p.PrivateMemorySize64 / 1MB, 1)
      }
    }
    Write-Host "— окно $window из $Windows (простой $IdleSeconds с + $($SampleSeconds * ($window - 1)) с)"
    $rows | Format-Table -Property Процесс, 'CPU мс за окно', '% ядра', '% все ядра', 'WS МБ', 'Private МБ' -AutoSize | Out-String | Write-Host
  }

  $desktop = $rows | Where-Object { $_.Процесс -like 'rharness (*' }
  $supervisor = $rows | Where-Object { $_.Процесс -eq 'rharness-supervisor' }
  $ok = $true
  if ($desktop.'WS МБ' -gt $DesktopBudgetMB) { $ok = $false; Write-Host "✗ оболочка: $($desktop.'WS МБ') МБ > $DesktopBudgetMB МБ (АДР-004)" }
  if ($desktop.'% ядра' -gt $CpuBudgetPercent) { $ok = $false; Write-Host "✗ оболочка: CPU $($desktop.'% ядра') % ядра в простое > $CpuBudgetPercent % (последнее окно)" }
  if ($supervisor -and $supervisor.'WS МБ' -gt $SupervisorBudgetMB) { $ok = $false; Write-Host "✗ супервизор: $($supervisor.'WS МБ') МБ > $SupervisorBudgetMB МБ" }
  if ($ok) { Write-Host "✓ бюджет АДР-004 держится (простой $IdleSeconds с, окна $Windows × $SampleSeconds с, ядер $cores)" }
  else { exit 1 }
}
finally {
  $cleanup = @($shell)
  if ($supervisorId) { $cleanup += Get-Process -Id $supervisorId -ErrorAction SilentlyContinue }
  foreach ($p in $cleanup) {
    if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
  }
}
