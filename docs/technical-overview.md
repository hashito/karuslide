# かるスライド 技術資料

バージョン 1.3.0 時点（2026-12-10）。

## 1. 概要

かるスライドは Windows 用の軽量なプレゼンテーション編集アプリです。

- PowerPoint の `.pptx` をそのまま開いて編集し、そのまま保存します。
- 外部パッケージを使わず、Windows に標準で入っている .NET Framework だけで動きます。
- インストールは不要です。`karuslide.exe`（約 1.4 MB）を 1 つ置くだけで起動します。

## 2. 言語と実行環境

| 項目 | 内容 |
|---|---|
| 言語 | C#（`LangVersion` = latest）。画面のスタイルの一部だけ XAML |
| UI フレームワーク | WPF（Windows Presentation Foundation） |
| ターゲット | .NET Framework 4.7.2（`net472`）。Windows 10 / 11 には標準で入っています |
| プロジェクト形式 | SDK 形式の csproj（`Microsoft.NET.Sdk`、`UseWPF`） |
| ビルドに使う SDK | .NET SDK（この機では 10.0.300）。`dotnet build` でビルドします |
| 出力 | `WinExe`、AnyCPU、64bit 優先（`Prefer32Bit=false`） |
| マニフェスト | 管理者権限なし（`asInvoker`）、Per-Monitor V2 DPI 対応、長いパス対応 |
| Nullable | 無効 |
| 解析 | `EnableNETAnalyzers=true`（.NET 標準のアナライザー） |
| 整形 | `.editorconfig` に従い `dotnet format whitespace` |

## 3. 使っているパッケージ

**NuGet パッケージは 1 つも使っていません。** すべて .NET Framework 標準のアセンブリと Windows の API です。
サードパーティのコードを含まないので、依存パッケージの脆弱性やライセンスを管理する必要がありません。

### 3-1. 参照している .NET Framework 標準アセンブリ

| アセンブリ | 用途 |
|---|---|
| WPF 一式（PresentationCore / PresentationFramework / WindowsBase） | 画面、描画、テキスト、画像、印刷のプレビュー |
| System.Xml / System.Xml.Linq | .pptx の中の XML を読み書きします（`XDocument`） |
| System.IO.Compression | .pptx（ZIP）を開いて保存します |
| System.Drawing | カーソル位置などの一部 Win32 連携に使います |
| System.Printing / ReachFramework | 印刷 |
| System.Security.Cryptography | 再生用にメディアを一時ファイルへ書き出すときの名前付け（SHA-256） |

### 3-2. 呼び出している Windows の機能（P/Invoke・COM）

| DLL | 用途 | 使っている場所 |
|---|---|---|
| `mfplat.dll` / `mfreadwrite.dll`（Media Foundation） | MP4 動画の書き出し、動画のフレーム読み込み | `Export/MediaFoundation.cs` |
| `winmm.dll`（MCI） | スライドショー中の音声 | `Show/SlideShow.cs` |
| `user32.dll` | モニター一覧、ウィンドウの配置と前面化、カーソル位置 | `UI/Dialogs.cs`、`UI/MainWindow.Extras.cs`、`Export/Film.cs` |

### 3-3. 自前で実装しているもの

外部ライブラリを使わない代わりに、次の機能を自分で書いています。

| 機能 | 内容 | ファイル |
|---|---|---|
| OOXML（.pptx）の読み書き | パッケージ、パーツ、リレーションを扱い、XML ツリーのまま編集します | `Core/Package.cs`、`Core/Deck.cs` |
| 図形のジオメトリ | プリセット図形の式を評価します | `Core/Geometry.cs` |
| テキストのレイアウト | 折り返し、自動調整、段組み | `Render/TextLayout.cs` |
| 数式の表示 | Office Math を箱組みで配置します | `Render/MathLayout.cs` |
| グラフの描画 | `c:chartSpace` から描きます | `Render/ChartRenderer.cs` |
| PDF の書き出し | ベクター PDF を書きます。文字はアウトラインにし、検索用の透明テキストを重ねます | `Export/Pdf.cs` |
| SVG の読み込み | パス、基本図形、グラデーション、簡単な CSS | `Core/SvgImport.cs` |
| アニメーションと画面切り替え | タイミングツリーを解釈して再生します | `Render/Playback.cs`、`Render/TransitionDraw.cs` |
| テストランナー | パッケージなしで動く小さなランナー | `tests/Hakushi.Tests/Runner.cs` |

## 4. 設計のポイント

