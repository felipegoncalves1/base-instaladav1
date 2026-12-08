# Framework Library

The core heuristics to audit against. Cite by name and number in every finding. You don't need to apply all of these to every screen — pick the lenses that fit the profile and the task, but always cite the specific one you're invoking.

## Table of contents
1. Nielsen's 10 Usability Heuristics
2. Shneiderman's 8 Golden Rules
3. Gerhardt-Powals' Cognitive Engineering Principles
4. Behavioral laws (Hick, Fitts, Miller, Jakob, Peak-end, Doherty)
5. Fogg Behavior Model
6. Cialdini's Principles of Influence
7. Gestalt Principles
8. Norman's Design Principles
9. Tognazzini's First Principles of Interaction Design

---

## 1. Nielsen's 10 Usability Heuristics
Cite as "Nielsen #N".

1. **Visibility of system status** — the system keeps users informed with timely feedback (loading, saved, sent, progress).
2. **Match between system and the real world** — speak the users' language; follow real-world conventions; info in a natural, logical order.
3. **User control and freedom** — clearly marked exits, undo, redo; don't trap users in states.
4. **Consistency and standards** — same words/actions mean the same thing; follow platform conventions.
5. **Error prevention** — eliminate error-prone conditions or confirm before commitment; better than good error messages.
6. **Recognition rather than recall** — make options, actions, and info visible; don't force users to remember across screens.
7. **Flexibility and efficiency of use** — accelerators/shortcuts for experts without hindering novices; let users tailor frequent actions.
8. **Aesthetic and minimalist design** — no irrelevant or rarely-needed info competing with the essential; every extra unit dilutes the important.
9. **Help users recognize, diagnose, and recover from errors** — plain-language error messages, precise problem statement, constructive next step.
10. **Help and documentation** — ideally none needed, but when present it's searchable, task-focused, concrete, and not too large.

## 2. Shneiderman's 8 Golden Rules
Cite as "Shneiderman #N".

