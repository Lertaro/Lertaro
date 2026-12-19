# Lertaro 设置界面体验重构方案（修订 v2）

> **分支差异特别说明（搜索语法帮助页 `SearchSyntaxSettingsPage`）**：该帮助页面仅存在于 `regex` 分支，`main` 与 `feat/setting-ui` 分支不存在。本方案**暂不处理**该页面，也不为其设计迁移或路由映射；待后续分支合流时再决定是否并入「搜索与排序」分区。

除常规设置查找外，部分操作与位置规则也经常引起用户困惑，例如内嵌搜索窗口的右上角位置是次选（优先选择窗口正下方，放不下时才回到窗口内上方/右上区域）；如何移动或临时关闭内嵌搜索窗口（拖动 logo 移动、中键临时关闭当前宿主、右键 logo 回归默认位置等）缺乏显式提示。本方案将这些问题一并纳入解决范围。

## Context（背景与根因诊断）

当前 Lertaro 的设置界面导致约 50% 近期 issue 反复询问已有功能，结合代码库现状定位出五个根因：

1. **信息架构按代码模块而非用户意图划分**：打开设置默认落入诊断页「运行状态（Service）」（日志与服务心跳）；「通用（General）」承担了 6 个子标签页，`GeneralSettingsSystemTab.xaml` 单页混装 25+ 项无关配置（启动、提权钩子、GitHub 镜像/Token、模糊匹配、内嵌搜索尺寸、第三方文件管理器、界面语言等）。
2. **核心高频能力被埋在 4 层插件树深处**：
   - `Plugins/CoreExtensions/CoreExtensionsPlugin.cs` 将「自定义应用搜索文件夹（便携软件）」「资源管理器内嵌窗口行为」「搜索/自定义过滤器」「缩略图后缀」「快速面板 · 最近文件」「命令解释器」埋在 插件 → 核心功能扩展插件 → 配置 → 子标签；最近拆分的桌面内嵌适配器 `ExplorerDesktopInlineSearchAdapter`（默认禁用）也在插件组件列表中。
   - `Plugins/ContentSearch/ContentSearchPlugin.cs` 将全文正文搜索（触发词 `cs`、监测目录、后缀、上限、重建索引）埋在 插件 → 内容搜索 → 配置。
3. **同一主题跨页撕裂**：「优先级」分散在 索引 → 索引规则、通用 → 快速搜索窗口 → 结果类型优先级 与 插件 → 核心功能扩展 → 自定义应用搜索文件夹（导致 `ExclusionsTab.xaml` 顶部堆叠 6 段共约 490 字提示文字互相“指路”，其中 `Exclusions_ProgramPriorityHint` 同时引用 3 条旧路径）；「内嵌搜索」一半在 通用 → 系统、一半在 CoreExtensions；「更新」开关在 通用 → 系统、按钮在 关于；「语言」在 通用 → 系统、外观在 外观。
4. **设置搜索仅匹配单一正式标签**：`App/Views/Settings/SettingsWindowSearchExtensions.cs`（第 239–243 行）仍调用旧字符串重载 `FuzzyMatcher.IsMatch(query, candidate.entry.Label)` / `ComputeMatchWeight` 仅匹配显示名，不搜描述、不搜面包屑、无口语同义词，且结果塞在 320px 窄弹层中；`SearchSettingsInstantProvider.cs`（`set xxx`）存在相同局限。同时 `BuildAllEntries` 在搜索首次按键时会访问 `vm.Plugins.Plugins`，触发全量插件反射。
5. **多窗口概念与隐蔽手势缺乏直觉提示**：用户仅凭名称难以区分「快速搜索窗口」「完整搜索窗口」「内嵌搜索」「预览窗口」「快速面板」「快速导航」，且项目无在线服务器、不允许塞入大体积图片/视频；`InlineSearchWindow` 未设置 `SearchBox.IconClickHint`，其位置规则与 logo 拖动/中键/右键手势完全没有提示。

## 预期目标（按优先级）

1. **搜索即直达**：设置搜索与 `set xxx` 共享 Host 侧多字段语义引擎，支持大白话/口语/描述/面包屑与跨字段组合词命中，且首键响应无明显卡顿；
2. **常用设置 1–2 次点击直达**：消除「通用」大杂烩与「运行状态」默认首屏，将核心插件高频项投影至主设置页，阅读负担大幅降低；
3. **文案精准克制**：展示文案与搜索语义解耦，消灭静态文字墙与旧路径指引；
4. **零图片/零视频直观引导**：极简纯 XAML 几何示意图 +「打开看看」+ 5 窗口就地设置入口 + 内嵌手势与位置显式说明；
5. **不打扰的轻量上手**：在「概览」页内嵌可折叠 3 步快速上手卡，零独立弹窗干扰，拦截高频基础提问。

---

## 设计参考与核心范例

| 目标优先级 | 借鉴范例 | 落地到 Lertaro 的具体做法 |
| --- | --- | --- |
| 1. 搜索可用性高 | VS Code Settings Search + macOS System Settings（多字段 + 同义词 + 宽结果视图） | 复用 `Core/SearchIndex/FuzzyQuery.cs`，联合匹配「标题 / 口语同义词 / 面包屑 / 副标」，升级为宽幅结果面板，并通过 `SettingsSearchService` 统一服务 `set xxx`。 |
| 2. 常用设置易查找、易读性 | Windows 11 设置（首页高频卡片 + 统一 SettingsCard 列表）+ Raycast（核心功能扁平一级化） | 侧栏按用户心智重组为 8 主 + 2 底分区；首屏改为「概览（Home）」；将 CoreExtensions 与 ContentSearch 高频配置投影至主设置页（唯一编辑入口）。 |
| 3. 文本准确、不啰唆 | Apple HIG / Linear（展示文案与搜索元数据解耦 + 渐进披露） | 统一三层信息结构：① 精炼准确标题（≤12 字，写作规范）② 一句话结果导向副标（≤28 字，写作规范）③ 边界规则/语法示例收进可展开 ⓘ 面板；口语提问词全部放进隐藏同义词表。 |
| 4. 零体积直观示例 & 手势清晰 | PowerToys（模块顶部示意横幅 + 立即体验）改良为 极简 XAML 几何示意 | 用极简 WPF 几何色块绘制 6 套轻量窗口示意图（每套 ≤ 25 行 XAML、无内嵌小字、总增重 < 5 KB），配快捷键徽章 +「打开看看」真实窗口演示 + 5 窗口就地直达入口 + 内嵌手势提示。 |

