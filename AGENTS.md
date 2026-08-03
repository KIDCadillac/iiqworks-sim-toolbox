# Codex Instructions

## Working language

- Reply to the user in Chinese by default.
- Keep code, identifiers, and file names in English.

## Project memory is authoritative

For every resumed development turn, read these files first and in this order:

1. `PROJECT_STATE.md`
2. `HANDOFF.md`
3. `TODO.md`
4. `DECISIONS.md`

Treat earlier chat history, screenshots, command transcripts, expanded diffs,
and superseded handoffs as non-authoritative unless one of the four memory
files points to a specific item as required evidence. After each bounded work
slice, update the relevant memory files before reporting completion.

## Context hygiene

- Work on one smallest testable task at a time.
- Search targeted source paths with `rg`; do not recursively inventory the
  whole repository without a concrete reason.
- Summarize diffs and command output. Do not paste full generated files, full
  logs, or large diffs into chat.
- Do not proactively read `.git/`, `bin/`, `obj/`, `dist/`, `.smoke/`,
  `build/`, `logs/`, `debug/`, `screenshots/`, `generated/`, `node_modules/`,
  or `.gradle/`. Read a specific artifact there only when the active task
  explicitly requires it.
- Store raw local evidence outside Git and write only sanitized conclusions to
  project memory.
- During a project-memory compression pass, modify documentation only; do not
  modify business code, build, install, publish, or operate external software.

## Privacy and safety

- Never commit controller addresses, instance identifiers, usernames,
  passwords, product keys, serial numbers, customer files, raw screenshots,
  diagnostic archives, or Cockpit session data.
- Do not control the user's screen, mouse, keyboard, iiQWorks.Sim, Cockpit, or
  KUKA.DeviceManager unless the user explicitly requests that interaction.
- Do not install, commit, push, tag, or release unless the current task and
  user authorization explicitly include that action.

## Subagents

- Up to five reusable specialist roles may support the project, subject to the
  platform's live-concurrency limit.
- Give each specialist one bounded responsibility and avoid having multiple
  agents reload the same large context.
- The primary agent integrates the result and reruns the relevant verification
  before accepting it.
