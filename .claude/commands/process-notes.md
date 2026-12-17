---
description: Fix the issues in new in-game dev notes (F1) from .devnotes/
---

Process the new developer notes that Jonny wrote in-game with F1.

Each note is a pair in `.devnotes/` at the project root:
- `<timestamp>.json`: `status`, `note` (what Jonny saw or wants), `screenshot`, `snapshot` (scene, camera, git commit, key component values, recent errors and log lines), `summary`.
- `<timestamp>.png`: the frame he was looking at when he pressed F1.

For each note whose `status` is `"new"`, oldest first:

1. Read the note and look at the screenshot. Use the snapshot to understand the exact moment: positions, velocities, boot state, oxygen, tutorial step, and especially `recentErrors`.
2. If `snapshot.gitCommit` differs from the current HEAD, keep in mind the code may have moved since.
3. Find the code or data causing it under `Assets/` and make the smallest fix that does what the note asks. Prefer tuning values, JSON text or ScriptableObjects when that is enough, because those don't need a script reload.
4. If the note is unclear or the fix would be large or risky, don't guess: set `status` to `"question"` and write your question in `summary`.
5. Otherwise set `status` to `"done"` and write a one or two sentence `summary` of what you changed and which files.
6. Commit each fix on its own, with the note text in the commit message, so it can be rolled back in one step. Never commit `.devnotes/`.

Never delete notes or screenshots. Finish with a short list: each note, what you did, and anything Jonny should check in Play mode.