---

## 目标信息架构（IA 重组方案）

左侧导航按使用频率重构（保留紧凑折叠能力 `SettingsSidebarLayout.cs`，并将旧版 `lertaro://settings/page/<OldSection>` 映射到新位置以保证向后兼容；注：`SearchSyntax` 仅存在于 `regex` 分支，本阶段不纳入）：

### 主导航区

1. **概览（Home）**（默认首屏，替代原「运行状态」）
   - **可折叠 3 步快速上手卡**（新用户默认展开、老用户默认折叠；可随时通过快捷帮助条重开）：整合核心用法与高频开关，替代独立新手弹窗。
   - **服务状态精简条**：正常时仅显示一行绿灯与已索引总数，并常驻「查看运行日志」小链接；异常/未安装/钩子未提权时高亮为操作卡片（附一键安装/修复/开启高完整性/打开日志）。
   - **高频常用 6 卡片**：呼出快捷键、开机启动、主题与语言、搜文档正文（ContentSearch 开关与直达）、添加便携应用目录（直达「应用来源与便携软件」）、排序与屏蔽规则（直达）。
   - **快捷帮助条**：按钮「30 秒快速上手」（展开/重开上手卡）+ 提示“随时按 `set 关键词` 直达任意设置”。
2. **搜索与排序（Search）**（集中解决“怎么搜、怎么排、搜不到便携软件”）
   - 子页 **匹配与结果排序**：模糊匹配、OR/AND 优先级（收进高级折叠卡）、保留搜索词、结果类型优先级与首字符触发符。
   - 子页 **应用来源与便携软件**：自定义应用搜索文件夹（投影自 CoreExtensions，单独成页，避免与匹配/排序规则混排）。
   - 子页 **类型与自定义过滤器**：内置类型过滤器 + 自定义过滤器（`:@doc` 等）+ 路径/通配符过滤前缀（投影自 CoreExtensions）。
   - 子页 **触发词与命令**：命令解释器（`$`/`#`）、`set` 触发词、查询标记总前导字符（投影自 CoreExtensions）。
3. **窗口与交互（Windows）**（集中所有窗口形态，每子页顶部配极简几何示意图 + 快捷键徽章 +「打开看看」；子页共 7 个，**不使用横向子标签条**，改用左侧二级竖排导航或卡片式入口，保证最小宽度 880、200% DPI 与长语种不溢出）
   - 子页 **快速搜索窗口**：原 Layout（尺寸、显示器、时钟、剪贴板自动填入、类型筛选栏）。
   - 子页 **快速启动（整体保留、不拆分）**：启用快速启动面板、显示快捷键徽章、手动快速启动项目、数据源。原 `QuickLaunchSettingsPage.xaml` 一页完整迁入。
   - 子页 **完整搜索窗口**：原 SearchWindow（尺寸、单实例、重复热键关闭、列/侧栏/动作菜单顺序）。
   - 子页 **内嵌搜索与文件管理**：合并原 通用→系统 的内嵌宽度/条数/自动跟随/显示已打开文件夹 + 投影 CoreExtensions 的内嵌双击打开与快捷命令 + Explorer 新标签页 + 第三方文件管理器 + **桌面内嵌搜索开关**（联动 `ExplorerDesktopInlineSearchAdapter` 组件启用状态）；新增「显示位置」卡片（`优先窗口下方（放不下时窗口内上方/右上）` / `始终窗口内右上`——并注明对自定义 `IInlineSearchDockAnchor` 适配器与桌面模式保持原有停靠策略）与「操作手势」说明（拖动 logo 移动、中键临时关闭当前宿主、右键 logo 重置位置）。
   - 子页 **预览与缩略图**：合并原 预览窗口 尺寸 + 预览与缩略图提供者顺序 + 投影 CoreExtensions 的缩略图后缀列表。
   - 子页 **快速面板**：原 快速面板 工作区与插件标签 + 投影 CoreExtensions 的「最近文件」目录/数量/时间 + 面板专属黑名单（**唯一编辑入口**）。
   - 子页 **快速导航**：原 快速导航 提供者顺序 + 双击/中键/快捷键触发设置联动。
4. **索引与正文搜索（Index）**
   - 子页 **文件索引**：本地驱动器、网络驱动器、WSL、文件夹索引（保持原有独立标签或分组卡片）。
   - 子页 **内容搜索（搜正文）**：投影提升自 ContentSearch 插件：总开关/触发词 `cs`、监测文件夹白名单、文件后缀、单文件与数据库上限、排除正则、清空/重建索引按钮与实时状态；在影响索引扫描的字段旁明确标注“应用后将重建正文索引”。
   - 子页 **排除与路径优先级**：重构 `ExclusionsTab.xaml`，顶部放清晰的跨页指引条（“调整应用大类顺序请前往 → 搜索与排序 → 应用来源与便携软件 / 匹配与结果排序”），把原 6 段说明墙压缩为一句话 + 可折叠「规则语法速查（含 `!`/`-`/`+` 与正则提醒）」。
5. **快捷键（Hotkeys）**
   - 子页 **全局与窗口**（按“呼出 / 列表浏览 / 窗口操作”卡片分组）、**插件动作**、**应用黑名单**（仅全局黑名单；快速面板黑名单在快速面板页编辑，此处只给链接，避免双入口）。
