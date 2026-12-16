# 在 Windows x64 上安装或更新 JinglePaws
# 安装文件只位于指定的应用目录；不写注册表，不添加启动项。
# 可在仓库根目录运行，也可直接通过原始 GitHub 地址运行。
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$repo = 'https://github.com/caowei922/JinglePaws'
$dest = Join-Path ([Environment]::GetFolderPath('Desktop')) 'JinglePaws'
if ($env:JINGLEPAWS_INSTALL_DIR) {
    $dest = [IO.Path]::GetFullPath($env:JINGLEPAWS_INSTALL_DIR)
}
if (-not [Environment]::Is64BitOperatingSystem) { throw 'JinglePaws 需要 64 位 Windows。' }
$dest = $dest.TrimEnd('\', '/')
$parent = Split-Path -Parent $dest
if (-not (Test-Path -LiteralPath $parent -PathType Container)) { throw "请先创建安装位置的上一级目录：$parent" }
New-Item -ItemType Directory -Path $dest -Force | Out-Null
if (Get-Process -Name 'JinglePaws' -ErrorAction SilentlyContinue) { throw 'JinglePaws 正在运行。请先从托盘退出，再重新安装。' }
$stage = Join-Path $dest '.update-staging'
if (Test-Path -LiteralPath $stage) { throw "发现未完成的暂存目录，请检查后处理：$stage" }
New-Item -ItemType Directory -Path $stage | Out-Null
$archive = Join-Path $stage 'JinglePaws-win-x64.zip'
$checksum = Join-Path $stage 'JinglePaws-win-x64.zip.sha256'
try {
    Write-Host '正在从 GitHub 下载 JinglePaws…'
    Invoke-WebRequest -Uri "$repo/releases/latest/download/JinglePaws-win-x64.zip" -OutFile $archive -UseBasicParsing
    Invoke-WebRequest -Uri "$repo/releases/latest/download/JinglePaws-win-x64.zip.sha256" -OutFile $checksum -UseBasicParsing
    $expected = ((Get-Content -LiteralPath $checksum -Raw).Trim() -split '\s+')[0].ToLowerInvariant()
    $actual = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($expected -notmatch '^[0-9a-f]{64}$' -or $actual -ne $expected) { throw '安装包校验失败，未覆盖任何应用文件。请稍后重试。' }
    $expanded = Join-Path $stage 'app'
    Expand-Archive -LiteralPath $archive -DestinationPath $expanded
    $entry = Join-Path $expanded 'JinglePaws.exe'
    if (-not (Test-Path -LiteralPath $entry -PathType Leaf)) { throw '压缩包缺少 JinglePaws.exe。' }
    $files = @(Get-ChildItem -LiteralPath $expanded -File -Recurse)
    if ($files.Count -gt 80 -or ($files | Where-Object { $_.Length -gt 100MB })) { throw '发行包文件数或大小异常，请检查来源。' }
    # 仅覆盖本应用的文件，不删除安装目录中用户添加的其他文件。
    foreach ($f in $files) {
        $relative = $f.FullName.Substring($expanded.Length + 1)
        $target = Join-Path $dest $relative
        $targetParent = Split-Path -Parent $target
        New-Item -ItemType Directory -Path $targetParent -Force | Out-Null
        Copy-Item -LiteralPath $f.FullName -Destination $target -Force
    }
    Write-Host "已校验并安装到：$dest"
    Start-Process -FilePath (Join-Path $dest 'JinglePaws.exe') -WorkingDirectory $dest
    Write-Host '小猫已启动。按 A–L 打鼓，M 静音，F1 打开帮助。'
}
finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