- **モデルは XML ツリーそのもの。** 独自のオブジェクトモデルに変換せず、.pptx の XML（`XDocument`）を直接編集します。知らない要素も消えずに残るので、PowerPoint で作ったファイルを壊しません。
- **元に戻す/やり直し。** `XDocument` の変更イベントを記録して実現しています。編集コマンドごとに 1 ステップにまとめます。
- **スキーマ順の維持。** 要素を足すときは `X.InsertOrdered` と要素の順序表を使い、OOXML スキーマの順番を守ります。PowerPoint が「修復」を求めないようにするためです。
- **描画は 1 本の経路。** 画面、サムネイル、印刷、PDF、動画の書き出しで同じ描画コード（`Render/`）を使います。
- **遅延読み込み。** XML パーツは最初に必要になったときに解析します。リボンのタブも最初に開いたときに作ります。
- **安全面。** 外部リンクは `Core/LinkSafety.cs` で確かめてから開きます。設定とエラーログは `%LOCALAPPDATA%\KaruSlide` に保存します。

## 5. フォルダ構成


```
hakushi/
├─ Directory.Build.props   全プロジェクト共通の設定（net472・バージョン 1.3.0・アナライザー）
├─ build-dist.ps1          配布用のフォルダと ZIP（＋SHA256）を dist\ に作るスクリプト
├─ .editorconfig           書式のルール
├─ README.md               使い方と機能の一覧
├─ CHANGELOG.md            変更履歴
├─ MANUAL_TEST.md          手で行う確認の手順（1〜10 章）
├─ docs/
│   ├─ technical-overview.md  この資料
│   ├─ screen.png  画面の見本
├─ src/Hakushi/            アプリ本体（Hakushi.csproj）
│   ├─ Core/       ファイル形式とデータの操作（描画も画面も持たない層）
│   ├─ Render/     描画（スライド・図形・テキスト・表・グラフ・数式・アニメーション）
│   ├─ Show/       スライドショーとプレビュー再生
│   ├─ Export/     PDF・印刷ページ・動画の書き出し
│   ├─ UI/         ウィンドウ・リボン・編集キャンバス・ダイアログ
│   ├─ Assets/     アイコン（hakushi.ico）
│   └─ app.manifest
├─ tests/Hakushi.Tests/    テスト（Hakushi.Tests.csproj、コンソール EXE）
└─ dist/                   配布物（Git 管理外）。KaruSlide-1.3.0\ と KaruSlide-1.3.0.zip
```

### 5-1. src/Hakushi/Core — ファイル形式とデータ

| ファイル | 行数 | 役割 |
|---|---:|---|
| Package.cs | 473 | OPC パッケージ（ZIP）のパーツとリレーション。XML は必要になるまで解析しません |
| Deck.cs | 694 | プレゼンテーション全体の操作（スライドの追加・複製・並べ替えなど） |
| Shapes.cs | 280 | 図形の位置と大きさ（親の座標系） |
| Style.cs | 348 | テーマ、カラーマップ、プレースホルダーの継承を解決します |
| Txt.cs | 387 | テキストの段落と文字の書式 |
| Geometry.cs | 917 | プリセット図形の式と調整ハンドル |
| Charts.cs | 661 | グラフのデータ、種類、スタイル、レイアウト、線 |
| Anim.cs | 455 | アニメーションウィンドウの項目と効果のオプション |
| Transition.cs | 150 | 画面切り替えの設定 |
| Diagram.cs | 338 | SmartArt 風の図を、編集できる図形のグループとして作ります |
| Template.cs | 211 | 組み込みデザインの色、フォント、飾り |
| Comments.cs | 94 | コメントと返信（新旧どちらの形式も読みます） |
| SvgImport.cs | 269 | SVG の読み込み |
| LinkSafety.cs | 47 | リンクを開く前の安全確認 |
| Util.cs | 123 | 名前空間と XML の小さな道具 |
| Polyfill.cs | 4 | 新しい C# 構文を net472 で使うための補い |

### 5-2. src/Hakushi/Render — 描画

| ファイル | 行数 | 役割 |
|---|---:|---|
| Renderer.cs | 851 | 図形 1 つ分の描画。当たり判定、編集、アニメーションに必要な情報も持ちます |
| Scene.cs | 225 | スライド 1 枚を、任意の時点に動かせる描画ツリーとして組みます |
| TextLayout.cs | 749 | テキストの配置（折り返し、自動調整、段組み） |
| Tables.cs | 341 | 表のスタイル（よく使われるものと、ファイルに保存された独自のもの） |
| ChartRenderer.cs | 638 | グラフの描画 |
| MathLayout.cs | 457 | 数式の配置 |
| Playback.cs | 380 | アニメーションのある時点で、対象がどう見えるかを計算します |
| Reveal.cs | 137 | ワイプ、ブラインドなどで見える範囲 |
| TransitionDraw.cs | 337 | 画面切り替えの途中のコマを描きます |
| Imaging.cs | 208 | 画像のエンコードと画素の効果 |

### 5-3. src/Hakushi/Show — スライドショー

