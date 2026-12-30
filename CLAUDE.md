# Claude Code notes for Emberstep

The project guide is shared by every agent and lives in AGENTS.md:

@AGENTS.md

Keep shared rules there. Only add something here if it applies to Claude Code alone.

- Always pass `--project-path` with the full path of this folder to `unity command`, because other Unity Editors may be open.
- If the `unity-pipeline` skill is available, load it before driving the Editor. Load `instrument-game-telemetry` before changing telemetry.
- Editor scripts for one-off checks belong in your scratch folder, not in `Assets/`, where Unity would compile them into the game.
- To look at a visual change, take a screenshot in Play Mode and check it yourself before saying it is done.
