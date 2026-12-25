<#
  かるスライドの Microsoft Store 用 MSIX を作る
  使い方: powershell -ExecutionPolicy Bypass -File scripts\build-msix.ps1             （Store 提出用。store/msix.json の Partner Center の値を使う）
          powershell -ExecutionPolicy Bypass -File scripts\build-msix.ps1 -LocalTest  （この PC で試す用。ID をテスト用の値にする）
          -Build を付けると先に dotnet build -c Release を打つ
  - 中身: src/Hakushi/bin/Release/net472 の karuslide.exe と、その隣のファイル（.config・dll など）すべて
  - 出力: dist/msix/ に .msix と、展開したままのフォルダ（layout / layout-localtest）
  - Store 提出用の .msix は署名しない（Store が Microsoft の証明書で署名し直す）。
    -LocalTest のものを入れて試すときは、テスト用の証明書で署名する
  - 表示名・説明・ファイルの種類の名前は ja-JP / en-US の resources.pri に入れる（マニフェストは ms-resource: で引く）
  - アイコンは src/Hakushi/Assets/karuslide.ico（藍の角丸に白い「ス」）の各サイズから作る
#>
param(
  [switch] $LocalTest,
  [switch] $Build,
  [string] $Version = ''
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2
[Console]::OutputEncoding = [Text.Encoding]::UTF8

$Root = Split-Path -Parent $PSScriptRoot
$Bin = Join-Path $Root 'src\Hakushi\bin\Release\net472'
$IconFile = Join-Path $Root 'src\Hakushi\Assets\karuslide.ico'
$Template = Join-Path $Root 'store\msix\AppxManifest.template.xml'
$Out = Join-Path $Root 'dist\msix'
$Layout = Join-Path $Out $(if ($LocalTest) { 'layout-localtest' } else { 'layout' })

$cfg = Get-Content (Join-Path $Root 'store\msix.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$Exe = Join-Path $Bin $cfg.executable

if ($Build) {
  dotnet build (Join-Path $Root 'src\Hakushi') -c Release -v q
  if ($LASTEXITCODE -ne 0) { throw 'dotnet build が失敗しました' }
}
if (-not (Test-Path $Exe)) { throw "見つかりません: $Exe （先に build-dist.ps1 か dotnet build -c Release、または -Build を付けて打ってください）" }
$MakeAppx = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\*\x64\makeappx.exe' -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $MakeAppx) { throw 'makeappx.exe がありません。Windows SDK を入れてください' }
$MakePri = Join-Path $MakeAppx.DirectoryName 'makepri.exe'
if (-not (Test-Path $MakePri)) { throw 'makepri.exe がありません。Windows SDK を入れてください' }

if (-not $Version) {
  [xml]$props = Get-Content (Join-Path $Root 'Directory.Build.props') -Encoding UTF8
  $Version = [string]$props.Project.PropertyGroup.Version
}
# MSIX の版は 4 つの数字。Store では 4 つ目は 0 にする決まり
$parts = @($Version.Split('.') | ForEach-Object { [int]$_ })
while ($parts.Count -lt 4) { $parts += 0 }
if ($parts[3] -ne 0) { throw "4 つ目の数字は 0 にしてください（$Version）" }
$MsixVersion = ($parts[0..3] -join '.')

if ($LocalTest) {
  $id = @{ IdentityName = 'HashitoSystem.KaruSlide.LocalTest'; Publisher = 'CN=KaruSlideLocalTest'; PublisherDisplayName = 'ローカルテスト' }
} else {
  if ($cfg.identityName -like 'TODO*' -or $cfg.publisher -like '*TODO*' -or $cfg.publisherDisplayName -like 'TODO*') {
    throw 'store/msix.json に Partner Center の「製品 ID」の値を入れてください（試すだけなら -LocalTest）'
  }
  $id = @{ IdentityName = $cfg.identityName; Publisher = $cfg.publisher; PublisherDisplayName = $cfg.publisherDisplayName }
}

# ---------- 並べる ----------
if (Test-Path $Layout) { Remove-Item -Recurse -Force $Layout }
New-Item -ItemType Directory -Force (Join-Path $Layout 'Assets') | Out-Null
# exe の隣のファイルをすべて（デバッグ用の .pdb は除く）
Get-ChildItem $Bin -Recurse -File | Where-Object { $_.Extension -ne '.pdb' } | ForEach-Object {
  $rel = $_.FullName.Substring($Bin.Length).TrimStart('\')
  $dst = Join-Path $Layout $rel
  New-Item -ItemType Directory -Force (Split-Path -Parent $dst) | Out-Null
  Copy-Item $_.FullName $dst
}

# ---------- アイコン ----------
# .ico の各サイズ（16〜256px）を取り出し、作る大きさ以上でいちばん小さいものから縮める（小さいタイルほどくっきり）
Add-Type -AssemblyName PresentationCore, System.Drawing
$frames = @{}
$fs = [IO.File]::OpenRead($IconFile)
try {
  $dec = New-Object Windows.Media.Imaging.IconBitmapDecoder($fs, [Windows.Media.Imaging.BitmapCreateOptions]::None, [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
  foreach ($f in $dec.Frames) {
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($f))
    $ms = New-Object IO.MemoryStream
    $enc.Save($ms)
    $ms.Position = 0
    $frames[[int]$f.PixelWidth] = New-Object Drawing.Bitmap($ms)
  }
} finally { $fs.Dispose() }
if (-not $frames.ContainsKey(256)) { throw "$IconFile に 256px の絵がありません" }

function Save-Asset([string] $name, [int] $w, [int] $h, [double] $scale = 1.0) {
  $s = [int][Math]::Round([Math]::Min($w, $h) * $scale)
  $size = @($frames.Keys | Where-Object { $_ -ge $s } | Sort-Object | Select-Object -First 1)
  $src = $frames[$(if ($size.Count) { $size[0] } else { 256 })]
  $bmp = New-Object Drawing.Bitmap $w, $h
  $g = [Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::HighQuality
  $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $g.Clear([Drawing.Color]::Transparent)
  $g.DrawImage($src, [int](($w - $s) / 2), [int](($h - $s) / 2), $s, $s)
  $g.Dispose()
  $bmp.Save((Join-Path $Layout "Assets\$name"), [Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
}
try {
  Save-Asset 'StoreLogo.png' 50 50
  Save-Asset 'Square44x44Logo.png' 44 44
  Save-Asset 'Square71x71Logo.png' 71 71 0.8
  Save-Asset 'Square150x150Logo.png' 150 150 0.66
  Save-Asset 'Wide310x150Logo.png' 310 150 0.66
  Save-Asset 'Square310x310Logo.png' 310 310 0.66
  # タスクバー・スタートメニュー・Alt+Tab 用。targetsize が無いと Windows は 44px を
  # アクセントカラーの「プレート」に載せて描き、角丸の透けた四隅にその色が出る。unplated と lightunplated を両方置く
  foreach ($t in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
    Save-Asset "Square44x44Logo.targetsize-$t.png" $t $t
    Save-Asset "Square44x44Logo.targetsize-${t}_altform-unplated.png" $t $t
    Save-Asset "Square44x44Logo.targetsize-${t}_altform-lightunplated.png" $t $t
  }
} finally { foreach ($b in $frames.Values) { $b.Dispose() } }

# ---------- 言語ごとの文字（resources.pri） ----------
$esc = { param($s) [Security.SecurityElement]::Escape([string]$s) }
$langs = @($cfg.resources.PSObject.Properties.Name)
foreach ($need in 'ja-JP', 'en-US') { if ($langs -notcontains $need) { throw "store/msix.json の resources に $need がありません" } }
foreach ($lang in $langs) {
  $r = $cfg.resources.$lang
  if ($r.displayName.Length -gt 256 -or $r.description.Length -gt 2048) { throw "$lang の表示名か説明が長すぎます" }
  $dir = Join-Path $Layout "Strings\$lang"
  New-Item -ItemType Directory -Force $dir | Out-Null
  $items = foreach ($k in @(@('AppDisplayName', $r.displayName), @('AppDescription', $r.description), @('FileTypeName', $r.fileTypeName))) {
    "  <data name=`"$($k[0])`" xml:space=`"preserve`"><value>$(& $esc $k[1])</value></data>"
  }
  $resw = @"
<?xml version="1.0" encoding="utf-8"?>
<root>
  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
  <resheader name="version"><value>2.0</value></resheader>
  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
$($items -join "`n")
</root>
"@
  [IO.File]::WriteAllText((Join-Path $dir 'Resources.resw'), $resw, (New-Object Text.UTF8Encoding $false))
}

# ---------- マニフェスト ----------
$ftLines = ($cfg.fileTypes | ForEach-Object { "              <uap:FileType>$(& $esc $_)</uap:FileType>" }) -join "`r`n"
$xml = [IO.File]::ReadAllText($Template)
$xml = $xml.Replace('{{IdentityName}}', (& $esc $id.IdentityName)).Replace('{{Publisher}}', (& $esc $id.Publisher)).Replace('{{PublisherDisplayName}}', (& $esc $id.PublisherDisplayName))
$xml = $xml.Replace('{{Version}}', $MsixVersion).Replace('{{Executable}}', (& $esc $cfg.executable)).Replace('{{FileTypes}}', $ftLines)
if ($xml -match '\{\{[A-Za-z]+\}\}') { throw 'マニフェストに埋めていない {{…}} が残っています' }
[IO.File]::WriteAllText((Join-Path $Layout 'AppxManifest.xml'), $xml, (New-Object Text.UTF8Encoding $false))

# 修飾子付きのアセット（targetsize-NN）と言語ごとの文字は resources.pri が無いと使われない
$PriConfig = Join-Path $Out 'priconfig.xml'
& $MakePri createconfig /cf $PriConfig /dq ja-JP /pv 10.0.0 /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makepri createconfig が失敗しました（$LASTEXITCODE）" }
# 既定の設定は言語ごとに resources.language-xx.pri へ分ける（リソース パッケージ用）。1 つの .msix に全部入れるので分けない
[xml]$pc = [IO.File]::ReadAllText($PriConfig)
foreach ($n in @($pc.SelectNodes('//packaging'))) { [void]$n.ParentNode.RemoveChild($n) }
$pc.Save($PriConfig)
& $MakePri new /pr $Layout /cf $PriConfig /mn (Join-Path $Layout 'AppxManifest.xml') /of (Join-Path $Layout 'resources.pri') /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makepri new が失敗しました（$LASTEXITCODE）" }
# 文字は resources.pri に入ったので、元の .resw はパッケージに入れない
Remove-Item -Recurse -Force (Join-Path $Layout 'Strings')

# ---------- 包む ----------
$name = '{0}_{1}_x64{2}.msix' -f $cfg.packageFileName, $MsixVersion, $(if ($LocalTest) { '_localtest' } else { '' })
$msix = Join-Path $Out $name
if (Test-Path $msix) { Remove-Item -Force $msix }
$log = & $MakeAppx.FullName pack /d $Layout /p $msix /o 2>&1
if ($LASTEXITCODE -ne 0) { throw "makeappx が失敗しました`n$($log -join "`n")" }

# 包んだマニフェストの ID が msix.json（または -LocalTest の値）と同じか確かめる
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($msix)
try {
  $sr = New-Object IO.StreamReader(($zip.Entries | Where-Object FullName -eq 'AppxManifest.xml').Open())
  [xml]$packed = $sr.ReadToEnd(); $sr.Dispose()
} finally { $zip.Dispose() }
$pi = $packed.Package.Identity
if ($pi.Name -ne $id.IdentityName -or $pi.Publisher -ne $id.Publisher -or $pi.Version -ne $MsixVersion -or $packed.Package.Properties.PublisherDisplayName -ne $id.PublisherDisplayName) {
  throw "包んだマニフェストの ID が違います: $($pi.Name) / $($pi.Publisher) / $($pi.Version)"
}
Write-Host "MSIX を作りました: $msix（版 $MsixVersion、$([Math]::Round((Get-Item $msix).Length / 1MB, 2)) MB）" -ForegroundColor Green
Write-Host "ID: $($pi.Name) / $($pi.Publisher) / $($packed.Package.Properties.PublisherDisplayName)"
Write-Host "展開したフォルダ: $Layout"
