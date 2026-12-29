# 轻录 ClickFlow 桌面改版与验证指南

改版从 `main` 的 `71ac8643fb3fb0b99ef5360609ce8113161d0d8d` 开始。保留 WinForms、.NET 10、1.2.6 版本号和现有数据目录规则。该分支用于代码审查和 Windows 验证。没有更新线上版本。

## 先看使用变化

| 场景 | 使用方法与行为 |
| --- | --- |
| 录制和回放 | 左侧分开显示录制、选中目标和回放参数。右侧始终可见历史。F2 执行已选记录。点击其他行的播放键会先切换选择，第二次才执行。读取宏文件时顶部已有可聚焦的停止键。 |
| 历史 | Ctrl+F 跳到搜索，Esc 清空非空查询。卡片有焦点时，上下选中，左右收展，Enter 或空格切换展开，Delete 请求确认。每页 24 条，展开预览最早的 40 个操作。编辑页可查看完整步骤。 |
| 自动连点 | 显示有效点击方式、间隔、坐标、次数和进度。固定点可用 F5 立即读取，或点击取点后在 3 秒内移动。双击按组计数。若急停和连点开关都无法注册，将禁用启动。 |
| 设置 | 外观、通用与快捷键、数据与更新共三页。Ctrl+Tab 切换，Esc 取消。可滚动查看 12 款渐变和 10 款纯色，保留自定义颜色。配色保存后生效，语言和字号重启生效。 |
| 键盘与反馈 | 主窗口 Ctrl+Tab 切换两种模式，Ctrl+H 查看实际生效的快捷键。保留 F1–F5 的习惯，冲突时尝试备用键。焦点框、选中条、按键提示和文字状态可与颜色提示相互补充。危险确认默认聚焦取消。 |

![主窗口](../screenshots/macro.png)

![自动连点](../screenshots/auto.png)

截图为 Wine 10.0、96 DPI、深空黑、中文标准字号，客户区 1220 × 800。所有历史记录均由仓库示例生成。

## 审计发现、处理与边界

| 观察 | 修改 | 仍需注意 |
| --- | --- | --- |
| 历史构建摘要时会创建整段格式化时间轴，展开少量明细也要处理整个结果。过滤名称受系统语言排序影响。 | 共用一个遍历过程，分为只计数、限量预览、完整输出。保留相同时间戳的顺序规则。收起或复用卡片时取消过期请求，最多并发两次预览读取。按名称做不区分大小写的字面匹配。 | 仍须反序列化完整文档并遍历事件。预览限制不会截断原数据。 |
| 读取大文件、长间隔、双击间隔和窗口等待都可能遇到停止请求。 | 传递取消令牌，使用单调时钟与可被取消唤醒的等待。取消后不追赶积压的连点。计时器精度只在需要时申请并配对恢复。 | 线程调度和显示器切换仍受 Windows 影响。同步排序、磁盘和系统调用没有实时性保证。 |
| 回放遇到异常时，先构造错误步骤可能延迟松键。注入失败、鼠标读数失败或无效坐标也不能继续点击。 | 先释放已成功按下的输入，再构造错误信息。单次释放被系统拒绝时额外尝试一次，保留其他键的清理机会。限制并发回放，检查活动显示器和绑定窗口。 | Windows 可能持续拒绝注入，此时会提示手动确认键鼠状态。不能保证跨权限释放或进程被强行终止时的清理。 |
| 在 Wine 的独立目标窗口中，重复设置悬浮条置顶曾导致失焦，系统键状态已恢复，目标仍显示 A 按下。 | 窗口创建时只设一次置顶。位置、窗口尺寸变化时刷新停止区。钩子线程先建立消息队列再报告就绪，回调出现异常时停止相关操作。 | Windows 可能静默移除超时的低级钩子。Wine 不足以证明物理设备的拦截和释放行为。 |
| 在零倒计时下，按 Ctrl+F2 持续按住 Ctrl，旧路径已开始回放。 | 回放和连点启动前检查启动键、修饰键和鼠标按键的当前状态。提示松键，持续按住 3 秒便取消。普通输入字符不参与检查。 | 用户正在按下自定义的快捷键本身时也需先松开。 |
| 录制停止按钮的点击可能留在最后一段，已有输入也可能在达到上限后继续分配。 | 只裁剪与停止控件位置相符的最后一次点击或本地停止键。保留普通点击及拖入控件的手势。达到 20 万个事件的录制上限时停止追加。 | 不改动已存文件。不同键盘布局、侧键、触摸板及输入法仍需实测。 |
| 旧设置可能越界、损坏或带有新版扩展字段，频繁保存也会产生磁盘写入。 | 校正越界参数，保留未知顶层设置。在写回前备份损坏的 JSON。内容相同的小文件跳过写入。错误日志约 1 MiB 轮换一次，保留一个旧文件。 | 局部损坏不会自动恢复所有偏好。日志可能含本机路径，请勿直接发到公开渠道。 |

