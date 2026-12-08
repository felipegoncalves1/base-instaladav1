# Profile: mobile-app

Native or PWA on a phone/tablet. What matters most here, and how it changes the weighting of the general frameworks.

## Weight these heavily
- **Thumb reachability & target size.** Primary actions in the thumb zone (lower half); no critical actions crammed into top corners. For touch targets, the web WCAG AA baseline is 24×24 CSS px or the 2.5.8 spacing exception; the familiar **44×44** figure is *platform guidance* (Apple HIG uses 44pt; Material ~48dp) and WCAG **2.5.5 AAA**, not AA — cite whichever you mean, and prefer 44+ as the practical target for primary touch controls. (Fitts.)
- **One primary action per screen.** Small screens punish competing CTAs hard. (COG-2.)
- **Navigation model.** Is the nav pattern conventional (tab bar, back gesture, hamburger used appropriately)? Does back always work and never lose state? (Jakob's Law, Nielsen #3.)
- **Input cost.** Typing on mobile is expensive — right keyboard type per field, autofill, sensible defaults, minimal required fields. Every avoidable keystroke is friction.
- **System status on slow networks.** Loading, offline, and error states are first-class, not afterthoughts. (Nielsen #1, Doherty.)
- **Interruption resilience.** State survives backgrounding, calls, rotation. Never lose the user's input. (Tog: protect users' work.)

## Common mobile findings
- Tap targets too small or too close together.
- Critical action in a hard-to-reach corner.
- Form fields with font-size below 16px, which iOS auto-zooms on focus (jarring); and small body text hurting legibility generally.
- Modal/keyboard obscuring the field being edited or the submit button.
- No offline/empty/loading states.
- Horizontal scroll or clipped content at common widths.

## Calibrate
Judge against native platform conventions (iOS HIG / Android Material) where they apply — deviating from them costs users (Jakob). Don't demand desktop density on a phone.
