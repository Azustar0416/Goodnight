# 晚安 · 定时关机

想让电脑再运行半小时，或在今晚 23:30 自动关机？晚安是一款 Windows 小工具，可以按倒计时或指定时间关机，也可以到点只提醒。开始后可以暂停、延时或取消。

**[下载 Windows x64 免安装版](https://github.com/Azustar0416/Goodnight/releases/download/v1.2.0/Goodnight-v1.2.0-win-x64.zip)**　·　[11 秒操作演示](https://github.com/Azustar0416/Goodnight/releases/download/v1.2.0/Goodnight-v1.2.0-demo.mp4)　·　[版本与校验值](https://github.com/Azustar0416/Goodnight/releases/tag/v1.2.0)

| 双列滚轮 | 时间尺 |
| :---: | :---: |
| ![双列滚轮，选中分钟后显示短线](docs/images/wheels.png) | ![时间尺，指针固定在中央](docs/images/ruler.png) |
| 分别上下滚动小时和分钟 | 左右拖动，按分钟微调 |

## 开始使用

支持 64 位 Windows 10 和 11，需要 .NET Framework 4.8 或更高版本。程序离线运行，无需安装后台服务。

1. 下载上方 ZIP，解压到普通文件夹，打开 `晚安定时关机.exe`。打开窗口不会自动启动任务。
2. 初次试用可在右上角的「计时设置」里打开 **仅提醒，不关机**，点「完成」。选择「倒计时」，输入 1 分钟，点「开始提醒计时」。一分钟后应弹出提醒。
3. 准备关机时先保存文件，再关闭「仅提醒，不关机」。选择时长或指定时间，核对大钟下方的日期和时间，点击「开始计时」或「设定关机时间」。

> 计时期间关闭窗口会收进系统托盘，任务仍在运行。要停止任务，请点击「取消关机」或「取消提醒」。程序退出或电脑重启后不会恢复任务。

## 时间输入方式

在右上角的「计时设置」中选择「时间输入方式」，点「完成」即可返回。切换样式会保留当前输入。正式版只将样式写入本机的 `%LOCALAPPDATA%\Goodnight\time-input.txt`，预览和测试不会读写这个文件。文件缺失或无法读取时默认使用双列滚轮。

- **双列滚轮**　指定时间的小时、分钟分列调节。上下拖动、滚动鼠标滚轮或点上下两排小数字即可调整。两列独立循环，调整分钟从 59 到 00 时，小时保持不变。倒计时按总分钟数单列显示。
- **时间尺**　左右拖动或点击刻度，中央指针指向选定时间。每小格 1 分钟，每 5 分钟加长一格，每 15 分钟显示数字。指定时间可连续跨过午夜。选中刻度区后可用方向键微调。
- 两种样式都能点中间数字直接输入。细短线提示当前编辑的位置。两侧加减按钮每次调整 5 分钟，指定时间会正常进位。倒计时范围为 1 至 1440 分钟。更改输入方式不会启动任务。

[查看设置界面](docs/images/settings.png)　·　[版本变化与动效来源](CHANGELOG.md)

## 常用操作

| 想做什么 | 怎么操作 |
| --- | --- |
| 30 分钟后关机 | 选「倒计时」，点「30 分钟」，再点「开始计时」。可输入 1 到 1440 分钟。 |
| 凌晨关机 | 选「指定时间」，输入 24 小时制的时、分。以大数字下方的日期为准，已过的时刻会顺延到下一次。 |
| 微调时间 | 两侧的减号和加号每次改 5 分钟。选中数字后，键盘上下方向键可调整 1 个单位。 |
| 延后关机 | 计时中点加 5、10 或 30 分钟。暂停时也可以加时。 |
| 暂停并继续 | 暂停会保留剩余时间，继续后重新计算关机时刻。 |
| 隐藏与恢复 | 计时中点右上角关闭会收进系统托盘。点通知区域的月亮图标，或再次打开程序即可恢复。 |
| 取消 | 在倒计时结束前点「取消关机」，也可以右键托盘图标取消。没有任务时关闭窗口会退出。 |
| 立即关机 | 需要单独确认，确认后有 10 秒可撤销。 |

## 使用边界

- 默认在最后 1 分钟显示窗口。计时期间会请求系统保持唤醒，屏幕仍可正常熄灭。两项可在设置中关闭。暂停、取消或完成后会释放保持唤醒请求。
- 不会主动唤醒休眠的电脑。若睡眠、时钟大幅跳变或程序长时间无响应导致错过时刻，会跳过本次任务并提示。不要依赖它在合盖或休眠时关机。
- 计时只在程序运行期间有效。退出、注销或重启后不会自动恢复任务，仅保留时间输入方式，提醒和防睡眠开关会复原。切换时区时，请核对窗口显示的关机时刻。
- 到点时才请求 Windows 正常关机，不强制关闭应用。其他应用未保存的内容或系统限制可能阻止关机。程序只取消自己的倒计时，无法撤回已提交的系统请求，也不会取消其他软件设置的任务。
- 本地构建的 EXE 未做商业代码签名。请核对文件来源，保留 Windows 安全设置。

## 本地构建和验证

在源码目录打开 Windows PowerShell。系统自带的 64 位 C# 编译器、WPF 程序集及 PowerShell 即可完成构建，无需联网安装包。

```powershell
.\build.ps1 -Test
.\build.ps1 -Preview
.\build.ps1
```

- `-Test` 编译独立的测试程序，用模拟时钟和假关机接口运行计时及界面检查，在输出目录生成界面预览。Slide、Preset、Plus、Grow、TimeChange、Rollover 和 Mode 显示动效中间帧，Hover 显示悬停效果。测试会采样数字区域的实际渲染像素，并使用真实的窗口定时刷新配合模拟时钟验证跨秒动画。测试程序不包含真实关机实现。
- `-Preview` 生成 `bin\Goodnight.Preview.exe`，窗口会标记「预览模式」，到点拦截关机，也不会请求阻止睡眠。
- 不加参数生成正式版 `bin\Goodnight.exe`，只需这一个文件。可用 `-Output` 指定构建目录。

| 文件 | 用途 |
| --- | --- |
| `Timer.cs` | 倒计时、时区转换、暂停、延时与到期判断 |
| `Window.xaml`、`View.cs` | 界面控件、输入校验、交互和提示 |
| `Picker.cs` | 滚轮和时间尺的绘制、拖动、刻度定位与样式偏好 |
| `Motion.cs` | 悬停、按压、选中和页面切换动画 |
| `NumberFlow.cs` | 逐位滚动、数字进位、缓动与连续调整 |
| `Program.cs`、`Desktop.cs` | 实例唤回、系统托盘、保持唤醒与 Windows 关机请求 |
| `assets/harbor.png`、`tools/Icon.cs` | 项目专用月夜插画及图标绘制代码 |
| `tests/Tests.cs` | 模拟计时与界面回归测试 |

系统接口参考 [Windows shutdown 命令](https://learn.microsoft.com/zh-cn/windows-server/administration/windows-commands/shutdown) 和 [SetThreadExecutionState](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-setthreadexecutionstate)。

## 资源与致谢

- [NumberFlow](https://github.com/barvian/number-flow/tree/c5906cf35c86583e756a6b91e043291c10b416e0) 提供数字滚动算法与缓动采样，WPF 移植见 [NumberFlow.cs](NumberFlow.cs) 和 [MIT 许可](NumberFlow-LICENSE.txt)。
- [Fluent UI](https://github.com/microsoft/fluentui) 提供动效曲线和时长参考，见 [Motion.cs](Motion.cs) 和 [MIT 许可](FluentUI-LICENSE.txt)。
- 时间输入交互参考 [Windows 时间选取器](https://learn.microsoft.com/windows/apps/develop/ui/controls/time-picker) 和 [Ruler Picker](https://github.com/elsunhoty/Ruler-picker)。月夜插画由 ChatGPT 生成，保存在 [assets/harbor.png](assets/harbor.png)。
