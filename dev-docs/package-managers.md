# WinGet 与 Scoop 分发

清单复用官方 GitHub Release 的 x64/ARM64 安装器（固定版本地址，不能引用 `releases/latest/download`）。仓库中 WinGet 历史清单目录位于 `packaging/winget/manifests/l/Lertaro/Lertaro/`，Scoop 清单位于 [bucket/lertaro-np.json](../bucket/lertaro-np.json)。安装器静默安装结束后不自动启动应用。

## WinGet

清单采用 `1.28.0` schema。`InstallerType: inno` 使用 WinGet 的 Inno 静默参数，额外选择开始菜单与 `lff` PATH 任务。固定 AppId 让 WinGet 关联手工安装和后续升级，依赖声明使用 `.NET 10 Desktop Runtime`，安装器自身也能补装运行时。

本地校验与提交（以版本号 `<version>` 为例）：

```powershell
winget validate --manifest ./packaging/winget/manifests/l/Lertaro/Lertaro/<version>
wingetcreate submit ./packaging/winget/manifests/l/Lertaro/Lertaro/<version>
```

提交需要有效 GitHub 登录和向个人 fork 推送分支的权限。审核合并、源索引更新后，用户可运行：

```powershell
winget install --exact --id Lertaro.Lertaro
winget upgrade --exact --id Lertaro.Lertaro
```

## Scoop

[bucket/lertaro-np.json](../bucket/lertaro-np.json) 是自建 bucket 的安装器包，名称遵循 Scoop 非便携软件的 `-np` 约定。用户先在普通终端添加 bucket，再在管理员终端执行全局安装、升级或卸载（以下为独立操作，不应一次全部执行）：

```powershell
scoop bucket add lertaro https://github.com/Lertaro/Lertaro
scoop install --global lertaro/lertaro-np
scoop update --global lertaro-np
scoop uninstall --global lertaro-np
```

程序由官方安装器安装到现有注册目录或默认 Program Files 目录；Scoop 自己的版本目录保存安装器、`install.log` 和包元数据。安装完成后从 HKLM 卸载项读取实际 `InstallLocation`，检查 App、Service、CLI 的可执行文件、程序集、运行时配置和共享依赖共 13 个文件，再显示程序目录。任一文件缺失会报错并指出文件路径及安装日志位置。

后台服务的可执行路径稳定，Scoop 更新阶段的 uninstaller hook 跳过真正卸载，新的安装器完成原地升级。主动 `scoop uninstall` 才调用注册目录中的 Inno 卸载器；执行失败会抛错。若安装失败且未创建卸载项，或程序已在系统中卸载，则允许清理 Scoop 包记录；注册表访问失败和空安装路径仍会报错。普通用户或非全局安装会拒绝执行。

不使用 ZIP 加 `persist: Data`：程序会把目录保护为管理员可写，并拒绝特权目录下的链接；Scoop 的数据 junction 和普通用户写包元数据与这些约束冲突。设置沿用安装版的 LocalAppData / ProgramData，卸载程序不清除设置。Scoop、WinGet 和手动安装共用同一个 AppId，应选一种工具维护同一份安装。内置更新仍可运行，但其版本不会自动回写 Scoop 的包记录。

### 文件缺失时修复

如果安装目录出现文件缺失，先更新 bucket，再在管理员终端强制重装当前版本：

```powershell
scoop update
scoop update --global --force --no-cache lertaro-np
```

`--force` 让已记录为同一版本的安装也重新执行安装器，`--no-cache` 重新下载并按清单校验哈希。若 Scoop 提示尚未安装，执行 `scoop install --global lertaro/lertaro-np`。安装成功后从开始菜单或输出目录中的 `Lertaro.App.exe` 启动；`Lertaro.Service.exe` 是后台服务入口。

已有手动安装时，Inno 会沿用注册目录。重装后若仍缺文件，保留 Scoop 输出及其版本目录中的 `install.log`，据此核对安装位置与文件复制结果。`scoop reset` 只重建 Scoop 链接等元数据，不会重新执行安装器。

## 发布后更新清单

### Scoop

官方仓库的 [Build and Release](../.github/workflows/release.yml) 发布正式版后，在同一个任务中运行 [update-scoop.ps1](../.github/scripts/update-scoop.ps1)。脚本核对 x64 和 ARM64 安装器的本地 SHA-256 与 GitHub 附件摘要。两者都通过后，工作流使用现有的 `GITHUB_TOKEN` 向默认分支提交 `bucket/lertaro-np.json`，同步版本号、固定版本下载地址和哈希。发布被限流跳过时，清单保持不变。

旧版本和内容未变的重复发布不会产生提交。同一版本的安装器哈希发生变化时，脚本会报错，应发布新版本。写入时会校验读取清单时的文件 SHA，避免覆盖并发修改。

如果只有 `Update Scoop manifest` 步骤失败，GitHub Release 已经发布。先检查附件和报错，避免重跑打包流程覆盖附件。确认附件正确后，可在最新默认分支上使用 Scoop 自带工具补录：

```powershell
$checkver = Join-Path (scoop prefix scoop) 'bin/checkver.ps1'
& $checkver -App lertaro-np -Dir ./bucket -Update
```

`checkver` 查找正式 GitHub Release；`autoupdate` 生成两个架构的固定版本地址，Scoop 工具取得哈希。检查 diff、核对附件后提交并推送 bucket 更新。`scoop update` 不会替维护者生成新清单。

### WinGet

WinGet 首次收录后，用 WinGetCreate 更新已收录包的版本、两个安装器 URL 和哈希，再校验、提交上游 PR。新的三份清单放在新版本目录，保留旧版本。

## 验证边界

Scoop hooks 由 `PackageManagerManifestTests` 使用隔离 PowerShell 进程执行，替换外部安装命令和注册表读取，以临时文件验证安装完整性。覆盖权限拒绝、安装失败、缺文件、文件被同名目录替代、缺卸载项、空安装路径、注册表拒绝访问、升级不卸载、显式卸载及卸载失败。实际首次安装、升级、卸载仍应在干净 Windows 虚拟机验证，ARM64 要用对应系统。

官方参考：[WinGet 清单](https://learn.microsoft.com/windows/package-manager/package/manifest)、[WinGetCreate](https://github.com/microsoft/winget-create)、[Scoop 清单](https://github.com/ScoopInstaller/Scoop/wiki/App-Manifests)、[Scoop 自动更新](https://github.com/ScoopInstaller/Scoop/wiki/App-Manifest-Autoupdate)、[非便携 bucket](https://github.com/ScoopInstaller/Nonportable)。
