# 时序画板 WaveSketch 2.1

Windows x64 中文时序图编辑器。前往 [GitHub Releases](https://github.com/stupidkami/wave-drawing/releases/latest) 下载单文件版 [WaveSketch.exe](https://github.com/stupidkami/wave-drawing/releases/latest/download/WaveSketch.exe)，双击就能新建工程。无需登录，也无需运行 .env 中的开发脚本。若选择[便携版 ZIP](https://github.com/stupidkami/wave-drawing/releases/latest/download/WaveSketch-portable-win-x64.zip)，请先完整解压，保留同目录下的库文件，再启动其中的 WaveSketch.exe。

## 从混合信号开始

在空白画布上点“混合信号示例”，或用 Ctrl+O 打开 [混合信号.wsketch](examples/混合信号.wsketch)。这张 24 ns 的图展示了差分模拟输入、转换触发、忙信号、数据就绪、8 位总线和读时钟之间的关系。示例中的 ADC 数值仅供练习绘图。

![混合信号示例和时钟属性](docs/images/mixed.png)

- 按 M，点击总线 9 ns 处的交叉点，再点击 RD_CLK 的 11 ns 上升沿，查看 2 ns 时间差。再点一次可重新测量，Esc 退出。临时游标不参与保存、撤销和导出。若需在图上保留标注，请用“建立”或“保持”。
- 按 Ctrl+F 输入 CLK，按 Enter 或 Shift+Enter 在 CLK 和 RD_CLK 之间切换，Esc 收起查找栏。按 F 把完整时间范围放入可见区域，滚轮仍可查看较下方的信号。
- 在左侧上下拖动 D[7:0] 的行名调整顺序。移动后，连接到信号的标注会跟着移动。按 Ctrl+Z 撤销，或在拖动中按 Esc 取消。
- 单击第一行名称，调整右侧“频率”或“削顶”。频率按每个时间单位的周期数输入。例如，时间单位为 ns 时，填 0.1 表示每周期 10 ns。
- 点文件菜单可切换中文或英文。界面语言和明暗主题按本机用户保存。工程中的名称、标注和单位保持原文。

## 第一次手绘数字波形

1. 从“文件 → 示例 · 建立时间”打开内置示例。也可以用 Ctrl+O 打开 [建立时间 2ns.wsketch](examples/建立时间%202ns.wsketch)。
2. 在 DATA 行把 8 ns 的上升沿向左拖一格。标注从 2 ns 变成 3 ns。点 CLK 名称，将右侧“周期”从 10 改为 12 并按 Enter。标注变为 5 ns。
3. 用 Ctrl+Shift+S 另存为新工程。用“导出”选择 PNG、SVG 或 PDF。导出会使用当前画面中的编辑，即使它尚未保存到工程。
4. 用 Ctrl+N 新建，点工具栏“信号”从低电平开始绘图。点空白处或工具栏设置按钮可调整总时长、吸附步长和信号间距。

![已选中时钟的示例工程](docs/images/sample.png)

## 布局与属性

普通窗口上方放置文件操作，下一排为绘图工具。窗口高度在 720 DIP 及以下时默认使用单行工具栏，按 F11 可切换。窄窗口先隐藏次要按钮的文字，再把放不下的工具收入“更多”。悬停图标可读到工具名称。单行模式下，查找、全图设置、主题和帮助也在文件菜单中。

拖动属性栏的左边界可调宽，双击边界恢复。F4 收起或展开属性栏。单击行名、总线段等需要输入文字的对象时，属性栏会重新打开。数字框用 ↑ 和 ↓ 微调，按住 Shift 每次调整 10，按住 Ctrl 每次调整 0.1，整数框除外。颜色框输入 #RRGGBB，或直接点色板。点最左侧的重置格可恢复默认颜色。

## 鼠标与键盘

在画布上用下列快捷键。输入框有焦点时，字母键和文字编辑快捷键优先用于输入。

| 操作 | 结果 |
| --- | --- |
| Ctrl+F，Enter / Shift+Enter | 按名称查找信号，向后或向前循环定位 |
| M，单击两点 | 临时测量时间差，按住 Ctrl 可暂停边沿吸附 |
| F / G | 适合全图宽度 / 显示或隐藏时间网格 |
| F4 / F11 | 切换属性栏 / 切换单双行工具栏 |
| 拖动行名 / F2 / Ctrl+D | 调整顺序 / 重命名 / 复制当前行 |
| 双击普通信号行的上、中、下区域 | 从该时间起设高电平、Z 高阻、低电平，直到下一次变化 |
| Alt + 双击 | 普通信号设为 HL 双轨，总线设为高阻 |
| 在相同高、低电平双击 | 创建短暂下冲或上冲，可在全图设置关闭 |
| 双击已有跳变沿或毛刺 | 删除该沿或毛刺。相邻相同电平自动合并 |
| 左右拖动边沿 | 改变跳变时刻，不能跨过相邻沿。按 Esc 放弃此次拖动 |
| 单击行名、线段或边沿 | 编辑整行、单段或单沿属性。时刻可直接输入小数 |
| 左右拖动时钟 | 改变相位，右拖四分之一周期增加 90° |
| 双击总线 | 建立新段并聚焦“分段文本”。Enter 提交，Shift+Enter 换行 |
| 单击刻度或标尺空白 | 修改该刻度或整条标尺。刻度编号和真实时间分开存储 |
| 右键 | 对指向的行或对象改色、复制、粘贴、移动、反相或删除 |
| Ctrl+滚轮 / + / − | 缩放。0 恢复 100%，点击百分比可选择“适合全图” |
| 中键拖动 / 空格加左键拖动 | 平移画布。Shift+滚轮横向滚动，普通滚轮优先上下滚动 |
| Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z | 文档撤销或重做。文本框获得焦点时优先编辑文字 |
| Ctrl+C / Delete | 画布焦点下复制当前图或删除选中的对象 |
| Ctrl+N / O / S / Shift+S | 配合 Ctrl 新建、打开、保存、另存为。F1 打开操作说明 |

## 模拟波形、信号样式与标尺

- 添加时钟后，可在“波形”切换方波、正弦波、三角波和锯齿波。方波用周期和占空比控制，其他波形按频率和削顶量控制。在四种时钟中，只有方波时钟会提供可吸附的数字跳变沿。
- 选中信号或方波时钟，展开“边沿特效”，可选不确定过渡、振铃、RC 曲线、斜坡、S 曲线、带振铃的 S 曲线和阶梯。单击单个跳变可单独覆盖，拖动上方三角调整宽度。两边的相邻跳变会限制实际过渡范围。
- 展开“差分与噪声”或“电源与电压标记”，可叠加镜像波形、噪声和阈值线。分段可设置填充、斜纹、透明度和文字样式。用 V_{IN} 表示下标，x^{2} 表示上标。
- 单击标尺后，展开“跳号”自定义编号，或在“标记线序列”设置起止编号和间隔。每组最多 5000 条。已跳过的编号和重复标记会自动略过。改变编号不移动跳变。
- 默认深色画布会适当提亮暗色线条和文字以方便阅读，导出仍使用工程的浅色配色。选中状态、悬停线、临时测量区等编辑提示不进入导出。

## 标注与导出

选择“建立”后依次点击数据沿和采样沿，选择“保持”后依次点击采样沿和后续数据沿。蓝点表示绑定实际边沿。括号显示两端时间差的绝对值，软件不判定器件是否满足电气指标。单击标注后可拖动端点，或在右侧解除吸附、自定义标签。按方向键微调，按住 Shift 增大步长。

直箭头、贝塞尔曲线和分组括号同样使用两次点击。曲线可拖动控制点。时间断点单击放在全部行，Shift+单击只放在当前行，底层时间数据不变。首次启动时，空画布上会直接询问使用浅色还是深色主题。切换主题后会在本机用户的 LocalAppData/WaveSketch 目录记住选择。

全图设置中的“吸附步长”默认为 0.1，设 1 可按整格绘制，设 0 关闭时间网格吸附。标注吸附是另一项开关。默认工程范围 0–20 ns，修改时间单位只更改单位文字。全图设置中的“边框与导出”可设置右侧裁切时刻、边框与边距。裁切 0 表示完整时间范围。PNG 提供 1、2、4 倍输出，单张上限 6400 万像素。导出采用浅色主题，默认白底。SVG 文字使用本机字体，接收端需支持中文。

工程是版本化 UTF-8 JSON，后缀 .wsketch。导出图不包含可编辑工程的全部信息。当前未提供 TimeGen 原生工程导入。支持读取 WaveSketch 1.0 工程。建议另存新版工程，以免旧版本再次保存时丢失新增属性。软件用于时序绘图，不执行电路仿真或器件时序校验。

## 开发与复测

工作区已具备 .env。使用 PowerShell 7 在项目根目录运行以下脚本。关闭正在运行的 release 目录中的实例后再重新发布。

```powershell
. .\.env\activate.ps1
dotnet --version
.\scripts\build.ps1
.\scripts\publish.ps1
.\scripts\smoke.ps1
```

build.ps1 通过根目录的 [WaveSketch.sln](WaveSketch.sln) 使用本地包构建并运行核心、桌面测试，生成截图和样例；解决方案包含 Core、Rendering、WaveSketch、CoreTests 和 DesktopTests 五个项目，构建时传入 `-p:RuntimeIdentifiers=win-x64` 以保持与仓库内 `packages.lock.json` 的 win-x64 锁定项一致。publish.ps1 发布到全新时间戳目录，复制 EXE 并生成便携 ZIP。smoke.ps1 从独立路径验证 EXE 和 ZIP，不修改全局 PATH 或网络设置。构建与发布脚本默认使用本地包，增加 -Online 参数可从 NuGet 还原。源码包不包含 SDK，如在另一台机器重建，可将 Windows x64 的 .NET 10 SDK 解压至 .env/dotnet，先创建 .env/temp、.env/nuget、.env/cache 三个目录，再用 -Online 构建和发布。

根目录的 [global.json](global.json) 将 SDK 锁定为 `10.0.405`（与 `.env/dotnet` 一致），`rollForward` 设为 `latestPatch`，只允许同一 10.0.4xx 功能带内不低于 10.0.405 的补丁版本，不跨功能带或大版本，`allowPrerelease` 为 `false`，以便本地和 CI 使用一致的 SDK。若系统只安装了 .NET 8 SDK，在仓库根目录直接运行未激活环境的 `dotnet` 会因找不到兼容 SDK 而报错；本仓库脚本都会先执行 `.env/activate.ps1` 切换到本地 10.0.405，因此构建脚本不受影响。IDE 或手工命令请先加载 `.env/activate.ps1`，再执行 `dotnet build WaveSketch.sln -c Release -p:RuntimeIdentifiers=win-x64`。

GitHub Actions 工作流位于 [ci.yml](.github/workflows/ci.yml)，在 `windows-latest` 上通过 `actions/setup-dotnet` 读取 `global.json` 安装 SDK，在 push 与 pull_request 时执行 restore、解决方案 Release 构建和 CoreTests。DesktopTests 在 CI 中跳过：实测 windows-latest runner 能创建 WPF 窗口并跑过前 67 项断言，但在 `10 tools fit 820, en=True` 布局断言处因 runner 字体/DPI 与本地不同而失败，属于环境相关的不稳定项；桌面测试请在本机执行 `scripts/build.ps1`。

```powershell
# 启动本地开发版本
dotnet run --project src/WaveSketch -c Release --no-restore
# 从命令行导出已有工程，扩展名可选 .png、.svg、.pdf
& .\release\WaveSketch.exe --export ".\examples\建立时间 2ns.wsketch" ".\artifacts\导出.svg"
```

- [Core](src/Core/) 保存时间、跳变、标注关系、编辑历史和文件格式。
- [Rendering](src/Rendering/) 负责 SkiaSharp 画布、标注命中和图形导出。
- [WaveSketch](src/WaveSketch/) 负责 WPF 窗口、属性输入、鼠标交互与快捷键。
- [测试记录](测试记录.md)列出通过项和未验证条件。测试源代码位于 [tests](tests/)。

本次使用 .NET SDK 10.0.405、Windows Desktop 运行时 10.0.16、SkiaSharp、SkiaSharp.Views.WPF、SkiaSharp.NativeAssets.Win32 4.159.0。目标为 net10.0-windows10.0.19041.0，win-x64。传递依赖及校验值见 [NuGet 锁定文件](src/WaveSketch/packages.lock.json)。

## 许可证

本项目基于 [MIT 许可证](LICENSE) 发布，完整条款见仓库根目录的 [LICENSE](LICENSE) 文件。
