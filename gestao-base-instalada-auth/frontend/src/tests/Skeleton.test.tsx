/**
 * Skeleton.test.tsx
 * Tests for all skeleton loading components
 */
import { describe, it, expect } from 'vitest';
import { render } from '@testing-library/react';
import { Skeleton, SkeletonText } from '../components/ui/Skeleton';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { SkeletonKpiCard, SkeletonProjectCard, SkeletonListCard } from '../components/ui/SkeletonCard';
import { SkeletonForm, SkeletonUserAccessCard } from '../components/ui/SkeletonForm';
import { SkeletonList } from '../components/ui/SkeletonList';
import { SkeletonKpiGrid, SkeletonTimelineEntry } from '../components/ui/SkeletonKpiGrid';

// ─── Skeleton base ────────────────────────────────────────────────────────────

describe('Skeleton — base component', () => {
  it('renders without crashing', () => {
    const { container } = render(<Skeleton />);
    expect(container.querySelector('[data-skeleton]')).toBeTruthy();
  });

  it('aria-hidden="true" — invisible to screen readers', () => {
    const { container } = render(<Skeleton />);
    expect(container.querySelector('[data-skeleton]')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('tabIndex=-1 — not focusable', () => {
    const { container } = render(<Skeleton />);
    expect(container.querySelector('[data-skeleton]')?.getAttribute('tabindex')).toBe('-1');
  });

  it('variant text → rounded class', () => {
    const { container } = render(<Skeleton variant="text" />);
    expect(container.querySelector('[data-skeleton]')?.className).toContain('rounded');
  });

  it('variant circular → rounded-full class', () => {
    const { container } = render(<Skeleton variant="circular" width={40} height={40} />);
    expect(container.querySelector('[data-skeleton]')?.className).toContain('rounded-full');
  });

  it('variant rounded → rounded-lg class', () => {
    const { container } = render(<Skeleton variant="rounded" />);
    expect(container.querySelector('[data-skeleton]')?.className).toContain('rounded-lg');
  });

  it('numeric width/height applied as px style', () => {
    const { container } = render(<Skeleton width={120} height={40} />);
    const el = container.querySelector('[data-skeleton]') as HTMLElement;
    expect(el.style.width).toBe('120px');
    expect(el.style.height).toBe('40px');
  });

  it('string width/height applied as-is', () => {
    const { container } = render(<Skeleton width="50%" height="2rem" />);
    const el = container.querySelector('[data-skeleton]') as HTMLElement;
    expect(el.style.width).toBe('50%');
    expect(el.style.height).toBe('2rem');
  });

  it('custom className applied', () => {
    const { container } = render(<Skeleton className="test-custom" />);
    expect(container.querySelector('[data-skeleton]')?.className).toContain('test-custom');
  });

  it('animation=pulse → animate-pulse class', () => {
    const { container } = render(<Skeleton animation="pulse" />);
    expect(container.querySelector('[data-skeleton]')?.className).toContain('animate-pulse');
  });

  it('animation=wave → skeleton-wave class', () => {
    const { container } = render(<Skeleton animation="wave" />);
    expect(container.querySelector('[data-skeleton]')?.className).toContain('skeleton-wave');
  });

  it('animation=none → no animation class', () => {
    const { container } = render(<Skeleton animation="none" />);
    const cls = container.querySelector('[data-skeleton]')?.className ?? '';
    expect(cls).not.toContain('animate-pulse');
    expect(cls).not.toContain('skeleton-wave');
  });
});

// ─── SkeletonText ─────────────────────────────────────────────────────────────

describe('SkeletonText', () => {
  it('renders 1 line by default', () => {
    const { container } = render(<SkeletonText />);
    expect(container.querySelectorAll('[data-skeleton]').length).toBe(1);
  });

  it('renders correct number of lines', () => {
    const { container } = render(<SkeletonText lines={4} />);
    expect(container.querySelectorAll('[data-skeleton]').length).toBe(4);
  });

  it('container is aria-hidden', () => {
    const { container } = render(<SkeletonText lines={2} />);
    expect(container.querySelector('[aria-hidden="true"]')).toBeTruthy();
  });
});

// ─── SkeletonTable ────────────────────────────────────────────────────────────

describe('SkeletonTable', () => {
  it('renders without crashing', () => {
    const { container } = render(<SkeletonTable rows={3} columns={3} />);
    expect(container.firstChild).toBeTruthy();
  });

  it('renders header row by default (bg-slate-50)', () => {
    const { container } = render(<SkeletonTable rows={3} columns={3} showHeader />);
    expect(container.querySelector('.bg-slate-50')).toBeTruthy();
  });

  it('no header when showHeader=false', () => {
    const { container } = render(<SkeletonTable rows={3} columns={3} showHeader={false} />);
    expect(container.querySelector('.bg-slate-50')).toBeNull();
  });

  it('is aria-hidden', () => {
    const { container } = render(<SkeletonTable rows={3} columns={3} />);
    expect(container.querySelector('[aria-hidden="true"]')).toBeTruthy();
  });

  it('custom className applied', () => {
    const { container } = render(<SkeletonTable rows={2} columns={2} className="custom-cls" />);
    expect((container.firstChild as HTMLElement)?.className).toContain('custom-cls');
  });

  it('renders correct number of data rows', () => {
    const { container } = render(<SkeletonTable rows={5} columns={2} showHeader={false} />);
    // divide-y container has N children divs
    const rowContainer = container.querySelector('.divide-y');
    expect(rowContainer?.children.length).toBe(5);
  });
});

// ─── SkeletonForm ─────────────────────────────────────────────────────────────

describe('SkeletonForm', () => {
  it('renders without crashing', () => {
    const { container } = render(<SkeletonForm />);
    expect(container.firstChild).toBeTruthy();
  });

  it('is aria-hidden', () => {
    const { container } = render(<SkeletonForm />);
    expect(container.querySelector('[aria-hidden="true"]')).toBeTruthy();
  });

  it('renders footer when withFooter=true', () => {
    const { container } = render(<SkeletonForm withFooter />);
    expect(container.querySelector('.border-t.border-border')).toBeTruthy();
  });

  it('no footer when withFooter=false', () => {
    const { container } = render(<SkeletonForm withFooter={false} />);
    expect(container.querySelector('.border-t.border-border')).toBeNull();
  });
});

// ─── SkeletonKpiCard ──────────────────────────────────────────────────────────

describe('SkeletonKpiCard', () => {
  it('renders without crashing', () => {
    const { container } = render(<SkeletonKpiCard />);
    expect(container.firstChild).toBeTruthy();
  });

  it('is aria-hidden', () => {
    const { container } = render(<SkeletonKpiCard />);
    expect(container.querySelector('[aria-hidden="true"]')).toBeTruthy();
  });

  it('has presentation role', () => {
    const { container } = render(<SkeletonKpiCard />);
    expect(container.querySelector('[role="presentation"]')).toBeTruthy();
  });
});

// ─── SkeletonKpiGrid ──────────────────────────────────────────────────────────

describe('SkeletonKpiGrid', () => {
  it('renders without crashing', () => {
    const { container } = render(<SkeletonKpiGrid cards={9} />);
    expect(container.firstChild).toBeTruthy();
  });

  it('is aria-hidden', () => {
    const { container } = render(<SkeletonKpiGrid />);
    expect(container.querySelector('[aria-hidden="true"]')).toBeTruthy();
  });

  it('renders cards grid + distribution + alerts sections', () => {
    const { container } = render(<SkeletonKpiGrid cards={5} />);
    // space-y-6 wrapper with 3 children: kpi grid, dist, alerts
    const wrapper = container.firstChild as HTMLElement;
    expect(wrapper?.children.length).toBe(3);
  });
});

// ─── SkeletonList ─────────────────────────────────────────────────────────────

describe('SkeletonList', () => {
  it('renders project variant without crashing', () => {
    const { container } = render(<SkeletonList variant="project" items={4} />);
    expect(container.firstChild).toBeTruthy();
  });

  it('renders card variant without crashing', () => {
    const { container } = render(<SkeletonList variant="card" items={3} />);
    expect(container.firstChild).toBeTruthy();
  });

  it('project variant renders grid container', () => {
    const { container } = render(<SkeletonList variant="project" items={4} />);
    expect((container.firstChild as HTMLElement)?.className).toContain('grid');
  });

  it('card variant renders space-y container', () => {
    const { container } = render(<SkeletonList variant="card" items={3} />);
    expect((container.firstChild as HTMLElement)?.className).toContain('space-y');
  });
});

// ─── SkeletonTimelineEntry ────────────────────────────────────────────────────

describe('SkeletonTimelineEntry', () => {
  it('renders without crashing', () => {
    const { container } = render(<SkeletonTimelineEntry />);
    expect(container.firstChild).toBeTruthy();
  });

  it('is aria-hidden', () => {
    const { container } = render(<SkeletonTimelineEntry />);
    expect(container.querySelector('[aria-hidden="true"]')).toBeTruthy();
  });

  it('has presentation role', () => {
    const { container } = render(<SkeletonTimelineEntry />);
    expect(container.querySelector('[role="presentation"]')).toBeTruthy();
  });
});

// ─── SkeletonProjectCard ──────────────────────────────────────────────────────

describe('SkeletonProjectCard', () => {
  it('renders without crashing', () => {
    const { container } = render(<SkeletonProjectCard />);
    expect(container.firstChild).toBeTruthy();
  });

  it('is aria-hidden', () => {
    const { container } = render(<SkeletonProjectCard />);
    expect(container.querySelector('[aria-hidden="true"]')).toBeTruthy();
  });
});

// ─── SkeletonUserAccessCard ───────────────────────────────────────────────────

describe('SkeletonUserAccessCard', () => {
  it('renders without crashing', () => {
    const { container } = render(<SkeletonUserAccessCard />);
    expect(container.firstChild).toBeTruthy();
  });

  it('is aria-hidden', () => {
    const { container } = render(<SkeletonUserAccessCard />);
    expect(container.querySelector('[aria-hidden="true"]')).toBeTruthy();
  });

  it('renders three info rows', () => {
    const { container } = render(<SkeletonUserAccessCard />);
    // Each info item has the bg-slate-50 class (token do tema, claro e escuro)
    const infos = container.querySelectorAll('.bg-slate-50');
    expect(infos.length).toBeGreaterThanOrEqual(3);
  });
});

// ─── SkeletonListCard ─────────────────────────────────────────────────────────

describe('SkeletonListCard', () => {
  it('renders avatar when showAvatar=true', () => {
    const { container } = render(<SkeletonListCard showAvatar />);
    // Should have 4+ skeleton elements (avatar + lines + badge)
    expect(container.querySelectorAll('[data-skeleton]').length).toBeGreaterThanOrEqual(3);
  });

  it('renders without avatar when showAvatar=false', () => {
    const { container } = render(<SkeletonListCard showAvatar={false} />);
    expect(container.firstChild).toBeTruthy();
  });
});
