/**
 * OverflowSafety.test.tsx
 * Testes de segurança de overflow para componentes utilitários e páginas.
 */
import { describe, it, expect } from 'vitest';
import { render, screen } from '@testing-library/react';
import { TruncatedText } from '../components/TruncatedText';
import { MoneyValue } from '../components/MoneyValue';

// ─── TruncatedText ────────────────────────────────────────────────────────────

describe('TruncatedText — overflow safety', () => {
  it('renderiza texto curto sem truncar visualmente', () => {
    render(<TruncatedText text="Nokia" />);
    expect(screen.getByText('Nokia')).toBeInTheDocument();
  });

  it('renderiza texto muito longo sem quebrar estrutura', () => {
    const longText = 'A'.repeat(200);
    render(<TruncatedText text={longText} />);
    expect(screen.getByText(longText)).toBeInTheDocument();
  });

  it('adiciona title com valor completo quando withTitle=true', () => {
    const text = 'Razão Social Muito Longa Ltda';
    render(<TruncatedText text={text} withTitle />);
    const el = screen.getByText(text);
    expect(el.getAttribute('title')).toBe(text);
  });

  it('não adiciona title quando withTitle=false', () => {
    render(<TruncatedText text="Texto" withTitle={false} />);
    const el = screen.getByText('Texto');
    expect(el.getAttribute('title')).toBeNull();
  });

  it('aplica classes CSS de truncate (overflow ellipsis)', () => {
    render(<TruncatedText text="Texto Longo" />);
    const el = screen.getByText('Texto Longo');
    expect(el.className).toContain('overflow-hidden');
    expect(el.className).toContain('text-ellipsis');
    expect(el.className).toContain('whitespace-nowrap');
  });

  it('renderiza fallback quando texto é null', () => {
    render(<TruncatedText text={null} fallback="—" />);
    expect(screen.getByText('—')).toBeInTheDocument();
  });

  it('renderiza fallback quando texto é string vazia', () => {
    render(<TruncatedText text="" fallback="N/A" />);
    expect(screen.getByText('N/A')).toBeInTheDocument();
  });

  it('aceita className customizado', () => {
    render(<TruncatedText text="teste" className="text-red-500" />);
    const el = screen.getByText('teste');
    expect(el.className).toContain('text-red-500');
  });
});

// ─── MoneyValue ───────────────────────────────────────────────────────────────

describe('MoneyValue — overflow safety', () => {
  it('renderiza valor zero', () => {
    render(<MoneyValue value={0} />);
    expect(screen.getByText('R$ 0,00')).toBeInTheDocument();
  });

  it('renderiza valor positivo formatado em pt-BR', () => {
    render(<MoneyValue value={1234.56} />);
    expect(screen.getByText('R$ 1.234,56')).toBeInTheDocument();
  });

  it('aplica title com valor completo', () => {
    render(<MoneyValue value={50490} />);
    const el = screen.getByText('R$ 50.490,00');
    expect(el.getAttribute('title')).toBe('R$ 50.490,00');
  });

  it('aplica classe truncate para controle de overflow', () => {
    render(<MoneyValue value={999999999} />);
    const el = screen.queryByText(/R\$/);
    expect(el?.className).toContain('truncate');
  });

  it('renderiza fallback quando valor é null', () => {
    render(<MoneyValue value={null} fallback="R$ 0,00" />);
    expect(screen.getByText('R$ 0,00')).toBeInTheDocument();
  });

  it('valor muito grande tem title com valor completo', () => {
    render(<MoneyValue value={1234567890.99} />);
    const el = screen.queryByText(/R\$/);
    expect(el?.getAttribute('title')).toBeTruthy();
  });

  it('abbreviate=true mostra formato curto para milhões', () => {
    render(<MoneyValue value={1500000} abbreviate />);
    // Get the visible span (aria-label contains the full value, text content has abbrev)
    const els = screen.getAllByText(/R\$/);
    const visible = els.find(e => !e.className.includes('sr-only'));
    expect(visible?.textContent).toContain('M');
  });

  it('abbreviate=true mostra formato curto para milhares', () => {
    render(<MoneyValue value={1500} abbreviate />);
    const els = screen.getAllByText(/R\$/);
    const visible = els.find(e => !e.className.includes('sr-only'));
    expect(visible?.textContent).toContain('K');
  });

  it('abbreviate=true tem title com valor completo mesmo quando abreviado', () => {
    render(<MoneyValue value={2000000} abbreviate />);
    const els = screen.getAllByText(/R\$/);
    const withTitle = els.find(e => e.getAttribute('title'));
    expect(withTitle?.getAttribute('title')).toContain('R$');
    expect(withTitle?.getAttribute('title')).toContain('000');
  });

  it('aceita sizeClass customizado', () => {
    render(<MoneyValue value={100} sizeClass="text-2xl" />);
    const el = screen.queryByText(/R\$/);
    expect(el?.className).toContain('text-2xl');
  });
});

// ─── Estrutura de containers safe ─────────────────────────────────────────────

describe('Layout safety — estrutura dos containers', () => {
  it('TruncatedText é um elemento block (não inline)', () => {
    render(<TruncatedText text="teste" />);
    const el = screen.getByText('teste');
    expect(el.tagName.toLowerCase()).toBe('span');
    expect(el.className).toContain('block');
  });

  it('MoneyValue é block e tem font-bold', () => {
    render(<MoneyValue value={100} />);
    const el = screen.getByText('R$ 100,00');
    expect(el.className).toContain('block');
    expect(el.className).toContain('font-bold');
  });
});