### 数据隔离与兼容

保留 `.cfmacro` v1 和 v2。带目标窗口或等待步骤的文件依旧需要支持这些功能的版本。未更改默认应用目录、历史索引格式、手动恢复入口或同名文件的去重规则。测试覆盖旧字段缺省值、显式关闭项、损坏索引重建、恢复去重、文件占用导致删除失败、编辑副本、快捷键和连点预设回读。

1. 指定非空的进程环境变量 `CLICKFLOW_DATA_DIR` 时使用该路径，并跳过相邻 `data` 目录的自动导入。命令行明确指定的宏仍允许导入。
2. 未指定变量时，程序旁的空白 `portable.flag` 选择同目录 `data`。旧发行包内容为 `portable` 的标志沿用原有迁移规则。
3. 常规版默认使用 `%LOCALAPPDATA%\ClickFlow`。数据恢复会操作本机文件。测试时仅使用新临时目录与示例副本。

## 如何复查

在 Windows 10 或 11 x64 的独立测试会话中，先确认没有旧实例正在运行。保留单实例保护。使用普通权限，关闭有私人内容的窗口。以下命令从仓库根目录启动，变量只影响当前 PowerShell 及子进程。

```powershell
$env:CLICKFLOW_DATA_DIR = Join-Path ([IO.Path]::GetTempPath()) ("ClickFlow-QA-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $env:CLICKFLOW_DATA_DIR | Out-Null
dotnet --list-sdks
dotnet build tests/ClickFlow.Regression -c Release -r win-x64 -warnaserror
dotnet run --project tests/ClickFlow.Regression -c Release -- samples/demo.cfmacro
dotnet run --project tests/ClickFlow.Regression -c Release -- --ui-layout samples/demo.cfmacro
dotnet run --project tests/ClickFlow.Regression -c Release -- --ui-smoke samples/demo.cfmacro
```

第一组回归使用临时文件和模拟输入接收器。两个桌面检查使用真实 WinForms 消息循环，创建独立临时数据和隐藏测试窗体，会尝试注册全局快捷键。加载回放测试在进入输入阶段前取消。`--ui-smoke` 额外计时 100 次强制刷新切换。请在无其他轻录实例的测试会话中依次运行。

可在另一个终端启动下列可见的测试窗口。它只统计窗口内收到的鼠标按下、抬起、最后位置和 A 键状态，无全局监听，不记录文本或落盘。

```powershell
dotnet run --project tests/ClickFlow.Regression -c Release -- --input-target
```

在刚才设置临时目录的 PowerShell 中启动实际程序。传入示例会导入文件。请先检查步骤，不要对任意桌面回放示例。实测用例使用新录制的无害操作。

```powershell
$app = Resolve-Path '.\ClickFlow\bin\Release\net10.0-windows\win-x64\ClickFlow.exe'
& $app (Resolve-Path '.\samples\demo.cfmacro').Path
```

Linux 交叉编译需要 Windows 定向包。构建成功只说明可以生成目标程序集和 Windows 应用宿主。

```sh
dotnet restore tests/ClickFlow.Regression -r win-x64 -p:EnableWindowsTargeting=true
dotnet build tests/ClickFlow.Regression -c Release -r win-x64 -p:EnableWindowsTargeting=true --no-restore -warnaserror
```

## 云端证据及其范围

运行环境为 Linux x64、.NET SDK 10.0.405、Wine 10.0、Windows Desktop Runtime 10.0.16，使用独立 2304 × 1600 的 Xvfb 显示器。中文字体在 Wine 中由 Noto Sans CJK SC 替代。截图截取实际 WinForms 客户区，未使用网页或绘图重建界面。