6. **收藏与历史（Library）**
   - 子页：收藏夹、历史记录（搜索记录 / 关键字记录 / 查询关联）。快速启动不再放在这里。
7. **局域网传输（LocalSend）**
   - 独立页（未启用时显示简洁开启卡片，启用后展开完整配置与状态）。
8. **扩展插件（Plugins）**
   - 保留插件管理与运行状态；在 CoreExtensions 与 ContentSearch 详情卡增加显眼徽标条「核心配置已整合至对应主设置页 [前往]」，避免普通用户在插件页迷路。
   - **投影字段在插件页只读**：显示只读摘要卡 +「前往设置」按钮，不再提供第二套可编辑控件；组件开关与非投影的高级字段仍在此编辑。徽标文案明确“主设置页修改并在应用后生效；此处仅供查看”。

### 底部固定区（LstSectionsBottom）

9. **外观与语言（Appearance）**：合并原 外观（主题模式、配色卡片、界面字体）+ 原 通用 → 系统 的「界面语言」。
10. **系统与维护（System）**：
    - 子页 **启动与更新**：卡片 1「启动与权限」（开机自启、隐藏托盘、支持管理员程序——标注“应用后重新加载钩子生效”）；卡片 2「版本更新」（检查更新按钮、自动检查、静默更新；GitHub 镜像与 GitHub/GitLab Token 收进默认折叠的「自定义下载源与令牌」）。
    - 子页 **兼容与诊断**：卡片 1「性能与外部兼容」（Everything IPC、硬件加速——标注“需重启应用生效”）；卡片 2「后台服务与运行日志」（原 ServiceSettingsPage、日志等级、允许导出排序详情）。
    - 子页 **备份与关于**：配置导入/导出/还原、数据目录链接、版本信息、项目主页与用户手册。

---

## 彻底消灭「通用大杂烩」的拆分与防膨胀机制

### 1. 彻底移除「通用」入口，原 General 6 个子标签全量拆解归位

不保留任何叫“通用/其他/杂项”的分区，将原 `GeneralSettingsSystemTab.xaml` 及另外 5 个子标签的全部设置按使用对象彻底拆空：

| 原 通用 内的设置项 | 拆解后的新归属 | 默认显隐策略 |
| --- | --- | --- |
| 开机自启、隐藏托盘、高完整性钩子 | 系统 → 启动与更新（启动与权限卡） | 始终展示（仅 3 项） |
| 自动检查更新、静默更新 | 系统 → 启动与更新（版本更新卡） | 始终展示（与「检查更新」合并） |
| GitHub 镜像（3 槽）、GitHub/GitLab Token | 系统 → 启动与更新 → 折叠卡「下载源与令牌」 | 默认折叠（搜索命中自动展开） |
| 界面语言 | 外观与语言 | 始终展示 |
| 模糊匹配、关闭窗口保留搜索内容 | 搜索与排序 → 匹配与结果排序 | 始终展示 |
| OR 优先于 AND | 搜索与排序 → 匹配与结果排序 → 折叠卡「高级匹配语法」 | 默认折叠（附单行示例） |
| 查询标记总前导字符 | 搜索与排序 → 触发词与命令 | 始终展示（附单行示例） |
| Explorer 新标签页、第三方文件管理器、内嵌打开文件夹/对话框自动跟随/宽度/条数 | 窗口与交互 → 内嵌搜索与文件管理 | 分为「打开文件夹」「对话框联动」「内嵌尺寸」「显示位置与手势」4 张聚焦小卡 |
| 快速搜索布局 | 窗口与交互 → 快速搜索窗口 | 顶部配极简几何示意图 |
| 结果类型优先级与触发符 | 搜索与排序 → 匹配与结果排序 | 独立卡片 |
| 完整搜索窗口、预览窗口、预览与缩略图、快速导航 | 窗口与交互 对应独立子页 | 每页顶部配极简几何示意图 |
| Everything IPC 兼容、硬件加速 | 系统 → 兼容与诊断（性能与兼容卡） | 始终展示（仅 2 项，硬件加速带重启标识） |
| 日志等级、允许导出本页排序详情 | 系统 → 兼容与诊断（服务与日志区） | 紧邻日志面板，不干扰日常页 |

### 2. 页面内“80/20 折叠”与防杂乱上限

- 单页默认首屏可见控件 ≤ 6–8 项：一张 SettingsCard 只承担一个具体子主题（2–4 字小标题），杜绝超过 10 项的无标题长表单。
- 统一「高级设置」折叠卡（`SettingsAdvancedExpander`）：将低频、极客、易误触或需要理解底层原理的配置（如 GitHub 镜像/Token、OR/AND 结合律、查询前缀符、内容搜索数据库上限与正则黑名单、硬件加速/排序导出）统一放入所在页面的底部折叠卡，默认收起、标题附带简短摘要提示。
- 搜索命中自动展开折叠卡：`SettingsSearchEntry.Activate` 支持自动将目标所在的 Expander 设为 `IsExpanded = true` 后再滚动高亮，确保“默认收起但搜索零阻力”。

### 3. 长期防退化的新增设置准入规则

- 后续迭代新增设置遵循三步放置规则：① 先定对象（影响哪个窗口/哪个功能就进哪页，严禁新建“杂项”卡片）；② 再定层级（非 80% 用户日常需求放进该页「高级设置」折叠卡）；③ 强制索引门禁（由 `SettingsSearchIndexTests` 静态校验每个 `Row*` 锚点已登记搜索索引，并新增测试校验每条索引都有 `AliasKey`/`DescriptionKey` 且各语种翻译齐全）。

---

## 核心技术与交互设计

### 1. 语义增强搜索（复用 `FuzzyQuery`，设置页 + `set xxx` 统一 Host 引擎）

