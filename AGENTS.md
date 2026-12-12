# Agent Instructions — InvenTree Link for SOLIDWORKS

A C# WPF add-in for SolidWorks that bridges parts and assemblies to an InvenTree inventory server.

## Who decides

The user is a mechanical engineer and the SolidWorks/InvenTree domain expert. They decide what the add-in does: anything an engineer could notice, the shape of data stored in InvenTree or the SolidWorks document, and anything a user must configure.

Agents own the codebase's design and long-term maintainability. They make code-design decisions and fix review findings themselves, and bring the user only domain and behaviour questions.

Write to the user per [user-preferences.md](docs/agents/user-preferences.md).

## How work flows

Every piece of work follows [workflow.md](docs/agents/workflow.md): the routes, the three stops where the user is needed, verification before QA, and the process terms. Read it before starting any ticket.

## Design discipline

Every change that creates, changes, or removes a public seam, including a parameter or member added to an existing interface, starts here: read `docs/agents/coding-standards.md` `## Module Design`, consult `/codebase-design`, and proceed only when you can state the seam declaration it requires.

## Review discipline

Every PR passes `/code-review` against its base branch before it leaves draft. Findings are adjudicated and fixed per `docs/agents/coding-standards.md` `## Review findings`.

## Spec discipline

Before a spec publishes to the issue tracker, run `/spec-playback` and wait for the user's confirmation.

## Changing conventions

This file, `docs/agents/`, and every skill change only by a draft PR the user approves. Write and edit them with `/writing-for-agents`.

## Quick commands

- Test: `dotnet test "SwInventreeAddin.Tests/SwInventreeAddin.Tests.csproj" --disable-build-servers` — primary verification loop. Builds the add-in into a throwaway `bin_unit_test` folder, so it can run while SolidWorks is open.
- Window captures: the same command with `--filter "Name~Capture_<Surface>"` renders dialogs and Task Pane states to PNG; see `docs/agents/coding-standards.md` `## Build & Test Commands`.
- Build: `dotnet build "SwInventreeAddin/SwInventreeAddin.csproj" --disable-build-servers` — produces the SolidWorks-facing `bin\Debug\net48` output. Manual step only: SolidWorks locks `bin\Debug\net48\SwInventreeAddin.dll` while running, so agents verify with the test command and never run this one.
- Full solution build: `dotnet build "Solidworks Inventree Add-In.sln" --disable-build-servers` — same SolidWorks-closed constraint as Build, so it is not an agent verification command.
- Package manager: NuGet (restored automatically by `dotnet build`).

## Skills

- Matt Pocock's skills (`/tdd`, `/code-review`, `/to-spec`, `/wayfinder`, …) come from the `mattpocock-skills` Claude plugin, a prerequisite for working here.
- Repo skills for Claude live in `.claude/skills/`.
- `.devin/skills/` (Devin-only) and `.agents/skills/` (copies from the old setup, tracked in `skills-lock.json`) are retired: history, not instructions.

## Where to look next

- [Build, test, language, naming, code-quality, and review rules](docs/agents/coding-standards.md)
- [UI design language — read before any XAML or GUI-visible change](docs/agents/design-language.md)
- [Branch and pull request conventions](docs/agents/pr-conventions.md)
- [Scope: what the add-in does and out-of-bounds](docs/agents/scope.md)
- [Writing to the user](docs/agents/user-preferences.md)
- [Domain glossary and ADRs](docs/agents/domain.md) — see also [GLOSSARY.md](GLOSSARY.md)
- [Issue tracker conventions](docs/agents/issue-tracker.md) — see also [triage labels](docs/agents/triage-labels.md)
