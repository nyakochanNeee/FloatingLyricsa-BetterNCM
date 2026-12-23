$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$distDir = Join-Path $root "plugin\dist"
$appOutDir = Join-Path $root "release\app"
$distAppDir = Join-Path $distDir "app"
$outDir = Join-Path $root "release"
$zipPath = Join-Path $outDir "floating_lyrics.zip"
$pluginPath = Join-Path $outDir "floating_lyrics.plugin"

New-Item -ItemType Directory -Force -Path $outDir | Out-Null
New-Item -ItemType Directory -Force -Path $distAppDir | Out-Null

# 将最新的 FloatingLyrics.exe 及运行文件内置到插件包 app/ 目录中，实现单插件自动启停
Remove-Item (Join-Path $distAppDir "*") -Force -Recurse -ErrorAction SilentlyContinue
Copy-Item -Path (Join-Path $appOutDir "FloatingLyrics.exe") -Destination $distAppDir -Force
Copy-Item -Path (Join-Path $appOutDir "FloatingLyrics.dll") -Destination $distAppDir -Force
Copy-Item -Path (Join-Path $appOutDir "FloatingLyrics.deps.json") -Destination $distAppDir -Force
Copy-Item -Path (Join-Path $appOutDir "FloatingLyrics.runtimeconfig.json") -Destination $distAppDir -Force

if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
if (Test-Path $pluginPath) { Remove-Item $pluginPath -Force }

Compress-Archive -Path (Join-Path $distDir "*") -DestinationPath $zipPath -Force
Rename-Item -Path $zipPath -NewName "floating_lyrics.plugin"

Write-Host "Packaged single plugin with embedded app: $pluginPath"
