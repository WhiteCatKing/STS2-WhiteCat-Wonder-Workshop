[CmdletBinding()]
param(
    [ValidateRange(1, 1000000)][int]$Tail = 250,
    [switch]$All,
    [switch]$Follow,
    [switch]$Previous
)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:APPDATA 'SlayTheSpire2\logs'
$path = Join-Path $dir 'godot.log'
if ($Previous) {
    $last = Get-ChildItem -LiteralPath $dir -File -Filter 'godot*.log' |
        Where-Object Name -ne 'godot.log' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (!$last) { throw '没有找到上一轮日志。' }
    $path = $last.FullName
}
Write-Host $path
Get-Content -LiteralPath $path -Encoding UTF8 -Tail $Tail -Wait:$Follow |
    Where-Object { $All -or $_ -match 'OppressiveCombatUI|白猫的奇幻工坊|压迫感战斗UI|ERROR|Exception|desync|checksum mismatch' }