(Current edition naming from *Designing the User Interface*; older editions used different wording for #2/#5/#7, noted inline.)

1. **Strive for consistency** — consistent sequences of actions, terminology, layout, color.
2. **Seek universal usability** — recognize diverse users and contexts; add accelerators for experts and explanations for novices (older editions phrased this as "enable frequent users to use shortcuts").
3. **Offer informative feedback** — for every action, proportional to its significance.
4. **Design dialogs to yield closure** — sequences have a beginning, middle, and a clear end with a completion signal.
5. **Prevent errors** — design so users can't make serious errors; if they do, offer a simple, comprehensible recovery (older editions: "offer simple error handling").
6. **Permit easy reversal of actions** — reduces anxiety; encourages exploration.
7. **Keep users in control** — users are initiators, not responders; the system responds to them (older editions: "support internal locus of control").
8. **Reduce short-term memory load** — keep displays simple; consolidate (relates to Miller's chunking, below).

## 3. Gerhardt-Powals' Cognitive Engineering Principles
Cite as "Gerhardt-Powals". Human-performance oriented; strong for data-dense/operational UIs.

1. **Automate unwanted workload** — free cognitive resources for high-level tasks; eliminate mental calculation, estimation, comparison.
2. **Reduce uncertainty** — display data clearly and unambiguously.
3. **Fuse data** — bring together lower-level data into higher-level summaries to reduce load.
4. **Present new information with meaningful aids to interpretation** — use familiar frameworks, metaphors, terms; don't force new mental models.
5. **Use names that are context-dependent and conceptually tied to function** — labels should reflect their function and the current context, consistently.
6. **Group data in consistent, meaningful ways** — decrease search time.
7. **Limit data-driven tasks** — reduce time spent assimilating raw data; use color and graphics.
8. **Include only the information the user needs at a given time.**
9. **Provide multiple coding of data where appropriate.**
10. **Practice judicious redundancy** — resolve the tension between principles 6/8 and this one.

## 4. Behavioral laws
Cite by name.

- **Hick's (Hick–Hyman) Law** — the time to choose among *n* roughly-equiprobable, known alternatives grows logarithmically with *n*. It models choice reaction time, not "every decision is harder" — don't over-extend it to paralysis claims. Practical use: for simple selections, fewer or well-grouped options are faster; break long option lists into steps.
- **Fitts's Law** — time to hit a target depends on its size and distance. Make primary/frequent targets big and close; tiny or crowded tap targets are a finding (see also WCAG target size).
- **Miller's Law** — immediate (working) memory span is roughly 7±2 **chunks** of meaningful information. This is about what a person can hold in mind at once, *not* a hard cap on how many items may appear on screen (a well-scanned table can show far more). Use it to argue for chunking and reducing what the user must *remember across steps*, not to count visible elements.
- **Jakob's Law** — users spend most of their time on *other* sites/apps, so they expect yours to work the same way. Novelty for its own sake in core patterns (nav, forms, checkout) is a cost, not a feature.
- **Peak-end Rule** — people's *retrospective* evaluation of an experience is weighted toward its most intense moment and its end, more than the average or duration. Invest in the peak (the "aha") and the ending (confirmation, success state). It describes remembered experience, so treat it as a design emphasis, not a hard law about in-the-moment usability.
- **Doherty Threshold** — a historical interaction heuristic: interactive productivity improves markedly when system response is around or under ~400ms. Treat it as a rule of thumb, not a universal cutoff — acknowledge input instantly even when the result is slow. (Relevant in live mode.)

## 5. Fogg Behavior Model
Cite as "Fogg (B=MAP)". Behavior happens when **Motivation**, **Ability**, and a **Prompt** converge at the same moment. (Fogg's current model names the third element **Prompt**; earlier writing called it a **Trigger** — B=MAT is the historical form.)

- If a desired action isn't happening, one of the three is missing: the user doesn't want it enough (motivation), it's too hard (ability), or there's no clear prompt (prompt/trigger).
- Design lever order: **make it easier** (raise ability) before trying to crank motivation. A prominent, well-timed prompt on an easy action beats a hard action with heavy persuasion.
- Use to diagnose weak CTAs, abandoned flows, ignored features.

## 6. Cialdini's Principles of Influence
Cite as "Cialdini: <principle>". Use to evaluate persuasion and trust — and to flag manipulation (see TRUST check for dark patterns).

- **Reciprocity** — give value first (free tool, useful content) before asking.
- **Commitment & consistency** — small yeses lead to bigger ones; honor prior choices.
- **Social proof** — testimonials, counts, logos, reviews reduce uncertainty.
- **Authority** — credentials, expertise signals, trust badges.
- **Liking** — we say yes to those we like; warmth, similarity, real faces.
- **Scarcity** — limited quantity/time raises value — but fake scarcity is a dark pattern; flag it.
- **Unity** — shared identity ("people like us").

## 7. Gestalt Principles
Cite as "Gestalt: <principle>". How the eye groups visual elements — the basis of layout and hierarchy.

- **Proximity** — things near each other are perceived as related. Spacing communicates grouping; wrong spacing implies wrong relationships.
- **Similarity** — similar elements (color, shape, size) are seen as a group.
- **Common region** — elements inside a shared boundary (card, panel) group together.
- **Continuity** — the eye follows lines and curves; align elements to guide the path.
- **Closure** — the mind completes familiar shapes; enables minimal iconography.
- **Figure/ground** — foreground vs background separation; weak separation = unclear focus.
- **Common fate** — elements moving together are grouped (animation, transitions).

## 8. Norman's Design Principles
Cite as "Norman: <principle>". From *The Design of Everyday Things*.

- **Affordances** — the action possibilities between a user and an element (a button *can* be pressed, a link *can* be followed). An affordance is a relationship, not a look. Norman's key correction: what an element's *appearance* communicates about how to use it is a **signifier**, not the affordance itself. So "this looks pressable" is a signifier claim — cite it as such.
- **Signifiers** — the perceivable cues that communicate where/how to act (a raised/filled look, labels, icons, arrows, underlines). Flat, ambiguous controls fail here: the affordance may exist but nothing signifies it. This is usually what people mean when they loosely say "poor affordance".
- **Mapping** — the relationship between controls and their effects should be natural (up = more).
- **Feedback** — every action gets an immediate, informative response (overlaps Nielsen #1).
- **Constraints** — limit possible actions to prevent errors (disable invalid options, mask inputs).
- **Conceptual model** — the UI should let users build an accurate mental model of how it works.
- **Discoverability** — can the user figure out what's possible and how, just by looking?

## 9. Tognazzini's First Principles of Interaction Design
Cite as "Tog: <principle>". Selected high-value ones:

- **Anticipation** — bring to the user everything they need at each step; don't make them go hunting.
- **Autonomy** — keep users in control; keep status visible and current.
- **Consistency** — but know when to break it (a distinct look for a destructive action is good inconsistency).
- **Efficiency of the user** (not the system) — optimize the human's productivity, not the machine's.
- **Fitts's Law** (see above) — Tog notes that on **pointer-driven** displays, screen edges and corners act as oversized targets because the pointer pins against them. This applies to mouse/trackpad UIs, not touch targets or arbitrary browser-window edges — don't invoke it for mobile.
- **Latency reduction** — acknowledge input instantly even when the result is slow (optimistic UI, spinners with context).
- **Learnability** — new users become productive quickly; complexity is layered, not front-loaded.
- **Protect users' work** — never lose their input (autosave, restore, confirm before discard).
