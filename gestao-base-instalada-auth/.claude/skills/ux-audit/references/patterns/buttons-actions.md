# Pattern: Buttons & Actions

Checklist for buttons, links, and calls-to-action. The recurring failure is unclear hierarchy — the user can't tell the primary action from the rest. Cite the source in the finding.

## Hierarchy
- **One primary action per view.** It should be the most visually prominent thing; secondary actions are lower-emphasis (outline/ghost), tertiary are text/links. Two equal-weight buttons split attention and stall the decision (COG-2; Gestalt similarity — equal weight reads as equal priority). This is the single most common button finding.
- Emphasis should map to consequence *and* frequency: the safe, common action gets the weight; a rare destructive one gets a distinct (not necessarily loud) treatment (Tog: good inconsistency for danger).

## Labels
- **Label the outcome, verb-first:** "Create invoice", "Send to 200 people" — not "Submit", "OK", "Go". The user should predict the result from the label (Content-2, Content-3).
- Keep CTA voice consistent across the product; mixed styles ("Get started" / "Let's go!" / "Proceed") read as inconsistency (Nielsen #4).

## Affordance & state (Norman signifiers)
- A button must **look interactive** — fill, border, or clear affordance. Flat text that's actually a button (or styled text that looks like a button but isn't) breaks the signifier (Norman: signifiers). Don't make non-links look like links.
- Provide **all relevant states**: default, hover, focus, active, disabled, and loading. A **disabled button should explain why** it's disabled or, better, stay enabled and show the validation on click (a silently-disabled submit is a dead end — Nielsen #1/#9).
- Show a **loading/pending state** and prevent double-submit on slow actions (Nielsen #1, Doherty).

## Size, target & placement
- Primary/frequent actions large and reachable; meet target-size minimums (WCAG 2.5.8; Fitts). On mobile keep primary actions in the thumb zone.
- Adequate spacing between adjacent actions so users don't hit the wrong one, especially destructive-next-to-safe (Fitts; WCAG 2.5.8 spacing).
- Consistent action placement across similar screens/dialogs (Nielsen #4).

## Accessibility (verify in live mode)
- Real `<button>`/`<a>` semantics (not click-handlers on divs); icon-only buttons have accessible names (WCAG 4.1.2); visible focus (WCAG 2.4.7). _(W3C ARIA Authoring Practices — Button pattern.)_

## Common findings
- Two or more equal-weight primary buttons; no clear default.
- Vague labels ("Submit"/"OK") that hide the outcome.
- Button that doesn't look pressable, or a link styled as a button that behaves differently.
- Disabled submit with no explanation; no loading state → double submits.
- Destructive action adjacent to and same-weight as the safe one.
