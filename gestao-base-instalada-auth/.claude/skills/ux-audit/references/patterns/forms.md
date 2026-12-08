# Pattern: Forms & Inputs

Concrete checklist for any form, from a single login to a multi-step wizard. Cite the source in the finding; where a rule is simply well-established craft, say so rather than inventing a citation.

## Structure & flow
- **One column, top to bottom.** Multi-column forms cause ambiguous scanning paths (does the user go right or down?) and slow completion. Reserve side-by-side only for tightly-coupled fields (city/state/zip, card expiry/CVC). _(Baymard Institute checkout research; NN/g.)_
- **Ask for the fewest fields that do the job.** Every optional field costs completion. Drop "nice to have" fields or defer them. If a field is optional, mark it optional (don't only mark required).
- **Group related fields** with headings/sections; a long flat form reads as more work than the same fields chunked (Gestalt proximity; Miller — reduce what's tracked at once).
- **Break long forms into steps with a visible progress indicator** so the end is in sight (Nielsen #1; Shneiderman #4 closure).

## Labels & inputs
- **Persistent labels above the field.** Placeholder-only labels disappear on focus, hurting recall and accessibility. Top-aligned labels are fastest to scan and reflow best on mobile. _(NN/g "Placeholders in Form Fields Are Harmful"; WCAG 3.3.2 / 4.1.2.)_
- Match input type and keyboard to the data (email, tel, number); use autocomplete tokens so browsers/password managers can fill.
- Set field width to signal expected length (a zip field shouldn't be as wide as an address).
- Use the right control for the choice count: ≤5 mutually-exclusive options → radios (all visible, Hick); many → select; multi-select small set → checkboxes.

## Validation & errors
- **Validate inline, after the user leaves the field** — not only on submit, and not aggressively on every keystroke before they've finished. _(NN/g inline-validation guidance.)_
- **Error messages say what's wrong AND how to fix it,** next to the offending field, in plain language (WCAG 3.3.1 / 3.3.3; Nielsen #9). Never rely on red border alone (WCAG 1.4.1).
- On submit failure, move focus to the first error and summarize what needs attention; never clear the user's input (Tog: protect users' work).
- Preserve entered data across steps and back-navigation; auto-fill anything already provided (WCAG 3.3.7 Redundant Entry).

## Actions
- One clear primary submit; secondary actions (cancel, save draft) visually subordinate (COG-2; Fitts for the primary).
- Disable-and-explain or guard destructive/irreversible submits (TRUST-1); show progress on slow submits and prevent double-submit (Nielsen #1).

## Common findings
- Placeholder used as the only label.
- Multi-column layout forcing a zig-zag scan.
- Errors only on submit, or a generic "invalid input" with no fix.
- Required/optional ambiguity; over-long forms with no chunking or progress.
- Input loses data on validation failure or back-navigation.
