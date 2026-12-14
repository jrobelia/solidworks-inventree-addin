# Coding Standards

Extends `/workflow:coding-standards` with this repo's language, commands, naming, test, and code-quality rules. The verify command is in `## Build & Test Commands`.

---

## Language & Framework

Language: C# 8.0
Runtime: .NET Framework 4.8 (`net48`)
UI: WPF (XAML + code-behind)
InvenTree client: `SwInventreeAddin/InvenTree/` — wraps InvenTree REST endpoints; uses `System.Text.Json`

Style guide: Microsoft C# coding conventions. Nullable reference types enabled. No C# 9+ features (`init`, `record`, top-level statements).

---

## Build & Test Commands

Agent verification: `dotnet test "SwInventreeAddin.Tests/SwInventreeAddin.Tests.csproj" --disable-build-servers`. Agents run this command only — it compiles the add-in into `bin_unit_test\net48` and runs the suite while SolidWorks is open.

The `dotnet build` commands below produce the SolidWorks-facing `bin\Debug\net48` output. SolidWorks locks `bin\Debug\net48\SwInventreeAddin.dll` while running, so they fail on the file copy and are manual steps only — run them with SolidWorks closed when the add-in DLL itself needs refreshing.

Build: `dotnet build "SwInventreeAddin/SwInventreeAddin.csproj" --disable-build-servers` — builds just the add-in project.
Solution build: `dotnet build "Solidworks Inventree Add-In.sln" --disable-build-servers` — builds the full solution, including the test project.

Check: `dotnet format "Solidworks Inventree Add-In.sln" --verify-no-changes` — enforces the root `.editorconfig`; CI runs it on every push. `Microsoft.CodeAnalysis.NetAnalyzers` warnings surface inside `dotnet test` / `dotnet build`.

Window captures: `dotnet test "SwInventreeAddin.Tests/SwInventreeAddin.Tests.csproj" --disable-build-servers --filter "Name~Capture_<Surface>"` renders a dialog or Task Pane surface to PNG without SolidWorks. `Name~Capture_` renders the whole catalog; `Name~Capture_<Surface>_<state>` renders one state. Each render writes `<Surface>-<state>.png` under `SwInventreeAddin.Tests/bin/Debug/net48/Captures/`. Captures are `[Explicit]`, so the normal suite skips them. The catalog lives in `SwInventreeAddin.Tests/Capture/SurfaceCapture.cs`; a new surface or state is one `Entry` plus its stub wiring.

Notes:
- All commands above use `--disable-build-servers` and `UseSharedCompilation=false` in `Directory.Build.props` to stop long-running `dotnet` and `VBCSCompiler` processes from holding file locks.
- `dotnet test` emits ~50 lines of pre-existing `warning CS8618` noise before the result line on every run. When only the verdict matters, append `2>&1 | grep -v "warning CS"` so a green run costs a few lines of context.
- `NUnitEngineUnloadException` may appear in test output at process exit — a known NUnit 3.14 + net48 testhost domain-unload race. Pre-existing noise, not a failure; don't re-diagnose it per run.

---

## Naming Conventions

- Classes and interfaces: `PascalCase` (`TaskPaneViewModel`, `IInventreeClient`)
- Interfaces: prefixed with `I` (`IInventreeClient`, `IDocumentPropertyService`)
- Methods: `PascalCase` (`GetPartByIpnAsync`, `LoadRootCategoriesAsync`)
- Private fields: `_camelCase` (`_client`, `_isBusy`, `_propertyService`)
- Local variables: `camelCase` (`partNumber`, `selectedCategory`)
- Properties: `PascalCase` (`PartNumber`, `CreateEnabled`)
- Test methods: `MethodOrState_Scenario_ExpectedResult` (`CreateEnabled_NoCategory_IsFalse`)
- Async methods: suffix with `Async` (`FetchPartAsync`, `UpdatePartRevisionAsync`)
- Stub classes: prefix with `Stub` (`StubInventreeClient`, `StubDocumentPropertyService`)

---

## Test Conventions

Framework: NUnit 3.14

Structure: Arrange / Act / Assert (implicit). Use `[TestFixture]`, `[SetUp]`, `[Test]`, `[TestCase]`. Async tests use `async Task`.

Location: All tests in `SwInventreeAddin.Tests/`. Stubs live in `SwInventreeAddin.Tests/Stubs/`. One test file per production class.

