# Accessibility — WCAG 2.2 quick reference

Accessibility failures are usability failures for everyone, and legal/ethical liabilities. This is a **non-exhaustive** working subset of WCAG 2.2 — enough to catch the common, high-frequency problems, not a substitute for a full conformance audit. Cite each finding by its exact criterion number **and level** (A / AA / AAA), because level determines whether it's a baseline requirement or an enhancement. Getting the number or level wrong undermines the whole point of citing.

**What a static screenshot can and cannot tell you:** pixels reveal contrast, visible labels, target sizes, and color-only signalling. They cannot establish conformance for programmatic semantics, keyboard operability, focus management, dynamic state, or authentication. In static mode, mark those as **not tested** rather than passing or failing them — see the coverage section of the report template. In live mode, use `agent-browser` (`get styles`, `snapshot`, keyboard nav, `set viewport`, `set media`) to actually check them.

## High-frequency checks (AA baseline — do these every time)

- **Text contrast — 1.4.3 (AA).** Body text ≥ 4.5:1 against its background; large text (≥24px, or ≥18.66px bold) ≥ 3:1. Light-gray-on-white body copy is the most common violation. In live mode, sample actual colors and compute the ratio rather than eyeballing.
- **Non-text contrast — 1.4.11 (AA).** Visual information needed to identify UI components and states, and meaningful graphics, ≥ 3:1. This applies to the parts that convey the control's boundary or state — not every decorative border. A control with no visible boundary *and* no other affordance can fail; one with an adequate visible cue elsewhere may not.
- **Target size (minimum) — 2.5.8 (AA).** Interactive targets ≥ 24×24 CSS px, **with exceptions**: targets with sufficient spacing around them, inline targets in text, or where a UA-determined size is essential are permitted below 24px. Don't flag an undersized target without checking the spacing exception. (The 44×44 CSS px figure is 2.5.5 **AAA**, not AA — cite it as AAA if you invoke it.) Ties to Fitts's Law.
- **Focus visible — 2.4.7 (AA).** Every interactive element shows a focus indicator when tabbed to. `outline: none` with no replacement is an instant finding. Live mode: Tab through and screenshot focus states.
- **Focus not obscured (minimum) — 2.4.11 (AA, new in 2.2).** When an element receives focus, it is **not entirely hidden** by author content (e.g. sticky headers/footers). Partial obscuring is allowed at AA; "no part obscured" is 2.4.12 **AAA**.
- **Names, roles, values / info & relationships / labels — 4.1.2, 1.3.1, 3.3.2 (A / A / A).** Inputs have programmatically-associated labels and accessible names; icon-only buttons have accessible names; structure/relationships are exposed to assistive tech. A visible placeholder is **not** a substitute for a label. Note: a persistent *visible* label is good practice but the criterion is about the programmatic name/relationship — check via `agent-browser snapshot`, and mark "not tested" in static mode.
- **Use of color — 1.4.1 (A).** Color is not the *only* means of conveying information or distinguishing an element (red/green status with no icon or text). Colorblind users miss it.
- **Resize text / reflow — 1.4.4, 1.4.10 (AA).** Text survives 200% resize (1.4.4); content reflows to a **320 CSS px** width equivalent without loss of information or two-dimensional scrolling (1.4.10). Live mode: `set viewport 320 800` and re-screenshot.

## Situational checks

- **Non-text content — 1.1.1 (A)** — informative images have text alternatives; decorative ones are hidden from AT.
- **Pause, stop, hide — 2.2.2 (A)** — auto-starting motion/scrolling/blinking that lasts >5s can be paused, stopped, or hidden.
- **Three flashes — 2.3.1 (A)** — nothing flashes more than 3× per second (above the general/red flash thresholds). (The unconditional no-more-than-3-flashes rule is 2.3.2 **AAA**.)
- **Animation from interactions — 2.3.3 (AAA)** — motion triggered by interaction can be disabled unless essential; respecting `prefers-reduced-motion` addresses this. It's AAA, so cite it as an enhancement, not a baseline miss. Live mode: `set media reduced-motion`.
- **Keyboard — 2.1.1 (A)** — all functionality is operable by keyboard. **No keyboard trap — 2.1.2 (A)** — focus can always move away by keyboard. These are two different criteria; cite the right one (a trap is 2.1.2, general inoperability is 2.1.1).
- **Dragging movements — 2.5.7 (AA, new in 2.2)** — any drag operation has a single-pointer alternative (tap/click), unless essential.
- **Redundant entry — 3.3.7 (A, new in 2.2)** — information the user already entered in a process is auto-populated or selectable, not re-typed.
- **Consistent navigation / consistent help — 3.2.3 (AA), 3.2.6 (A, new in 2.2)** — repeated navigation appears in the same *relative order* across pages (not pixel-identical placement); help mechanisms appear in a consistent relative order.
- **Accessible authentication (minimum) — 3.3.8 (AA, new in 2.2)** — no cognitive-function test (e.g. transcribing a code with no paste, solving a puzzle) as the only way to authenticate, unless an alternative or a mechanism (paste, password manager) is available.
- **Error identification / suggestion — 3.3.1 (A), 3.3.3 (AA)** — errors are identified in text; where the fix is known, a correction is suggested.

## Severity guidance for a11y findings

- Unreadable contrast on essential text, keyboard traps (2.1.2), unlabeled critical inputs → **Critical**.
- Missing focus indicators, primary targets below 24px with no spacing exception, color-only status → **Major**.
- Minor contrast misses on secondary text, decorative alt gaps → **Minor**.
- AAA-level items (2.5.5, 2.4.12, 2.3.3, 2.3.2) → note as enhancements, not baseline failures, unless the user is explicitly targeting AAA.
