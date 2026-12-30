# S.T Puzzle Solver

[简体中文](README.md) · **English**

**Sliding puzzle desktop client** · Windows x64 · WPF · [USPI 1.0](https://github.com/TTclubRmat/USPI/blob/main/README.en.md)

Edit a board, switch engines, compare paths of equal length and replay a solution one move at a time. The interface is in Simplified Chinese. The portable bundle includes [Stellar Tide Engine 5.5 and 5.4](https://github.com/TTclubRmat/Stellar-Tide-Engine/blob/main/README.en.md). Each engine runs in its own process. You can also connect other USPI engines.

**[Download the portable bundle](https://github.com/TTclubRmat/ST-Puzzle-Solver/releases/download/v1.0.0/ST-Puzzle-Solver-win-x64.zip)** · [GUI only](https://github.com/TTclubRmat/ST-Puzzle-Solver/releases/download/v1.0.0/ST-Puzzle-Solver-GUI-win-x64.zip) · [Release notes and checksums](https://github.com/TTclubRmat/ST-Puzzle-Solver/releases/tag/v1.0.0)

![A local 5×5 puzzle, engine selector and compressed path](https://raw.githubusercontent.com/TTclubRmat/ST-Puzzle-Solver/v1.0.0/docs/preview.png)

## Quick start

1. Extract the complete ZIP to a writable directory. Keep the `Engines` folder in place and run `S.T Puzzle Solver.exe`. Use Windows 10 or 11 x64. The bundled engines require AVX2. You can run the application without signing in or installing Python, CUDA or .NET.
2. On first launch the app selects 5.5 and the CPU. Choose **打乱** (Shuffle) to generate a solvable board or paste one with Ctrl+V. Use one row per line, separate numbers with spaces or commas and enter `0` for the blank.
3. In **时间上限** (Time limit), choose unlimited, 1, 5 or 10 seconds, or enter a custom value in milliseconds. Press Enter to start. Press Enter again or Esc to stop and keep the best path found. The GUI omits the limit when an engine does not support it.
4. Select **导入路径** (Import path) to supply an existing solution. You can continue the search with another engine that supports the same dimensions. A valid solution provides an upper bound. To start over, return to the first frame and reapply the board.

### Understand the result

- Directions always describe the **blank**. One move shifts it by one cell. The default notation `RUL3URD` expands to `RULLLURD`. You can switch to individual letters or arrows.
- **可行解** (Feasible) means the path has passed replay. The lower bound is the minimum number of moves the engine has proved necessary. The upper bound is the length of the best known path. When the bounds meet, the GUI shows **最短解** (Optimal). Replay checks the upper bound. Certification depends on the engine's proof.
- Multiple paths may have the same minimum length. Use the selector beside the result to switch paths. The number returned depends on your settings, engine capabilities and search budget.
- Enter a playback speed from 0.1 to 1000 TPS or choose a preset. TPS counts moves per second. Above the display refresh rate, the app may skip visual frames while retaining every move for replay and stepping.

<details>
<summary>Two six-move shortest paths for the same board</summary>

![Switching between two shortest paths of six moves](https://raw.githubusercontent.com/TTclubRmat/ST-Puzzle-Solver/v1.0.0/docs/multi.png)

Enter this board and request at least two paths. Both `DRULDR` and `RDLURD` solve it in six moves.

```text
1 2 3
4 0 8
7 6 5
```

</details>

### Keyboard shortcuts

| Action | Shortcut |
|---|---|
| Edit, apply | Ctrl+E, Ctrl+Enter |
| Copy the current frame, paste a board | Ctrl+C, Ctrl+V |
| Shuffle | Ctrl+R |
| Start or stop search | Enter |
| Play or pause | Space |
| Step backward or forward, jump to start or end | ← / →, Home, End |
| Help | F1 |

## Engines and models

The bundled engines support square boards from 3×3 to 10×10. Exact CPU algorithms handle 3×3 and 4×4. On boards of 5×5 or larger, choose the CPU or a specific GPU. GPU mode uses Direct3D 11 for batched inference while CPU search continues. Speed varies with the board, hardware, system load and driver. The CPU may be faster.

Use the gear in the upper right to load a trusted USPI executable, adjust the maximum number of paths and set colors and animations. The engine declares support for rectangular or larger boards. The model control lets you import and export models and select supported weight directories. Each Stellar Tide `.stmodel` must match the engine version. Algorithm-only engines can run without models.

The GUI starts local executables. Check their origin before loading them. Preferences are saved in `%LOCALAPPDATA%\STPuzzle\settings.json`. Communication logging is off by default. When enabled, it keeps the most recent 250 messages in memory. Review board data and local paths before sharing a log.

## Build from source

Use Windows x64, PowerShell 7 and the .NET 10 SDK. Run the following command from the repository root.

```powershell
pwsh -File ./build.ps1
```

The script builds a self-contained WPF executable, downloads the engine archives pinned in [engines.lock.json](engines.lock.json), verifies their SHA-256 hashes and produces both ZIPs and `dist/SHA256SUMS`. The source tree avoids duplicate copies of the engine binaries. The portable bundle runs offline.

```powershell
# Build only the GUI
pwsh -File ./build.ps1 -GuiOnly

# Use already downloaded, unmodified release archives
pwsh -File ./build.ps1 -EnginePackages ./packages

# Test with a directory containing the USPI BFS reference engine
pwsh -File ./build.ps1 -TestBfs ./Bfs
```

To compile an engine yourself, build the [Stellar Tide source](https://github.com/TTclubRmat/Stellar-Tide-Engine/tree/v5.5.0) and select the resulting executable in GUI settings. The [USPI developer kit](https://github.com/TTclubRmat/USPI/releases/tag/v1.0.0) provides the BFS executable used in the tests. A temporary copy under `out/` exercises model import, cancellation, incumbent preservation, multiple paths, TPS, time limits, logging and a rectangular board through a third-party engine.

## Licensing

The GUI source, interface icons and build scripts use [MPL-2.0](LICENSE). The independent engines use AGPL-3.0-only and the weights use Apache-2.0. See [NOTICE.md](NOTICE.md) for runtime and third-party terms and links to the corresponding source.
