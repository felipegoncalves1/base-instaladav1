# Pattern: Sidebar & Multi-Level Navigation

Component-level checklist for left sidebars and hierarchical menus. Use alongside the principle library — these are the concrete "does this specific component behave well" rules. Cite the source in the finding.

## Layout & hierarchy
- **Put primary navigation on the left, not the top.** A vertical list is scanned in a single column, so users see many items in one sweep instead of reading across a horizontal row. _(UX Movement, "The Fastest Navigation Layout for a Three-Level Menu".)_
- **Keep the primary level on a different plane from secondary/tertiary.** Separating parent categories from children communicates hierarchy and prevents the levels from blurring together. Secondary and tertiary (both children) can share a plane. _(UX Movement, same.)_
- **Prefer left-primary → top-secondary → top-tertiary ("left-top-top") for speed;** it minimizes menu scrolling and keeps the primary categories always visible so users know where they are. Use **left-left-left** only for image/video-heavy UIs where preserving content width matters more than raw speed. _(UX Movement, same.)_
- **Don't alternate planes** (e.g. top → left → top). Making the eye jump between vertical levels across steps is disorienting and slows navigation. _(UX Movement, same.)_
- **Put the account / global menu in the sidebar, not top-right.** The account menu is a *global* control (system-wide actions); placing it top-right next to page-level actions makes users read it as page-scoped and unsure where to manage their account. The sidebar keeps global and page-level scope visually separate. _(UX Movement, "Why Account Menus Work Better in the Sidebar".)_

## Depth
- **Avoid deep multi-level nesting inside the sidebar itself.** Cramming many items and sub-items into a narrow column creates clutter and makes users misread which level they're on or click the wrong item. Flatten, group, or move deeper levels onto another plane instead. _(UX Movement, "A Better Approach to Multi-Level Sidebar Navigation".)_
- Practical ceiling: two visible levels in the rail; a third level belongs in a panel/top bar, not a third indent. (General best practice; ties to Miller — reduce what must be tracked at once.)

## Grouping & findability
- **Group related items under labeled sections** once the list grows past ~7 items. An ungrouped long list forces a full linear scan; grouping lets users jump to the right cluster. (Gestalt: proximity/common region; ungrouped-list problem noted by UX Movement.)
- Order groups and items by frequency/importance, not alphabetically, unless the set is a lookup (e.g. countries).

## Selection indicator (which item am I on?)
- **Always show a persistent indicator for the current item.** After navigating, the user needs an unambiguous cue for where they are (active background, weight change, and/or a leading accent bar). (Nielsen #1 visibility of system status.) _(UX Movement, "The Optimal Design for Sidebar Indicators".)_
- **Don't over-color the indicator.** A loud, saturated highlight sitting in the peripheral field is distracting every time the eye passes the sidebar; a restrained treatment reads as "selected" without shouting. _(UX Movement, same.)_
- The indicator must not rely on color alone — pair it with weight, a shape/bar, or an icon state (WCAG 1.4.1).

## Collapsible / space-saving sidebars
- On desktop, a collapsible sidebar reclaims width for content; worthwhile for data-dense and media-rich screens. But collapsing must not hide the *current location* — keep the active item's icon and indicator visible in the collapsed rail. (UX Movement's collapsible-sidebar thesis.)
- Provide an obvious, consistent toggle; remember the user's collapsed/expanded choice across sessions (Nielsen #3, Tog: protect users' work).
- Collapsed icon-only rails need accessible names on every item (WCAG 4.1.2) and adequate target size (WCAG 2.5.8).

## Accessibility (verify in live mode)
- Use a `<nav>` landmark; the current item carries `aria-current="page"`. Expandable groups follow the disclosure pattern (`aria-expanded`, keyboard operable). _(W3C ARIA Authoring Practices Guide.)_
- Full keyboard operability, visible focus on each item (WCAG 2.1.1, 2.4.7).

## Common findings
- Top-nav used for a deep hierarchy that would scan faster as a left rail.
- Three-deep indents inside the rail → users lose their place.
- No active-item indicator, or a neon highlight that fights the content.
- Long ungrouped list; frequency-poor ordering.
- Collapsed rail with unlabeled icon buttons / no current-location cue.
