import { calendarDay, computeFieldChanges } from '../utils/domainEventDiff';
import { sanitizePayload } from '../utils/sensitiveData';

describe('eventos e auditoria — datas', () => {
  it('Date não vira {} no conteúdo (vai como ISO)', () => {
    const out = sanitizePayload({ data_inicio: new Date('2026-01-31T03:00:00.000Z'), nome: 'X' }) as Record<string, unknown>;
    expect(out.data_inicio).toBe('2026-01-31T03:00:00.000Z');
  });

  it('dia de calendário: Date do driver (meia-noite −03:00) e texto "YYYY-MM-DD" dão o mesmo dia', () => {
    expect(calendarDay(new Date('2026-01-31T03:00:00.000Z'))).toBe('2026-01-31');
    expect(calendarDay('2026-01-31')).toBe('2026-01-31');
    expect(calendarDay('2026-01-31T03:00:00.000Z')).toBe('2026-01-31'); // texto com hora = instante (meia-noite em SP)
  });

  it('reenviar a mesma data não conta como alteração; mudar o dia conta', () => {
    const antes = { data_inicio: new Date('2026-01-31T03:00:00.000Z'), data_fim: new Date('2026-12-31T03:00:00.000Z') };
    expect(computeFieldChanges(antes, { data_inicio: '2026-01-31' }, ['data_inicio'], { dateFields: ['data_inicio'] })).toEqual([]);
    expect(computeFieldChanges(antes, { data_fim: '2027-01-15' }, ['data_fim'], { dateFields: ['data_fim'] }))
      .toEqual([{ field: 'data_fim', oldValue: antes.data_fim, newValue: '2027-01-15' }]);
  });
});
