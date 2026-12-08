/**
 * Personalização da conta — preferências de interface (posição do menu, tema, cor do menu).
 * Testes sem banco: o knex é substituído por uma cadeia simulada.
 */

const chain: any = {
  where: jest.fn().mockReturnThis(),
  first: jest.fn(),
  insert: jest.fn().mockReturnThis(),
  onConflict: jest.fn().mockReturnThis(),
  merge: jest.fn(),
};

jest.mock('../config/db', () => {
  const fn = jest.fn(() => chain);
  (fn as any).fn = { now: jest.fn(() => 'NOW()') };
  return fn;
});

jest.mock('../services/AuditService', () => ({
  AuditService: { log: jest.fn().mockResolvedValue(undefined) },
}));

import {
  DEFAULT_PREFERENCES,
  parsePreferencesChange,
  PreferencesError,
  toPreferences,
  UserPreferencesService,
} from '../services/UserPreferencesService';
import { AuditService } from '../services/AuditService';

const missingTable = Object.assign(new Error("Table 'user_preferences' doesn't exist"), { code: 'ER_NO_SUCH_TABLE', errno: 1146 });

beforeEach(() => {
  jest.clearAllMocks();
  chain.where.mockReturnThis();
  chain.insert.mockReturnThis();
  chain.onConflict.mockReturnThis();
});

describe('parsePreferencesChange', () => {
  it('aceita só os campos informados', () => {
    expect(parsePreferencesChange({ menuLayout: 'top' })).toEqual({ menuLayout: 'top' });
    expect(parsePreferencesChange({ theme: 'system', menuColor: 'grafite' })).toEqual({ theme: 'system', menuColor: 'grafite' });
  });

  it('recusa valores fora da lista, com a mensagem do campo', () => {
    expect(() => parsePreferencesChange({ menuLayout: 'bottom' })).toThrow(/Posição do menu inválida/);
    expect(() => parsePreferencesChange({ theme: 'blue' })).toThrow(/Tema inválido/);
    expect(() => parsePreferencesChange({ menuColor: '#ff0000' })).toThrow(/Cor do menu inválida/);
  });

  it('recusa campo desconhecido (não grava nada que não seja preferência)', () => {
    try {
      parsePreferencesChange({ theme: 'dark', userId: 99 });
      throw new Error('deveria falhar');
    } catch (err) {
      expect(err).toBeInstanceOf(PreferencesError);
      expect((err as PreferencesError).status).toBe(400);
      expect((err as PreferencesError).message).toMatch(/Campo não reconhecido: userId/);
    }
  });

  it('exige ao menos uma preferência', () => {
    expect(() => parsePreferencesChange({})).toThrow(/ao menos uma preferência/);
    expect(() => parsePreferencesChange(undefined)).toThrow(/ao menos uma preferência/);
  });
});

describe('toPreferences', () => {
  it('sem linha: o padrão (menu lateral, tema claro, verde)', () => {
    expect(toPreferences(undefined)).toEqual({ menuLayout: 'side', theme: 'light', menuColor: 'verde' });
  });

  it('valor desconhecido volta ao padrão só naquele campo', () => {
    expect(toPreferences({ menu_layout: 'top', theme: 'sepia', menu_color: 'azul' })).toEqual({
      menuLayout: 'top', theme: 'light', menuColor: 'azul',
    });
  });
});

describe('UserPreferencesService.get', () => {
  it('lê a linha da conta', async () => {
    chain.first.mockResolvedValueOnce({ menu_layout: 'top', theme: 'dark', menu_color: 'petroleo' });
    await expect(UserPreferencesService.get(7)).resolves.toEqual({ menuLayout: 'top', theme: 'dark', menuColor: 'petroleo' });
    expect(chain.where).toHaveBeenCalledWith({ user_id: 7 });
  });

  it('sem a tabela (migração pendente) devolve o padrão — o /auth/me não quebra', async () => {
    chain.first.mockRejectedValueOnce(missingTable);
    await expect(UserPreferencesService.get(7)).resolves.toEqual(DEFAULT_PREFERENCES);
  });

  it('outros erros de banco sobem', async () => {
    chain.first.mockRejectedValueOnce(new Error('conexão recusada'));
    await expect(UserPreferencesService.get(7)).rejects.toThrow('conexão recusada');
  });
});

describe('UserPreferencesService.update', () => {
  it('mescla com o atual, grava e registra na auditoria', async () => {
    chain.first.mockResolvedValueOnce({ menu_layout: 'side', theme: 'light', menu_color: 'verde' });
    chain.merge.mockResolvedValueOnce(undefined);

    const result = await UserPreferencesService.update(7, { theme: 'dark' }, { ip: '10.0.0.1', userAgent: 'jest' });

    expect(result).toEqual({ menuLayout: 'side', theme: 'dark', menuColor: 'verde' });
    expect(chain.insert).toHaveBeenCalledWith({ user_id: 7, menu_layout: 'side', theme: 'dark', menu_color: 'verde' });
    expect(chain.onConflict).toHaveBeenCalledWith('user_id');
    expect(AuditService.log).toHaveBeenCalledWith(expect.objectContaining({
      actorUserId: 7,
      targetUserId: 7,
      action: 'preferencias_interface_atualizadas',
      oldValues: { menuLayout: 'side', theme: 'light', menuColor: 'verde' },
      newValues: { menuLayout: 'side', theme: 'dark', menuColor: 'verde' },
    }));
  });

  it('sem a tabela: erro 503 com mensagem para a pessoa usuária', async () => {
    chain.first.mockRejectedValueOnce(missingTable);
    chain.merge.mockRejectedValueOnce(missingTable);

    await expect(UserPreferencesService.update(7, { menuLayout: 'top' })).rejects.toMatchObject({
      status: 503,
      message: expect.stringMatching(/atualização do banco de dados está pendente/),
    });
    expect(AuditService.log).not.toHaveBeenCalled();
  });
});
