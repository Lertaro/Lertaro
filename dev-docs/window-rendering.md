# 窗口渲染与清晰度

实现入口：[WindowParking](../App/Helpers/Visuals/WindowParking.cs)、[AppTypography](../App/Services/AppTypography.cs)、[DwmWindowCorners](../App/Helpers/Visuals/DwmWindowCorners.cs)。下文的硬件测量来自 2026 年 10 月，保留用于解释设计取舍。

## 文字与轮廓

- 有内容的窗口采用不透明表面，避免分层透明窗口带来的文字渲染代价；不透明只是提供渲染条件，不能承诺所有硬件都使用 ClearType。
- 不再全局强制 `TextFormattingMode=Display`。文本测量与实际排版必须一致；只改渲染模式、不改 `FormattedText` 的测量方式，会造成宽度偏差。
- 根节点通过 `AppTypography` 开启 `UseLayoutRounding / SnapsToDevicePixels`。计算字号使用 `SnapFontSize` 向上取档或取整；这首先是尺寸约定，不应再解释成 Ideal 模式下清晰度的充分条件。
- 静态字号统一走 [Typography.xaml](../App/Resources/Styles/Tokens/Typography.xaml) 的 `FontSize*` token（XAML 用 `DynamicResource`，代码用 `AppTypography.ResolveFontSize` 并带回退值）；XAML 不再写字面量字号，`TypographyTokenTests` 守护。调整全局字号或做字号预设时只改这一份 token，不要逐处改值。
- 文本不要落在 `BitmapCache`、`Effect` 或 `Opacity < 1` 的子树里：位图缓存在非 100% DPI 下会重采样，元素透明度低于 1 会关闭 ClearType。主题卡片只缓存不含文字的阴影缩略图；需要弱化文字时用与背景混合后的实色画刷，不要用 Opacity。
- 有文字的弹出层必须是 `AllowsTransparency=false` 的不透明 HWND（菜单统一走 `MenuPopup`）；`AllowsTransparency=true` 只留给无内容的托盘/菜单锚点窗口，分层窗口无法使用 ClearType。
- 顶层轮廓用 `CornerRadiusWindow=8`、内层带区 7 的资源约定。最大化后还原也读资源，不写第二份常量。DWM 请求需要 HWND，构造期调用应延后到 `SourceInitialized`。
- 不透明 Popup 的内容必须填满整个客户区，直接给 Border 画圆角会留下黑角。[MenuPopup](../App/Helpers/Visuals/MenuPopup.cs) 每次打开时从子元素取得当前 HWND，向 DWM 请求圆角并同步主题边框色。系统不支持时保留矩形边界。
- 整窗或内容根淡出不能用于掩盖首帧；内部高亮动画与整窗透明度是不同层。文字模糊还要检查容器缩放、位图缓存和分数滚动偏移。

## 首帧与位置

`Show()` 返回只说明窗口已显示，`UpdateLayout()` 只完成布局，都不表示像素已提交。新增不透明窗口必须检查第一次 Show、重建 HWND、改变尺寸和 DPI 这几条路径。

| 场景 | 现行做法与前提 |
| --- | --- |
| 尚无目标位置的窗口 | `Park` 同时设置 Left/Top；只写 Top 而 Left 为 NaN，会落入系统默认级联位置 |
| 调用方定位的卡片 | 先定目标横坐标，再 `ShowThenPlace`；保留目标列，只抬起纵坐标 |
| WPF 定位的大窗或模态窗 | Show/ShowDialog 前安装 `ParkUntilPainted`，在 `SourceInitialized` 捕获位置，再延后恢复 |
| 跨 DPI 落位 | 同步 WPF 的 DIP 状态，并用 HWND 的物理坐标落位；不能把旧缩放下捕获的 DIP 直接写回 |
| 隐藏的菜单锚点 | 无内容、全透明并复用；“尺寸设为零”不等于没有屏幕像素 |

`AfterFrame` 经过 Render 和 Loaded 两次 dispatcher 调度。历史探针中，停在 -32000 等 `ContentRendered` 的 32 次尝试全部超时，因此它不能作为离屏放行条件。停靠可减少冷布局暴露，但多等 0–260 ms 并未消除落位后的约 22–31 ms 残差；不能写成“保证零黑帧”。

现有快速、内联和通知卡片经 `CardRenderMode` 使用软件合成；该选择有本机测量依据，不等于所有 WPF 窗口都应改软件渲染。QuickLook 与 PreviewOverlay 同样使用先停靠再显示的路径。

## 复用和尺寸的教训

- 内联窗口 dismiss 是 Hide + Park，Dispose 才 Close。复用时重置 owner、会话、键盘布局、菜单和宿主相关状态；不能只保存 HWND 而保留上一宿主的尺寸和缓存。
- 停靠和全透明窗口仍可能报告 `IsVisible=true`，不能据此选为对话框 owner。托盘与菜单锚点都要声明 `ITransientHostWindow`；延迟居中前也要重新检查 owner，否则弹窗会被搬到屏幕外，看起来像刚出现就关闭。
- 上屏前先定宽度再量高度。`IsSearching` 等异步早退条件不能否掉同步召唤阶段唯一一次尺寸计算；空结果区域不能被冻结为整个查询的高度。
- 首次特别明显的问题先比较状态初始化，持续黑边先检查布局。`SizeToContent` 被窗口最大尺寸夹住时，内容可能没有同步夹住；应量完后固定实际尺寸，再让内容行分配剩余空间。
- 预热、DPIChanged、位置更新不能把仍在停靠的窗口提前搬上屏。守卫放在实际定位入口，不能只靠某一个调用方自觉。

## 如何复核

先读 `[WindowPark]` 的停靠是否守住、落位与首帧间隔，再与内容到达和高度变化日志对齐。区分未绘制帧、尺寸空条、第二个顶层窗口与长期黑边；不要统一归因于“渲染慢”。

现有 [WindowParkingTests](../Tests/App/Helpers/Visuals/WindowParkingTests.cs)、[AppTypographyTests](../Tests/App/Helpers/Visuals/AppTypographyTests.cs) 和 [DwmWindowCornersTests](../Tests/App/Helpers/Visuals/DwmWindowCornersTests.cs) 验证机制。混合 DPI、混合显卡、真实焦点和拖拽仍需真机验证；不要用单元测试或离屏截图声称已经排除这些问题。
