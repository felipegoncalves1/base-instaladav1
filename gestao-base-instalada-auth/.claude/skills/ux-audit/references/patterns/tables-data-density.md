# Pattern: Tables & Data-Dense Views

Checklist for data tables, grids, and dashboards — where cognitive load and scanning efficiency dominate (apply Gerhardt-Powals heavily). Cite the source in the finding.

## Readability & scanning
- **Left-align text, right-align numbers**, and align on the decimal for figures you compare down a column — misaligned numbers can't be scanned or compared. _(Established data-viz/table practice; ties to Gerhardt-Powals: reduce data-driven task time.)_
- **Use tabular (monospaced) figures** for numeric columns so digits line up vertically.
- **Keep row height comfortable and consistent**; offer a density toggle (comfortable/compact) for power users instead of forcing one (Nielsen #7 flexibility).
- **Minimize heavy gridlines.** Zebra striping or light horizontal rules guide the eye along a row better than full boxes (Gestalt: continuity; aesthetic-minimalist, Nielsen #8).
- Right-size columns to content; truncate with a tooltip/expand rather than wrapping unpredictably.
- **When users keep losing their place in a sea of rows, a card/list layout may beat a table.** A dense grid of text and numbers is easy to lose your row in; grouping each record into a scannable card can reduce backtracking — worth flagging for record-oriented views (as opposed to true column-comparison tables). _(UX Movement, "How to Turn Basic Data Tables into Visual Cards".)_

## Headers & structure
- **Sticky header row** (and sticky first/identifier column for wide tables) so context survives scrolling (Nielsen #6 recognition over recall).
- Make columns **sortable** where order matters; show the active sort direction clearly.
- Use a real semantic `<table>` with `<th>` scope for accessibility, not a grid of divs (WCAG 1.3.1). _(W3C ARIA Authoring Practices — table/grid patterns.)_

## Finding & filtering data
- **Provide filtering/search when rows exceed roughly one screen;** pair with sensible defaults so the most useful view loads first (Gerhardt-Powals: show only what's needed now).
- **Don't give every filter equal weight.** A wall of 20 identical dropdowns implies all filters matter equally, but users arrive with a specific goal and typically need only a few. Surface the high-use filters prominently and demote the rest (behind "more filters"/an advanced panel) — this is the 80/20 of visual hierarchy applied to filters: ~20% front-and-center, ~80% minimized until needed. _(UX Movement, "How to Simplify 20 Dropdown Filters Without Removing Any" and "The 80/20 Rule to Design Any Visual Hierarchy".)_
- Show the result count and the active filters as removable chips; make "clear all" easy.
- **Paginate or virtualize long sets;** never render thousands of rows into an unscannable wall. State the total and current range.

## Actions on rows
- Row actions discoverable but not noisy (on-hover reveal on desktop is fine; ensure a non-hover path on touch — WCAG 2.5.7).
- **Bulk actions:** clear selection state, a visible count of what's selected, and confirmation + stated scope before destructive bulk operations (TRUST-1, TRUST-6).

## Empty, loading, error
- Distinguish "no data yet" from "no results for this filter" — the second should offer to relax the filter (see empty-states pattern).
- Skeleton/loader for slow loads; never a frozen blank grid (Nielsen #1).

## Common findings
- Numbers left-aligned or proportionally-spaced → uncomparable columns.
- Header scrolls away; no sticky context on a tall table.
- No filter/search on a long set; no result count; unbounded rows.
- Destructive bulk action with no confirm or no stated scope.
- Div-grid with no semantics → unusable with assistive tech.
