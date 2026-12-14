# InvenTree Link for SOLIDWORKS

A C# WPF add-in for SolidWorks that bridges parts and assemblies to an InvenTree inventory server.

- Work here follows Jon's shared `workflow` Claude plugin, starting at `/workflow:core`. Matt Pocock's skills come from the `mattpocock-skills` plugin. Both are prerequisites.
- Repo details for the shared skills: `docs/agents/`. Repo skills: `.claude/skills/`. `.devin/skills/` is for Devin only.
- Branch from, and target PRs at, the active milestone branch named in [pr-conventions.md](docs/agents/pr-conventions.md) `## Base branch`.
- Agents verify with the command in [coding-standards.md](docs/agents/coding-standards.md) `## Build & Test Commands`.

## Overrides

- Review backstop is the fourth pass, not round 3: [build.md](docs/agents/build.md) `## Verify and review (step 6)`.
- QA findings get dispositions, and QA can start from closed issues or a diff: [qa.md](docs/agents/qa.md) `## Overrides`.

## Where to look next

- [UI design language: read before any XAML or GUI-visible change](docs/agents/design-language.md)
- [Scope: what the add-in does and out-of-bounds](docs/agents/scope.md)
- [Writing to the user](docs/agents/user-preferences.md)
- [Domain glossary and ADRs](docs/agents/domain.md), see also [GLOSSARY.md](GLOSSARY.md)
