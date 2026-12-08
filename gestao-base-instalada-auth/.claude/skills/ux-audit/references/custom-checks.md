# Custom Checks: FTU, TRUST, COG

The named frameworks catch a lot, but three recurring failure modes slip through them: new users who can't get started, high-stakes moments that aren't safe, and screens that quietly overload the user. These three checklists exist to catch those reliably. **Run all three on every audit.**

Treat each line as a **screening trigger, not an automatic verdict.** The numeric thresholds below (≤3 decisions, ≤2 jargon terms, ~50 words, etc.) are deliberately concrete so they're easy to check — but a threshold being crossed is a *prompt to look closer*, not proof of a problem on its own. A screen with four decisions that are genuinely easy and well-grouped may be fine; fifty-one words that read effortlessly are not a defect. When a trigger fires, confirm there's a real usability cost before writing it up, and cite it as e.g. "FTU-2" or "TRUST-4" with the concrete impact you observed. This keeps the checks sharp without turning them into box-ticking.

---

## FTU — First-Time User survivability

The question behind every line: *can a brand-new user, who has never seen this before and has no one to ask, succeed?* Most products are designed by people who've normalized their own product and can no longer see the cliff a newcomer falls off.

- **FTU-1 — The 5-second test.** Within five seconds of landing, can a first-time user identify what this screen is and what to do next? If the primary action isn't obvious at a glance, that's a finding.
- **FTU-2 — No prerequisite knowledge.** Can the user proceed without already knowing a concept, a term, or a step that isn't taught on-screen? If success depends on tribal knowledge, flag it.
- **FTU-3 — Recoverable mistakes with clear cost.** If the user does the wrong thing, can they get back? Is the cost of a mistake visible *before* they commit? Irreversible-and-unmarked is critical.
- **FTU-4 — Instructive empty states.** Do empty states teach the next action ("Create your first project →") rather than just showing emptiness? A blank screen with no guidance is a dead end for a newcomer.
- **FTU-5 — Jargon budget.** No more than ~2 product-specific terms on a screen before the user is oriented. Every made-up noun ("Spaces", "Blocks", "Flows") is a small tax; spend them carefully and define them.

## TRUST — safety at high-stakes moments

The question: *when the stakes are real (money, data, publishing, deleting, going live), does the UI protect the user?* This is where a slick-looking product loses people permanently. Apply hardest to destructive, financial, and publish/send actions.

- **TRUST-1 — Preview before commit.** Can the user see exactly what will happen before it happens (a preview, a summary, a "you're about to…")? No blind commits on consequential actions.
- **TRUST-2 — A safe place to try.** Is there a test/sandbox/draft mode so users can experiment without real consequences? Its absence on a high-stakes tool is a finding.
- **TRUST-3 — Clear state indicators.** Is the object's state unambiguous — draft vs live, paused vs running, scheduled vs sent, saved vs unsaved? Ambiguous state causes the worst mistakes.
- **TRUST-4 — Transparent undo.** Is it clear whether an action can be undone, and how hard that is? "Delete" that's actually permanent must say so; "Delete" that's recoverable should reassure.
- **TRUST-5 — Audit trail.** For shared/multi-user contexts, is it visible what changed, when, and by whom? Silent changes erode trust in teams.
- **TRUST-6 — Scale of impact is obvious.** Before acting, does the user know the blast radius — "this emails 12,000 people", "this deletes 3 projects and their data"? Hidden scale is dangerous.
- **TRUST-7 — No dark patterns.** No forced choices, misleading copy, fake scarcity/urgency, pre-checked opt-ins, hard-to-find cancel, or confirmshaming. Any of these is a finding regardless of how well it "converts" — it's a trust liability. (Cross-reference Cialdini: persuasion is fine, manipulation is not.)

## COG — cognitive load

The question: *is the screen asking the user to hold or process more than they comfortably can?* These are deliberately simple and countable so they're hard to argue with — count the things and compare to the threshold. Grounded in Miller's Law, Hick's Law, and Nielsen #8.

- **COG-1 — ≤3 decisions before progress.** How many choices must the user make before they can move forward on this screen? More than three and you're stalling them; defer or sequence the rest.
- **COG-2 — One obvious next step.** Is there a single, visually dominant primary action per screen? Competing equal-weight CTAs split attention (violates hierarchy; see Fitts + Gestalt).
- **COG-3 — One new concept per screen.** Are you introducing at most one unfamiliar idea at a time? Stacking new concepts is how onboarding loses people.
- **COG-4 — Body copy ≤~50 words in the review area.** In the main decision/action zone, is the text scannable and short? Walls of text at a decision point don't get read; the user guesses instead.
