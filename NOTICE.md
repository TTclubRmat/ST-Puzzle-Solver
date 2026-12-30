# S.T Puzzle Solver · Distribution notices

Copyright © 2026 TTclubRmat and contributors.

The desktop GUI, its artwork and packaging scripts are available under the **Mozilla Public License 2.0**. Read [LICENSE](LICENSE). Obtain the [corresponding GUI source](https://github.com/TTclubRmat/ST-Puzzle-Solver/tree/v1.0.0) or its [source ZIP](https://github.com/TTclubRmat/ST-Puzzle-Solver/archive/refs/tags/v1.0.0.zip).

The complete Windows distribution also contains two independent executables in `Engines/5.5` and `Engines/5.4`. They communicate by [USPI 1.0](https://github.com/TTclubRmat/USPI/tree/v1.0.0) over standard streams. They run separately and are replaceable. No engine source is linked into the GUI.

| Component | Terms | Corresponding files |
|---|---|---|
| Stellar Tide Engine 5.5 and 5.4 | AGPL-3.0-only | [Engine source, build scripts and algorithms](https://github.com/TTclubRmat/Stellar-Tide-Engine/tree/v5.5.0) · [Source ZIP](https://github.com/TTclubRmat/Stellar-Tide-Engine/archive/refs/tags/v5.5.0.zip) |
| Bundled inference weights | Apache-2.0 | [Weights, hashes and format](https://github.com/TTclubRmat/Stellar-Tide-Engine/tree/v5.5.0/weights) |
| JSON for Modern C++ | MIT | See each engine’s `licenses/nlohmann-json-MIT.txt` |
| .NET runtime and Windows Desktop runtime | MIT and third-party notices | See `licenses/` in the Windows distribution |

Each engine carries its own license texts and notices. Only the complete archive contains engines and weights. Custom engines and models remain subject to their respective licenses.
