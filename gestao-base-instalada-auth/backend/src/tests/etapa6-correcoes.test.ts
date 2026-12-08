/**
 * Correções no Node apontadas na etapa 6 da migração para .NET.
 */
import { cicloCodigoYear, todaySaoPaulo } from '../utils/saoPauloTime';
import { validarDadosEncerramento } from '../services/CicloLoteService';
import { validateFavoritePayload, type FavoritePayload } from '../services/FavoritesService';

describe('ano do código do ciclo e data do cancelamento em São Paulo', () => {
  it('31/12 às 22h em São Paulo (01/01 UTC) ainda é o ano corrente', () => {
    const instante = new Date('2027-01-01T01:00:00Z');
    expect(cicloCodigoYear(instante)).toBe(2026);
    expect(todaySaoPaulo(instante)).toBe('2026-12-31');
  });
});

describe('encerramento em lote: limite do motivo', () => {
  it('motivo acima de 500 caracteres responde 400 no campo, antes de tentar os ciclos', () => {
    expect(() => validarDadosEncerramento({ statusFinal: 'INATIVO', motivoEncerramento: 'x'.repeat(501) }))
      .toThrow(expect.objectContaining({ status: 400, field: 'motivoEncerramento' }));
  });

  it('500 caracteres (depois de aparar) passa', () => {
    const r = validarDadosEncerramento({ statusFinal: 'INATIVO', motivoEncerramento: `  ${'x'.repeat(500)}  ` });
    expect(r.motivoEncerramento).toHaveLength(500);
  });
});

describe('favoritos: validação antes de gravar', () => {
  const base: FavoritePayload = { type: 'MENU', key: 'ativos', label: 'Ativos', route: '/ativos', moduleName: 'ativos', icon: 'hard-drive', sortOrder: 0 };

  it('payload válido passa', () => {
    expect(() => validateFavoritePayload(base)).not.toThrow();
  });

  it('tipo fora da lista → 400 no campo type (antes era 500 do banco)', () => {
    expect(() => validateFavoritePayload({ ...base, type: 'OUTRO' as any }))
      .toThrow(expect.objectContaining({ status: 400, field: 'type' }));
  });

  it('texto acima do tamanho da coluna → 400 no campo', () => {
    expect(() => validateFavoritePayload({ ...base, label: 'x'.repeat(201) }))
      .toThrow(expect.objectContaining({ status: 400, field: 'label' }));
    expect(() => validateFavoritePayload({ ...base, route: 'x'.repeat(501) }))
      .toThrow(expect.objectContaining({ status: 400, field: 'route' }));
  });

  it('sortOrder não inteiro → 400', () => {
    expect(() => validateFavoritePayload({ ...base, sortOrder: 1.5 }))
      .toThrow(expect.objectContaining({ status: 400, field: 'sortOrder' }));
  });
});
