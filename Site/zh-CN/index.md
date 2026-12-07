---
layout: home
hero:
  name: Lertaro
  text: 可扩展的 Windows 本地文件搜索与启动工具
  tagline: 基于后台 USN / MFT 索引与模糊匹配，支持中文拼音搜索、文件对话框集成与开放的 .NET 10 插件生态。
  image:
    src: /logo.svg
    alt: Lertaro Logo
securityWarning:
  title: "安全警告：仅信任官方来源"
  details: "为确保安全，请仅通过下方官方链接下载 Lertaro。请勿运行来自未经验证的来源或仓库的文件。"
features:
  - icon: 💡
    title: 开源文件搜索与效率启动器
    details: 面向 Windows 的开源文件检索与启动工具，基于 .NET 10 与 WPF 构建，支持按需扩展。
  - icon: ⚡
    title: USN 与 MFT 后台索引
    details: 读取 NTFS 的 MFT 建立索引，并通过 USN Journal 跟踪 NTFS / ReFS 变更，同时支持 FAT32 / exFAT 变动监听与网络共享缓存。
  - icon: 🎯
    title: fzf 模糊匹配与多语言别名
    details: 支持字符跳跃模糊匹配、盘符/路径与类型筛选，内置拼音及重音别名引擎，便于检索中文与多语言文件名。
  - icon: 🖱️
    title: 文件对话框与管理器集成
    details: 支持 Windows 原生打开/保存对话框、文件资源管理器、Total Commander、Directory Opus 等多种文件管理器。
  - icon: 🎬
    title: 动作菜单与内置预览面板
    details: 按 Ctrl+O 呼出动作菜单与原生 Shell 右键菜单，按 Alt+P 开关内置预览面板（可选接入第三方 QuickLook）。
  - icon: 📊
    title: 基于索引的磁盘空间分析
    details: 直接利用已有内存索引生成矩形树图（Treemap），无需重新扫描磁盘即可逐层查看大文件和文件夹。
  - icon: 🧩
    title: 开放插件 SDK 与生态兼容
    details: 提供 .NET 10 官方 C# 插件 SDK，支持扩展搜索源、动作与窗口适配，并内置 Flow Launcher 社区插件桥接。
  - icon: 🛡️
    title: 三进程隔离与离线优先隐私
    details: 索引服务、桌面界面与钩子进程彼此隔离。本地索引与检索离线运行且零遥测；联网插件与更新检查仅按需连接。
---
