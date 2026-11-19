import { useEffect, useRef, useCallback } from 'react';

// ─── Constants ────────────────────────────────────────────────────────────────

// Events that represent genuine user interaction within the app
const ACTIVITY_EVENTS = ['click', 'keydown', 'pointerdown', 'scroll'] as const;

const THROTTLE_MS      = 1_000;   // Update lastActivity at most once per second
const CHECK_INTERVAL_MS = 30_000;  // Check for expiry every 30 seconds (not every ms)

// ─── Hook ─────────────────────────────────────────────────────────────────────

/**
 * Tracks user inactivity within the application and calls onExpire when
 * SESSION_INACTIVITY_MINUTES has elapsed without any user interaction.
 *
 * Rules:
 * - Only counts activity INSIDE the app (clicks, keys, touch, scroll)
 * - Does NOT count: polling, background API calls, or activity in other apps/tabs
 * - Throttles activity tracking to 1s to avoid excessive state updates
 * - Checks for expiry every 30 seconds (not continuously)
 *
 * @param inactivityMinutes  SESSION_INACTIVITY_MINUTES from backend config
 * @param onExpire           Called when inactivity threshold is exceeded
 * @param enabled            Only run when user is authenticated
 */
export function useSessionTimeout(
  inactivityMinutes: number,
  onExpire: () => void,
  enabled: boolean
): void {
  const lastActivityRef = useRef(Date.now());
  const onExpireRef     = useRef(onExpire);
  const throttleRef     = useRef<ReturnType<typeof setTimeout> | null>(null);

  // Keep onExpire ref current without re-registering listeners
  onExpireRef.current = onExpire;

  const handleActivity = useCallback(() => {
    if (throttleRef.current) return; // already scheduled
    throttleRef.current = setTimeout(() => {
      lastActivityRef.current = Date.now();
      throttleRef.current = null;
    }, THROTTLE_MS);
  }, []);

  useEffect(() => {
    if (!enabled || !inactivityMinutes || inactivityMinutes <= 0) return;

    // Reset timer when hook activates (e.g. user just logged in)
    lastActivityRef.current = Date.now();

    // Register activity listeners
    ACTIVITY_EVENTS.forEach(ev => {
      window.addEventListener(ev, handleActivity, { passive: true });
    });

    let expired = false; // prevent double-expiry

    // Periodic expiry check — does NOT count as user activity
    const intervalId = setInterval(() => {
      if (expired) return;
      const elapsedMs = Date.now() - lastActivityRef.current;
      const limitMs   = inactivityMinutes * 60_000;

      if (elapsedMs >= limitMs) {
        expired = true;
        clearInterval(intervalId);
        onExpireRef.current();
      }
    }, CHECK_INTERVAL_MS);

    return () => {
      ACTIVITY_EVENTS.forEach(ev => window.removeEventListener(ev, handleActivity));
      clearInterval(intervalId);
      if (throttleRef.current) {
        clearTimeout(throttleRef.current);
        throttleRef.current = null;
      }
    };
  }, [enabled, inactivityMinutes, handleActivity]);
}

// ─── Session expiry message helpers ──────────────────────────────────────────

const SESSION_EXPIRY_KEY = 'session_expired_reason';

export function setSessionExpiredMessage(reason: string): void {
  try { sessionStorage.setItem(SESSION_EXPIRY_KEY, reason); } catch {}
}

export function getAndClearSessionExpiredMessage(): string | null {
  try {
    const msg = sessionStorage.getItem(SESSION_EXPIRY_KEY);
    sessionStorage.removeItem(SESSION_EXPIRY_KEY);
    return msg;
  } catch {
    return null;
  }
}
