# Test Plan Formats

Use these templates when presenting the test plan and walking steps. Print the plan in the chat response; keep the `AskUserQuestion` prompt concise. Do not put the full plan inside the `AskUserQuestion` body — a long question box can break the UI.

## Full test plan

Use the **compact format** for plan approval: titles only. Show the group and step titles so the user can quickly confirm the plan covers the issue changes. The full step detail (preconditions, action, expected) lives in the **detailed format**, which the agent uses during the walk or on an explicit `expand` request.

### Compact format

```
Here is the test plan — N Test Groups, N steps total.

**Group 1: #12 — Add save button** (3 steps)
1. [Step title]
2. [Step title]
3. [Step title]

**Group 2: #15, #16 — Profile edit and display** (5 steps)
1. ...

Ready to start? Approve, edit, merge/split, reorder, or expand any group/step. On approval, choose step-by-step (default) or group-at-a-time for observation-only groups.
```

### Detailed format

Use this when the user asks to expand a step before the walk, or when presenting a step during the walk. During the walk, prefix the step with the running `Step k/M` counter described in `docs/agents/qa.md` `## Walk` so the user can see progress through the plan.

```
**Group 1: #12 — Add save button** (3 steps)
1. [Step title]
   - Preconditions: [setup needed, or "none"]
   - Action: [user action in the SolidWorks InvenTree Add-In GUI]
   - Expected: [observable result]
```


### Group walk format

Use this only for a user-approved observation-only group. Include every step in the question so the user can perform them as one pass.

```
Group 1 — steps 1/8 through 3/8: Add save button

1. [Step title]
   - Preconditions: ...
   - Action: ...
   - Expected: ...
2. ...

All steps passed, one or more failed, or one or more skipped?
```

## GUI functionality testing

Add a GUI functionality group when the change touches the **Task Pane**, a **dialog**, a **control**, or a **data-bound property**. The group must include at least one step for each category:

- **Visibility** — the new or changed control appears and is enabled or disabled as expected.
- **Layout / sizing** — the control or dialog renders without clipping, overlap, or unusable scroll areas.
- **Interaction** — clicking, focusing, typing, toggling, or selecting produces the expected action.
- **Data binding** — the control reflects the current value and updates when the underlying state changes.
- **Error / empty state** — invalid, empty, or edge-case input shows the expected message, disabled state, or validation.

### Example group

**Group 2: #34 — Add InvenTree Flags to Create Part dialog** (5 steps)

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

## Plan sizing

The plan is the minimum set of steps that proves the changes under test — size by risk, not by breadth of coverage.

- One step per distinct behavior the diff changes, plus one per interaction the change has with a neighboring feature — shared state, a shared prompt, a shared command gate.
- Cut a step when its observable result is produced by another step in the plan.
- Unit-test coverage retires a step only for pure ViewModel logic — anything reached through a SolidWorks event, WPF binding, or the add-in load path keeps its step.

## Step quality reminder

Every step must be:

- A specific action in the SolidWorks InvenTree Add-In GUI
- A concrete observable result the user can see (e.g. "the preview shows the part name")
- Preconditions listed, even if "none"
- Phrased in domain terms from `GLOSSARY.md` (Task Pane, IPN, InvenTree Part PK, Fetch, Apply, Push, Part Sync, BOM Compare, etc.)
- Stays in the GUI and domain language; source files, diffs, and line numbers are not test-step content
- Covering at least one edge case per feature area

## Diff-to-test signals

Use the diff as a source of *what* to test. Match common code changes to GUI test steps. Keep steps in domain language; do not cite source paths or line numbers.

| Diff signal | Test step to add |
| --- | --- |
| XAML file added or changed | Visibility, layout, interaction, data binding, and empty/error state checks for the affected window or dialog |
| New or renamed ViewModel property that drives the UI | Data binding: the control reflects the value and updates when the value changes |
| Control enabled state tied to a `*Health` or `*Enabled` property | Check both enabled and disabled states with representative inputs |
| New button, menu, or command | Interaction: the action runs and produces the expected result |
| Removed button, option, or command (e.g. **Copy to local**) | Verify the old surface no longer appears and the UI still makes sense |
| New validation or error service | Error / empty state: invalid or edge-case input shows the expected message or disabled state |
| New `Config/` type or property surfaced in Settings | Settings window: the new option is visible, persists, and takes effect |
