#!/usr/bin/env bash
# live_capture.sh — reference playbook for auditing a LIVE app with agent-browser.
#
# This is NOT a fully-automated script — journeys depend on what the app actually
# does, so you (the agent) drive agent-browser step by step, using this as the
# command reference and capture discipline. agent-browser is the ONLY browser tool
# used here (never Playwright).
#
# All commands run against a DEDICATED named session (--session ux-audit) so this
# never collides with other browser work, and an EXIT trap closes it even on error.
#
# SAFETY: never carry a destructive / financial / publish action through to
# completion against a real system. Stop at the confirmation/preview and screenshot
# THAT. Only complete such an action if the user pointed you at a throwaway
# test/staging environment.
#
# Usage:
#   scripts/live_capture.sh <url> [out_dir]

set -euo pipefail

SESSION="ux-audit"
ab() { agent-browser --session "$SESSION" "$@"; }
cleanup() { agent-browser --session "$SESSION" close >/dev/null 2>&1 || true; }
trap cleanup EXIT

# ---------------------------------------------------------------------------
# 0. Sanity
# ---------------------------------------------------------------------------
command -v agent-browser >/dev/null || { echo "agent-browser not found on PATH"; exit 1; }

URL="${1:?Usage: live_capture.sh <url> [out_dir]}"
OUT="${2:-./ux-audit-captures/$(date +%Y-%m-%d-%H%M)}"
mkdir -p "$OUT"
echo "Capturing $URL -> $OUT (session: $SESSION)"

# ---------------------------------------------------------------------------
# 1. Land on the app and capture the entry screen at real viewports
# ---------------------------------------------------------------------------
# Desktop
ab set viewport 1440 900
ab open "$URL"
ab screenshot "$OUT/01-landing-desktop.png"
# Structure for the audit (accessibility tree — read this for labels/roles/names):
ab snapshot > "$OUT/01-landing-snapshot.txt"

# Mobile layout (proper viewport emulation, not window.resizeTo which browsers ignore
# for the current tab). Use a device profile OR an explicit viewport.
ab set viewport 390 844          # or: ab set device "iPhone 12"
ab screenshot "$OUT/01-landing-mobile.png"

# WCAG 1.4.10 reflow is defined at 320 CSS px — capture that width explicitly.
ab set viewport 320 800
ab screenshot "$OUT/01-landing-reflow-320.png"
ab set viewport 1440 900         # back to desktop for the rest

# Optional emulation the CLI supports — useful evidence:
#   ab set media dark            # dark-mode rendering
#   ab set media reduced-motion  # verify motion respects the preference (WCAG 2.3.3)
#   ab set offline on            # mobile: does the app degrade gracefully offline?

# ---------------------------------------------------------------------------
# 2. Generate 3–6 journeys from what the app does, then WALK each one.
# ---------------------------------------------------------------------------
# Pick journeys that expose real UX, e.g.:
#   - Sign up / first run  (FTU lens)
#   - Empty state -> first value ("aha")  (FTU + Peak-end)
#   - The core task the product exists for
#   - A destructive / high-stakes action  (TRUST lens — STOP AT CONFIRM, see SAFETY)
#   - An error / recovery path            (understand->decide->act->RECOVER)
#
# Interact with SEMANTIC locators (agent-browser `find`), which are robust and match
# how the a11y tree reads. `fill` clears-then-enters (deterministic for fixtures);
# `type` sends real keystrokes when you need keydown/keyup behavior.
#
#   ab find text "Get started" click
#   ab screenshot "$OUT/journey1-step1.png"
#   ab find label "Email" fill "test@example.com"
#   ab screenshot "$OUT/journey1-step2-filled.png"
#   ab find role button click --name "Create account"   # note: --name flag goes LAST
#   ab screenshot "$OUT/journey1-step3-result.png"
#
# (CSS selectors also work where semantics are missing: ab click "button.primary")
#
# Capture the states static images can't show:
#   - Focus rings:      ab press Tab ; ab screenshot "$OUT/focus-1.png"
#   - Disabled states:  screenshot the submit button before required fields are filled
#   - Validation errors: submit an empty/invalid form, screenshot the error
#   - Loading states:   screenshot immediately after a slow action
#   - Empty states:     navigate to a zero-data view and screenshot
#
# Sample real colors for contrast math instead of eyeballing:
#   ab get styles "p.subtitle"          # read color + background-color
#   ab get styles "button.primary"
#
# Verify labels/names on inputs and icon-only buttons via the accessibility tree:
#   ab snapshot | grep -i -E "textbox|button|link"

# ---------------------------------------------------------------------------
# 3. Done — the EXIT trap closes the session.
# ---------------------------------------------------------------------------
echo "Done. Screenshots + snapshots in $OUT — feed these into the audit (SKILL.md step 3)."
