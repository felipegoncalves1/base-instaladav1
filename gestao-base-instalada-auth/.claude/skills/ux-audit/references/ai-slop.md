# AI-Slop Detector

A distinct, high-value lens for **generic, undifferentiated design** — the cluster of default patterns that reads as templated and unfinished, whether or not it was actually AI-generated. Don't claim how the UI was made; you can't know that from the pixels, and asserting it is both wrong-able and needlessly accusatory. Describe the *visible* pattern and its *effect in this context*: on a marketing page or anything asking for money or a signup, a generic template look undercuts credibility and differentiation, which is a real conversion and trust cost.

These are **desirability/craft findings**, usually 🟡 Minor to 🟠 Major depending on how central the surface is (a hero section: Major; a settings sub-page: Minor). Cite as "Generic-pattern: <pattern>".

## The tells

- **Purple/violet gradient defaults.** The indigo→purple→pink gradient (and its cousin, the teal→blue) is the single most overused AI-generated look. On a hero or primary button it screams template. Flag it and suggest a palette with actual brand rationale.
- **Emoji as UI icons.** 🚀 for "launch", ✨ for "AI", 📊 for "analytics" used as interface iconography (not content). Reads as placeholder; use a real icon set.
- **Placeholder / generic copy.** "Welcome to the future of X", "Supercharge your workflow", "Seamlessly integrate", "Lorem ipsum" survivors, "Your amazing headline here", feature cards that describe nothing specific. Copy that could belong to any product belongs to none.
- **Centered-everything.** Every section center-aligned, symmetric, no intentional asymmetry or rhythm. Real design uses alignment and negative space deliberately; dead-center-all is the default no one chose.
- **Untouched component-library defaults.** Stock shadcn/ui, MUI, or Bootstrap with default radius, default shadow, default spacing, default gray — no tokens, no identity. Recognizable at a glance as "the framework's demo".
- **Three identical feature cards.** The obligatory 3-column card row with an icon, a two-word title, and a sentence of vague benefit. Fine as a pattern, damning when it's clearly filler.
- **Fake/uniform imagery.** Obvious stock photos, AI-generated hero images with the telltale smudges, or repeated abstract blobs. Avatars that are all the same generated face.
- **No visual hierarchy.** Everything the same size and weight; no clear focal point; the eye has nowhere to land. Often co-occurs with centered-everything.
- **Meaningless motion.** Elements that fade/slide in for no reason, everything animating on scroll, motion that decorates instead of communicating.
- **Gradient text on gradient background**, glassmorphism applied to everything, or a dark-mode-only look with neon accents used as a substitute for actual design decisions.

## How to report it

Don't just say "looks AI-generated" — that's not actionable. Name the specific tell, say why it undermines the goal (trust, differentiation, conversion), and give a concrete direction: "The hero uses the default indigo→purple gradient and centered stack seen on thousands of generated sites, which undercuts the 'established, trustworthy' positioning. Consider a single brand color with intentional left-aligned hierarchy and one real product screenshot as the focal point."

If the UI is genuinely distinctive and intentional, **say so as a strength** — the absence of slop on a surface that easily could have had it is worth calling out.
