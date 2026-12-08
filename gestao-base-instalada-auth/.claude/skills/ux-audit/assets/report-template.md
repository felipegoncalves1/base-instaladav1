# Report Templates

Two deliverables. Produce the **markdown report** and the **fix-plan** every time. Offer the **HTML export** as a follow-up.

---

## 1. Markdown report — use this exact structure

```markdown
# UX Audit — <product / screen name>
_Date · Profile: <mobile-app | web-app | marketing-site | other> · Mode: <static | live>_

## Summary
<2–4 sentences: what was audited, for whom, the headline takeaways. Lead with the
single most important thing to fix.>

**Context assumed:** target user = <…>; primary task = <…>. <State assumptions if the
user didn't specify them.>

## Coverage
- **Reviewed:** <what you actually examined — which screens/flows, static vs live>.
- **Not tested:** <what this pass could NOT verify and why — e.g. "keyboard operability,
  focus order, and screen-reader semantics (static screenshots only)"; "performance /
  Doherty (no live timing)">. Be honest here — silent gaps read as "all clear".

## Findings

### 🔴 Critical
- **[F1] <Finding title>** — <what's wrong, specifically, and where>.
  _Cites: <Nielsen #5 / FTU-3 / WCAG 1.4.3 (AA) …>._ _Evidence: <screen / element / measured value, e.g. "signup.png, subtitle, 2.9:1">._
  **Fix:** <the concrete change>.

### 🟠 Major
- **[F2] …**

### 🟡 Minor
- **[F3] …**

### 🔵 Cosmetic
- **[F4] …**

## Priority table
| ID | Severity | Category | Finding | Fix |
|----|----------|----------|---------|-----|
| F1 | 🔴 | Safety (TRUST) | Delete has no confirm and is permanent | Add confirm + state permanence |
| F2 | 🟠 | Accessibility | Subtitle contrast 2.9:1 (WCAG 1.4.3 AA) | Darken to ≥4.5:1 |

## Quick wins (3–5, high impact / low effort)
- <F#: …>

## Strengths to preserve
- <2–4 things that are working — so they survive the fixes>
```

**Rules for filling it in**
- Give every finding a **stable ID** (F1, F2, …) and carry that same ID into the priority table, quick wins, and the fix-plan — that's what makes the audit traceable end-to-end.
- Each finding names **evidence**: the exact screen/element and, for measurable issues, the measured value. A finding you can't point to is a finding you can't defend.
- Order findings by severity, most severe first. Include a11y **level** (A/AA/AAA) on WCAG cites.
- Every finding cites at least one named heuristic/criterion **that genuinely fits** — no uncited opinions, and no citations stapled to unrelated claims.
- Each finding is Actionable, Specific, Kind (ASK). Point at the exact element; propose the exact fix.
- Keep it scannable — the priority table is what a busy person reads first.

---

## 2. fix-plan.md — for a coding agent

Re-express the findings as ranked, executable tasks. If a codebase is available, name the likely file/component; otherwise describe the target precisely.

```markdown
# UX Audit Fix Plan — <product / screen>
Ranked by severity × impact. Each task is self-contained and independently shippable.

## P0 — Critical
### F1 — Add confirmation + permanence to the Delete action
- **Where:** <component / file, e.g. `src/components/ProjectRow.tsx`>
- **Change:** intercept delete with a confirm dialog; state that it's permanent and
  name how many items are affected (TRUST-1, TRUST-6).
- **Done when:** deleting requires explicit confirm; the dialog states scope and
  permanence; there is an undo window OR the copy makes irreversibility clear.

## P1 — Major
### F2 — Fix subtitle contrast
- **Where:** `<selector / token>`
- **Change:** raise text color to meet WCAG 1.4.3 AA (≥4.5:1). Prefer fixing the token,
  not the instance.
- **Done when:** measured contrast ≥ 4.5:1 in both themes.

## P2 — Minor
## P3 — Cosmetic
```

**Rules**
- **Reuse the report's finding IDs** (F1, F2, …) as the task headers so each task maps back to its finding and evidence. Rank P0→P3 matching the severity levels.
- Each task has: where, what change, and a **"Done when"** acceptance check — that's what lets an agent verify its own work.
- Prefer token/system-level fixes over one-off patches when the finding is systemic.

---

## 3. HTML export (offer as follow-up, don't produce by default)

A single self-contained `.html` file — no external assets — for sharing with teammates/clients. Build it from the markdown report with:

- Inline `<style>`; theme-aware via `@media (prefers-color-scheme: dark)`.
- Severity chips (🔴🟠🟡🔵) as colored pills.
- The priority table rendered as a styled table.
- **Screenshots embedded as base64 data URIs** (in live mode, from the `.captures/` dir; in static mode, from the images the user provided) so the file is portable.
- Save as `ux-audit-<product>-YYYY-MM-DD.html`.

Keep it clean and readable — this is a credibility artifact. Don't over-design it; the content is the point.