Rules:
- Unit tests must run on a machine with no SolidWorks installed. Every host-facing dependency sits behind a `Stub*` adapter so the suite never loads SolidWorks interop assemblies.
- Tests use stub implementations (from `Stubs/`), never mocking frameworks.
- Each test verifies one logical assertion using the NUnit constraint model: `Assert.That(x, Is.EqualTo(y))` — never the classic `Assert.AreEqual`.
- Tests must not depend on each other or rely on execution order.
- ViewModels must be constructable in tests without STA threads, WinForms, or WPF controls.
- Live-window tests that `Show()` a real window must keep it off every monitor via `HiddenTestWindow`. Park the owner with `CreateOwnerForm()` and assert the dialog rect stays off-screen with `IsOnScreen`. Never hide with `Opacity` (it stops rendering and leaves an unpainted black window) or with a maximized on-screen owner (it snaps back onto a monitor).
- Use `[SetUp]` to construct stubs; use a private factory method (e.g. `CreateVm(...)`) to construct the subject under test.
- Stub adapters mirror production semantics — writes apply, reads reflect writes, deletes remove — never merely record calls. A recording-only stub hides re-read bugs and bends the production code it stands behind into compensating for the stub (the #232 `StubConfigProvider.SaveServerConfig` bug). Adapters sharing a seam run one contract suite — e.g. `ConfigProviderContract`, executed by `StubConfigProviderContractTests` and `EncryptedConfigProviderTests` — so a divergence fails a named behaviour.
- Every guard clause implies a stub that can violate it. A stub that only honours the contract leaves the guard dead code, so give the stub a misbehave knob — e.g. `StubSettingsApplyService.IgnoreCallerCancellation` delivers a normal result after the caller's token fires — and test the guard through it.
- Firing an event the subject itself publishes goes through the field-like event's compiler-generated backing field (`GetField("<EventName>", NonPublic | Instance)` → `as EventHandler<T>` → `Invoke`) — the approved headless technique, not a smell. A WPF control's own events use `RaiseEvent` instead.

---

## Module Design

`/workflow:coding-standards` `## Module design` owns the rules. In this repo they mean:

- **Interfaces for all cross-layer dependencies** create real seams. `IInventreeClient`, `IDocumentPropertyService`, `IAssemblyBomService`, and `IViewportCaptureService` each have production and `Stub*` test adapters.
- **No static state** keeps module interfaces explicit.
- **No business logic in UI code** puts depth behind services and ViewModels, not in XAML code-behind. A `Part Sync` module exposes `Fetch`, `Apply`, and `Push`; a `BOM Compare` module hides SolidWorks BOM table traversal and InvenTree diff logic behind `Compare` and `Push`.
- **Accept dependencies, don't create them.** Prefer `public SomeService(IInventreeClient client)` over constructing `new InventreeHttpClient()` inside the class.

---

## Code Quality Rules

- **No business logic in UI code.** ViewModels call services; services own logic. XAML code-behind only wires events and delegates to the ViewModel.
- **No static state.** Pass all dependencies through constructors.
- **Interfaces for all cross-layer dependencies.** Every external service (InvenTree client, document property service, viewport capture) must be accessed through an interface so it can be stubbed in tests.
- **`System.Text.Json` only.** Never use Newtonsoft.Json.
- **SolidWorks DLLs never copied to output.** `Private=False`, `EmbedInteropTypes=True` — no exceptions.
- **Null-check every SolidWorks COM return.** The COM API often returns null instead of throwing.
- **Keep SolidWorks COM calls on the host STA thread.** Never call them directly from a background thread; marshal document and UI work back to the host thread.
- **Release field-held SolidWorks COM references in `DisconnectFromSW`.** Interop objects stored in fields (`_swApp`, `_taskPaneView`) are released with `Marshal.ReleaseComObject` and nulled during teardown. Short-lived per-call COM references do not require explicit release.
- **Catch `ConnectToSW` at the add-in boundary.** SolidWorks can swallow an unhandled exception during add-in load; log the failure and return `false`.
- **Property names user-configurable.** Never hardcode SolidWorks ↔ InvenTree property name mappings; always read from `IPropertyMappingProvider`.
- **IPN is server-side.** After creating a part, always re-fetch from InvenTree to get the assigned IPN. Never assume or generate the IPN locally.
- **InvenTree-only BOM lines are read-only.** The add-in must never modify or delete them.
- **XML doc comments on public APIs are welcome.** Other comments follow `/workflow:coding-standards` `## Implementation`.
- **`ConfigureAwait(false)` on all HTTP awaits; `RunOnUiThread` for UI updates.** In ViewModels, await HTTP calls with `.ConfigureAwait(false)` so they run on the thread pool. Then wrap all property sets and status updates in `RunOnUiThread(...)` to marshal back to the STA thread. Do not use `ConfigureAwait(true)` as a substitute for `RunOnUiThread`. `RunOnUiThread` is a managed-thread-id check, never a `SynchronizationContext` comparison — copy `SettingsViewModel`'s implementation; see ADR 0002.
- **`async void` only on event handlers.** Every other async method returns `Task`. An unhandled throw in `async void` has no caller to catch it and crashes the SolidWorks host process.
- **Catch at the event-handler boundary and surface errors in a dialog.** Event handlers catch exceptions and show `MessageDialog` owned by the SolidWorks window handle (`SolidWorksWindowHandle.Get()`) or the add-in window that spawned the action. An error that only reaches Task Pane status text can pass unnoticed.
- **`Set<T>` for all `INotifyPropertyChanged` properties.** Use the `Set(ref _field, value)` helper rather than calling `PropertyChanged` directly. Computed properties (no backing field) fire `PropertyChanged` explicitly from the setters of their dependencies.
- **Batch data-bound collection updates.** When updating a data-bound `ObservableCollection`, update items in place or raise a single `Reset` notification rather than calling `Clear()` followed by multiple `Add()` calls. Each `Clear`/`Add` raises a separate `CollectionChanged` event and triggers a WPF layout pass; during a host repaint callback (e.g. a SolidWorks view notification), re-entrant layout can crash the host process.
- **Section separator comments.** Use `// ── Section name ─────` dividers to separate logical sections within a class (Dependencies, Bindable properties, State, Constructors, Commands, Behaviour, Helpers). Match the existing style exactly.
- **No column-aligned declarations.** `dotnet format` enforces single-space layout — do not hand-align columns; the verify step in CI rejects it.
- **Domain terminology.** Use terms from `GLOSSARY.md`: IPN (not part number), Fetch (not load/pull), Apply (InvenTree → SW), Push (SW → InvenTree), Task Pane (not sidebar/panel). Use these in identifiers, comments, and status strings.

---

## UI Design Language

GUI changes follow the add-in's documented visual vocabulary in [design-language.md](design-language.md) — the tokens, container patterns, and status conventions reused across the Task Pane, Settings, and dialogs. Read it before adding a control, grouping content, or surfacing state in XAML.

- **No hardcoded visual literals.** Colors, fonts, spacing, and control styles come from `SwInventreeAddin/UI/DesignTokens.xaml` resources. Never hex literals, pixel guesses, or ad-hoc `Style` blocks where a named token or style exists.
- **Reuse the documented patterns.** A grouped choice or state summary uses the card pattern; a status report uses `StatusBarControl`; a message prompt uses `MessageDialog`. Invent a new pattern only when none fits, and call it out in the PR so it can be reviewed on its own merits.
- **Status colors are severities only.** `BrushStatus*` brushes render severity — never decoration, branding, or emphasis.

---

## What Reviewers Look For

- Business logic or InvenTree API calls placed directly in XAML code-behind instead of the ViewModel.
- Missing interface for a new dependency (makes it untestable).
- Tests that use `Assert.AreEqual` or `Assert.IsTrue` instead of the constraint model.
- Tests that test multiple independent behaviours in a single `[Test]` method.
- Hardcoded property name strings that should come from `IPropertyMappingProvider`.
- IPN assumed after creation instead of re-fetched.
- `ThrowOnUpdate` / `ThrowOnUpload` / exception paths not covered in tests when the new code can throw.
- Forgetting to dispose `IDisposable` resources (e.g. `HttpClient`, `Bitmap`).
- A SolidWorks COM reference stored in a field that `DisconnectFromSW` does not release.
- Missing `RunOnUiThread` wrapper around property sets inside an async method — silently breaks on the STA thread.
- Using `ConfigureAwait(true)` or omitting `ConfigureAwait` on HTTP awaits in ViewModels.
- `async void` on a method that is not an event handler — an unhandled throw crashes the SolidWorks host process.
- An event handler that lets an exception escape or reports failure only to Task Pane status text, instead of showing a `MessageDialog` owned by the SolidWorks window.
- New properties using `PropertyChanged?.Invoke(...)` directly instead of the `Set<T>` helper.
- Data-bound `ObservableCollection` updated with `Clear()` + multiple `Add()` instead of in-place updates or a single `Reset` — risks re-entrant WPF layout crashes during host repaint callbacks.
- Domain terminology violations: `Load` instead of `Fetch`, `sync` instead of `Apply`/`Push`, `part number` instead of `IPN`.
- Test code that references SolidWorks interop types or otherwise cannot run on a machine without SolidWorks installed.
- Live-window tests missing the `HiddenTestWindow` off-screen guard.
- Hardcoded color, font, or spacing literals in XAML instead of `DesignTokens.xaml` resources.
- A new visual pattern invented where a `design-language.md` pattern exists — cards, section headers, status bars, action rows — without being flagged in the PR.
- `BrushStatus*` colors used for decoration rather than severity, or more than one `PrimaryButtonStyle` button in a dialog.

---

## Review findings

`/workflow:build` step 6 owns how findings are handled. This repo adds:

- **Backstop at four passes**, overriding step 6's round 3. A pass is one round of fixes followed by a re-review of the changed areas; it is clean when it leaves nothing to fix. When the fourth pass still finds something to fix, stop patching, rethink that part, record why in the PR's design note, and tell the user at the next stop. The redesign is reviewed from pass one.
- **Mandated scaffolding is not duplication**: test-arrange boilerplate, per-element XAML attribute conventions, stub literals, a `Stub*` re-encoding its seam contract. A file-wide idiom the diff merely joins is out of scope.
- **A nit is taste only.** A finding backed by a documented rule (this file, `design-language.md`, an ADR, the ticket) is never a nit.
- A finding with more than one possible fix names the smallest-interface fix.
