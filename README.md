# S.T Puzzle Solver

**数字华容道桌面求解器** · Windows x64 · WPF · [USPI 1.0](https://github.com/TTclubRmat/USPI)

编辑棋盘、切换引擎、比较等长路线，并逐步回放解法。完整便携包内置 [Stellar Tide Engine 5.5 和 5.4](https://github.com/TTclubRmat/Stellar-Tide-Engine)。界面和引擎是独立进程，兼容其他 USPI 引擎。

**[下载完整便携版](https://github.com/TTclubRmat/ST-Puzzle-Solver/releases/download/v1.0.0/ST-Puzzle-Solver-win-x64.zip)** · [仅下载 GUI](https://github.com/TTclubRmat/ST-Puzzle-Solver/releases/download/v1.0.0/ST-Puzzle-Solver-GUI-win-x64.zip) · [发行说明与校验值](https://github.com/TTclubRmat/ST-Puzzle-Solver/releases/tag/v1.0.0) · [English](#english)

![本地 5×5 棋盘、引擎选择与压缩路径](https://raw.githubusercontent.com/TTclubRmat/ST-Puzzle-Solver/v1.0.0/docs/preview.png)

## 快速开始

1. 将完整 ZIP 解压到可写目录，保留 `Engines`，双击 `S.T Puzzle Solver.exe`。支持 Windows 10/11 x64，官方引擎要求 AVX2。无需另装 Python、CUDA 或 .NET，也无需登录。
2. 首次运行默认使用 5.5 和 CPU。点击“打乱”生成可解局面，或按 Ctrl+V 粘贴棋盘。每行一排，空格填 0，数字之间用空格或逗号分隔。
3. 可在主界面选择不限时、1 秒、5 秒、10 秒，或输入自定义毫秒数。按 Enter 开始，搜索中再按 Enter 或 Esc 停止并保留当前最好路线。限时不支持时，界面不会向引擎发送该参数。
4. 点击“导入路径”输入已有解，或切换另一款支持该尺寸的引擎后继续探索。合法的已有解会作为上界保留。想从头计算时，先回到起点，再重新应用棋盘。

### 看懂结果

- 方向始终表示空格的移动方向，空格每移动一格计一步。默认 `RUL3URD` 代表 `RULLLURD`，可切换为展开字母或方向箭头。
- “可行解”已通过回放。下界表示引擎证明至少需要多少步，上界表示现有路线的长度。上下界相等时显示“最短解”。只有上界能通过简单回放独立确认，最优性依赖引擎的证明实现。
- 最短步数可以对应多条不同路线。点击结果旁的路线选择框切换。路径数量受设置、引擎能力和搜索预算限制。
- 播放栏可输入 0.1～1000 TPS，或选择预设。TPS 为每秒移动格数。高于刷新率时允许跳帧，完整路线及单步操作不丢步。

<details>
<summary>示例：一盘棋的两条 6 步最短路线</summary>

![两条 6 步最短路线的切换界面](https://raw.githubusercontent.com/TTclubRmat/ST-Puzzle-Solver/v1.0.0/docs/multi.png)

输入下方棋盘并请求至少两条路线，可得到 `DRULDR` 和 `RDLURD`。

```text
1 2 3
4 0 8
7 6 5
```

</details>

### 快捷键

| 操作 | 快捷键 |
|---|---|
| 编辑、应用 | Ctrl+E、Ctrl+Enter |
| 复制当前帧、粘贴棋盘 | Ctrl+C、Ctrl+V |
| 随机打乱 | Ctrl+R |
| 求解或停止 | Enter |
| 播放或暂停 | 空格 |
| 单步、起点、终点 | ← / →、Home、End |
| 使用说明 | F1 |

## 引擎与模型

官方引擎支持 3×3 至 10×10 方阵。3×3 和 4×4 使用 CPU 精确算法。5×5 以上可在 CPU 与指定显卡之间切换。GPU 方式通过 Direct3D 11 批量推理，同时保留 CPU 搜索。耗时取决于棋盘、硬件、负载和驱动，不承诺 GPU 一定更快。

右上方齿轮可载入可信的第三方 USPI 可执行文件、调整最多返回路线数、配色和动画。矩形和更大棋盘是否可用由引擎声明。模型按钮支持导入、导出及引擎认可的权重文件夹。Stellar Tide 的 `.stmodel` 需匹配引擎版本。纯算法引擎无需模型。

GUI 在本地启动可执行程序，请核对来源。偏好保存在 `%LOCALAPPDATA%\STPuzzle\settings.json`。通信日志默认关闭，启用后只在内存保留最近 250 条消息。分享前请检查其中的棋盘和本机路径。

## 从源码构建

需要 Windows x64、PowerShell 7 和支持 .NET 10 的 SDK。在仓库根目录执行下列命令。

```powershell
pwsh -File ./build.ps1
```

脚本构建自包含的 WPF 程序，下载 [engines.lock.json](engines.lock.json) 指定的官方引擎包并验证 SHA-256，输出两种 ZIP 和 `dist/SHA256SUMS`。源代码树不存放重复的预编译引擎。完整发行包可离线使用。

```powershell
# Build only the GUI
pwsh -File ./build.ps1 -GuiOnly

# Use already downloaded, unmodified release archives
pwsh -File ./build.ps1 -EnginePackages ./packages

# Test with a directory containing the USPI BFS reference engine
pwsh -File ./build.ps1 -TestBfs ./Bfs
```

如需自行编译引擎，请使用 [Stellar Tide 源码](https://github.com/TTclubRmat/Stellar-Tide-Engine/tree/v5.5.0)，然后从 GUI 的设置中选择生成的 EXE。测试所用 BFS 程序见 [USPI 开发套件](https://github.com/TTclubRmat/USPI/releases/tag/v1.0.0)。测试会在 `out/` 的临时副本内验证模型导入、停止、路线继承、多解、TPS、时间、日志及第三方矩形棋盘。

## English

S.T Puzzle Solver is a Windows desktop client for sliding puzzles. The [portable bundle](https://github.com/TTclubRmat/ST-Puzzle-Solver/releases/latest) ships both Stellar Tide engines, with the interface in Simplified Chinese. Extract the ZIP and run `S.T Puzzle Solver.exe`. Use the gear button to select another USPI executable. Model support, dimensions and analysis limits are negotiated per engine. To build from source, run `pwsh -File ./build.ps1` with the .NET 10 SDK.

## 许可

GUI 源码、界面图标及构建脚本采用 [MPL-2.0](LICENSE)。独立引擎采用 AGPL-3.0-only，权重采用 Apache-2.0。运行库、第三方组件、对应源码链接与适用条款见 [NOTICE.md](NOTICE.md)。
