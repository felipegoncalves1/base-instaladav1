# Pattern: Empty States

Checklist for any screen with no data yet — first-run, zero-results, cleared inbox, error-empty. Empty states are where first-time users are won or lost, so they're a first-class design surface, not an afterthought (tie to FTU). Cite the source in the finding.

## The core rule
- **An empty state must teach the next action, not just report emptiness.** "No projects yet" is a dead end; "No projects yet — create your first to get started [Create project]" is an on-ramp (FTU-4; Nielsen #1). A blank screen with nothing to do is the most common first-run failure.

## Distinguish the three kinds of empty
Each needs different copy and actions — conflating them is a frequent finding:
1. **First-use / no data yet** — motivate and instruct: what this feature does, the value, and one obvious primary action to create the first item. Consider a lightweight illustration or example/sample data.
2. **No results (search/filter)** — say why it's empty ("No invoices match these filters") and offer the fix: relax or clear the filter, check spelling, broaden the query. Never look identical to first-use.
3. **Everything done / cleared** — a positive, brief acknowledgement ("You're all caught up") rather than an alarming void.

## Content & tone
- Lead with the action, keep copy short and scannable (COG-4, Content-8); tone matches the moment — encouraging for first-use, neutral-helpful for no-results (Content-9).
- Set expectations: if data will appear later automatically (e.g. "Results sync every hour"), say so.
- One clear primary action; don't crowd the empty state with multiple competing CTAs (COG-2).

## Error-empty vs data-empty
- A failed load is **not** an empty state — don't show "No items" when the request errored. Show the error and a retry (Nielsen #9; avoid silent failure). Distinguish "couldn't load" from "nothing here".

## Accessibility & craft
- Empty-state illustrations are decorative — hide from assistive tech or give a meaningful alt (WCAG 1.1.1); the instructive text and action must be real, focusable content.

## Common findings
- "No data" with no guidance or action → first-run dead end.
- No-results view identical to first-use view (user thinks the feature is broken/empty).
- A load error rendered as an empty state (masks the failure).
- Empty state buried, tiny, or crowded with competing actions.