| 层次 | 已复查的结果 | 不能据此推断 |
| --- | --- | --- |
| 编译与静态检查 | Release、win-x64、将警告视为错误，主项目及回归程序参与。检查 Git diff、PE 宿主与交付文件哈希。 | 不能推断实际输入与 GUI 行为。 |
| 模拟接收器 | 在长达 60 秒的间隔中取消，检测键和鼠标释放、移动与按下间的取消、双击中断、光标读取失败、并发回放拒绝和释放重试。 | 计时只反映这次测试进程。没有真实键鼠设备或原生钩子参与这组模拟。 |
| Wine 布局 | 100 条合成录制、搜索与分页、读取中抢先停止、键盘焦点、控件的可访问对象、主题切换、22 个预设的指定文本和主要按钮对比度检查。96 和 144 DPI 均测试中英文。 | 不等于屏幕阅读器认证。系统字体、窗口边框、输入法、混合 DPI、实时切屏都可能不同。 |
| Wine 程序入口 | 从 `ClickFlow.exe` 传入仓库示例。设置显式目录后，程序旁的合成旧设置和录制哈希不变，没有迁移标记，指定目录只导入一份示例。 | 未使用个人数据或改动既有安装。 |
| Wine 独立目标窗口 | 通过 X11 生成输入。F1 录制 A 和左击，F3 停止得到四个事件，F2 回放后测试窗口计数 13/13 → 14/14。回放按住 A 和左键时，Esc 对应 6/5 → 6/6，F3 对应 8/7 → 8/8，A 都恢复到 up。悬浮条在首个动作前停止，目标画面无变化。 | 只测试了一个目标应用和一台虚拟显示器。按住 Ctrl+F2 的准备阶段观察到 Wine 短暂切换前台，松键后回放时目标已恢复前台。 |
| Wine 取点 | F5 读取另一 Wine 窗口的 (247, 350)。3 秒取点得到 (300, 372)，三次点击后目标计数 8/8 → 11/11，最后坐标吻合。 | 在 Wine 外部的裸 X11 桌面，之前曾返回旧坐标。该现象仍未确认消除，不能推断原生 Windows 跨程序取点通过。 |
| Wine 热键冲突 | 独立测试进程占用 F3、Ctrl+F3、F6、F4、Ctrl+F4。注册返回 1409，启动连点被禁用，目标无变化。 | Windows 保留键、不同权限或系统辅助工具仍须单测。 |

**历史摘要基准。** 基线调用 `DisplayActionBuilder.Build(events, sortActions: false).Summary`，改版调用 `Summarize(events)`。各自使用原应用 DLL，数据为 10 万对按下和抬起 A 键的事件。各预热 2 次、测 7 次，均计出 10 万次操作。该组测量的耗时中位数为 123.82 ms 和 2.48 ms，当前线程托管分配中位数为 58,098,168 B 和 808 B。仅测已反序列化事件的摘要计算，不含 JSON、磁盘、窗口绘制和进程总内存。时间随主机负载波动。复核程序与明细见交付包。

## 原生 Windows 验收清单

以下项目仍待实机验收。每次记录系统版本、显示器排列、缩放、语言、字号、主题、快捷键、构建提交号与异常复现步骤。首次只用有限次数和测试窗口。

