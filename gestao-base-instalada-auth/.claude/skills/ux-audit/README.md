# ux-audit

A [Claude](https://claude.com/claude-code) **skill** that audits any UI — a screenshot, a set of screens, a Figma export, or a live app at a URL — against established UX, usability, and accessibility frameworks, and returns **severity-scored, heuristic-cited findings plus a coding-agent fix-plan**.

The core idea: *AI design feedback is only as good as what you evaluate it against.* Asking for "feedback on this screen" produces mush. Checking it against Nielsen's heuristics, Fitts's Law, a first-time-user survivability checklist, and WCAG contrast produces findings you can act on and defend.

## What makes it different

- **Cites its sources.** Every finding names the specific heuristic or criterion it rests on (e.g. `Nielsen #1`, `WCAG 1.4.3 (AA)`, `Fitts's Law`, `FTU-2`) — and the skill explicitly refuses to staple a famous name onto an unrelated claim.
- **Principle library + component patterns.** A principle layer (Nielsen, Shneiderman, Gerhardt-Powals, the behavioral laws, Fogg, Cialdini, Gestalt, Norman, Tognazzini, WCAG 2.2) *and* a growing component-pattern layer (sidebars, forms, tables, modals, buttons, empty states) with concrete, cited checklists.
- **Three custom checks** for the failure modes generic heuristics miss: **FTU** (first-time-user survivability), **TRUST** (safety at high-stakes moments), **COG** (cognitive load).
- **Context-aware.** Adapts criteria by profile — mobile-app, web-app, or marketing-site.
- **Generic-pattern ("AI-slop") detector** for templated, undifferentiated design.
- **Live mode** drives a real browser via [`agent-browser`](https://www.npmjs.com/package/agent-browser) (not Playwright): walks journeys, captures real states (focus, errors, empty/loading), and scores each flow on *understand → decide → act → recover*.
- **Executable output.** A markdown report *and* a `fix-plan.md` written for a coding agent, with stable finding IDs that trace report → priority table → fix.

## Install

Copy the `ux-audit` folder into your Claude skills directory:

```bash
git clone https://github.com/sabirmgd/ux-audit.git ~/.claude/skills/ux-audit
```

(Or drop it wherever your Claude setup loads skills from.) Live mode additionally needs the `agent-browser` CLI on your `PATH`:

```bash
npm install -g agent-browser
```

## Use

Just ask, in Claude:

- `audit this UI` + attach a screenshot
- `review my design` / `is this screen confusing?` + an image
- `UX audit https://localhost:3000` — live walk of a running app
- `accessibility review of this signup form` + a screenshot

## Structure

```
ux-audit/
├── SKILL.md                       # workflow + when-to-use (lean; the always-loaded part)
├── references/
│   ├── frameworks.md              # the cited principle library
│   ├── custom-checks.md           # FTU / TRUST / COG
│   ├── accessibility.md           # WCAG 2.2 quick reference (with A/AA/AAA levels)
│   ├── ai-slop.md                 # generic-pattern detector
│   ├── content-heuristics.md      # copy & content
│   ├── profiles/                  # mobile-app / web-app / marketing-site
│   └── patterns/                  # sidebar, forms, tables, modals, buttons, empty-states
├── scripts/
│   └── live_capture.sh            # agent-browser journey-capture playbook
└── assets/
    └── report-template.md         # report + fix-plan + HTML export
```

## Attribution & method

The skill distills *principles* from established, publicly-documented sources and cites each one — it does not reproduce any source's copyrighted prose. Frameworks and criteria are attributed inline to their authors and to the W3C (WCAG), the W3C ARIA Authoring Practices, Nielsen Norman Group, Baymard Institute, and UX Movement, among others. Design principles and facts are freely usable; specific wording is not, and none is copied here.

## License

MIT © Sabir Moglad. See [LICENSE](LICENSE).