- **数据结构扩展**：
  - `App/Helpers/SettingsSearchIndex.cs` 的 `SettingsSearchEntry` 增加可选 `DescriptionKey`、`AliasKey`（同义词翻译键）和 `SectionGroup`；
  - `PluginSdk/Services/SettingsSearchService.cs` 的 `SettingsSearchEntryInfo` 增加可选 `Description`、`MatchedAlias`（保持向后兼容默认空字符串），并新增由 Host 实现的 `SearchFunc`（如 `SettingsSearchService.Search(string query)`）；
  - `PluginSdk/Abstractions/IConfigurable.cs` 的 `PluginConfigField` 增加可选 `SearchAliasesKey`（供 CoreExtensions、ContentSearch 及后续插件声明口语搜索词）。
- **直接复用现有 `Core/SearchIndex/FuzzyQuery.cs`（不重复造轮子）**：
  - `FuzzyQuery.Parse(query)` 已实现单次解析跨候选复用，且提供 `IsMatch`、`Rank`、`HighlightMask` 及 `RankWithEvidence` / `BestMatchWithEvidence`；
  - 在 App 侧新建精简的统一排名器（供设置窗口与 `SettingsSearchService.Search` 共用）：一次 `FuzzyQuery.Parse(query)` 后，按**字段档位优先、同档内比 `FuzzyQuery.Rank` 质量**排序（标题 > 口语同义词 > 面包屑路径 > 一句话描述），避免同义词高分压过标题匹配；
  - 支持跨字段组合词：按空白拆词，每词需在任一字段命中，并记录命中字段与命中的同义词用于标题高亮和“相关：便携软件”徽章（例如搜“内容 文件夹”同时命中面包屑「内容搜索」与标题「监测文件夹」）；
  - **拼音策略（不内置独立拼音表）**：直接沿用 `FuzzyQuery` 所接入的 `AliasProviderRegistry`（`PinyinAlias` 启用时自动支持全拼/首字母命中）；当 `PinyinAlias` 被禁用时优雅降级为中文同义词 + 英文别名命中，并在零结果兜底提示中说明。
- **搜索性能（守住 issue #186）**：
  - `SettingsWindowSearchExtensions.BuildAllEntries` 不再在首次按键时同步访问 `vm.Plugins.Plugins`（避免触发全量程序集反射）；
  - 首次按键立即检索静态索引 + 已加载/已缓存的插件条目快照（静态索引已涵盖主页面与所有核心投影项），其余第三方插件动态条目在后台异步补入或复用缓存，保证冷启动打开设置 < 200ms、首次搜索按键 < 50ms。
- **宽幅搜索结果面板与零结果兜底**：
  - 将 `SettingsWindow.xaml` 的 `SearchResultsPopup` 宽度从 320px 提升至 ≥ 520px（随窗口自适应），每行展示：主标题（高亮）+ 一句话副标 + 面包屑 + 若为同义词命中则显示小徽章（如 `相关：便携软件`）；
  - 零结果时显示 5 个高频场景一键跳转胶囊（搜不到便携软件 / 搜文档正文 / 调整排序置顶 / 修改呼出热键 / 对话框内嵌不生效）；
  - 设置页支持 `/` 或 `Ctrl+F` 重新聚焦搜索框。
- **`set xxx` 同步增强**：
  - `SearchSettingsInstantProvider` 改为优先调用 Host 提供的 `SettingsSearchService.Search(term)`（与设置窗口 100% 同源排序与同义词匹配，无需在 `PluginSdk` 暴露复杂的多字段匹配协议）；
  - 同义词命中时在 `Description` 附带「相关：xxx」；`App.xaml.cs` 中的缓存随语言切换与组件刷新自动失效重建。
- **同义词词库建设**：
  - 在 `Plugins/CoreExtensions/Resources/Translations/zh-CN/App.json`（及 `en-US`）中新增 `SettingsAlias_*` 键，覆盖真实高频 issue 用语（如 便携软件 绿色版 exe 找不到应用、正文 全文 pdf word 搜内容、管理员 uac 失效 提权、置顶 排序 屏蔽 忽略、空白处双击 中键 等）；
  - **旧名称自动纳入同义词**：通用、运行状态、索引规则、外观、关于等旧标签与旧页面路径词自动映射，保护老用户肌肉记忆。

### 2. 核心插件设置投影（零配置迁移、单一编辑入口、兼顾启动性能）

- **单一数据源**：不迁移 JSON 键，底层读写仍复用 `PluginSettingsService` 与 `PluginConfigFieldViewModel`（`App/ViewModels/Settings/Plugins/PluginConfigFieldViewModel.cs`）。
- **按需单插件加载（守住 issue #186 性能约束）**：
  - 在 `SettingsViewModel` 新增按 `pluginId` 构造单个内置插件配置句柄的轻量方法（仅解析 CoreExtensions 或 ContentSearch 自身 `GetConfigSchema()`，不扫描其余第三方插件 DLL）；
  - `SettingsPagePrewarmer` 预热包含投影宿主的主页面时，仅构造该单个内置插件句柄，**绝不触发 `SettingsViewModel.Plugins` 的全量反射**；
  - 当真正访问 Plugins 页时复用已建实例，共享同一套 `PluginConfigFieldViewModel` 状态，并妥善处理 `PluginConfigFieldViewModel.IsDirty` / `DiscardRowsIfClean` 切页生命周期，防止已编辑未应用的投影字段在切换页面后被误丢弃。
- **投影宿主控件**：新增 `App/Views/Settings/Controls/ProjectedPluginFieldsHost.xaml`，绑定指定插件的指定 `GroupKey` 或 `FieldKey` 列表，直接复用现有 `FieldRowTemplate.xaml`（升级行样式与主设置页统一，适配数组/自定义面板绑定）。
- **唯一可编辑入口与去重**：
  - 主设置页是投影字段的唯一编辑处（随统一保存链路落盘）；插件页对应字段改为只读摘要卡 +「前往设置」，组件开关与非投影的高级字段仍在插件页编辑；
  - 维护投影清单（`pluginId + fieldKey` → 主页面锚点），`SettingsWindowSearchExtensions.AddDynamicEntries` 跳过已投影字段，确保搜索不出现重复条目且面包屑指向主设置页；
  - 插件被禁用/未安装时，主页面投影区域显示禁用说明与「前往启用」CTA，而不是可编辑的死控件。

