# 窗口渲染、位置与会话

实现入口：[WindowParking](../App/Helpers/Visuals/WindowParking.cs)、[AppTypography](../App/Services/AppTypography.cs)、[DwmWindowCorners](../App/Helpers/Visuals/DwmWindowCorners.cs)。硬件测量来自 2026 年 10 月，用于解释现有取舍；通知会话按正则分支的当前实现核对。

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

`Show()` 完成显示调用，`UpdateLayout()` 完成布局；像素提交仍须等待绘制。新增不透明窗口需检查首次显示、重建 HWND、改变尺寸和 DPI。

| 场景 | 当前做法 |
| --- | --- |
| 尚无目标位置 | `Park` 同时设置 Left/Top；Left 为 NaN 时只写 Top 会触发系统级联位置 |
| 调用方定位的卡片 | 先定横坐标，再 `ShowThenPlace`；保留目标列，只抬起纵坐标 |
| WPF 定位的大窗或模态窗 | Show/ShowDialog 前安装 `ParkUntilPainted`，在 `SourceInitialized` 捕获位置，再延后恢复 |
| 跨 DPI 落位 | 同步 WPF 的 DIP 状态，用 HWND 物理坐标落位；旧 DPI 的坐标先换算 |
| 隐藏的菜单锚点 | 复用无内容、全透明窗口；零尺寸仍可能占有屏幕像素 |

`AfterFrame` 经过 Render 和 Loaded 两次 dispatcher 调度。离屏等待 `ContentRendered` 的历史探针共 32 次，全部超时。停靠减少冷布局暴露，但多等 0–260 ms 后仍测得约 22–31 ms 的落位残差。

快速、内嵌和通知卡片经 `CardRenderMode` 使用软件合成，依据来自本机对照。QuickLook 与 PreviewOverlay 也先停靠再显示。

## 通知会话与窗口复用

[NotificationService](../App/Services/Notifications/NotificationService.cs) 在插件产生通知前订阅会话事件，再读取当前锁屏状态。[NotificationSessionState](../App/Services/Notifications/NotificationSessionState.cs) 读取 WTS 状态；WTS 不可用时通过输入桌面判断，暂停期间定期复查。锁屏隐藏窗口并冻结倒计时，解锁重置计时基点，从剩余时间继续。

| 场景 | 当前处理与回归要点 |
| --- | --- |
| 同 ID 的可见卡片替换 | 保留 Sequence 和窗口，旧 handle 以 Replaced 结束；取消尚未呈现的替换项时，也能找到并关闭原槽位 |
| 卡片高度超出工作区 | 回到待显示队列，保留测量高度与剩余时间；有容量后再呈现，handle 保持待完成 |
| Alt+F4 等外部关闭 | `Closed` 移除 runner 并通知队列；批量主动关闭只报告一次批次 |
| 插件的全部组件被禁用 | 先关闭通知接纳入口，再结束已显示和排队请求；重启生产者前重新开放。卸载中的迟到提交会被拒绝 |
| 显示器变化或开始拖动 | 变化时清除拖动锚点并重新排列，保持剩余时间；拖动开始先停止原位置动画 |

[NotificationWindowManager](../App/Services/Notifications/NotificationWindowManager.cs) 将新窗放到离屏位置，完成布局并等待绘制调度后排列。位置动画完成时核对仍是当前动画，避免旧回调覆盖新位置。

回归入口：[NotificationSessionStateTests](../Tests/App/Services/Notifications/NotificationSessionStateTests.cs)、[NotificationQueueTests](../Tests/App/Services/Notifications/NotificationQueueTests.cs)、[NotificationWindowManagerTests](../Tests/App/Services/Notifications/NotificationWindowManagerTests.cs)。

## 复用和尺寸的经验

- 内嵌窗口 dismiss 使用 Hide + Park，Dispose 才 Close。复用时重置 owner、会话、键盘布局、菜单与宿主尺寸缓存。
- 停靠或全透明窗口仍可能为 `IsVisible=true`。托盘与菜单锚点声明 `ITransientHostWindow`，对话框延迟居中前重新检查 owner，避免落到屏幕外。
- 上屏前先定宽度再量高度。同步召唤阶段的尺寸计算须允许执行，避免 `IsSearching` 等异步早退条件冻结空结果高度。
- 首次显示问题先查初始化，持续黑边先查布局。`SizeToContent` 被最大尺寸夹住时，量完固定实际尺寸，再让内容行分配剩余空间。
- 停靠状态的守卫放在实际定位入口，覆盖预热、DPIChanged 和位置更新。
- 设置页跳转先选择目标再显示或还原窗口，滚动与高亮待布局后执行，避免先闪现上一页面。

## 复核入口

将 `[WindowPark]` 的停靠、落位与首帧日志对齐内容到达和高度变化，分别判断未绘制帧、尺寸空条、额外顶层窗口与长期黑边。

[WindowParkingTests](../Tests/App/Helpers/Visuals/WindowParkingTests.cs)、[AppTypographyTests](../Tests/App/Helpers/Visuals/AppTypographyTests.cs) 和 [DwmWindowCornersTests](../Tests/App/Helpers/Visuals/DwmWindowCornersTests.cs) 验证机制；混合 DPI、混合显卡、焦点与拖拽使用真机复核。
