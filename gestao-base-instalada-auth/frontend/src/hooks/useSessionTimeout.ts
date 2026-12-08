import { useEffect, useRef, useCallback, useState } from 'react';

// ─── Constants ────────────────────────────────────────────────────────────────

// Events that represent genuine user interaction within the app
const ACTIVITY_EVENTS = ['click', 'keydown', 'pointerdown', 'scroll'] as const;

const THROTTLE_MS      = 1_000;   // Update lastActivity at most once per second
const CHECK_INTERVAL_MS = 30_000;  // Check for expiry every 30 seconds (not every ms)

/** Antecedência padrão do aviso de expiração (UX-017). */
export const SESSION_WARNING_SECONDS = 120;

/** Interações dentro do próprio aviso não contam como atividade. */
const WARNING_DIALOG_SELECTOR = '[data-session-warning]';

// ─── Types ────────────────────────────────────────────────────────────────────

export interface SessionTimeoutOptions {
  /**
   * Segundos de antecedência do aviso (padrão 120). Fica limitado à metade do
   * tempo de inatividade, para sessões curtas.
   */
  warningSeconds?: number;
}

export interface SessionTimeoutState {
  /** O aviso "Sua sessão vai expirar" deve ser exibido. */
  warning: boolean;
  /** Momento (ms) previsto para o encerramento por inatividade, quando em aviso. */
  expiresAt: number | null;
  /** "Continuar conectado": reinicia a contagem e fecha o aviso. */
  extend: () => void;
}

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
 * - Warns `warningSeconds` before expiring (UX-017); the configured time is unchanged
 *
 * @param inactivityMinutes  SESSION_INACTIVITY_MINUTES from backend config
 * @param onExpire           Called when inactivity threshold is exceeded
 * @param enabled            Only run when user is authenticated
 */
export function useSessionTimeout(
  inactivityMinutes: number,
  onExpire: () => void,
  enabled: boolean,
  options: SessionTimeoutOptions = {},
): SessionTimeoutState {
  const lastActivityRef = useRef(0);
  const onExpireRef     = useRef(onExpire);
  const throttleRef     = useRef<ReturnType<typeof setTimeout> | null>(null);
  const warningRef      = useRef(false);
  const [warningState, setWarningState] = useState<{ warning: boolean; expiresAt: number | null }>({
    warning: false,
    expiresAt: null,
  });

  // Keep onExpire ref current without re-registering listeners
  useEffect(() => { onExpireRef.current = onExpire; }, [onExpire]);

  const clearWarning = useCallback(() => {
    if (!warningRef.current) return;
    warningRef.current = false;
    setWarningState({ warning: false, expiresAt: null });
  }, []);

  const handleActivity = useCallback((event?: Event) => {
    const target = event?.target as Element | null | undefined;
    if (target && typeof target.closest === 'function' && target.closest(WARNING_DIALOG_SELECTOR)) return;
    if (throttleRef.current) return; // already scheduled
    throttleRef.current = setTimeout(() => {
      lastActivityRef.current = Date.now();
      throttleRef.current = null;
      clearWarning();
    }, THROTTLE_MS);
  }, [clearWarning]);

  const extend = useCallback(() => {
    lastActivityRef.current = Date.now();
    clearWarning();
  }, [clearWarning]);

  const warningSeconds = options.warningSeconds ?? SESSION_WARNING_SECONDS;

  useEffect(() => {
    if (!enabled || !inactivityMinutes || inactivityMinutes <= 0) return;

    // Reset timer when hook activates (e.g. user just logged in)
    lastActivityRef.current = Date.now();

    // Register activity listeners
    ACTIVITY_EVENTS.forEach(ev => {
      window.addEventListener(ev, handleActivity, { passive: true });
    });

    let expired = false; // prevent double-expiry
    let expiryTimer: ReturnType<typeof setTimeout> | null = null;
    const limitMs = inactivityMinutes * 60_000;
    const warnMs  = Math.min(warningSeconds * 1000, limitMs / 2);

    const expire = () => {
      if (expired) return;
      expired = true;
      clearInterval(intervalId);
      if (expiryTimer) clearTimeout(expiryTimer);
      onExpireRef.current();
    };

    // Periodic expiry check — does NOT count as user activity
    const intervalId = setInterval(() => {
      if (expired) return;
      const elapsedMs = Date.now() - lastActivityRef.current;

      if (elapsedMs >= limitMs) {
        expire();
        return;
      }

      if (elapsedMs >= limitMs - warnMs && !warningRef.current) {
        const expiresAt = lastActivityRef.current + limitMs;
        warningRef.current = true;
        setWarningState({ warning: true, expiresAt });
        // Encerramento no horário exato (sem esperar a próxima verificação)
        if (expiryTimer) clearTimeout(expiryTimer);
        expiryTimer = setTimeout(() => {
          if (Date.now() - lastActivityRef.current >= limitMs) expire();
        }, Math.max(0, expiresAt - Date.now()));
      }
    }, CHECK_INTERVAL_MS);

    return () => {
      ACTIVITY_EVENTS.forEach(ev => window.removeEventListener(ev, handleActivity));
      clearInterval(intervalId);
      if (expiryTimer) clearTimeout(expiryTimer);
      if (throttleRef.current) {
        clearTimeout(throttleRef.current);
        throttleRef.current = null;
      }
      warningRef.current = false;
    };
  }, [enabled, inactivityMinutes, handleActivity, warningSeconds]);

  return { warning: warningState.warning, expiresAt: warningState.expiresAt, extend };
}

// ─── Session expiry message helpers ──────────────────────────────────────────

const SESSION_EXPIRY_KEY = 'session_expired_reason';

export function setSessionExpiredMessage(reason: string): void {
  try { sessionStorage.setItem(SESSION_EXPIRY_KEY, reason); } catch { /* armazenamento indisponível */ }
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