### 3. 保留统一保存链路 + 升级保存反馈（放弃全站即时自动保存）

考虑到现有 12+ 个子 ViewModel 均为严格的 staging 模式，且跨页/跨插件触发词冲突校验依赖 `SettingsValidationGate`（不走 WPF `Validation.ErrorEvent`），同时 `LocalDrive` / `Exclusions` / `AliasProvider` / `ContentSearch` / `RequestElevatedHook` / `LocalSend` 均有显著外部副作用，本方案**不引入全站即时自动保存与 5–8s 撤销栈**，而是以最小改动把现有统一保存体验做到清晰、克制、无歧义：

- **统一提交与完整校验**：保留 `SettingsViewModel.ApplyAsync()` 与 `SettingsValidationGate` 跨页校验链路，确保触发词/前缀冲突、多字段联动与所有高代价项（本地驱动器、网络/WSL/文件夹索引、排除规则、插件启停、`AliasProvider` 启停、ContentSearch 重建索引）保持单一心智模型。外观主题与界面语言维持现有的即时预览体验。
- **底部保存栏升级（脏状态可见化）**：
  - 将底部栏改造为状态感知保存条：无未保存改动时保持静默精简（或淡化显示），一旦任一页面产生修改，保存条高亮提示「有未保存更改」，提供「确定」「应用」「放弃更改（重置当前未应用编辑）」；
  - 若 `SettingsValidationGate` 拒绝保存，保留清晰红字提示并支持点击跳转到首个出错字段；
  - 部分失败（例如个人设置已保存但本地驱动器因非管理员/服务未就绪未应用）改为在页面顶部显示可重试的持久错误条，逐步替代阻断式弹窗。
- **生效方式显式标注**：对非即时生效或有高代价副作用的设置项，在控件副标或徽章中明确标出：
  - `重新加载钩子后生效`（`RequestElevatedHook`）
  - `需重启应用生效`（`EnableHardwareAcceleration`、插件程序集启停——应用/关窗后复用 `AppRestartService.RequestRestart()`）
  - `应用后将重建索引`（本地/网络/文件夹索引、排除规则、ContentSearch 监测目录/后缀/上限/排除正则、`AliasProvider` 启用）。

### 4. 文案瘦身与渐进披露控件

- 新增统一轻量样式与控件（复用 `App/Resources/Styles/Windows/SettingsWindow.xaml`）：
  - `SettingsHintToggle`（可展开 ⓘ 详情面板）：默认折叠，点击展开显示边界说明与单行 `输入 → 效果` 示例，消灭所有 3 行以上的静态提示文字墙（重点重构 `ExclusionsTab.xaml`、`GeneralSettingsSystemTab.xaml`、`GeneralSettingsLayoutTab.xaml`），支持键盘可达与 `AutomationProperties.Name`。
- 文案书写规范：
  - 标题：准确、短小（4–12 字，写作规范），允许换行不截断；
  - 副标：面向用户目的的一句话（≤28 字，写作规范），例如 `General_ElevatedHook` 改为标题「支持管理员权限程序」、副标「允许在以管理员运行的软件中响应热键与文件对话框」、ⓘ 中再解释高完整性与 UAC 机制；
  - 术语统一：所有文案严格使用一致的 6 大窗口命名，维护术语对照表。
- **旧路径文案清理**：
  - 调整 `Settings_SaveTip` 文案以匹配新版保存条；
  - 全量替换内嵌旧路径的文案（如 `Exclusions_ProgramPriorityHint`）；
  - 同步更新用户手册、`Site/` 与 `Readmes/` 中引用旧设置路径的说明；
  - 新增静态测试门禁：翻译 JSON 中禁止出现“设置 → 通用”等旧路径模式。
- **多语言策略**：先完整打磨 `zh-CN` 与 `en-US` 的精简文案与同义词表，再同步更新 `zh-HK`、`zh-TW`、`ja-JP`、`ko-KR`、`es-ES`；发布前用测试卡住 7 个语种的 key 完整性，并以最长语种（`es-ES` / `ja-JP`）做布局验收。

### 5. 极简纯 XAML 几何示意图 + 真实演示 + 就地入口 + 内嵌手势与位置提示

- **极简原生几何示意图**：新增 `App/Views/Settings/Controls/WindowPreviewDiagram.xaml`，以极简 `Border`/`Rectangle` 几何色块绘制 6 种窗口形态示意（**每套 ≤ 25 行 XAML、不含多语种内嵌细字**，符合 `DEVELOPMENT_GUIDE.md` 文件行数规范），全部绑定主题 `DynamicResource`，无任何 PNG/GIF/MP4，发布增量 < 5 KB，确保在 100%–200% DPI 与 7 种语种下均无错位与截断。每个示意图配 `AutomationProperties.Name` 与旁侧文字标签。
- **窗口设置页统一顶栏横幅**：左侧极简几何示意图 + 中间一句话定位与当前呼出快捷键徽章（点击跳去改热键）+ 右侧「打开看看」按钮（调用 `AppWindowManager` 展示真实窗口；内嵌/预览/导航等依赖上下文的窗口提供简短触发提示，不抢焦点、按 Esc 可关闭）。
- **内嵌搜索窗口的手势与位置提示（保留既有三键约定，不破坏老习惯）**：
  - 保持现有 Logo 三键行为不变：`IconDrag` 移动、`IconMiddleClicked` 临时关闭当前宿主（`DismissFromLogo`）、`IconRightClicked` 重置位置（`ResetUserDrag`）、对话框 `IconLeftClicked` 快捷导航；结果列表右键保持 `EnterActionsMode`；
  - **立即补齐 `InlineSearchWindow` 的 `SearchBox.IconClickHint`**（复用 `SearchBoxControl` 现有 Tooltip 机制，与 `QuickSearchWindow` 一致）：`"拖动移动卡片\n右键重置位置\n中键本次隐藏\n（对话框中点击打开快速导航）"`；
  - 内嵌卡片首次出现时在底部/顶栏显示一条可关闭的轻量手势提示条：“拖动 logo 移动 · 中键本次关闭 · 右键 logo 重置位置”；
  - 在内嵌搜索框右侧提供微型齿轮按钮（或仅在非 Logo 区域提供设置入口，不劫持 Logo 右键）直达 `Windows/InlineSearch`；
  - 设置页「窗口与交互 → 内嵌搜索与文件管理」新增：
    1. 「显示位置」选项：`优先窗口下方（放不下时窗口内上方/右上）`（默认） / `始终窗口内右上` —— 代码层面作用于 `InlineSearchWindowPositioner` 中 `hangsBelow` 的判定（仅对普通宿主窗口/未提供 `IInlineSearchDockAnchor` 的窗口生效，继续保留文件对话框 `fileList` / `physClientTop` 防遮挡裁剪与桌面右下角停靠逻辑）；
    2. 「桌面内嵌搜索」开关（显式映射 `ExplorerDesktopInlineSearchAdapter` 的启停状态）；
    3. 「操作手势」紧凑说明卡。
