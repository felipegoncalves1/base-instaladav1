import { computeFieldChanges } from '../utils/domainEventDiff';

describe('computeFieldChanges', () => {
  it('returns no changes when values are identical', () => {
    const before = { nome: 'Impressora A', status: 'ATIVO' };
    const after = { nome: 'Impressora A', status: 'ATIVO' };
    expect(computeFieldChanges(before, after, ['nome', 'status'])).toEqual([]);
  });

  it('ignores fields not present in the update payload, even if listed', () => {
    const before = { nome: 'A', status: 'ATIVO' };
    const after = { nome: 'B' }; // status not sent at all
    const changes = computeFieldChanges(before, after, ['nome', 'status']);
    expect(changes).toEqual([{ field: 'nome', oldValue: 'A', newValue: 'B' }]);
  });

  it('does not flag a field as changed when the same value is resent', () => {
    const before = { descricao: 'Toner preto' };
    const after = { descricao: 'Toner preto' };
    expect(computeFieldChanges(before, after, ['descricao'])).toEqual([]);
  });

  it('reports only the fields that actually changed out of several sent', () => {
    const before = { a: 1, b: 2, c: 3 };
    const after = { a: 1, b: 99, c: 3 };
    expect(computeFieldChanges(before, after, ['a', 'b', 'c'])).toEqual([
      { field: 'b', oldValue: 2, newValue: 99 },
    ]);
  });

  it('treats null and undefined as equivalent (no change)', () => {
    const before = { observacao: null };
    const after = { observacao: undefined };
    expect(computeFieldChanges(before, after, ['observacao'])).toEqual([]);
  });

  it('treats null and empty string as equivalent (no change)', () => {
    const before = { observacao: null };
    const after = { observacao: '' };
    expect(computeFieldChanges(before, after, ['observacao'])).toEqual([]);
  });

  describe('numericFields — DECIMAL columns returned as strings by mysql2', () => {
    it('does not report a change when the DB string and the API number represent the same value', () => {
      const before = { valor_amortizacao: '1000.00' };
      const after = { valor_amortizacao: 1000 };
      expect(
        computeFieldChanges(before, after, ['valor_amortizacao'], { numericFields: ['valor_amortizacao'] }),
      ).toEqual([]);
    });

    it('still reports a real numeric change', () => {
      const before = { valor_amortizacao: '1000.00' };
      const after = { valor_amortizacao: 1500.5 };
      expect(
        computeFieldChanges(before, after, ['valor_amortizacao'], { numericFields: ['valor_amortizacao'] }),
      ).toEqual([{ field: 'valor_amortizacao', oldValue: '1000.00', newValue: 1500.5 }]);
    });

    it('without numericFields, the same values would be treated as a change (regression guard)', () => {
      const before = { valor_amortizacao: '1000.00' };
      const after = { valor_amortizacao: 1000 };
      expect(computeFieldChanges(before, after, ['valor_amortizacao'])).toEqual([
        { field: 'valor_amortizacao', oldValue: '1000.00', newValue: 1000 },
      ]);
    });

    it('does not coerce non-numeric-field strings, so leading-zero codes stay distinct', () => {
      const before = { codigo_terceiros: '007' };
      const after = { codigo_terceiros: '07' };
      // codigo_terceiros is intentionally NOT in numericFields — "007" and "07"
      // are different identifiers even though they're numerically equal.
      expect(computeFieldChanges(before, after, ['codigo_terceiros'])).toEqual([
        { field: 'codigo_terceiros', oldValue: '007', newValue: '07' },
      ]);
    });
  });

  describe('dateFields — DATE/DATETIME columns returned as Date objects', () => {
    it('does not report a change when a Date object and an equivalent ISO string represent the same instant', () => {
      const before = { data_nf_saida: new Date('2026-01-15T00:00:00.000Z') };
      const after = { data_nf_saida: '2026-01-15T00:00:00.000Z' };
      expect(
        computeFieldChanges(before, after, ['data_nf_saida'], { dateFields: ['data_nf_saida'] }),
      ).toEqual([]);
    });

    it('still reports a real date change', () => {
      const before = { data_nf_saida: new Date('2026-01-15T00:00:00.000Z') };
      const after = { data_nf_saida: '2026-02-20T00:00:00.000Z' };
      const changes = computeFieldChanges(before, after, ['data_nf_saida'], { dateFields: ['data_nf_saida'] });
      expect(changes).toHaveLength(1);
      expect(changes[0].field).toBe('data_nf_saida');
    });
  });
});
