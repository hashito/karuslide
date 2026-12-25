# かるスライド (Karu Slide) を AI から操作する（かる AI 操作・プロトコル 1）

> English: Karu Slide can be driven by AI over the same command list people use. Method names, command ids, argument names and error codes are English identifiers and do not depend on the screen language; `commands` returns names in the screen language or in `params.lang` ("ja" / "en").

かるスライドは、画面でできる操作をコマンドで行えます。人が使う「やりたいことを入力」と同じコマンド一覧を使い、AI 専用の裏口はありません。`karuslide.exe ai help` でもこの文書を表示します。

## 入口

| 入口 | 使い方 |
|---|---|
| 起動中のウィンドウへ | `karuslide.exe ai <method> [JSON]`。結果を JSON 1 行で標準出力に出します。起動していなければ `--launch` を付けると起動してから送ります。複数起動しているときは `--pid <番号>` で選べます |
| 画面なし | `karuslide.exe ai --headless --file 発表.pptx <method> [JSON]`。ウィンドウを出さずに開いて操作します。保存は `save` で行います |
| まとめて実行 | `karuslide.exe ai --headless --file 発表.pptx --script steps.json`。`steps.json` は `[{"method": "...", "params": {...}}, ...]`。1 手ごとに 1 行の結果を出し、失敗したらそこで止まります |
| 名前付きパイプ | `\\.\pipe\karu.karuslide.<pid>`。1 行 1 リクエストの JSON（UTF-8）。CLI はこれを使います |

- パイプに接続できるのは、いまサインインしているユーザーだけです（ネットワーク越しには開きません）。
- 既定でオンです。「オプション」の「AI からの操作を受け付ける」でオフにでき、オフのときはパイプを作りません。`--headless` は自分でファイルを開くのでこの設定に関係しません。
- 通信は端末の中だけで、外部には何も送りません。
- JSON は引数 1 つで渡します。PowerShell では `'{"id":"slide.add"}'` のように単引用符で囲みます。`-` を渡すと標準入力から読みます。
- 終了コードは成功 0、失敗 1、接続できない 2 です。

## 形

リクエスト: `{"id": 1, "method": "run", "params": {...}}`

返事: `{"id": 1, "ok": true, "result": {...}}`、または `{"id": 1, "ok": false, "error": {"code": "missing_args", "message": "...", "need": [...]}}`

エラーの `code` は言語に関係なく同じで、`message` は今の画面の言語です。code: `missing_args`（足りない値。`need` に名前・型・既定値・選択肢）、`invalid_args`、`not_found`、`not_available`（今は使えない）、`not_supported`（人が画面でする操作）、`failed`、`bad_request`。

位置と大きさの単位は **pt**（1 pt = 1/72 インチ）です。スライドの番号は 1 から数えます。

## メソッド

| method | params | result |
|---|---|---|
| `hello` | — | `{app: "karuslide", name, version, protocol: 1, pid, methods}` |
| `help` | — | この文書 |
| `commands` | `{query?, lang?}` | `[{id, name, group, tip, keys?, enabled, checked?, args: [{name, type, required, choices?, default?}], notForAi?}]`。`name`・`tip` は今の画面の言語、`lang`（`"ja"` / `"en"`）で指定もできます。`query` は日本語・英語の名前とひらがなの読みで探し、メニューの項目（`item` の選択肢）も出します |
| `run` | `{id, args?}` | コマンドを実行して `state` を返します。ダイアログは出さず、`args` の値を使います |
| `state` | — | `{file, title, dirty, slide, slides, selection, view, zoom, canUndo, canRedo, undo, presenting}` |
| `select` | `{slide?, shape? \| shapes? \| all? \| none?}` | スライドへ移動し、図形を選びます |
| `read` | `{}` / `{slide}` / `{slide, shape}` | スライド一覧・レイアウト一覧 / 図形の一覧（ID・種類・文字・位置） / 1 つの図形の段落・文字の書式・表のセル |
| `write` | `{slide?, shape, text?, x?, y?, w?, h?, rot?, format?, notes?}` | 文字・位置・大きさ・書式を書き換えます。1 回の `write` は 1 回の「元に戻す」で戻ります |
| `open` | `{path, discard?}` | ファイルを開きます。保存していない変更があるときは `discard: true` が要ります |
| `save` | `{path?, overwrite?}` | 上書き保存。まだ保存していないときは `path` が要ります |
| `saveAs` | `{path, overwrite?}` | 名前を付けて保存（.pptx / .ppsx / .potx） |
| `export` | `{path, format?, overwrite?, ...}` | `pptx`（コピー）、`pdf`、`png` / `jpg`（「すべてのスライド」: false で今のスライドだけ）、`mp4`、`gif` |
| `undo` / `redo` | — | |
| `screenshot` | `{path?, target?: "window" \| "slide", slide?, width?}` | PNG に保存してパスを返します |
| `close` | `{discard?}` | ウィンドウを閉じます。保存していない変更があるときは `discard: true` |

既にあるファイルへの保存・書き出しは `overwrite: true` が無ければ `missing_args` になります（確認ダイアログは出しません）。

