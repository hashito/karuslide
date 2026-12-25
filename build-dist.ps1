# Builds かるスライド in Release and puts a ready-to-run folder and zip under dist\.
# Usage: powershell -ExecutionPolicy Bypass -File build-dist.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = $props.Project.PropertyGroup.Version
$name = "KaruSlide-$version"
$out = Join-Path $root "dist\$name"
$zip = Join-Path $root "dist\$name.zip"

dotnet build (Join-Path $root 'src\Hakushi') -c Release -v q
if ($LASTEXITCODE -ne 0) { throw "build failed" }

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Force $out | Out-Null
$bin = Join-Path $root 'src\Hakushi\bin\Release\net472'
Copy-Item (Join-Path $bin 'karuslide.exe'), (Join-Path $bin 'karuslide.exe.config') $out
Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'CHANGELOG.md'), (Join-Path $root 'LICENSE') $out
@"
かるスライド $version

karuslide.exe をダブルクリックすると起動します。インストールは要りません。
Windows 10 / 11（.NET Framework 4.7.2 以降、標準で入っています）で動きます。
設定とエラーログは %LOCALAPPDATA%\KaruSlide に置かれます。
旧名「白紙 (Hakushi)」の設定（%LOCALAPPDATA%\Hakushi）があれば、初回起動時に引き継ぎます（元のフォルダーは消しません）。
AI（Claude Code など）からの操作: karuslide.exe ai help

Karu Slide $version
Double-click karuslide.exe to start. No installation is needed (Windows 10 / 11, .NET Framework 4.7.2 or later).
The screen follows the Windows display language (Japanese or English); change it in Options > Language.
AI control: karuslide.exe ai help
"@ | Out-File (Join-Path $out 'はじめにお読みください.txt') -Encoding utf8

Compress-Archive -Path $out -DestinationPath $zip
Get-FileHash -Algorithm SHA256 $zip | ForEach-Object { "$($_.Hash)  $name.zip" } | Out-File (Join-Path $root "dist\$name.zip.sha256") -Encoding ascii
Get-ChildItem $out, $zip | Select-Object FullName, Length
