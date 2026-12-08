# Profile: web-app

A tool people use to get work done — dashboards, SaaS products, admin panels, editors, internal tools. Success = task completion with low friction and few costly mistakes. This is the profile where FTU, TRUST, and COG earn their keep.

## Weight these heavily
- **Task completion path.** Is the primary job-to-be-done obvious and unobstructed? Can a user complete the core task without dead ends? (Journey: understand → decide → act → recover.)
- **Cognitive load in dense UIs.** Data tables, forms, and settings pages are where overload lives. Apply COG and Gerhardt-Powals (fuse data, automate workload, show only what's needed now).
- **State & safety (TRUST).** Draft/live/saved/unsaved indicators, undo, preview-before-commit, blast-radius clarity on bulk and destructive actions. Web-apps are where irreversible mistakes hurt most.
- **First-time user onboarding (FTU).** Empty states that teach, no prerequisite knowledge, jargon budget. Most SaaS churn is a failed first session.
- **Efficiency for repeat users.** Keyboard shortcuts, bulk actions, sensible defaults, remembered choices. (Shneiderman #2, Nielsen #7.)
- **Feedback & system status.** Every action acknowledged; long operations show progress; optimistic UI where safe. (Nielsen #1, Doherty.)
- **Consistency across the app.** Same component, same behavior everywhere. (Nielsen #4, Shneiderman #1.)

## Common web-app findings
- Two or more equal-weight primary buttons; unclear default action.
- Destructive action with no confirm, no undo, or no stated scope.
- Ambiguous save state (did my change persist?).
- Forms asking for more than needed, poor inline validation, errors only on submit.
- Empty states that show nothing instead of teaching the first action.
- Overloaded screens: too many decisions before any progress (COG-1).
- No keyboard support / no focus management in a tool used all day.

## Calibrate
Expert/internal tools can carry more density and jargon than consumer apps — judge by the actual target user. But density is not an excuse for poor hierarchy or unsafe destructive actions.
