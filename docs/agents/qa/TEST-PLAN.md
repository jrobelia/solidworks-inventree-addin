# Test plan reference

Repo detail for `docs/agents/qa.md` `## Size the walk (step 3)`.

## Step format

```
**Group 1: Create Part dialog** (3 steps)
1. [Step title]
   - Preconditions: [setup needed, or "none"]
   - Action: [user action in the SolidWorks InvenTree Add-In GUI]
   - Expected: [observable result]
```

## GUI changes

When the change touches the **Task Pane**, a **dialog**, a **control**, or a **data-bound property**, cover these:

- **Visibility** — the new or changed control appears and is enabled or disabled as expected.
- **Layout / sizing** — the control or dialog renders without clipping, overlap, or unusable scroll areas.
- **Interaction** — clicking, focusing, typing, toggling, or selecting produces the expected action.
- **Data binding** — the control reflects the current value and updates when the underlying state changes.
- **Error / empty state** — invalid, empty, or edge-case input shows the expected message, disabled state, or validation.

Example:

**Group 2: Create Part dialog: InvenTree Flags** (5 steps)

1. Verify the **Category tree** remains usable
   - Preconditions: Open a `.sldprt` with no **IPN**; open the **Create Part** dialog
   - Action: Scroll the **Category tree** and select any category
   - Expected: The tree is scrollable, the selected category is highlighted, and no items are clipped by the **InvenTree Flags** section

2. Verify the **InvenTree Flags** section is visible
   - Preconditions: The **Create Part** dialog is open
   - Action: Inspect the area below the **Category tree**
   - Expected: The **InvenTree Flags** list is fully visible, not overlapped, and its items are readable

3. Toggle an **InvenTree Flag** and confirm the selection updates
   - Preconditions: The **Create Part** dialog is open with a category selected
   - Action: Check one flag, then check a second flag
   - Expected: Each checked flag appears selected and the summary reflects the selected flags

4. Verify **data binding** from the document to the dialog
   - Preconditions: A `.sldprt` with an existing **IPN** is open
   - Action: Open the **Create Part** dialog
   - Expected: The dialog shows the existing **IPN** and the **Category tree** highlights the matching category

5. Verify the empty-state behavior
   - Preconditions: The **Create Part** dialog is open with no category selected and no flags checked
   - Action: Attempt to create the part
   - Expected: The **Create Part** button is disabled or a validation message explains that a category is required

## Sizing

Unit-test coverage retires a step only for pure ViewModel logic. Anything reached through a SolidWorks event, WPF binding, or the add-in load path keeps its step.

## Diff-to-test signals

| Diff signal | Test step to add |
| --- | --- |
| XAML file added or changed | Visibility, layout, interaction, data binding, and empty/error state checks for the affected window or dialog |
| New or renamed ViewModel property that drives the UI | Data binding: the control reflects the value and updates when the value changes |
| Control enabled state tied to a `*Health` or `*Enabled` property | Check both enabled and disabled states with representative inputs |
| New button, menu, or command | Interaction: the action runs and produces the expected result |
| Removed button, option, or command (e.g. **Copy to local**) | Verify the old surface no longer appears and the UI still makes sense |
| New validation or error service | Error / empty state: invalid or edge-case input shows the expected message or disabled state |
| New `Config/` type or property surfaced in Settings | Settings window: the new option is visible, persists, and takes effect |
