/**
 * SessionTimeout.test.tsx
 * Tests for the useSessionTimeout hook and session expiry behavior
 */
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { renderHook, act } from '@testing-library/react';
import { useSessionTimeout, setSessionExpiredMessage, getAndClearSessionExpiredMessage } from '../hooks/useSessionTimeout';

// ─── Mock timers ──────────────────────────────────────────────────────────────

beforeEach(() => {
  vi.useFakeTimers();
  vi.clearAllMocks();
});

afterEach(() => {
  vi.useRealTimers();
  sessionStorage.clear();
});

// ─── useSessionTimeout ────────────────────────────────────────────────────────

describe('useSessionTimeout — basic behavior', () => {
  it('does not call onExpire immediately', () => {
    const onExpire = vi.fn();
    renderHook(() => useSessionTimeout(1, onExpire, true));
    expect(onExpire).not.toHaveBeenCalled();
  });

  it('does not run when enabled=false', () => {
    const onExpire = vi.fn();
    renderHook(() => useSessionTimeout(1, onExpire, false));
    // Advance past the inactivity limit
    act(() => { vi.advanceTimersByTime(120_000); }); // 2 minutes
    expect(onExpire).not.toHaveBeenCalled();
  });

  it('does not run when inactivityMinutes=0', () => {
    const onExpire = vi.fn();
    renderHook(() => useSessionTimeout(0, onExpire, true));
    act(() => { vi.advanceTimersByTime(120_000); });
    expect(onExpire).not.toHaveBeenCalled();
  });

  it('calls onExpire after inactivity period + check interval', () => {
    const onExpire = vi.fn();
    renderHook(() => useSessionTimeout(1, onExpire, true)); // 1 minute

    // Advance past inactivity (60s) + check interval (30s) = 90s
    act(() => { vi.advanceTimersByTime(95_000); });

    expect(onExpire).toHaveBeenCalledTimes(1);
  });

  it('does NOT call onExpire before inactivity period', () => {
    const onExpire = vi.fn();
    renderHook(() => useSessionTimeout(5, onExpire, true)); // 5 minutes

    // Advance only 2 minutes (less than 5)
    act(() => { vi.advanceTimersByTime(2 * 60_000); });

    expect(onExpire).not.toHaveBeenCalled();
  });

  it('registers activity event listeners on mount', () => {
    const addSpy = vi.spyOn(window, 'addEventListener');
    renderHook(() => useSessionTimeout(30, vi.fn(), true));
    // Should register: click, keydown, pointerdown, scroll
    const events = addSpy.mock.calls.map(c => c[0]);
    expect(events).toContain('click');
    expect(events).toContain('keydown');
    expect(events).toContain('pointerdown');
    expect(events).toContain('scroll');
  });

  it('removes activity event listeners on unmount', () => {
    const removeSpy = vi.spyOn(window, 'removeEventListener');
    const { unmount } = renderHook(() => useSessionTimeout(30, vi.fn(), true));
    unmount();
    const events = removeSpy.mock.calls.map(c => c[0]);
    expect(events).toContain('click');
    expect(events).toContain('keydown');
  });
});

// ─── Activity resets timer ────────────────────────────────────────────────────

describe('useSessionTimeout — activity resets inactivity', () => {
  it('user activity (click) prevents expiry', () => {
    const onExpire = vi.fn();
    renderHook(() => useSessionTimeout(1, onExpire, true)); // 1 minute

    // After 50 seconds, simulate a click (updates lastActivity)
    act(() => {
      vi.advanceTimersByTime(50_000);
      window.dispatchEvent(new MouseEvent('click'));
    });

    // Advance throttle (1s) to process the activity
    act(() => { vi.advanceTimersByTime(1_100); });

    // Now advance another 50 seconds — total 101s from start, but only 51s from last activity
    act(() => { vi.advanceTimersByTime(50_000); });

    // Should NOT have expired because activity reset the timer
    expect(onExpire).not.toHaveBeenCalled();
  });
});

// ─── Session expired message helpers ─────────────────────────────────────────

describe('Session expiry message helpers', () => {
  it('setSessionExpiredMessage stores message in sessionStorage', () => {
    setSessionExpiredMessage('Sua sessão expirou.');
    expect(sessionStorage.getItem('session_expired_reason')).toBe('Sua sessão expirou.');
  });

  it('getAndClearSessionExpiredMessage returns and clears the message', () => {
    sessionStorage.setItem('session_expired_reason', 'Expirado por inatividade.');
    const msg = getAndClearSessionExpiredMessage();
    expect(msg).toBe('Expirado por inatividade.');
    expect(sessionStorage.getItem('session_expired_reason')).toBeNull();
  });

  it('getAndClearSessionExpiredMessage returns null when not set', () => {
    const msg = getAndClearSessionExpiredMessage();
    expect(msg).toBeNull();
  });
});

// ─── Concurrent calls — onExpire only once ────────────────────────────────────

describe('useSessionTimeout — no double expiry', () => {
  it('onExpire is called exactly once per expiry event', () => {
    const onExpire = vi.fn();
    renderHook(() => useSessionTimeout(1, onExpire, true));

    // Advance 2 full check intervals (each 30s) = 60s, but inactivity is 1 minute
    // First check at 30s: not expired yet (30s < 60s)
    act(() => { vi.advanceTimersByTime(30_000); });
    expect(onExpire).not.toHaveBeenCalled();

    // Second check at 60s: elapsed >= 60s
    act(() => { vi.advanceTimersByTime(31_000); }); // 61s total
    expect(onExpire).toHaveBeenCalledTimes(1);
  });
});
