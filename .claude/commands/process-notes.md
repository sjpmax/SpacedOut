---
description: Fix the issues in new in-game dev notes (F1) from .devnotes/
---

Process the new developer notes that Jonny wrote in-game with F1.

Each note is a pair in `.devnotes/` at the project root:
- `<timestamp>.json`: `status`, `note` (what Jonny saw or wants), `screenshot`, `snapshot` (scene, camera, git commit, key component values, recent errors and log lines), `reply`.
- `<timestamp>.png`: the frame he was looking at when he pressed F1.

The game shows each note's `status` and `reply` live in a panel, so Jonny can see what you are doing. Keep them current:
`new` (sent) → `seen` → `working` → `done` or `question`. Write each change as soon as it happens, editing only those two fields.

Handle every note whose `status` is `"new"` or `"seen"` (the watcher script marks notes `"seen"` before starting you). First set any `"new"` ones to `"seen"`. Then for each one, oldest first:

0. Set `status` to `"working"`.
1. Read the note and look at the screenshot. Use the snapshot to understand the exact moment: positions, velocities, boot state, oxygen, tutorial step, and especially `recentErrors`.
2. If `snapshot.gitCommit` differs from the current HEAD, keep in mind the code may have moved since.
3. Find the code or data causing it under `Assets/` and make the smallest fix that does what the note asks. Prefer tuning values, JSON text or ScriptableObjects when that is enough, because those don't need a script reload.
4. If the note is unclear or the fix would be large or risky, don't guess: set `status` to `"question"` and write your question in `reply`.
5. Otherwise set `status` to `"done"` and write a one or two sentence `reply` to Jonny: what you changed, in which files, and whether he needs to let Unity recompile. If the note is just a question, answer it in `reply`.
6. Commit each fix on its own, with the note text in the commit message, so it can be rolled back in one step. Never commit `.devnotes/`.

Never delete notes or screenshots. Finish with a short list: each note, what you did, and anything Jonny should check in Play mode.
