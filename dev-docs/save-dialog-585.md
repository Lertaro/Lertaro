# Photoshop 保存对话框跳转目录时保留文件名（#585）

用户在 Photoshop 保存新文件时，从“已打开的文件夹”选择普通目录，偶尔会看到路径留在文件名栏。报告没有给出能确定适配器的控件树或日志。Adobe 同时提供本机保存和云文档入口，复现时需要记录 Photoshop 版本、保存入口和是否启用旧版“另存为”。[原始报告与讨论](https://github.com/Lertaro/Lertaro/issues/585) · [Adobe 保存入口](https://helpx.adobe.com/photoshop/desktop/save-and-export/save-files/save-your-work.html)

## 当前代码能解释的现象

在 `StandardFileDialogAdapter.NavigateTo` 和 `ClassicFileDialogAdapter.NavigateTo` 中，适配器取一个 `Edit` 子控件，直接写入路径并读回，等待 300 毫秒，复核前台和字段，再投递回车。若等待期间切换窗口，复核会中止提交，已经写入的目录可能留在原处。另一种情况是对话框已接收回车但尚未切换目录。两条路径都可能解释报告，目前没有证据区分它们。讨论中的剪贴板时序也不能解释这两个方法的直接写入。

两个适配器在回车成功入队后就返回成功，400 毫秒后的目录检查仅用于记录日志。Windows 的 `PostMessage` 在目标线程处理消息之前即可返回。简单加长等待时间仍会把未完成的导航报为成功。[Microsoft 对 PostMessage 的说明](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-postmessagew)

## 建议的实现顺序

1. **先识别实际对话框。** 记录适配器名、窗口类、文件名和地址栏的控件类型、控件 ID、是否能读回当前目录，以及前台切换时机。记录字段是否相等即可，不需要收集用户的目录和文件名明文。
2. **对能识别地址栏的本地保存框，优先在地址栏导航。** 建议先试验限定在该对话框内，激活地址栏、确认编辑控件属于地址栏、探测可写的 UI Automation ValuePattern，再填写路径并向该控件提交一次。随后在有截止时间的等待内重新读取目录。仅在目标目录匹配并且文件名未变时报告成功。能否激活地址栏以及提交后能否读回路径，需要用实际 Photoshop 控件树确认。微软的控件模式可以按能力查询。`IFileDialog.SetFolder` 则需要持有该对话框实例，文档里的宿主示例自行创建实例，Lertaro 目前只拿到第三方窗口句柄。[UI Automation 控件模式](https://learn.microsoft.com/en-us/dotnet/framework/ui-automation/ui-automation-control-patterns-overview) · [Common Item Dialog](https://learn.microsoft.com/en-us/windows/win32/shell/common-file-dialog)
3. **仅对可识别的文件名控件保留现有回退。** 先保存原名称和选区，以字段 ID 或已验证的父子关系定位。提交前校验窗口、前台和字段内容。回车只发一次，等待目录变化并读回。恢复名称前再次确认同一对话框和控件，且当前值仍是本次写入的路径；已有用户输入时保留新值。若前台改变或到期，结束本次操作，禁止补发回车，区分“已到达”“已取消”和“无法确认”。

## 验收条件

在普通 Windows 本地保存框和报告所用 Photoshop 版本分别验证当前目录、另一个本地目录、慢速共享目录，以及回车前后切换窗口、用户重新输入名称、目标不可达。成功需同时满足目录正确、原文件名和扩展名保留、保存框仍然打开。中止需保留用户后续输入，全程不触发保存或覆盖确认。
