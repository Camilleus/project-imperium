# Third-party notices

This file lists third-party software that Project Imperium depends on, with its license and how it is used. It is separate from [LICENSES.md](LICENSES.md), which describes the licenses of this project's own material.

Update this file in the same pull request that adds, removes or upgrades a dependency. Versions below must match the pinned versions in the project files.

## Shipped in distributed builds

| Component | Version | License | Copyright holder | Notes |
|---|---|---|---|---|
| [Godot Engine](https://godotengine.org/license/) (.NET build) | pinned in M0 toolchain spike | MIT | Juan Linietsky, Ariel Manzur, Godot Engine contributors | Not yet used. Godot bundles further third-party components (listed in its own `COPYRIGHT.txt` and in-editor *Help → Copyright*); their notices must be included in every distributed build. |
| .NET runtime and base class libraries | net10.0 | MIT | .NET Foundation and contributors | Included in self-contained builds. |

No third-party fonts, graphics, audio, 3D models or datasets are included.

## Build and test only (not distributed)

| Component | Version | License | Used by |
|---|---|---|---|
| Microsoft.CodeAnalysis.BannedApiAnalyzers | 4.14.0 | MIT | `src/Imperium.Core` (analyzer) |
| xunit | 2.9.3 | Apache-2.0 | `tests/*` |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | `tests/*` |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | `tests/*` |
| coverlet.collector | 6.0.4 | MIT | `tests/*` |

License texts are available from each package on [nuget.org](https://www.nuget.org/) and in the upstream repositories.

## Rules for adding a dependency or asset

1. The license must be compatible with distribution under Apache-2.0 (permissive licenses: MIT, BSD, Apache-2.0, ISC, CC0, CC BY). Copyleft licenses (GPL, LGPL, AGPL, CC BY-SA, CC BY-NC) require an ADR first.
2. Record name, version, license, copyright holder and purpose in this file.
3. For assets and datasets, also record the origin URL and the required attribution text. Keep the license file next to the asset.