### 図形の指定

`shape` は図形の ID（`read` の `id`）、名前、またはプレースホルダーの種類（`"title"`、`"body"`、`"subTitle"` など）。`write` で `"shape": "new"` にすると新しいテキスト ボックスを作ります。

`format`: `bold`、`italic`、`underline`（true / false）、`size`（pt）、`color`（`#RRGGBB`）、`font`、`align`（left / center / right / justify）、`fill`（`#RRGGBB` / none）、`line`（`#RRGGBB` / none）。

## コマンドの引数（run の args）

コマンドの多くは引数なしで実行できます。ダイアログを使うコマンドは、引数なしで `run` すると `missing_args` と `need` で入力欄の一覧を返すので、その `name` を `args` に入れて送り直します。

- **フォーム**: 引数名は入力欄ごとの英語の識別子です（例 `"width"`、`"format"`、`"allSlides"`）。画面の言語に関係なく同じで、`need` の `name` に出ます（`label` は今の画面の見出し）。見出しそのもの（`"幅"` / `"Width"`）を書いても受け付けます。既定値のままで OK するときは `"ok": true`、キャンセルは `"cancel": true`。フォームの中のボタンは `"press": ["追加 →"]` で順に押せます。
- **メニュー・一覧から選ぶもの**: `"item": "項目名"`（今の画面の言語の名前。番号 1〜 でも可）。入れ子は `"親/子"`。メニューが続けて開くときは配列 `["1 つ目", "2 つ目"]`。
- **ボタンだけのウィンドウ**（記号、パターンなど）: `"button": "名前"`。記号は `"char": "★"` でも入れられます。
- **色**: `"color": "#RRGGBB"`（`"none"` で なし）。
- **確認**: はい / いいえは `"confirm": true`、3 択以上は `"answer": "保存しない"` のように選びます。お知らせ（OK だけ）は結果の `messages` に入ります。
- **ファイル**: `"path"`（複数は `"paths"`）。保存先が既にあるときは `"overwrite": true`。
- **図形・線・テキスト ボックス・ペンなど置く操作**: `"rect": [x, y, w, h]`（pt）で置きます。省略するとスライドの中央。ペン・曲線・フリーフォーム・軌跡は `"points": [[x, y], ...]`（閉じるとき `"closed": true`）。コメントとスポイトは `"at": [x, y]`、書式の貼り付けは `"target": 図形の ID`。
- **チェックの付いたコマンド**: `"value": true / false`。数値のコマンドは `"value": 数`。

### 主なコマンド ID

| ID | 内容 | 引数 |
|---|---|---|
| `slide.add` | 新しいスライド | `layout?`（レイアウト名。「タイトルのみ」/ "Title Only" のように日本語・英語どちらの名前でも）、`at?`（位置） |
| `slide.delete` | スライドの削除 | `slide?` |
| `slide.move` | スライドの移動 | `slide?`、`to` |
| `slide.duplicate` / `slide.hide` | 複製 / 非表示 | |
| `slide.go` / `slide.next` / `slide.prev` | スライドへ移動 | `slide` |
| `show.start` | 発表を始める | `from?` |
| `show.next` / `show.prev` / `show.stop` | 発表中に進む・戻る・終える | |
| `text.bold` など | 選んだ図形・文字の書式 | |
| `text.font` / `text.size` | フォント / サイズ | `name` / `size` |
| `edit.replace` | すべて置換 | `find`、`replace`、`case?`、`word?` |
| `file.pdf` / `file.images` / `file.video` | 書き出し（`export` と同じ） | フォームの項目と `path` |

道具箱（タブ）のコマンドの ID は `"タブ/名前"`（例 `"insert/表"`、`"design/テーマ"`）です。`commands` で探してください。

### AI からは実行できないもの

人が画面でする操作は `not_supported` を返します。理由は `commands` の `notForAi` に書いてあります。

- 印刷（Windows の印刷ダイアログでプリンターを選ぶため。PDF に書き出してください）
- スクリーンショットの挿入・画面録画（画面の範囲を人がドラッグで選ぶため。AI は `screenshot` メソッドか画像ファイルの挿入を使います）
- 録音（マイクを使うため。音声ファイルの挿入はできます）
- 音声・動画の再生（画面で確かめる操作のため）
- キーボードの移動だけの操作（F6）

## 例（PowerShell）

```powershell
karuslide.exe ai --launch hello
karuslide.exe ai run '{"id":"slide.add","args":{"layout":"タイトルとコンテンツ"}}'
karuslide.exe ai write '{"slide":2,"shape":"title","text":"今期のまとめ","format":{"bold":true,"color":"#4F5BD5"}}'
karuslide.exe ai read '{"slide":2}'
karuslide.exe ai run '{"id":"insert/図形","args":{"item":"四角形: 角を丸くする","rect":[80,120,240,90]}}'
karuslide.exe ai save '{"path":"C:\\work\\まとめ.pptx","overwrite":true}'
karuslide.exe ai export '{"path":"C:\\work\\まとめ.pdf"}'
karuslide.exe ai --headless --file C:\work\まとめ.pptx --script steps.json
```
