# 系統架構設計

Lertaro 採用多處理程序隔離與模組化分層設計，將背景索引、桌面介面與視窗掛鉤彼此隔離，兼顧執行安全與穩定性。

<ArchitectureDiagram />

## 1. 三處理程序隔離模型

為了規避單一元件異常導致整個系統當機，並將 Windows 特權限制在最小範圍內，Lertaro 的執行階段被明確劃分為三個獨立的處理程序：

### 1. 背景索引服務（`Lertaro.Service.exe`）

- **執行身分**：以 Windows 系統級 `LocalSystem` 身分常駐執行的 Windows 服務。
- **職責範圍**：負責全盤檔案索引與增量監聽。直接讀取 NTFS / ReFS 磁碟底層的 USN 變更記錄檔與 \$MFT 主檔案表；即時監聽 FAT32 / exFAT 磁碟變更；定時抓取並快取 SMB / NAS 網路共用。
- **安全與效能考量**：執行在 SYSTEM 級別使服務無需快顯任何 UAC 提權快顯視窗即可直接讀取原始磁碟卷的中繼資料；同時透過高效能具名管道向使用者態 App 返回檢索結果，避免前景 UI 處理程序持有不必要的全域高權限。

### 2. 使用者互動主程式（`Lertaro.App`）

- **執行身分**：標準 Windows 使用者態、Session 隔離的 WPF 前景桌面應用程式。
- **職責範圍**：承載快速搜尋置中浮動視窗、完整主搜尋視窗、設定中心、全域快速鍵分發、動作選單（`Ctrl+O`）以及 QuickLook 檔案即時預覽介面。
- **IPC 橋樑與 CLI 裝載**：透過雙向具名管道 `LertaroPipe` 與背景 Service 溝通（`Core.Services.Search.SearchService` 是 App 側的客戶端）；同時，App 自身還裝載了一條面向目前使用者的專屬具名管道服務（`AppSearchPipeService`），使外部伴隨工具（如 `lff` 命令列工具）能直接複用 App 已經建置好的記憶體別名表、外掛模組提供者與網路磁碟快取，無需重複初始化。

### 3. 全域鍵盤攔截與視窗適配處理程序（`Lertaro.Service --hook`）

- **執行身分**：由背景服務拉起的獨立輔助處理程序。預設沿用目前使用者的權杖執行，**僅當登入帳號是系統管理員且使用者於「設定 → 通用 → 系統」啟用提權掛鉤時才以提權方式啟動**；否則下述針對管理員視窗的跨 UIPI 互動不會生效。
- **職責範圍**：裝載低階全域鍵盤攔截（Low-Level Keyboard Hook）與滑鼠全域監聽。
- **UIPI 權限突破與當機隔離**：在 Windows 安全體系中，低完整性級別的使用者態處理程序無法向以管理員身分執行的最高權限視窗發送視窗訊息或模擬輸入（UIPI 隔離）。透過在該 Hook 處理程序中執行視窗整合適配器（[`IActivePathCollector`、`IFileDialogAdapter`、`IInlineSearchAdapter`](./sdk/system-adapters)），當 Hook 以提權方式執行時，Lertaro 便能讀取並驅動由管理員身分啟動的檔案總管、Total Commander 或第三方對話方塊。同時，底層攔截出現異常也不會影響主 App 處理程序的正常執行。

## 2. 共用核心層（Shared Core Library）

`Lertaro.Core` 是被 Service、App 和 Hook 處理程序同時引用的基礎類別庫，主要包含以下關鍵模組：

- **自研 fzf 模糊比對引擎（`Core/SearchIndex/Fzf/*`）**：實現基於 `fzf` 思路的跳躍字元模糊比對、子字串分段與字元級反白計算，配合 `SearchQueryParser` 處理磁碟機定向與路徑模式切分。
- **欄式記憶體索引（`Core/IndexV2/*`）**：採用記憶體對應欄式快照（Columnar Snapshot）與記憶體增量覆蓋層（Delta Overlay），支援快速索引檢索與增量更新。
- **二進位 IPC 通訊契約**：定義了 `SearchRequestMessage`、`SearchRequestBinarySerializer` 等緊湊的二進位通訊協定，用於多處理程序間高效通訊。
- **統一多處理程序記錄系統（`Logger`）**：分別輸出至 `service.log`、`app.log` 與 `hook.log`，並由 App 的設定中心記錄檢視器統一代理讀取與呈現。

## 3. 外掛模組系統在架構中的定位

所有第三方及內建外掛模組均基於 `Lertaro.PluginSdk` 建置，由 `Lertaro.App` 處理程序在啟動時自動反映掃描並載入：

- **零特權直接通訊**：外掛模組自身的程式碼與載入它的處理程序在同程序內執行——通常是 App，但 Service 也會載入的兩種類別請看下一項。程式碼本身不會自行跨越處理程序邊界，因此需要註冊自訂目錄索引的外掛模組會透過 `DirectoryIndexerService` 委派這項工作，而不是自己去周遊磁碟。
- **選擇性雙重載入機制**：搜尋來源、動作與介面擴充元件僅在 App 處理程序中執行。有三類元件會被額外載入到其他處理程序：視窗與檔案對話方塊適配器（`IActivePathCollector`、`IFileDialogAdapter`、`IInlineSearchAdapter`）會進入 Hook 處理程序，以處理跨權限的視窗自動化；而 `IAliasProvider` 與 `ITranslationProvider` 也會由 **Service** 載入（`ServicePluginLoader`），因為索引器要建置別名資料列，需要與介面顯示相同的轉寫與命名。