| ファイル | 行数 | 役割 |
|---|---:|---|
| SlidePlayer.cs | 396 | 画面切り替え、アニメーション、メディア、リンクを再生します（本番とプレビューで共用） |
| SlideShow.cs | 513 | スライドショーのウィンドウ、ペン、レーザーポインター、発表者ビュー |

### 5-4. src/Hakushi/Export — 書き出し

| ファイル | 行数 | 役割 |
|---|---:|---|
| Pdf.cs | 333 | ベクター PDF の書き出し |
| Pages.cs | 230 | 印刷と PDF のページ（スライド、配布資料、ノート、アウトライン） |
| Film.cs | 286 | スライドショー全体を一定のフレームレートの画像列にします |
| MediaFoundation.cs | 254 | Media Foundation を使った動画の読み書き |

### 5-5. src/Hakushi/UI — 画面

| ファイル | 行数 | 役割 |
|---|---:|---|
| Program.cs | 53 | エントリーポイント。起動時間の計測（`HAKUSHI_TRACE`）とエラーログ |
| MainWindow.cs | 587 | メインウィンドウ（和紙の白の上のスライド、上帯、道具箱、ページの点、横のペイン） |
| MainWindow.Tabs.cs | 811 | リボンの各タブ（挿入、デザイン、アニメーションなど） |
| MainWindow.Format.cs | 327 | 書式タブ（図形、表、グラフ） |
| MainWindow.Panes.cs | 372 | 横のペイン（アニメーション、コメントなど） |
| MainWindow.Shell.cs | 328 | スライドのまわりの枠（タイトルバーを兼ねる上帯、道具箱、コマンドライン Ctrl+K、選択の上に浮かぶバー、ページの点） |
| MainWindow.Extras.cs | 222 | PowerPoint との比較で見つかった細かい機能 |
| Ribbon.cs | 321 | リボン（タブは最初に開いたときに作ります） |
| SlideView.cs / .Mouse.cs / .Text.cs | 416 / 965 / 306 | 編集キャンバス。マウス操作と、IME を含む文字入力 |
| ThumbList.cs | 231 | サムネイル一覧と並べ替えビュー（見えている分だけ描きます） |
| Editor.cs / .Shape.cs / .Slides.cs / .Text.cs | 653 / 500 / 505 / 478 | 編集コマンドと、元に戻すための選択状態の保存 |
| Dialogs.cs | 407 | コードで組むダイアログ |
| Ui.cs | 366 | XAML を使わずに画面を組むための部品 |
| Theme.xaml | 420 | 配色（かるシリーズの藍）とコントロールのスタイル |

### 5-6. tests/Hakushi.Tests — テスト

| ファイル | 行数 | 役割 |
|---|---:|---|
| Runner.cs | 35 | パッケージを使わない小さなテストランナー |
| Tests.cs | 649 | 単体テスト（48 件） |
| Sample.cs | 136 | あらゆる要素を含む確認用のデッキを作ります |
| UiDriver.cs | 155 | 実際の画面を操作してスクリーンショットを撮るスクリプト実行 |
| Program.cs | 67 | 入口。引数なしでテストを実行します。`sample`・`stress`・`render`・`film`・`mp4`・`bench`・`ui` で確認用の処理を実行します |

### 5-7. 規模

- アプリ本体：C# と XAML で 51 ファイル、約 20,000 行
- テスト：5 ファイル、約 1,000 行

## 6. ビルドとテストと配布

ビルドは次のとおりです。

```powershell
dotnet build src\Hakushi -c Release
```

テストは次のとおりです。

```powershell
dotnet run --project tests\Hakushi.Tests
```

配布物は次のスクリプトで作ります。

```powershell
powershell -ExecutionPolicy Bypass -File build-dist.ps1
```

このスクリプトは次の 3 つを作ります。

- `dist\KaruSlide-<版>\`：`karuslide.exe`、`karuslide.exe.config`、README、CHANGELOG、「はじめにお読みください.txt」
- `dist\KaruSlide-<版>.zip`
- `dist\KaruSlide-<版>.zip.sha256`

## 7. 補足：ビルド対象外のファイル

`src/Hakushi/Core/` には、Git 管理外のファイルが 7 つあります。

- `Model.cs`
- `Story.cs`
- `Styles.cs`
- `Editor.cs`
- `Editor.Table.cs`
- `Editor.Refs.cs`
- `Editor.Review.cs`

`src/Hakushi/Layout/` フォルダ全体も Git 管理外です。

これらは 2026-12-09 に作られた、別の文書エディタ向けのコードです。`.git/info/exclude` で Git の管理から外してあり、ビルドにも含まれていません（`dotnet msbuild -getItem:Compile` で確認済み）。かるスライドの動作には関係しません。
