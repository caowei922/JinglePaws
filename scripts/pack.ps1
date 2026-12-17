param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'JinglePaws\JinglePaws.csproj'
$dist = Join-Path $root 'dist'
$release = Join-Path $root 'artifacts\publish'
$package = Join-Path $dist 'JinglePaws-win-x64.zip'
if (-not $SkipBuild) {
    if (-not (Test-Path -LiteralPath $project -PathType Leaf)) { throw '找不到 JinglePaws.csproj' }
    $publishArgs = @('publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true', '-p:DebugType=None', '-p:DebugSymbols=false', '-p:PublishReadyToRun=true', '-o', $release, '--nologo')
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish 失败。' }
}
if (-not (Test-Path -LiteralPath $release -PathType Container)) { throw '缺少发布目录。' }
$exe = Join-Path $release 'JinglePaws.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw '未找到单文件程序 JinglePaws.exe。' }
if (-not (Test-Path -LiteralPath $dist)) { New-Item -ItemType Directory -Path $dist | Out-Null }
# Include only the portable executable and short notices, never local test artifacts or development config.
if (-not (Test-Path -LiteralPath (Join-Path $release 'sounds') -PathType Container)) { New-Item -ItemType Directory -Path (Join-Path $release 'sounds') | Out-Null }
$readme = Join-Path $release 'README.txt'
@'
JinglePaws v1.0.0 | Windows x64 portable edition
MIT License. Source: https://github.com/caowei922/JinglePaws
Double-click JinglePaws.exe. No .NET install is needed.
Controls: A S D F (left hand) / H J K L (right hand); Shift accents.
Space auto play, P groove, M sound, K key hints, O pin, F1 help, Esc free play.
Drag to move. Right-click the taskbar icon to restore or exit.
The first launch can take a few seconds. Offline synthesized drums, sound on by default.
Custom sounds: put your WAV files as 01-hihat.wav ... 08-ride.wav in the sounds folder, then restart.
'@ | Set-Content -LiteralPath $readme -Encoding utf8
# Build the zip entry by entry: Compress-Archive would silently drop the empty sounds folder.
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Force }
$zip = [System.IO.Compression.ZipFile]::Open($package, 'Create')
try {
    foreach ($item in @($exe, $readme, (Join-Path $root 'LICENSE'))) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $item, (Split-Path -Leaf $item), 'Optimal') | Out-Null
    }
    $zip.CreateEntry('sounds/') | Out-Null
}
finally { $zip.Dispose() }
$hash = (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$package.sha256" -Encoding ascii -Value "$hash  JinglePaws-win-x64.zip"
Get-Item -LiteralPath $package, "$package.sha256", $exe | Select-Object FullName, Length
Write-Output "SHA-256: $hash"
