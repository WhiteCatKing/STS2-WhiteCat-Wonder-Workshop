#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(\.\d+)?$')][string]$Version,
    [string]$GameDir = $env:STS2_GAME_DIR,
    [string]$ModsDir
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
# 项目名和本地分发名可以变更，游戏安装目录和运行文件名跟随原 Mod ID。
$id = 'OppressiveCombatUI'
$project = 'WhiteCatWonderWorkshop'
$packageName = '白猫的奇幻工坊'
if (!$GameDir) { $GameDir = 'D:\steam\steamapps\common\Slay the Spire 2' }
if (!$ModsDir) { $ModsDir = Join-Path $GameDir 'mods' }
if (!(Test-Path -LiteralPath (Join-Path $GameDir 'data_sts2_windows_x86_64\sts2.dll') -PathType Leaf)) {
    throw '找不到游戏程序集，请检查 STS2_GAME_DIR。'
}
if (!(Test-Path -LiteralPath $ModsDir -PathType Container)) { throw "找不到 mods 目录 $ModsDir" }
$mods = (Get-Item -LiteralPath $ModsDir).FullName
if ($mods -eq $root) { throw '部署目录不能是仓库根目录。' }
if (!(Get-ChildItem -LiteralPath "$root\src\Modules" -File -Recurse -Filter 'Module.cs')) {
    throw '还没有 UI 模块，跳过打包和部署。'
}
if (Get-Process -Name SlayTheSpire2 -ErrorAction SilentlyContinue) {
    throw '请先退出游戏再部署，以免文件被占用。'
}
$manifest = Get-Content -LiteralPath "$root\packaging\$project.template.json" -Encoding UTF8 -Raw | ConvertFrom-Json
if ($manifest.id -cne $id -or $manifest.affects_gameplay -isnot [bool] -or $manifest.affects_gameplay -or
    $manifest.has_pck -ne $false -or $manifest.has_dll -ne $true) {
    throw '清单与纯本地 UI 的 DLL 打包规则不符。'
}
$manifest.version = $Version
$packageDir = Join-Path $root $packageName
if (Test-Path -LiteralPath $packageDir) {
    $folder = Get-Item -LiteralPath $packageDir -Force
    if (!$folder.PSIsContainer -or ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "成品路径不是普通目录 $packageDir"
    }
}
$targets = @((Join-Path $packageDir $id), (Join-Path $mods $id))
$zip = Join-Path $root "$packageName-v$Version.zip"
$names = @("$id.json", "$id.dll")
foreach ($dir in $targets) {
    if (!(Test-Path -LiteralPath $dir)) { continue }
    $item = Get-Item -LiteralPath $dir -Force
    if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "目标不是普通目录 $dir" }
    $files = @(Get-ChildItem -LiteralPath $dir -Force)
    if (!$files.Count) { continue }
    $existing = Get-Content -LiteralPath "$dir\$id.json" -Encoding UTF8 -Raw | ConvertFrom-Json
    if ($existing.id -cne $id) { throw "目标目录不属于本 Mod $dir" }
    foreach ($file in $files) {
        if ($file.Name -in $names -and ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            throw "目标不是普通文件 $file"
        }
        if ($dir -eq $targets[0] -and $file.Name -notin $names) { throw "根目录成品中存在额外文件，请核对 $file" }
    }
}
if (Test-Path -LiteralPath $zip) {
    $item = Get-Item -LiteralPath $zip -Force
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "压缩包路径异常 $zip" }
}

dotnet build "$root\src\$project.csproj" --nologo -c Release "-p:GameDir=$GameDir" "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) { throw '构建失败，未更新成品。' }
$work = Join-Path $root ('.build\' + [guid]::NewGuid().ToString('N'))
$stage = Join-Path $work $id
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item -LiteralPath "$root\src\bin\Release\net9.0\$id.dll" -Destination $stage
[IO.File]::WriteAllText("$stage\$id.json", ($manifest | ConvertTo-Json -Depth 10), [Text.UTF8Encoding]::new($false))
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage, "$work\$packageName-v$Version.zip", [IO.Compression.CompressionLevel]::Optimal, $true)

# 仅替换自有文件。写入之前保存旧文件，失败时逐一恢复。
$changes = @()
foreach ($dir in $targets) {
    if (!(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
    foreach ($name in $names) { $changes += @{ From = "$stage\$name"; To = "$dir\$name" } }
}
$changes += @{ From = "$work\$packageName-v$Version.zip"; To = $zip }
$written = @()
try {
    foreach ($change in $changes) {
        $change.Old = $null
        if (Test-Path -LiteralPath $change.To) {
            $backup = Join-Path $work ("previous-" + $written.Count)
            Copy-Item -LiteralPath $change.To -Destination $backup
            $change.Old = $backup
        }
        $written += $change
        Copy-Item -LiteralPath $change.From -Destination $change.To -Force
        if ((Get-FileHash -LiteralPath $change.From).Hash -ne (Get-FileHash -LiteralPath $change.To).Hash) {
            throw "校验失败 $($change.To)"
        }
    }
} catch {
    $reason = $_
    foreach ($change in $written) {
        if ($change.Old) { Copy-Item -LiteralPath $change.Old -Destination $change.To -Force -ErrorAction Continue }
        elseif (Test-Path -LiteralPath $change.To -PathType Leaf) { Remove-Item -LiteralPath $change.To -ErrorAction Continue }
    }
    throw "写入失败，已尝试回滚。备份位置 $work。$reason"
}
if ([IO.Path]::GetFullPath($work).StartsWith("$root\.build\", [StringComparison]::OrdinalIgnoreCase)) {
    Remove-Item -LiteralPath $work -Recurse -Force
}
Write-Host "已打包并校验 $packageName v$Version"
Write-Host $targets[0], $zip, $targets[1] -Separator ([Environment]::NewLine)
