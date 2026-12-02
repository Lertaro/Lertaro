# PR #586 类型筛选评审

建议修改后合并。评审对象是本地 `pr-586` 的 `b81b6090`，比较基点为 `318bedfd`。

## 发现

1. **P2 · 兼容插件返回的远程文件夹会被标成文件。** `PluginSearchResultMapper.cs:143` 根据提供者实现了 `IFullSearchFileResultProvider` 就将其 UNC 或 WSL Execute 目标标成 File。该接口明确允许文件夹，普通目录如 `\\nas\share\photos` 会因此进入“文件”，从“文件夹”消失。同一映射方法也处理该提供者通过 `GetInstantResults` 返回的行，此入口没有文件结果契约。建议让每一行携带可选的文件或目录类型，由 ContentSearch 标注其文件命中。没有类型证据的远程结果保留原有行为，避免为分类访问网络。
2. **P2 · “设置”仍会接收其他提供者的同名条目。** `TypeFilterProvider.cs:106` 检查了所有可搜索条目共有的前缀，然后把包含标题的整个字符串交给分类器。在 PR 程序集上调用真实的 `Type_Settings` 谓词，传入 `__SEARCHABLE_ITEM__:OtherProvider:SystemSettings.exe` 并设 `IsInstantResult=true`，结果为 true。建议在这个分支按提供者字段确认身份，并为相同标题来自两个提供者的情况补测试。
3. **P3 · 双斜杠盘符路径会丢失文件分类。** `SearchCategoryClassifier.cs:240` 将字符串任意位置的 `://` 视为网址。Windows 上 `Path.GetFullPath("C://Docs/report.pdf")` 返回 `C:\Docs\report.pdf`，PR 的 `Categorize` 对原写法返回空。建议识别受支持的网址协议，或先排除 Windows 盘符路径。可将两种分隔符写法与 HTTPS 收藏放入同一组数据测试。

## 验证

在 PR 提交上运行受影响的四个测试类，App 通过 29 项，PluginSdk 通过 72 项，CoreExtensions 通过 58 项，共 159 项。另用 PR 构建产物直接核对了第 2、3 项的输入和返回值。第 1 项来自对照 SDK 契约和映射分支。PR 的 `UncContentHit_IsListedUnderFilesAndDocuments(false)` 验证了映射和谓词；完整窗口在 `SearchViewModel.ApplyFiltersAndRender` 中另有排除内容搜索行的规则，因此这个测试不能证明切换标签后会显示该行。

## 评分

| 维度 | 分数 | 依据 |
|---|---|---|
| 必要性 | 8/10 | 清除了常见网址、计算器和图标路径对类型筛选的干扰。 |
| 紧急性 | 5/10 | 影响分类可靠性，用户仍可通过“全部”找到结果。 |
| 兼容性 | 7/10 | SDK 默认接口成员兼容既有实现，远程文件夹的类型处理需要修正。 |
| 代码质量 | 7/10 | 改动集中且有跨项目测试，设置提供者的识别规则分散在两处。 |
| 鲁棒性 | 6/10 | 常见误分类已有覆盖，远程目录、同名条目和盘符路径仍有反例。 |