- **5 个窗口就地直达设置（In-Context Deep Link）**：
  - `QuickSearchWindow.xaml(.cs)` 与 `SearchWindow.xaml(.cs)`：二者目前共用 `TrayIconService.ShowMenuAt(...)`，为 `TrayMenuController.ShowAt` 增加可选上下文菜单项参数（避免污染系统托盘菜单），分别在 Logo 菜单中注入「设置快速搜索窗口...」→ `Windows/QuickSearch` 与「设置完整搜索窗口...」→ `Windows/FullSearch`；
  - `InlineSearchWindow.xaml(.cs)`：搜索框右侧微型齿轮 → `Windows/InlineSearch`；
  - `QuickPanelWindow.xaml(.cs)`：悬停顶栏微型齿轮 → `Windows/QuickPanel`；
  - `QuickLookWindow.xaml(.cs)`：顶栏/菜单微型齿轮 → `Windows/Preview`。

### 6. 概览页内嵌 3 步快速上手卡（替代独立新手引导弹窗）

结论：放弃独立的 `OnboardingWindow`（避免新装首启时与服务安装、UAC、首次构建 USN 索引抢焦点撞车，且减少窗口生命周期与 DPI 适配成本），改为**内嵌在「概览（Home）」页顶部的可折叠 3 步快速上手卡**：

- **触发与记忆**：在 `Core/Settings/UserSettings.cs` 新增 `public int OnboardingVersion { get; set; }`。
  - 复用 `Core/Settings/UserSettingsPersistence.cs` 中 `LoadFromPath` 已有的 `hasPersistedData` 信号（同时覆盖 `user-settings.json` 与 `.bak.1..5` 备份文件）判定新老用户；
  - 老用户（含便携升级/覆盖安装/主文件从备份恢复）加载时静默置为当前版本，上手卡默认折叠；
  - 全新用户在首次打开设置时自动展开上手卡；首次启动最多通过现有轻量通知提示一次“按快捷键开始搜索，输入 `set` 或打开设置可完成快速配置”（零焦点抢占）。
- **3 步卡片内容**（每步可勾选/跳过，支持一键收起，随时可在概览页重开）：
  1. **确认呼出方式**：简要对比“全局速搜 / 空格预览 / 资源管理器直接打字”，内嵌 `HotkeyRecorderControl` 确认或修改全局呼出热键；
  2. **按需开启高频能力**：一键直达「开启文档正文搜索（`cs`）」「添加便携软件目录」；「支持管理员程序」「开机自启」作为显式可选项，勾选后随统一「应用」生效；
  3. **随时直达任意设置**：提示输入 `set 关键词` 或使用设置顶栏大白话搜索，提供「去试搜一次」按钮直接唤起 `QuickSearchWindow`。

---

## 旧路径兼容、路由稳定性与文档清理

- **兼容路由与稳定语义路由**：
  - `App/Services/UrlProtocol/UriRouter.cs` 与 `App/Services/AppWindow/AppWindowManager.cs` 建立旧分区名（`Service`、`General`、`Favorites`、`QuickLaunch`、`History`、`QuickPanel`、`About` 等）到新分区+子页的向后兼容路由表，并扩展支持 `lertaro://settings/page/<Section>/<SubPage>`（如 `Windows/QuickSearch`）的稳定语义深度跳转；
  - `lertaro://settings/page/Service` 落到「概览」并定位日志入口；
  - **明确 `entry/<index>` 边界**：`entry/<index>` 底层依赖动态列表下标（`App.xaml.cs`），仅保证单次会话内 `SettingsSearchService.GetEntries()` → `ShowEntry(entry)` 有效，不承诺跨 IA 重构后旧数字下标不变；外部/文档深链统一迁移至 `page/<Section>/<SubPage>` 或基于稳定键的语义入口。
- **旧标签同义词**：`SettingsAlias_*` 自动包含旧分区/旧标签名称，保证搜索“通用”“运行状态”“索引规则”仍能命中新位置。
- **文案与文档**：替换翻译文件中的旧路径文案、同步更新 `Site/`、`Readmes/` 与用户手册；新增“旧路径模式”静态检查，防止旧路径回流。
- **多语言完整性**：7 个语种的文案与同义词 key 在发布前全部补齐并有测试守护。

---

## 分阶段实施路线与关键文件（按 ROI 排序）

### Phase 1：语义搜索引擎 + 内嵌手势提示 + 5 窗口就地入口（最高 ROI、低风险，可独立先发）

