# Pulls the x64 VC++ runtime DLLs out of vc_redist.x64.exe without installing anything (no admin):
# carves every cabinet out of the bundle (and out of what those hold), expands them with expand.exe
# and keeps the x64 DLLs by their version-info file name.
param([string]$Exe, [string]$Out)
$ErrorActionPreference = 'Stop'
$work = Join-Path $env:RUNNER_TEMP 'vccarve'
New-Item -ItemType Directory -Force $work, $Out | Out-Null
$queue = New-Object System.Collections.Queue
$queue.Enqueue($Exe)
$n = 0
while ($queue.Count -gt 0 -and $n -lt 50) {
  $f = $queue.Dequeue()
  $b = [IO.File]::ReadAllBytes($f)
  $text = [Text.Encoding]::GetEncoding(28591).GetString($b)
  $i = -1
  while (($i = $text.IndexOf('MSCF', $i + 1, [StringComparison]::Ordinal)) -ge 0 -and $i -lt $b.Length - 36) {
    if ([BitConverter]::ToUInt32($b, $i+4) -ne 0 -or $b[$i+24] -ne 3 -or $b[$i+25] -ne 1) { continue }
    $size = [BitConverter]::ToUInt32($b, $i+8)
    if ($size -lt 36 -or $i + $size -gt $b.Length) { continue }
    $n++
    $cab = Join-Path $work "c$n.cab"; $dst = Join-Path $work "x$n"
    $seg = New-Object byte[] $size; [Array]::Copy($b, $i, $seg, 0, $size); [IO.File]::WriteAllBytes($cab, $seg)
    New-Item -ItemType Directory -Force $dst | Out-Null
    & expand.exe $cab -F:* $dst | Out-Null
    Write-Host "cab $n at $i ($size bytes) from $(Split-Path $f -Leaf): $((Get-ChildItem $dst -File).Count) files"
    Get-ChildItem $dst -File | ForEach-Object { $queue.Enqueue($_.FullName) }
    $i += $size - 1
  }
}
$want = 'vcruntime140.dll','vcruntime140_1.dll','msvcp140.dll','msvcp140_1.dll','msvcp140_2.dll','concrt140.dll'
Get-ChildItem $work -Recurse -File | ForEach-Object {
  $name = $_.VersionInfo.OriginalFilename
  if (-not $name -or $want -notcontains $name.ToLower()) { return }
  $fs = [IO.File]::OpenRead($_.FullName); $br = New-Object IO.BinaryReader $fs
  $fs.Position = 0x3C; $pe = $br.ReadInt32(); $fs.Position = $pe + 4; $machine = $br.ReadUInt16(); $fs.Close()
  if ($machine -ne 0x8664) { return }
  Copy-Item $_.FullName (Join-Path $Out $name.ToLower()) -Force
}
Get-ChildItem $Out | ForEach-Object { Write-Host "  runtime: $($_.Name) $($_.VersionInfo.FileVersion) $($_.Length)" }
if (-not (Test-Path (Join-Path $Out 'vcruntime140_1.dll'))) { throw "vcruntime140_1.dll not found in the redist" }
