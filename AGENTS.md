# InvenTree Link for SOLIDWORKS

A C# WPF add-in for SolidWorks that bridges parts and assemblies to an InvenTree inventory server.

- Work here follows Jon's shared `workflow` Claude plugin, starting at `/workflow:core`. Matt Pocock's skills come from the `mattpocock-skills` plugin. Both are prerequisites.
- Repo details for the shared skills: `docs/agents/`. Repo skills: `.claude/skills/`. `.devin/skills/` is for Devin only.
- The active branch is `milestone-3`, not `main`: [pr-conventions.md](docs/agents/pr-conventions.md) `## Base branch`.
- Agents verify with the test command in [coding-standards.md](docs/agents/coding-standards.md) `## Build & Test Commands`. The `dotnet build` commands there are manual steps for when SolidWorks is closed.

## Overrides

- Review backstop is four passes, not three: [coding-standards.md](docs/agents/coding-standards.md) `## Review findings`.

## Where to look next

- [UI design language: read before any XAML or GUI-visible change](docs/agents/design-language.md)
- [Scope: what the add-in does and out-of-bounds](docs/agents/scope.md)
- [Writing to the user](docs/agents/user-preferences.md)
- [Domain glossary and ADRs](docs/agents/domain.md), see also [GLOSSARY.md](GLOSSARY.md)
