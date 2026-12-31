<p align="center">
  <img src="../logo.svg" alt="Lertaro logo" width="120">
</p>

# Lertaro

[English](../README.md) | [简体中文](zh-CN.md) | 繁體中文（香港） | [繁體中文（台灣）](zh-TW.md) | [日本語](ja-JP.md) | [한국어](ko-KR.md) | [Español](es-ES.md)

> [!CAUTION]
> **安全警告：請僅從官方來源下載 Lertaro。** 為確保安全，請僅從官方倉庫、官方網站和 [GitHub Releases](https://github.com/Lertaro/Lertaro/releases) 下載 Lertaro。請勿下載或執行來自未經驗證的來源或倉庫的檔案。

Lertaro 是面向 Windows 的開源檔案搜尋與效率啟動工具，基於 .NET 10 / WPF。透過後台索引快速尋找檔案、資料夾與應用程式，並將搜尋、預覽與目錄跳轉融入日常工作。

[使用者手冊](https://lertaro.github.io/zh-HK/user-guide/) · [開發手冊](https://lertaro.github.io/zh-HK/dev-guide/) · [私隱政策](https://lertaro.github.io/zh-HK/privacy/) · [發布下載](https://github.com/Lertaro/Lertaro/releases) · [問題反饋](https://github.com/Lertaro/Lertaro/issues)

## 主要功能

- **檔案搜尋**：NTFS 使用 MFT 建立索引，NTFS / ReFS 透過 USN 日誌追蹤變動；支援 FAT32 / exFAT 與網絡共享。提供模糊比對、多關鍵詞、路徑與類型篩選，以及中文全拼和首字母搜尋。
- **文件內容搜尋**：內容搜尋插件可索引純文字、Markdown、PDF 和 Office 文件正文，顯示匹配片段；設定監測資料夾後，用 `cs 關鍵詞` 搜尋。
- **視窗與目錄導航**：快速視窗、完整搜尋視窗與內嵌搜尋，支援 Windows 開啟/儲存對話方塊、檔案總管及 Total Commander、Directory Opus 等檔案管理器；提供快速跳轉與導航選單。
- **檔案操作與預覽**：複製、移動、重新命名、刪除、原生右鍵選單，以及圖片、純文字、影音和資料夾預覽；可選接入第三方 QuickLook。
- **收藏與工作區**：快速啟動集中展示常用項目、收藏和歷史記錄；快速面板按工作區整理資料夾、最近檔案與拖放操作，支援關聯前景應用程式。
- **空間分析**：利用已有索引產生磁碟空間矩形樹圖，逐層查看大檔案和資料夾。
- **效率插件**：計算機、網頁搜尋、翻譯、瀏覽器書籤與歷史記錄、程序管理、視窗切換、自訂指令等；提供 C# 插件 SDK 與 Flow Launcher 插件橋接。
- **終端與外部整合**：`lff` 支援互動查找、指令碼查詢和 JSON 輸出；`lertaro://` 可從外部開啟搜尋或設定，另有可選的 Everything IPC 相容服務。
- **局域網傳輸與個人化**：內建 LocalSend 協議相容傳輸，可傳送檔案、資料夾與純文字；支援主題、多語言、快速鍵自訂與設定備份還原。

本地檔案索引與檢索可離線使用。網頁搜尋、翻譯與更新檢查等功能按需聯網；LocalSend 使用局域網。索引服務、前景介面與視窗整合輔助程序分開運行。

## 下載與安裝

支援 **Windows 10 / 11，x64 與 ARM64**。運行需要對應架構的 **.NET 10 Desktop Runtime**；安裝程式會檢測並補裝，便攜版可執行隨附的 `install-dotnet-runtime.bat` 安裝。

請從本倉庫的 [GitHub Releases](https://github.com/Lertaro/Lertaro/releases) 取得官方發布套件：

| 架構 | 安裝版（推薦） | 便攜版 |
| --- | --- | --- |
| x64（Intel / AMD） | [Lertaro-Setup.exe](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Setup.exe) | [Lertaro-Portable.zip](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Portable.zip) |
| ARM64（Windows on ARM） | [Lertaro-Setup-arm64.exe](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Setup-arm64.exe) | [Lertaro-Portable-arm64.zip](https://github.com/Lertaro/Lertaro/releases/latest/download/Lertaro-Portable-arm64.zip) |

安裝版執行安裝程式，便攜版完整解壓後執行 `Lertaro.App.exe`。首次啟動需要管理員確認以安裝索引服務。便攜版安裝服務後，更新或刪除程式目錄同樣需要管理員權限；刪除前請先執行 `portable-cleanup.bat` 清理服務。詳見[快速上手](https://lertaro.github.io/zh-HK/user-guide/getting-started)。

### 使用 Scoop

已安裝 [Scoop](https://scoop.sh/) 後，先在普通 PowerShell 終端加入官方 bucket：

```powershell
scoop bucket add lertaro https://github.com/Lertaro/Lertaro
```

然後在同一使用者的**管理員 PowerShell 終端**中安裝：

```powershell
scoop install --global lertaro/lertaro-np
```

升級時先刷新 bucket，再更新軟件（管理員終端）：

```powershell
scoop update
scoop update --global lertaro-np
```

解除安裝（管理員終端）：

```powershell
scoop uninstall --global lertaro-np
```

`lertaro-np` 透過官方安裝程式安裝到已有註冊目錄或預設的 Program Files，Scoop 目錄用於保存安裝程式和套件記錄。升級保留原安裝目錄，解除安裝保留使用者設定。安裝後從開始選單啟動 Lertaro；新開終端即可使用 `lff`。

Scoop、手動安裝與 WinGet 共用同一份安裝，應選擇單一渠道維護；內建更新不會同步 Scoop 的版本記錄。WinGet 收錄狀態、同版本強制重裝和故障日誌說明見[套件管理器指南](../dev-docs/package-managers.md)（簡體中文）。

## 快速上手

1. 啟動 `Lertaro.App.exe`，完成服務安裝，在 **設定 → 運行狀態** 查看首次索引進度；在索引設定中選擇磁碟機或新增資料夾。
2. 雙擊同一個 `Ctrl` 鍵呼出快速視窗，輸入檔案名、應用名或拼音，按 `↑` / `↓` 選擇，`Enter` 開啟，`Ctrl+Enter` 定位所在目錄。
3. 在 **設定 → 插件** 啟用和設定擴展功能；內容搜尋需要先設定監測資料夾。

| 預設按鍵 | 功能與使用位置 |
| --- | --- |
| 雙擊 `Ctrl` | 呼出/隱藏快速視窗 |
| `Ctrl+F` | 在快速視窗中開啟完整搜尋視窗 |
| `Ctrl+O` | 在快速視窗中開啟動作選單；完整視窗使用右鍵選單 |
| `Alt+P` | 在支援預覽的視窗切換預覽面板 |
| `Ctrl+G` | 在檔案對話方塊中跳轉到最近瀏覽的目錄 |
| `Ctrl+F2` | 呼出快速面板 |

`lff` 查詢需要 Lertaro App 正在運行。安裝版勾選加入 PATH（Scoop 安裝會自動選取），然後新開終端：

```powershell
lff --search 'report' --limit 20
```

更多用法：[搜尋語法](https://lertaro.github.io/zh-HK/user-guide/search-syntax) · [快速鍵](https://lertaro.github.io/zh-HK/user-guide/hotkeys) · [命令列](https://lertaro.github.io/zh-HK/user-guide/cli) · [故障排查](https://lertaro.github.io/zh-HK/user-guide/troubleshooting)

## 從原始碼建構

在 Windows 上安裝 .NET 10 SDK，取得原始碼後執行：

```powershell
git clone https://github.com/Lertaro/Lertaro.git
cd Lertaro
.\build_and_run.bat
```

該指令碼會停止正在運行的 Lertaro 介面與服務，編譯 App、Service、CLI 與插件，再啟動開發版本。

發布打包使用 `make.bat`，還需 PowerShell 7、64 位元 Inno Setup 7，以及與更新器公鑰匹配的 `LERTARO_SIGNING_KEY`。它會在 `dist/` 產生兩種架構的安裝程式、便攜包和簽章；設定方法見[發布鏈路](../dev-docs/gitlab-self-hosted-runner.md)（簡體中文），插件開發見[開發手冊](https://lertaro.github.io/zh-HK/dev-guide/)。

## 反饋與貢獻

歡迎提交 [Issue](https://github.com/Lertaro/Lertaro/issues) 或 Pull Request。回報問題時請附版本號、Windows 版本與架構、安裝方式、重現步驟及相關日誌；開發前可查閱[維護文檔](../dev-docs/README.md)（簡體中文）。

## 授權條款

[MIT License](../LICENSE)。
