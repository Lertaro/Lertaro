<p align="center">
  <img src="../logo.svg" alt="Lertaro logo" width="120">
</p>

# Lertaro

[English](../README.md) | [简体中文](zh-CN.md) | [繁體中文（香港）](zh-HK.md) | [繁體中文（台灣）](zh-TW.md) | 日本語 | [한국어](ko-KR.md) | [Español](es-ES.md)

> [!CAUTION]
> **セキュリティ警告：公式ソースのみから Lertaro をダウンロードしてください。** 安全のため、Lertaro は公式リポジトリ、公式ウェブサイト、[GitHub Releases](https://github.com/Lertaro/Lertaro/releases) からのみダウンロードしてください。未確認のソースやリポジトリからファイルをダウンロードしたり実行したりしないでください。

Lertaro は .NET 10 / WPF で構築された Windows 向けのオープンソースファイル検索・ランチャーツールです。バックグラウンドインデックスによりファイル、フォルダー、アプリケーションを素早く探し、検索・プレビュー・フォルダー移動を日々の作業に統合します。

[ユーザーマニュアル](https://lertaro.github.io/ja-JP/user-guide/) · [開発者マニュアル](https://lertaro.github.io/ja-JP/dev-guide/) · [プライバシーポリシー](https://lertaro.github.io/ja-JP/privacy/) · [リリース](https://github.com/Lertaro/Lertaro/releases) · [不具合を報告](https://github.com/Lertaro/Lertaro/issues)

## 主な機能

- **ファイル検索**：NTFS では MFT からインデックスを構築し、NTFS / ReFS の変更を USN ジャーナルで追跡します。FAT32 / exFAT やネットワーク共有にも対応し、あいまい検索、複数キーワード、パス・種類フィルター、中国語ピンイン（フル・頭文字）検索を利用できます。
- **ドキュメント本文検索**：コンテンツ検索プラグインがテキスト、Markdown、PDF、Office 文書の本文をインデックスし、一致箇所のスニペットを表示します。監視フォルダーを設定したうえで `cs キーワード` で検索できます。
- **ウィンドウとフォルダーナビゲーション**：クイック検索、フル検索、インライン検索ウィンドウが Windows の開く/保存ダイアログ、エクスプローラー、Total Commander、Directory Opus などのファイルマネージャーと連携し、クイックジャンプやナビゲーションメニューを提供します。
- **ファイル操作とプレビュー**：コピー、移動、名前変更、削除、標準右クリックメニューに対応。画像・テキスト・メディア・フォルダーのプレビュー機能を備え、スタンドアロンの QuickLook アプリとの任意連携も利用できます。
- **お気に入りとワークスペース**：クイック起動でピン留め項目・お気に入り・履歴をまとめて呼び出せます。クイックパネルはフォルダー、最近のファイル、ドラッグ＆ドロップ操作をワークスペース単位で整理し、前面アプリに応じた自動切り替えも可能です。
- **ディスク容量分析**：既存インデックスからツリーマップを表示し、大きなファイルやフォルダーを階層的に確認できます。
- **生産性プラグイン**：電卓、Web 検索、翻訳、ブラウザーのブックマークと履歴、プロセス管理、ウィンドウ切り替え、カスタムコマンドなどを収録。C# プラグイン SDK と Flow Launcher プラグインブリッジも備えています。
- **ターミナルと外部連携**：`lff` で対話選択、スクリプト検索、JSON 出力が可能です。`lertaro://` プロトコルによる外部起動や、任意の Everything IPC 互換サービスにも対応します。
- **LAN 転送とカスタマイズ**：内蔵の LocalSend プロトコル実装でファイル・フォルダー・テキストを送信できます。テーマ、言語、ショートカットのカスタマイズや設定のバックアップ・復元にも対応しています。

ローカルファイルのインデックス作成と検索はオフラインで動作します。Web 検索、翻訳、更新確認などは必要時にインターネットを使用し、LocalSend はローカルネットワークを使用します。インデックスサービス、デスクトップ UI、ウィンドウ統合ヘルパーは別プロセスで動作します。

## ダウンロードとインストール

**Windows 10 / 11（x64 / ARM64）** に対応しています。動作には対応アーキテクチャの **.NET 10 Desktop Runtime** が必要です。インストーラーは不足時に自動検出し導入します。ポータブル版は同梱の `install-dotnet-runtime.bat` を実行してください。

公式パッケージは [GitHub Releases](https://github.com/Lertaro/Lertaro/releases) からダウンロードできます：

| アーキテクチャ | インストーラー（推奨） | ポータブル版 |
| --- | --- | --- |
| x64（Intel / AMD） | [Lertaro-Setup.exe](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Setup.exe) | [Lertaro-Portable.zip](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Portable.zip) |
| ARM64（Windows on ARM） | [Lertaro-Setup-arm64.exe](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Setup-arm64.exe) | [Lertaro-Portable-arm64.zip](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Portable-arm64.zip) |

インストーラーを実行するか、ポータブル ZIP を展開して `Lertaro.App.exe` を起動してください。初回起動時にインデックスサービスを登録するための管理者承認が必要です。サービス登録後のポータブル版は更新やフォルダー削除にも管理者権限が必要になるため、削除前に `portable-cleanup.bat` を実行してサービスを解除してください。詳細は[はじめに](https://lertaro.github.io/ja-JP/user-guide/getting-started)を参照してください。

### Scoop を使う

[Scoop](https://scoop.sh/) を導入済みであれば、まず通常の PowerShell 端末で公式 bucket を追加します：

```powershell
scoop bucket add lertaro https://github.com/Lertaro/Lertaro
```

次に、同じユーザーの**管理者 PowerShell 端末**からインストールします：

```powershell
scoop install --global lertaro/lertaro-np
```

アップグレード時は管理者端末で bucket を更新してからパッケージを更新します：

```powershell
scoop update
scoop update --global lertaro-np
```

アンインストール（管理者端末）：

```powershell
scoop uninstall --global lertaro-np
```

`lertaro-np` は公式インストーラーを実行し、既存の登録先または既定の Program Files に配置します。Scoop ディレクトリにはインストーラーとパッケージ記録が保存されます。アップグレードではインストール先を維持し、アンインストールでもユーザー設定は保持されます。スタートメニューから Lertaro を起動し、新しい端末を開いて `lff` を利用してください。

Scoop、手動インストール、WinGet は単一のインストール先を共有するため、いずれか 1 つの経路で管理してください。アプリ内アップデーターは Scoop のバージョン記録を更新しません。WinGet の掲載状況、同一バージョンの再インストール、インストールログの詳細は[パッケージマネージャーガイド](../dev-docs/package-managers.md)（中国語）を参照してください。

## はじめに

1. `Lertaro.App.exe` を起動してサービス登録を完了し、**設定 → サービスの状態** で初回インデックスの進捗を確認します。インデックス設定からドライブ選択やフォルダー追加を行えます。
2. 同じ `Ctrl` キーを 2 回押してクイック検索を開きます。ファイル名・アプリ名・ピンインを入力し、`↑` / `↓` で選択、`Enter` で開く、`Ctrl+Enter` で保存先を表示します。
3. **設定 → プラグイン** で拡張機能を有効化・設定します。コンテンツ検索を使うには、先に監視フォルダーを設定してください。

| 既定のショートカット | 動作と使用箇所 |
| --- | --- |
| `Ctrl` を 2 回押す | クイック検索の表示/非表示 |
| `Ctrl+F` | クイック検索からフル検索ウィンドウを開く |
| `Ctrl+O` | クイック検索でアクションメニューを開く（フル検索では右クリック） |
| `Alt+P` | プレビュー対応ウィンドウでプレビューパネルを切り替え |
| `Ctrl+G` | ファイルダイアログで直前に閲覧したフォルダーへ移動 |
| `Ctrl+F2` | クイックパネルを開く |

`lff` の利用には Lertaro App が起動している必要があります。インストーラーで PATH 追加を選択し（Scoop では自動選択）、新しい端末を開いて実行します：

```powershell
lff --search 'report' --limit 20
```

詳細：[検索構文](https://lertaro.github.io/ja-JP/user-guide/search-syntax) · [ホットキー](https://lertaro.github.io/ja-JP/user-guide/hotkeys) · [コマンドライン](https://lertaro.github.io/ja-JP/user-guide/cli) · [トラブルシューティング](https://lertaro.github.io/ja-JP/user-guide/troubleshooting)

## ソースからのビルド

Windows に .NET 10 SDK をインストールし、ソースを取得して実行します：

```powershell
git clone https://github.com/Lertaro/Lertaro.git
cd Lertaro
.\build_and_run.bat
```

このスクリプトは実行中の Lertaro アプリとサービスを停止し、App、Service、CLI、プラグインをビルドしてから開発ビルドを起動します。

リリースパッケージ生成には `make.bat` を使用します。別途 PowerShell 7、64 ビット版 Inno Setup 7、およびアップデーターの公開鍵に対応する `LERTARO_SIGNING_KEY` が必要です。`dist/` に両アーキテクチャのインストーラー、ポータブル ZIP、署名ファイルを生成します。設定は[リリース手順](../dev-docs/gitlab-self-hosted-runner.md)（中国語）、プラグイン開発は[開発者マニュアル](https://lertaro.github.io/ja-JP/dev-guide/)を参照してください。

## フィードバックと貢献

[Issue](https://github.com/Lertaro/Lertaro/issues) や Pull Request を歓迎します。不具合報告の際は、アプリバージョン、Windows バージョンとアーキテクチャ、インストール方式、再現手順、関連ログを添えてください。コントリビュート前に[メンテナー向けドキュメント](../dev-docs/README.md)（中国語）をご確認ください。

## ライセンス

[MIT License](../LICENSE)。
