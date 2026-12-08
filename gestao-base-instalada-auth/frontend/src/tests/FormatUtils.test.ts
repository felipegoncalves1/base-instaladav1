import { describe, it, expect, vi, afterEach } from 'vitest';
import { renderHook, act } from '@testing-library/react';
import {
  formatDate,
  formatDateTime,
  formatMoney,
  formatNumber,
  formatCNPJ,
  formatCPF,
  formatDocument,
  pluralize,
  toDateInputValue,
} from '../utils/format';
import { normalizeText, matchesSearch, filterBySearch, useDebouncedValue } from '../utils/search';
import {
  MOTIVO_MONITORAMENTO_LABELS,
  MOTIVO_MONITORAMENTO_OPTIONS,
  STATUS_OPERACIONAL_LABELS,
  enumLabel,
  authTypeLabel,
} from '../utils/enumLabels';

const nbsp = (s: string) => s.split(String.fromCharCode(160)).join(' ');

describe('format — datas (UX-036)', () => {
  it('data sem hora vira dd/MM/aaaa sem deslocar o dia', () => {
    expect(formatDate('2026-06-15')).toBe('15/06/2026');
  });

  it('meia-noite UTC de coluna DATE continua no mesmo dia', () => {
    expect(formatDate('2026-06-15T00:00:00.000Z')).toBe('15/06/2026');
  });

  it('data e hora em dd/MM/aaaa HH:mm', () => {
    const local = new Date(2026, 0, 2, 9, 5); // 02/01/2026 09:05 no fuso local
    expect(formatDateTime(local)).toBe('02/01/2026 09:05');
  });

  it('aceita o formato do MySQL "aaaa-MM-dd HH:mm:ss"', () => {
    expect(formatDateTime('2026-03-04 14:30:00')).toBe('04/03/2026 14:30');
  });

  it('formatDateTime de data sem hora mostra só a data', () => {
    expect(formatDateTime('2026-06-15')).toBe('15/06/2026');
  });

  it('valores vazios ou inválidos usam o substituto', () => {
    expect(formatDate(null)).toBe('—');
    expect(formatDate('')).toBe('—');
    expect(formatDate('não é data', 'N/D')).toBe('N/D');
  });

  it('toDateInputValue gera aaaa-MM-dd para <input type="date">', () => {
    expect(toDateInputValue('2026-06-15T00:00:00.000Z')).toBe('2026-06-15');
    expect(toDateInputValue(undefined)).toBe('');
  });
});

describe('format — números e documentos', () => {
  it('moeda em reais', () => {
    expect(nbsp(formatMoney(1234.56))).toBe('R$ 1.234,56');
    expect(nbsp(formatMoney('10'))).toBe('R$ 10,00');
    expect(formatMoney(null)).toBe('—');
  });

  it('número com separadores pt-BR', () => {
    expect(formatNumber(12345)).toBe('12.345');
    expect(formatNumber(1.5, { decimals: 2 })).toBe('1,50');
  });

  it('CNPJ e CPF com máscara', () => {
    expect(formatCNPJ('99888777000166')).toBe('99.888.777/0001-66');
    expect(formatCPF('12345678901')).toBe('123.456.789-01');
    expect(formatDocument('99888777000166')).toBe('99.888.777/0001-66');
    expect(formatCNPJ('123')).toBe('123');
    expect(formatCNPJ(null)).toBe('—');
  });

  it('CNPJ alfanumérico com máscara', () => {
    expect(formatCNPJ('12ABC34501DE35')).toBe('12.ABC.345/01DE-35');
    expect(formatCNPJ('12abc34501de35')).toBe('12.ABC.345/01DE-35');
  });

  it('pluralização', () => {
    expect(pluralize(1, 'item', 'itens')).toBe('1 item');
    expect(pluralize(2, 'item', 'itens')).toBe('2 itens');
  });
});

describe('search — sem acentos (UX-031)', () => {
  it('normaliza acentos, caixa e espaços', () => {
    expect(normalizeText('  São   Paulo ')).toBe('sao paulo');
  });

  it('casa "sao paulo" com "São Paulo" e "brasilia" com "Brasília"', () => {
    expect(matchesSearch('São Paulo', 'sao paulo')).toBe(true);
    expect(matchesSearch('Brasília', 'BRASILIA')).toBe(true);
    expect(matchesSearch('Recife', 'sao')).toBe(false);
    expect(matchesSearch('qualquer', '')).toBe(true);
  });

  it('filtra por vários campos e várias palavras', () => {
    const items = [
      { nome: 'Filial São Paulo', codigo: 'SP01' },
      { nome: 'Filial Brasília', codigo: 'DF01' },
    ];
    expect(filterBySearch(items, 'sp01 sao', i => [i.nome, i.codigo])).toEqual([items[0]]);
    expect(filterBySearch(items, '', i => [i.nome])).toHaveLength(2);
  });

  describe('useDebouncedValue', () => {
    afterEach(() => { vi.useRealTimers(); });

    it('só atualiza depois que o valor para de mudar', () => {
      vi.useFakeTimers();
      const { result, rerender } = renderHook(({ v }) => useDebouncedValue(v, 300), { initialProps: { v: 'a' } });
      rerender({ v: 'ab' });
      rerender({ v: 'abc' });
      act(() => { vi.advanceTimersByTime(200); });
      expect(result.current).toBe('a');
      act(() => { vi.advanceTimersByTime(150); });
      expect(result.current).toBe('abc');
    });
  });
});

describe('enumLabels (UX-035, D-14, D-16)', () => {
  it('motivo de monitoramento com USB (não UBS)', () => {
    expect(MOTIVO_MONITORAMENTO_LABELS.USB).toBe('USB');
    expect(MOTIVO_MONITORAMENTO_LABELS.REDE).toBe('Rede');
    expect(MOTIVO_MONITORAMENTO_LABELS.NAO_COMUNICAVEL).toBe('Não comunicável');
    expect(MOTIVO_MONITORAMENTO_LABELS.OUTRO).toBe('Outro');
    expect(MOTIVO_MONITORAMENTO_OPTIONS.map(o => o.value)).toEqual(['USB', 'REDE', 'NAO_COMUNICAVEL', 'OUTRO']);
  });

  it('status operacional legível', () => {
    expect(STATUS_OPERACIONAL_LABELS.BACKUP).toBe('Backup');
    expect(STATUS_OPERACIONAL_LABELS.EM_MANUTENCAO).toBe('Em manutenção');
    expect(STATUS_OPERACIONAL_LABELS.ALOCADO).toBe('Alocado');
  });

  it('tipo de login conforme o glossário', () => {
    expect(authTypeLabel('local')).toBe('Local');
    expect(authTypeLabel('ad')).toBe('Rede (AD)');
  });

  it('código sem mapeamento vira texto legível (nunca código cru)', () => {
    expect(enumLabel({}, 'EM_PROCESSO_X')).toBe('Em processo x');
    expect(enumLabel({}, null)).toBe('—');
  });
});