- [ ] **建立隔离环境。** 启动后在「设置 → 数据与更新」核对目录。用示例副本验证显式目录优先、无相邻自动导入，确认默认设置和未知字段经重启仍按预期保留。移除测试变量时只清理本次 PowerShell 会话，不要把预览覆盖到旧程序目录。
- [ ] **界面与 DPI。** 100%、150%、200% 分别测试中英文、最小窗口、正常窗口、缩放后恢复、最大字号。跨不同缩放的两台显示器来回拖动。核对两栏、顶部停止、搜索、展开列表、编辑表格、设置三页、帮助、确认框、倒计时和悬浮条。不能遮住停止或保存，纵向滚动要能达到末项。
- [ ] **纯键盘与辅助技术。** 从主窗口 Tab 与 Shift+Tab 正反向走一遍。Ctrl+F、Esc、Ctrl+Tab、方向键、空格、Enter、Delete、Ctrl+H、PgDn、PgUp 都应可用。取消删除时保留文件。切换三个字号、主题及 Windows 高对比度，使用讲述人检查控件名称、焦点、选中、展开、数值、禁用及状态播报。
- [ ] **录制。** 指针移到 QA 窗口，用 F1 开始，按一下 A 并点击一次，以 F3 停止。核对文件内没有启动和停止热键。另用顶部停止按钮结束，末尾不能多出停止点击。再测左右 Ctrl、滚轮、侧键、拖动、移动轨迹开关及取消倒计时。
- [ ] **回放与急停。** 录制按住 A 与鼠标左键数秒再松开的动作。先松开实体按键，再在 QA 窗口 F2 回放。分别用 Esc、实际急停键、回放开关键中断，核对 A 为 up、按下与抬起数相同、光标按设置恢复、焦点没有转到悬浮条、键盘鼠标重新可用。在长等待的非拖动阶段另测悬浮条与顶部停止区。再测循环、切换显示器、最小化、关闭窗口以及快速重复开始和停止。
- [ ] **热键及启动安全。** 占用一个默认键时应显示可用备用键。尝试重复选键、Ctrl+F、Tab、Esc、F12 等保留键，取消后旧键应可用。占用全部急停和连点备用键时应提示并禁止启动连点。配置 Ctrl+F2 与零延迟，按住 Ctrl 不放应等待，3 秒后取消且目标无输入。
- [ ] **跨窗口取点。** 在 QA 和另一个普通 Windows 应用间交替，先读一个已知点，再读相距明显的第二点，分别验证 F5 和 3 秒取点。核对显示、重启后坐标、QA 的实际落点。覆盖负坐标副屏、显示器间隙、不同缩放、拔除副屏。先设 3 次、无偏移，观察完成计数，再测双击、随机偏移与 F4 停止。遇到旧坐标立即停止。
- [ ] **数据和失败路径。** 仅在测试目录中放入旧版示例、同名不同内容文件、坏索引、损坏设置和无效宏。检查去重、原始文件不变、损坏设置备份、只读目录错误提示、磁盘不可写时的重试和另存。搜索后快速展开、收起、翻页并退出，大文件读取中按停止，确认无旧内容覆盖和后台异常。
- [ ] **长期负载与边界。** 记录空闲、录制、长等待、100 次页面切换、大型历史滚动与退出后的 CPU、专用工作集、GDI 对象和文件写入。绑定窗口时测试失焦、遮挡、同名、超时和 DPI 差异，应拒绝错误目标。不要尝试绕过权限限制、UAC 或其他应用的输入保护。

出现卡键、目标错位、停止失效、意外写入默认目录或旧文件变化时中止测试，保留临时目录和必要的脱敏记录。未完成实机验收前不建议用于重要操作。

## 设计与技术依据

- [Microsoft Windows 排版](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography)与[应用设置指南](https://learn.microsoft.com/en-us/windows/apps/design/app-settings/guidelines-for-app-settings)用于标题与正文层级、内容分组和可预测的保存操作。[PowerToys 常规设置](https://learn.microsoft.com/en-us/windows/powertoys/general)作为成熟桌面工具的设置组织参考。
- [键盘无障碍](https://learn.microsoft.com/en-us/windows/apps/design/accessibility/keyboard-accessibility)、[高 DPI 桌面开发](https://learn.microsoft.com/en-us/windows/win32/hidpi/high-dpi-desktop-application-development-on-windows)和 [WinForms RichTextBox](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.richtextbox?view=windowsdesktop-10.0)用于焦点、方向键、DPI 和可滚动帮助页。[W3C 对比度说明](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html)只用作预设主题中指定前景与背景组合的 4.5∶1 检查参考。
- [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)用于冲突和 F12 保留键。[SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)和 [GetAsyncKeyState](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getasynckeystate)说明权限边界、启动前已有按键状态及高位判断。
- [LowLevelKeyboardProc](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc)与 [PostThreadMessageW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-postthreadmessagew)用于钩子线程、消息队列和低延迟回调。[MonitorFromPoint](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-monitorfrompoint)用于识别显示器范围与间隙。[timeBeginPeriod](https://learn.microsoft.com/en-us/windows/win32/api/timeapi/nf-timeapi-timebeginperiod)用于限制高精度计时的生效时间。
- [.NET SDK 的 NETSDK1100 说明](https://learn.microsoft.com/en-us/dotnet/core/tools/sdk-errors/netsdk1100)用于非 Windows 主机上的 Windows 目标编译。
