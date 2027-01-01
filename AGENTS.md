# InvenTree Link for SOLIDWORKS

Home: OpenRespirator (SolidWorks).

A C# WPF add-in for SolidWorks that bridges parts and assemblies to an InvenTree inventory server.

- Work here follows Jon's shared `workflow` Claude plugin, starting at `/workflow:core`. Matt Pocock's skills come from the `mattpocock-skills` plugin. Both are prerequisites.
- Repo details for the shared skills: `docs/agents/`. Repo skills: `.claude/skills/`.

## Overrides

- `/workflow:core` After a merge, step 1: the shared QA worktree `.scratch\qa\build` stays. SolidWorks loads the add-in from it, see [qa.md](docs/agents/qa.md) `## Where it runs`.

## Where to look next

- [UI design language: read before any XAML or GUI-visible change](docs/agents/design-language.md)
- [Scope: what the add-in does and out-of-bounds](docs/agents/scope.md)
- [Writing to the user](docs/agents/user-preferences.md)
- [Domain glossary and ADRs](docs/agents/domain.md), see also [GLOSSARY.md](GLOSSARY.md)
