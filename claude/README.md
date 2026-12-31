# Claude's notes: start here

Everything needed to carry on if the chat or the workspace is lost. The game ignores this folder.

| File | What's in it |
|---|---|
| [STATUS.md](STATUS.md) | where the project is now, what's next, what the owner still has to answer |
| [IDEAS.md](IDEAS.md) | every idea and its status |
| [RULES.md](RULES.md) | how marines, guards, salvagers and the rest behave, as the owner decided |
| [LOG.md](LOG.md) | what happened, newest first, and lessons learned |
| [tools/](tools) | check and publish scripts |

How the code hangs together is in the [README](../README.md); every build's changes are in `Changelog/`.

## Keeping it true
- When the owner says something about an idea, write it down in the same turn: the rule in RULES.md, its status in IDEAS.md.
- Finish every session by updating STATUS.md and LOG.md, and push.
- "Decided" is only what the owner said or agreed to. Everything else is "proposed".
- This repository is public: no personal details, no paths from the owner's computer, none of the game's or other mods' files.

## Setting up a new workspace
1. Clone with full history (the build number counts commits).
2. Building needs only the internet (`.github/release.sh` fetches its references) and mono's `mcs`.
3. Checking against 1.7 needs the game's `Assembly-CSharp.dll` and `UnityStubs.dll` from the owner's computer, and the .NET 10 SDK.
4. `claude/tools/check.sh <refs>`, then `claude/tools/ship.sh "Title"` with the change notes on stdin. A push to `main` publishes a release.
