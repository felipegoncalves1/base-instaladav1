# Pattern: Modals, Dialogs & Confirmations

Checklist for anything that interrupts the user with an overlay. Modals are expensive — they block the interface — so the first question is always *should this be a modal at all?* Cite the source in the finding.

## When (not) to use a modal
- **Use a modal only for focused, must-resolve-now tasks** or genuinely destructive confirmations. For non-blocking info use inline messaging, a toast, or a side panel — a modal for something the user didn't ask about is an interruption tax (Nielsen #8; NN/g modal guidance).
- **Don't stack modals** or chain a modal that opens another. If a flow needs multiple steps, use a single modal with steps or a dedicated page.

## Structure
- Clear title stating what this is; concise body; the primary action as the visually dominant button, cancel/dismiss subordinate (COG-2, Fitts).
- Action buttons **label the outcome** ("Delete 3 projects", "Discard changes"), not "OK/Yes" (Content-2). This is what makes a confirmation safe rather than a reflex click.
- Keep it short — a modal is not a page; if content scrolls a lot, it should be a page.

## Confirmations & destructive actions (TRUST)
- **Confirm destructive/irreversible actions and state the scope and permanence** ("This permanently deletes 3 projects and their data") before the user commits (TRUST-1, TRUST-6). A bare "Are you sure you want to do X?" is never enough — the dialog must make the *consequence* and the *right choice* obvious, or users click the button they regret. _(UX Movement, "Why Users Aren't Sure About Your Confirmation Dialogs".)_
- Prefer **undo over confirm** for reversible actions — a confirm dialog on every routine action is friction that trains users to click through (Nielsen #3; Fogg — don't add ability cost without reason).
- Put the destructive button in a distinct style; don't make "Delete" the default-focused/primary-styled button in a routine dialog.

## Behavior & accessibility (verify in live mode)
- **Focus moves into the dialog on open and is trapped within it; on close, focus returns to the trigger.** Esc closes; the backdrop click closes only non-destructive dialogs (don't let a stray click discard work). _(W3C ARIA Authoring Practices — Dialog (Modal) pattern; WCAG 2.4.3, 2.1.2.)_
- `role="dialog"` (or `alertdialog` for confirmations) with an accessible name via `aria-labelledby`; background content inert/`aria-hidden`.
- Visible focus on every control inside (WCAG 2.4.7); the dialog scrolls internally without the page jumping.

## Common findings
- Modal used for passive info that should be inline/toast.
- "Are you sure? OK/Cancel" with no statement of what/how many/permanence.
- Confirm-on-everything instead of undo; destructive button styled as the safe default.
- No focus trap / focus not returned on close; Esc doesn't work; backdrop-click discards unsaved input.
- Stacked modals.
