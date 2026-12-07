---
layout: home
hero:
  name: Lertaro
  text: 可擴展的 Windows 本地檔案搜尋與啟動工具
  tagline: 基於後台 USN / MFT 索引與模糊比對，支援中文拼音搜尋、檔案對話方塊整合與開放的 .NET 10 插件生態。
  image:
    src: /logo.svg
    alt: Lertaro Logo
securityWarning:
  title: "安全警告：僅信任官方來源"
  details: "為確保安全，請僅透過下方官方連結下載 Lertaro。請勿執行來自未經驗證來源或倉庫的檔案。"
features:
  - icon: 💡
    title: 開源檔案搜尋與效率啟動器
    details: 面向 Windows 的開源檔案檢索與啟動工具，基於 .NET 10 與 WPF 建構，支援按需擴展。
  - icon: ⚡
    title: USN 與 MFT 後台索引
    details: 讀取 NTFS 的 MFT 建立索引，並透過 USN Journal 追蹤 NTFS / ReFS 變更，同時支援 FAT32 / exFAT 變動監聽與網絡共享快取。
  - icon: 🎯
    title: fzf 模糊比對與多語言別名
    details: 支援字元跳躍模糊比對、磁碟機/路徑與類型篩選，內建拼音及重音別名引擎，便於檢索中文與多語言檔案名。
  - icon: 🖱️
    title: 檔案對話方塊與管理器整合
    details: 支援 Windows 原生開啟/儲存對話方塊、檔案總管、Total Commander、Directory Opus 等多種檔案管理器。
  - icon: 🎬
    title: 動作選單與內建預覽面板
    details: 按 Ctrl+O 呼出動作選單與原生 Shell 右鍵選單，按 Alt+P 開關內建預覽面板（可選接入第三方 QuickLook）。
  - icon: 📊
    title: 基於索引的磁碟空間分析
    details: 直接利用已有記憶體索引產生矩形樹圖（Treemap），無需重新掃描磁碟即可逐層查看大檔案和資料夾。
  - icon: 🧩
    title: 開放插件 SDK 與生態相容
    details: 提供 .NET 10 官方 C# 插件 SDK，支援擴展搜尋源、動作與視窗適配，並內建 Flow Launcher 社群插件橋接。
  - icon: 🛡️
    title: 三程序隔離與離線優先隱私
    details: 索引服務、桌面介面與鉤子程序彼此隔離。本地索引與檢索離線運行且零遙測；聯網插件與更新檢查僅按需連接。
---