- `PluginSdk/Abstractions/IConfigurable.cs`：为 `PluginConfigField` 增加可选 `SearchAliasesKey`。
- `PluginSdk/Services/SettingsSearchService.cs`：扩展 `SettingsSearchEntryInfo`（`Description`、`MatchedAlias`）并新增 `SearchFunc` 委托。
- `App/Helpers/SettingsSearchIndex.cs`：扩展 `SettingsSearchEntry` 支持 `DescriptionKey`、`AliasKey`。
- `App/Views/Settings/SettingsWindowSearchExtensions.cs` & `App/App.xaml.cs` & `Plugins/CoreExtensions/Providers/InstantAnswers/SearchSettingsInstantProvider.cs`：
  - 基于现有 `Core/SearchIndex/FuzzyQuery.cs` 构建 Host 侧统一多字段排名器（字段档位优先 + 跨字段组合词 + 同义词徽章），接入设置窗口与 `SettingsSearchService.Search`；
  - 避免首键按键同步触发 `vm.Plugins.Plugins` 全量插件反射；
  - 升级 `SettingsWindow.xaml` 的 `SearchResultsPopup` 为宽幅面板（≥ 520px）+ 零结果 5 胶囊兜底 + `/` / `Ctrl+F` 聚焦。
- 补齐核心同义词表（`zh-CN` / `en-US` 先行，并同步 7 语种）。
- 内嵌手势提示与 5 窗口就地入口：
  - `App/Views/InlineSearchWindow/InlineSearchWindow.xaml(.cs)`：设置 `SearchBox.IconClickHint`、增加首次可关闭手势提示条与搜索框右侧微型设置按钮（保留 Logo 右键重置位置不变）；
  - `App/Services/Tray/TrayMenuController.cs` + `QuickSearchWindow.xaml(.cs)` + `SearchWindow.xaml(.cs)`：为 `ShowMenuAt` 增加可选上下文菜单项参数，注入专属设置直达项且不污染托盘菜单；
  - `QuickPanelWindow.xaml(.cs)`、`QuickLookWindow.xaml(.cs)`：增加微型齿轮就地直达入口。

### Phase 2：信息架构重构 + 核心插件投影 + 概览上手卡 + 文案瘦身

- `App/ViewModels/Settings/SettingsViewModel.cs`：
  - 新增按 `pluginId` 单插件按需配置句柄加载（CoreExtensions / ContentSearch），绝不触发全量插件反射；
  - 升级底部保存栏为脏状态感知保存条（保留统一 `ApplyAsync` 与 `SettingsValidationGate` 校验，补齐部分失败页内错误条与生效方式标识）。
- 新增 `App/Views/Settings/Controls/ProjectedPluginFieldsHost.xaml(.cs)` 与投影清单（主页面唯一编辑入口、搜索去重、切页保留 `IsDirty` 状态）。
- `App/Views/Settings/SettingsWindow.xaml(.cs)` & `App/Views/Settings/SettingsWindowSearchActivationHelper.cs`：
  - 重构侧栏为 8 主 + 2 底，默认选中「概览」（注：不涉及仅在 `regex` 分支存在的 `SearchSyntax`）；
  - 子页 ≥ 6 的分区采用左侧二级竖排导航或卡片入口；
  - `SettingsPagePrewarmer` 保持懒加载与空闲预热且不触发全量插件反射。
- `App/Services/UrlProtocol/UriRouter.cs` & `App/Services/AppWindow/AppWindowManager.cs`：支持 `page/<Section>/<SubPage>` 语义路由与旧分区向后兼容路由表。
- 新增/重组设置页：
  - 新增 `App/Views/Settings/HomeSettingsPage.xaml(.cs)`（可折叠 3 步快速上手卡、精简服务状态条、高频 6 卡片、常驻日志链接）
  - 新增 `App/Views/Settings/SearchSettingsPage.xaml(.cs)`（匹配与结果排序、应用来源与便携软件、类型与自定义过滤器、触发词与命令）
  - 新增 `App/Views/Settings/WindowsSettingsPage.xaml(.cs)`（快速搜索、快速启动整体迁入、完整搜索、内嵌搜索与文件管理含显示位置/桌面内嵌开关/手势说明、预览与缩略图、快速面板、快速导航）
  - 升级 `App/Views/Settings/IndexSettingsPage.xaml`（新增投影自 ContentSearch 的「内容搜索」子页，瘦身 `ExclusionsTab.xaml`）
  - 新增 `App/Views/Settings/LibrarySettingsPage.xaml(.cs)`（聚合收藏夹、历史记录）
  - 升级 `App/Views/Settings/AppearanceSettingsPage.xaml`（迁入语言选择）
  - 新增 `App/Views/Settings/SystemSettingsPage.xaml(.cs)`（启动与更新、兼容与诊断、备份与关于）
  - 升级 `App/Views/Settings/Plugins/PluginCard.xaml`（投影字段只读摘要 +「前往设置」横幅；组件开关与非投影字段保留）。
- `Core/Settings/UserSettings.cs` & `Core/Settings/UserSettingsPersistence.cs`：新增 `OnboardingVersion`，复用 `LoadFromPath` 的 `hasPersistedData` 静默迁移老用户。
- `App/Views/InlineSearchWindow/Helpers/InlineSearchWindowPositioner.cs`：接入「显示位置」选项（仅影响非 `IInlineSearchDockAnchor`、非桌面宿主的 `hangsBelow` 判定，保持防遮挡裁剪）。

### Phase 3：极简几何示意图、高级折叠卡、多语种与文档收尾

- 新增 `App/Views/Settings/Controls/WindowPreviewDiagram.xaml`（极简几何色块，每套 ≤ 25 行 XAML，无内嵌文字）、`SettingsHintToggle` 与 `SettingsAdvancedExpander` 样式，并在 `SettingsWindowSearchActivationHelper.cs` 接入折叠卡命中自动展开。
- 精修 7 个语种的翻译文案与同义词表，清理旧路径文案；同步更新 `Site/`、`Readmes/` 与用户手册。
- 可访问性打磨（示意图 `AutomationProperties.Name`、键盘可达、高对比度主题）、性能阈值复核、7 语种与最小宽度 880 / 200% DPI 布局复核、发布产物增量核对。

