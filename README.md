# JinglePaws · 铃铛爪圣诞鼓手

> 一只会在桌面上打架子鼓的圣诞小猫。按键，鼓槌落下，鼓声就响。

![JinglePaws 圣诞小猫和架子鼓](site/assets/hero.png)

**[下载 Windows x64 版本](https://github.com/caowei922/JinglePaws/releases/latest/download/JinglePaws-win-x64.zip)** · **[查看发行记录](https://github.com/caowei922/JinglePaws/releases/latest)** · **[试玩网页鼓组](https://caowei922.github.io/JinglePaws/)**（需联网打开演示页面）

## 它是什么

一只戴红圣诞帽、围松绿围巾的小橘猫坐在松绿色鼓组后面。鼓上有花环、彩链、圣诞铃和雪橇图案；鼓槌是带金色箍的红毡头。

它是**原生 Windows 桌面应用**：透明无边框、可拖动、默认置顶，任务栏有图标。没有背景网页，也不会联网下载素材。敲键盘时，小猫对应一侧的鼓槌落向鼓面，底鼓有踏板动作，鼓垫随敲击变色。

**默认有声音。** 八个鼓件由程序实时合成，八种音色，不依赖麦克风、音频文件或第三方素材。顶栏的「声音」和快捷键 `M` 都能静音 / 恢复；没有连接音频设备时会提示，并允许稍后重试。默认音量随系统主音量调节，适合桌面伴奏。

音频输出有两条路径：优先直接写入 Windows 波形设备（`winmm`，节奏最准）；如果系统拒绝直接输出（受限或虚拟化主机），会自动改用系统默认播放设备播放合成结果，此时小猫照样会出声。

## 用自己的音频替换鼓声

项目里**没有存放现成的音频文件**——八种鼓声都是 `JinglePaws/DrumSynth.cs` 里的数学公式实时算出来的。想换成自己的采样，只需放几个 WAV 文件，不用改代码、不用重新编译：

1. 找到 `JinglePaws.exe` 所在的文件夹，在它旁边新建（或打开已有的）`sounds` 子文件夹。
2. 把鼓声 WAV 按下面的文件名放进去，每个鼓件一个文件；**只放你想替换的那几个也行**，没放的鼓件继续用合成音。第一次替换前没有现成的模板文件——直接拿你自己的 WAV 命名放进去即可。

| 文件名 | 鼓件 | 键位 | 也接受 |
|---|---|---|---|
| `01-hihat.wav` | 踩镲 HH | `A` | `hh.wav`、`踩镲.wav` |
| `02-snare.wav` | 军鼓 SD | `S` | `sd.wav`、`军鼓.wav` |
| `03-kick.wav` | 底鼓 KD | `D` | `kd.wav`、`底鼓.wav` |
| `04-high-tom.wav` | 嗵鼓 1 HT | `F` | `ht.wav`、`嗵鼓 1.wav` |
| `05-crash.wav` | 吊镲 CR | `H` | `cr.wav`、`吊镲.wav` |
| `06-mid-tom.wav` | 嗵鼓 2 MT | `J` | `mt.wav`、`嗵鼓 2.wav` |
| `07-floor-tom.wav` | 落地嗵 FT | `K` | `ft.wav`、`落地嗵.wav` |
| `08-ride.wav` | 叮叮镲 RD | `L` | `rd.wav`、`叮叮镲.wav` |

- 格式：未压缩的 WAV（PCM 8/16/24/32 位，或 32 位浮点），单声道/立体声都行，44100 Hz 或 48000 Hz 等任意采样率会自动按原音高播放。MP3、OGG、M4A 请先转成 WAV（例如用 Audacity、ffmpeg：`ffmpeg -i kick.mp3 -c:a pcm_s16le 03-kick.wav`）。
- 建议裁掉开头静音、保留自然衰减，单个鼓声 0.2–1 秒足够；响度以文件本身为准（重击会按比例更响）。
- 改完后**退出并重新启动 JinglePaws** 生效；按 `F1` 的帮助文字会显示「已启用 N 个自定义音频」。想换回合成音，把 `sounds` 里的 WAV 删掉（或整个文件夹改名）再启动即可。`scripts/install.ps1` 更新时不会删除你放在 `sounds` 里的文件。
- 网页展示页（`site/` 或 `docs/`）同样支持：把同样的 WAV 放进 `site/sounds/` 或 `docs/sounds/`，刷新页面后点一下鼓垫，控制栏会出现「♪ 自定义音频」按钮，可在自定义音频和合成鼓声之间切换。

## 直接运行（无需 SDK）

1. 下载并解压 [`JinglePaws-win-x64.zip`](https://github.com/caowei922/JinglePaws/releases/latest/download/JinglePaws-win-x64.zip) 到新文件夹。
2. 双击 `JinglePaws.exe`。这是便携版，包含 .NET 运行时，无需另行安装 .NET；首次启动请给它几秒加载。
3. 按 `A`，小猫就打一下踩镲。右键任务栏的小猫图标可以重新显示或退出。

要求：Windows 10 / 11 x64。未签名；若出现 SmartScreen 提示，可在确认文件来自本仓库后使用「更多信息 → 仍要运行」。发行包与 SHA-256 均在 GitHub Releases。无需管理员权限，不写注册表，不加启动项。

## 用 WorkBuddy 安装

**前提：Windows x64 桌面版，且当前会话可以执行 PowerShell。** WorkBuddy 不是通用安装包管理器；这里提供的是可直接发给它的自然语言指令，由它下载并执行仓库内的明确安装步骤。以下内容也可在 [`scripts/workbuddy-prompt.md`](scripts/workbuddy-prompt.md) 找到。

```text
请帮我安装 JinglePaws 圣诞架子鼓小猫，项目地址：
https://github.com/caowei922/JinglePaws
安装到：桌面/JinglePaws。
先阅读仓库 README 的 WorkBuddy 安装说明，下载官方 Windows x64 发行包及 SHA-256 校验文件，确认来源、核对哈希、解压并启动 JinglePaws.exe。只改动这个应用目录，不写注册表，不加启动项。保留声音。若当前环境不能执行 PowerShell，请直接下载发行包解压后启动，或从源码构建。
```

在支持命令行操作的会话里，也可让 WorkBuddy 执行仓库中的明确安装脚本（安装目录通过环境变量指定；脚本只操作该目录内的应用文件，临时暂存目录用完清理）：

```powershell
$env:JINGLEPAWS_INSTALL_DIR = "$HOME\Desktop\JinglePaws"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
& ([scriptblock]::Create((irm 'https://raw.githubusercontent.com/caowei922/JinglePaws/main/scripts/install.ps1')))
```

如果 WorkBuddy 的 PowerShell 受限，可让它在**有权限的终端**运行上述命令，或直接下载 ZIP。也可以让 WorkBuddy 克隆源码并运行 `dotnet run --project .\JinglePaws\JinglePaws.csproj`。**更新前先退出正在运行的 JinglePaws；脚本不会自动结束进程。**

## 怎么玩

按鼓组位置安排键位，而不是让键随便对应。左手负责鼓，右手负责镲，也支持鼠标点击与多键同时按。

| 左手 | 鼓件 | 右手 | 鼓件 |
|---|---|---|---|
| `A` | 踩镲 HH | `H` | 吊镲 CR |
| `S` | 军鼓 SD | `J` | 嗵鼓 2 MT |
| `D` | 底鼓 KD | `K` | 落地嗵 FT |
| `F` | 嗵鼓 1 HT | `L` | 叮叮镲 RD |

- `Shift` + 鼓键：重击（更响，撞击动作更明显）。支持按住鼓垫连续打，也可以同时按不同键。
- `Space`：自动演奏 / 暂停。自动演奏采用 96 BPM 的十六分音符步进，三套原创节奏：叮当爪、小鼓手、雪橇铃；自动演奏时敲任一鼓键会切换回手动。
- `P`：切换自动演奏的鼓谱；`Esc`：返回自由演奏；`F1`：打开演奏帮助。
- `K`：显示 / 隐藏鼓垫上的键位；`M`：静音 / 开声；`O` 或顶栏「置顶」：切换置顶状态。
- 方向键：移动窗口；拖动小猫的空白部分也可以移动。`Win + D` 会隐藏其他窗口，可从任务栏恢复。

需要先激活 JinglePaws，它不会在后台截获其他应用的按键。自动演奏、点击状态与置顶状态在本次运行有效，重启后回到默认值；不保存个人数据。静音后动画仍会播放，只是不发出声音。

## 从源码构建

需要 Windows 和 .NET 8 SDK。运行时项目**没有第三方 NuGet 依赖**，网页也是纯 HTML/CSS/JS，无 CDN、统计或外部字体。

```powershell
git clone https://github.com/caowei922/JinglePaws.git
Set-Location JinglePaws
dotnet run --project .\JinglePaws\JinglePaws.csproj
```

离线开发时可直接编译：`dotnet build .\JinglePaws\JinglePaws.csproj -c Release`。未安装 .NET 的电脑请用 Release 里的便携包。

### 项目结构

- `JinglePaws/MainWindow.cs`：透明置顶窗口、输入与鼓垫、托盘、响应式界面。
- `JinglePaws/KittenArt.cs`：矢量小猫、鼓槌动作、敲击表情与效果。
- `JinglePaws/DrumSynth.cs`：基于 Windows `winmm` 的合成器（16 路混音、8 种音色）；同时负责读取 `sounds` 文件夹里的自定义 WAV 并混入。
- `JinglePaws/KitRules.cs`：唯一的手动键位规则与自动演奏节奏。
- `JinglePaws/Assets/`：可编辑 SVG 鼓组、透明 PNG 和 ICO。小猫由代码绘制，鼓组由 SVG 渲染，与角色动作叠加。
- `site/`：无需构建的交互式展示页，带键盘/鼠标输入与 Web Audio 鼓组；所有资源相对路径可本地打开。
- `scripts/`：安装脚本、WorkBuddy 指令、发行构建脚本。`packaging/JinglePaws.nuspec` 是可选的 WinGet 清单模板，不含已审核的公开商店状态。
- `docs/`：可公开引用的程序截图与网页展示。

### 测试与重新生成素材

```powershell
dotnet run --project .\JinglePaws\JinglePaws.csproj -c Release -- --smoke-test .\artifacts
dotnet run --project .\JinglePaws\Tools\AssetBuilder.csproj -- .\JinglePaws\Assets\drum-kit.svg .\JinglePaws\Assets\drum-kit.png .\JinglePaws\Assets\app.ico
dotnet run --project .\JinglePaws\Tools\AssetBuilder.csproj -- hero .\site\assets\hero.png 752 730
```

`--smoke-test` 检查键位、节奏、透明画布与界面渲染，并真实初始化音频输出；回退路径下还会校验生成的 WAV 确实含有波形。**自动化测试不等同于人工听音与实体桌面验收**。本项目主要在 Windows 构建环境验证，建议贡献者在真实桌面听一遍并测试拖动、置顶和系统音频设备切换。

## 许可与素材

代码、鼓组插画、图标、合成音色和网页演示均在本仓库，采用 [MIT License](LICENSE)。可以学习、修改、再发布，保留许可声明即可。请勿把本项目描述为 WorkBuddy 官方应用或 GitHub 官方项目。
