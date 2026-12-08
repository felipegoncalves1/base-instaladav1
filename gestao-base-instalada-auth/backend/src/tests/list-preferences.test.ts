import { nameKey, parseKey, parseSavedFilterInput, parseTablePreference } from '../services/ListPreferencesService';
import { PreferencesError } from '../services/UserPreferencesService';

describe('preferências de tabela — validação', () => {
  it('aceita colunas ocultas e densidade; remove repetidas', () => {
    expect(parseTablePreference({ hiddenColumns: ['cnpj', 'cnpj', 'status'], density: 'compact' }))
      .toEqual({ hiddenColumns: ['cnpj', 'status'], density: 'compact' });
  });

  it('densidade ausente = confortável', () => {
    expect(parseTablePreference({ hiddenColumns: [] }).density).toBe('comfortable');
  });

  it('recusa lista inválida e densidade desconhecida, apontando o campo', () => {
    expect(() => parseTablePreference({ hiddenColumns: 'cnpj' })).toThrow(PreferencesError);
    try {
      parseTablePreference({ hiddenColumns: [], density: 'mini' });
    } catch (err) {
      expect((err as PreferencesError).details).toEqual([{ field: 'density', message: expect.any(String) }]);
    }
  });

  it('chave de tabela/tela: minúsculas, números e hífen', () => {
    expect(parseKey('base-instalada-geral', 'screen')).toBe('base-instalada-geral');
    expect(() => parseKey('../x', 'screen')).toThrow(PreferencesError);
    expect(() => parseKey('Ativos', 'screen')).toThrow(PreferencesError);
  });
});

describe('filtros salvos — validação', () => {
  it('nome obrigatório, até 60, espaços normalizados; consulta sem "?"', () => {
    expect(parseSavedFilterInput({ name: '  Pendentes   SP ', query: '?status=PENDENTE' }))
      .toEqual({ name: 'Pendentes SP', query: 'status=PENDENTE' });
    expect(() => parseSavedFilterInput({ name: ' ', query: '' })).toThrow('Informe o nome do filtro.');
    expect(() => parseSavedFilterInput({ name: 'x'.repeat(61), query: '' })).toThrow(/60 caracteres/);
  });

  it('atualização parcial só valida o que veio', () => {
    expect(parseSavedFilterInput({ isDefault: true }, true)).toEqual({ isDefault: true });
  });

  it('nome comparável ignora acento e caixa (unicidade por tela)', () => {
    expect(nameKey('Situação  Ativa')).toBe(nameKey('situacao ativa'));
  });
});