---

## Verification（验证方案）

### 1. 自动化测试（MSTest）

按 `AGENTS.md` 与 `DEVELOPMENT_GUIDE.md` 规则 10、11，在对应测试项目中同步补充并执行：

- `Tests/App/Helpers/SettingsSearchIndexTests.cs`：
  - 维持原有静态扫描守护（所有 `Row*` 锚点均在索引中、无悬空锚点）；
  - 新增索引完整性守护：每条索引具备 `AliasKey`/`DescriptionKey`（或显式豁免），7 个语种翻译 key 齐全；旧标签名自动出现在同义词中；翻译 JSON 不出现“设置 → 通用”等旧路径模式。
- 新增 `Tests/App/Views/Settings/SettingsSearchRankingTests.cs`：
  - 黄金查询排序表（验证“便携软件”“搜正文”“管理员失效”“置顶”“双击空白处”“内容 文件夹”及英文别名、启用 `PinyinAlias` 时的拼音缩写 top-1/top-3 命中正确目标）；
  - 验证字段档位优先于同档分数（同义词高分不得压过标题匹配）、跨字段组合词命中与高亮/同义词归因；
  - 验证 `PinyinAlias` 禁用时的平滑降级；验证搜索结果无重复条目（投影字段不在插件动态结果中重复）；
  - 性能冒烟：首次搜索按键不构造 `PluginManagementViewModel`、不触发全量插件反射。
- `Tests/App/Views/Settings/SettingsSearchTargetTests.cs`：
  - 验证新侧栏分区、子页切换、折叠卡自动展开、投影插件字段跳转，以及旧版 `lertaro://settings/page/General`、`page/Service` 与新版 `page/Windows/QuickSearch` 语义路由均能正确定位；
  - 验证 CoreExtensions / ContentSearch 单插件投影与 `SettingsPagePrewarmer` 预热不会触发其余插件的程序集反射加载。
- `Tests/App/ViewModels/Settings/SettingsValidationGateTests.cs`（更新/补充）：
  - 验证重构后 `SettingsValidationGate` 仍完整拦截跨页/跨投影插件的触发词与前缀冲突；
  - 验证脏状态检测、放弃更改回滚与部分失败错误条状态；
  - 验证 `ProjectedPluginFieldsHost` 切页后未应用的 `IsDirty` 字段不被 `DiscardRowsIfClean` 误清。
- `Tests/Core/Settings/`（新增/补充）：
  - 验证 `UserSettingsPersistence` 在全新目录、`user-settings.json` 存在、仅 `.bak` 存在三种情况下对 `OnboardingVersion` 的新老用户判定。
- `Tests/App/Views/InlineSearchWindow/`（补充）：
  - 验证「显示位置」选项对普通窗口/对话框 `hangsBelow` 的影响，以及不破坏 `IInlineSearchDockAnchor` 与桌面右下角停靠。
- `Tests/Plugins/CoreExtensions/Providers/InstantAnswers/SearchSettingsInstantProviderTests.cs`：
  - 验证 `set 便携软件`、`set 搜正文` 等口语查询经由 Host `SettingsSearchService.Search` 返回与设置页一致的排序结果与“相关：xxx”提示。
- 运行命令：

```powershell
dotnet test Tests/Core/Core.csproj
dotnet test Tests/App/App.csproj
dotnet test Tests/Plugins/CoreExtensions/CoreExtensions.csproj
dotnet test Tests/Plugins/ContentSearch/ContentSearch.csproj
```

### 2. 真实应用端到端手工验收

- **基线与量化指标**：改造前先测旧版基线（10–20 条真实提问的点击次数、找到耗时、搜索命中位置、零结果占比）；改造后对比 top-1/top-3 命中率、平均点击次数、平均任务耗时。
- **性能验收（量化阈值）**：冷启动打开设置窗口 < 200ms；首次搜索按键 < 50ms；切换所有页面与「插件」页无卡顿。
- **高频 issue 回归**：准备 10 条历史真实用户提问（便携应用搜不到、怎么搜 PDF 正文、如何让某目录排前面、资源管理器内嵌回车行为、管理员程序热键失效、修改双击空白处菜单、关闭快速搜索不清空文本、调整预览大小、更改界面语言、导出配置），在设置搜索框和 `set xxx` 中逐一输入，验收 100% 首屏前 3 条内直达。
- **视觉与主题验收**：切换浅色、深色及彩色主题与 100%/150%/200% DPI，检查 6 套极简几何示意图清晰无错位；在最小宽度 880 与最长语种（`es-ES` / `ja-JP`）下检查「窗口与交互」7 子页导航不溢出、不截断。
- **保存与校验验收**：修改常规项与投影插件项后观察底部保存条高亮与「应用」/「放弃更改」行为；验证跨页触发词冲突被 `SettingsValidationGate` 准确拦截；验证高代价项的副作用标注与生效提示。
- **就地入口、手势与上手卡验收**：从 5 个真实窗口点击就地入口确认精准跳到对应设置子页且不污染系统托盘菜单；验证内嵌窗口 `IconClickHint` 悬浮提示、首次可关闭提示条、Logo 拖动/中键/右键重置位置均正常，以及「显示位置」与「桌面内嵌开关」生效；使用干净数据目录验证概览页上手卡默认展开，使用现有老配置（含仅 `.bak` 场景与便携升级）验证上手卡默认折叠不打扰。
- **兼容与文档验收**：验证旧版 `lertaro://settings/page/<OldSection>` 与新版 `page/<Section>/<SubPage>` 跳转；确认翻译、用户手册、`Site/` 与 `Readmes/` 中无旧路径残留；核对发布产物增量 < 50 KB。
