# Licensing overview

Project Imperium uses different licenses for different kinds of material.

| Material | License | Where |
|---|---|---|
| Source code (C#, build scripts, tools, CI) | [Apache License 2.0](LICENSE) | everything not listed below |
| Documentation (`docs/`, design documents, ADRs) | [CC BY 4.0](docs/LICENSE) | `docs/` |
| Graphics, music, sound, 3D models | Separate license per asset, depending on origin | Not present yet. Each asset directory will carry its own license file and an entry in an asset register |
| Scenarios and data packs (`content/`) | Separate license, to be decided before the first content is published | Not present yet |
| Community mods | Allowed to be published under clearly defined terms (to be written before mod support ships) | Not applicable yet |

## Notes

- Third-party software and its licenses are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md); copyright attribution for this project is in [NOTICE](NOTICE).
- No third-party assets are included. Before any asset or dataset is added, its license and origin must be recorded in the pull request.
- Godot Engine is MIT licensed; its license does not restrict the license of a game built with it. Distributed builds must include Godot's and its dependencies' license notices (see THIRD_PARTY_NOTICES.md).
- Names, logos and the "Project Imperium" title are not licensed for use as trademarks beyond describing this project.
- Where this file and a license file inside a directory disagree, the license file in that directory wins.
