/**
 * Troca de senha (voluntária e obrigatória no primeiro acesso) — testes sem banco.
 * O knex é substituído por uma cadeia simulada por tabela; bcrypt é o real.
 */
import bcrypt from 'bcrypt';

const mockFirst = jest.fn();
const mockUpdate = jest.fn();
const mockDel = jest.fn();
const mockInsert = jest.fn();

jest.mock('../config/db', () => {
  const make = (table: string) => {
    const chain: any = {};
    chain.where = jest.fn(() => chain);
    chain.andWhere = jest.fn(() => chain);
    chain.orderBy = jest.fn(() => chain);
    chain.first = jest.fn(() => mockFirst(table));
    chain.update = jest.fn((payload: unknown) => mockUpdate(table, payload));
    chain.del = jest.fn(() => mockDel(table));
    chain.insert = jest.fn((payload: unknown) => mockInsert(table, payload));
    return chain;
  };
  const fn: any = jest.fn((table: string) => make(table));
  fn.transaction = jest.fn(async (cb: (trx: unknown) => unknown) => cb(fn));
  return fn;
});

jest.mock('../config/env', () => ({
  env: { jwt: { secret: 'segredo-teste', refreshSecret: 'segredo-refresh-teste', expiresIn: '15m', refreshExpiresIn: '7d' } },
}));

jest.mock('../services/LdapService', () => ({ LdapService: { authenticateAdUser: jest.fn() } }));

jest.mock('../services/AuditService', () => ({
  AuditService: { log: jest.fn().mockResolvedValue(undefined) },
}));

import {
  AD_PASSWORD_MESSAGE,
  checkPasswordPolicy,
  PasswordChangeService,
  STRONG_PASSWORD_POLICY,
} from '../services/PasswordChangeService';
import { AuthService } from '../services/AuthService';
import { AuditService } from '../services/AuditService';
import { AuthController } from '../api/controllers/AuthController';

const CURRENT = 'Provisoria@1';
const NEXT = 'Nova#Senha2026';
const CURRENT_HASH = bcrypt.hashSync(CURRENT, 4);
const BASIC = { ...STRONG_PASSWORD_POLICY, strong: false };

const localUser = (extra: Record<string, unknown> = {}) => ({
  id: 7,
  name: 'Ana Souza',
  email: 'ana@empresa.com',
  login: 'ana.souza',
  auth_type: 'local',
  status: 'ATIVO',
  password_hash: CURRENT_HASH,
  must_change_password: 0,
  ...extra,
});

const missingColumn = Object.assign(new Error("Unknown column 'must_change_password'"), { code: 'ER_BAD_FIELD_ERROR', errno: 1054 });

/** Nenhuma chamada de auditoria pode carregar senha (nem o hash). */
function expectAuditWithoutSecrets(...secrets: string[]) {
  const serialized = JSON.stringify((AuditService.log as jest.Mock).mock.calls);
  for (const secret of secrets) expect(serialized).not.toContain(secret);
}

beforeEach(() => {
  jest.clearAllMocks();
  mockFirst.mockResolvedValue(undefined); // system_configs sem linha = política forte
  mockUpdate.mockResolvedValue(1);
  mockDel.mockResolvedValue(2);
  mockInsert.mockResolvedValue([99]);
});

describe('checkPasswordPolicy', () => {
  it('política forte: lista tudo o que falta, em português', () => {
    const message = checkPasswordPolicy('abc', STRONG_PASSWORD_POLICY);
    expect(message).toBe('A nova senha precisa ter pelo menos 8 caracteres, uma letra maiúscula, um número e um caractere especial (ex.: ! @ # $ %).');
  });

  it('política forte: aceita senha completa, inclusive com acento e outros símbolos', () => {
    expect(checkPasswordPolicy(NEXT, STRONG_PASSWORD_POLICY)).toBeNull();
    expect(checkPasswordPolicy('Nova_Senha1', STRONG_PASSWORD_POLICY)).toBeNull();
    expect(checkPasswordPolicy('Ação#2026x', STRONG_PASSWORD_POLICY)).toBeNull();
  });

  it('política básica (senha forte desligada): 8 caracteres com letra e número', () => {
    expect(checkPasswordPolicy('abcdefgh', BASIC)).toBe('A nova senha precisa ter um número.');
    expect(checkPasswordPolicy('12345678', BASIC)).toBe('A nova senha precisa ter uma letra.');
    expect(checkPasswordPolicy('abcdefg1', BASIC)).toBeNull();
  });

  it('recusa senha longa demais (limite do bcrypt)', () => {
    expect(checkPasswordPolicy(`Aa1@${'x'.repeat(70)}`, STRONG_PASSWORD_POLICY)).toBe('A nova senha pode ter no máximo 64 caracteres.');
  });
});

describe('PasswordChangeService.getPolicy', () => {
  it('segue Configurações → Segurança (ENFORCE_STRONG_PASSWORD)', async () => {
    mockFirst.mockResolvedValueOnce({ config_key: 'ENFORCE_STRONG_PASSWORD', config_value: 'false' });
    await expect(PasswordChangeService.getPolicy()).resolves.toEqual({ strong: false, minLength: 8, maxLength: 64 });
  });

  it('sem a configuração ou com erro de leitura: a política forte (padrão)', async () => {
    await expect(PasswordChangeService.getPolicy()).resolves.toMatchObject({ strong: true });
    mockFirst.mockRejectedValueOnce(new Error('conexão recusada'));
    await expect(PasswordChangeService.getPolicy()).resolves.toMatchObject({ strong: true });
  });
});

describe('PasswordChangeService.changePassword', () => {
  const ctx = { origin: 'voluntaria' as const, ip: '10.0.0.1', userAgent: 'jest' };

  it('conta de rede (AD): recusa com mensagem clara, audita e não grava', async () => {
    const adUser = localUser({ auth_type: 'ad', password_hash: null });
    await expect(
      PasswordChangeService.changePassword(adUser, { currentPassword: CURRENT, newPassword: NEXT }, ctx),
    ).rejects.toMatchObject({ status: 403, code: 'PASSWORD_CHANGE_NOT_ALLOWED', message: AD_PASSWORD_MESSAGE });
    expect(mockUpdate).not.toHaveBeenCalled();
    expect(AuditService.log).toHaveBeenCalledWith(expect.objectContaining({ action: 'troca_senha_recusada', result: 'ERROR' }));
    expectAuditWithoutSecrets(CURRENT, NEXT);
  });

  it('campos vazios: erro em cada campo', async () => {
    await expect(PasswordChangeService.changePassword(localUser(), { currentPassword: '', newPassword: undefined }, ctx))
      .rejects.toMatchObject({
        status: 400,
        details: [
          { field: 'currentPassword', message: 'Informe a senha atual.' },
          { field: 'newPassword', message: 'Informe a nova senha.' },
        ],
      });
  });

  it('senha atual errada: erro no campo, 400 (não 401), auditoria sem senha', async () => {
    await expect(
      PasswordChangeService.changePassword(localUser(), { currentPassword: 'Errada@123', newPassword: NEXT }, ctx),
    ).rejects.toMatchObject({
      status: 400,
      code: 'CURRENT_PASSWORD_INVALID',
      details: [{ field: 'currentPassword', message: 'A senha atual está incorreta.' }],
    });
    expect(mockUpdate).not.toHaveBeenCalled();
    expect(AuditService.log).toHaveBeenCalledWith(expect.objectContaining({ action: 'troca_senha_falha', result: 'ERROR', targetUserId: 7 }));
    expectAuditWithoutSecrets('Errada@123', NEXT, CURRENT_HASH);
  });

  it('senha atual errada e nova fora da política: os dois campos de uma vez', async () => {
    await expect(
      PasswordChangeService.changePassword(localUser(), { currentPassword: 'Errada@123', newPassword: 'curta' }, ctx),
    ).rejects.toMatchObject({
      code: 'VALIDATION_ERROR',
      details: [
        { field: 'currentPassword', message: 'A senha atual está incorreta.' },
        { field: 'newPassword', message: expect.stringMatching(/^A nova senha precisa ter pelo menos 8 caracteres/) },
      ],
    });
  });

  it('nova senha fora da política: erro no campo da nova senha', async () => {
    await expect(
      PasswordChangeService.changePassword(localUser(), { currentPassword: CURRENT, newPassword: 'semnumero' }, ctx),
    ).rejects.toMatchObject({ status: 400, code: 'PASSWORD_POLICY', details: [{ field: 'newPassword' }] });
    expect(mockUpdate).not.toHaveBeenCalled();
  });

  it('nova senha igual à atual: recusa', async () => {
    await expect(
      PasswordChangeService.changePassword(localUser(), { currentPassword: CURRENT, newPassword: CURRENT }, ctx),
    ).rejects.toMatchObject({
      code: 'PASSWORD_REUSED',
      details: [{ field: 'newPassword', message: 'A nova senha deve ser diferente da atual.' }],
    });
  });

  it('sucesso: grava o hash (nunca a senha), zera a troca obrigatória, encerra as sessões e audita sem senha', async () => {
    const result = await PasswordChangeService.changePassword(
      localUser({ must_change_password: 1 }),
      { currentPassword: CURRENT, newPassword: NEXT },
      ctx,
    );

    expect(result).toEqual({ revokedSessions: 2 });
    const [table, payload] = mockUpdate.mock.calls[0];
    expect(table).toBe('users');
    expect(payload.must_change_password).toBe(false);
    expect(payload.password_hash).not.toBe(NEXT);
    expect(bcrypt.compareSync(NEXT, payload.password_hash)).toBe(true);
    expect(mockDel).toHaveBeenCalledWith('refresh_tokens');
    expect(AuditService.log).toHaveBeenCalledWith(expect.objectContaining({
      action: 'troca_senha',
      result: 'SUCCESS',
      newValues: { origem: 'voluntaria', troca_obrigatoria: true, sessoes_encerradas: 2 },
    }));
    expectAuditWithoutSecrets(CURRENT, NEXT, payload.password_hash, CURRENT_HASH);
  });

  it('sem a coluna must_change_password (migração pendente): grava só a senha', async () => {
    mockUpdate.mockRejectedValueOnce(missingColumn).mockResolvedValueOnce(1);
    await PasswordChangeService.changePassword(localUser(), { currentPassword: CURRENT, newPassword: NEXT }, ctx);
    expect(mockUpdate).toHaveBeenCalledTimes(2);
    expect(Object.keys(mockUpdate.mock.calls[1][1])).toEqual(['password_hash']);
  });
});

describe('PasswordChangeService.markMustChangePassword', () => {
  it('marca a conta', async () => {
    await expect(PasswordChangeService.markMustChangePassword(7)).resolves.toBe(true);
    expect(mockUpdate).toHaveBeenCalledWith('users', { must_change_password: true });
  });

  it('sem a coluna: não marca e não quebra o cadastro', async () => {
    const warn = jest.spyOn(console, 'warn').mockImplementation(() => undefined);
    mockUpdate.mockRejectedValueOnce(missingColumn);
    await expect(PasswordChangeService.markMustChangePassword(7)).resolves.toBe(false);
    warn.mockRestore();
  });

  it('outros erros de banco sobem', async () => {
    mockUpdate.mockRejectedValueOnce(new Error('conexão recusada'));
    await expect(PasswordChangeService.markMustChangePassword(7)).rejects.toThrow('conexão recusada');
  });
});

describe('AuthService — login e fluxos de troca', () => {
  const usersReturn = (user: unknown) =>
    mockFirst.mockImplementation((table: string) => Promise.resolve(table === 'users' ? user : undefined));

  it('login com senha provisória: não abre sessão e sinaliza PASSWORD_CHANGE_REQUIRED', async () => {
    usersReturn(localUser({ must_change_password: 1 }));
    const error = await AuthService.login('ana.souza', CURRENT).catch((err) => err);
    expect(AuthService.isPasswordChangeRequired(error)).toBe(true);
    expect(error.message).toMatch(/defina uma nova senha/i);
    expect(mockInsert).not.toHaveBeenCalledWith('refresh_tokens', expect.anything());
    expect(AuditService.log).toHaveBeenCalledWith(expect.objectContaining({ action: 'login_troca_senha_obrigatoria' }));
  });

  it('login com senha provisória errada: credenciais inválidas (não revela a troca)', async () => {
    usersReturn(localUser({ must_change_password: 1 }));
    const error = await AuthService.login('ana.souza', 'Errada@123').catch((err) => err);
    expect(AuthService.isPasswordChangeRequired(error)).toBe(false);
    expect(error.message).toBe('Credenciais inválidas.');
  });

  it('login sem a coluna (migração pendente): segue normal', async () => {
    const { must_change_password: _omit, ...withoutColumn } = localUser();
    usersReturn(withoutColumn);
    const session = await AuthService.login('ana.souza', CURRENT);
    expect(session.accessToken).toEqual(expect.any(String));
    expect(mockInsert).toHaveBeenCalledWith('refresh_tokens', expect.objectContaining({ user_id: 7 }));
  });

  it('troca voluntária: encerra as sessões e devolve um par novo de tokens', async () => {
    usersReturn(localUser());
    const result = await AuthService.changeOwnPassword(7, { currentPassword: CURRENT, newPassword: NEXT }, '10.0.0.1', 'jest');
    expect(result).toMatchObject({ accessToken: expect.any(String), refreshToken: expect.any(String), revokedSessions: 2 });
    expect(mockDel).toHaveBeenCalledWith('refresh_tokens');
    expect(mockInsert).toHaveBeenCalledWith('refresh_tokens', expect.objectContaining({ user_id: 7 }));
  });

  it('troca obrigatória: grava a nova senha e já devolve a sessão', async () => {
    usersReturn(localUser({ must_change_password: 1 }));
    const session = await AuthService.completeRequiredPasswordChange('ana.souza', { currentPassword: CURRENT, newPassword: NEXT });
    expect(session).toMatchObject({ accessToken: expect.any(String), refreshToken: expect.any(String), user: { id: 7, login: 'ana.souza' } });
    expect(mockUpdate).toHaveBeenCalledWith('users', expect.objectContaining({ must_change_password: false }));
    expect(AuditService.log).toHaveBeenCalledWith(expect.objectContaining({
      action: 'troca_senha',
      newValues: expect.objectContaining({ origem: 'primeiro_acesso' }),
    }));
    expectAuditWithoutSecrets(CURRENT, NEXT);
  });

  it('troca obrigatória em conta não marcada: confere a senha e responde 409 (sem gravar)', async () => {
    usersReturn(localUser({ must_change_password: 0 }));
    await expect(
      AuthService.completeRequiredPasswordChange('ana.souza', { currentPassword: CURRENT, newPassword: NEXT }),
    ).rejects.toMatchObject({ status: 409, code: 'PASSWORD_CHANGE_NOT_REQUIRED' });
    await expect(
      AuthService.completeRequiredPasswordChange('ana.souza', { currentPassword: 'Errada@123', newPassword: NEXT }),
    ).rejects.toMatchObject({ status: 400, code: 'INVALID_CREDENTIALS' });
    expect(mockUpdate).not.toHaveBeenCalled();
  });

  it('troca obrigatória para conta de rede (AD): recusa com a mensagem do AD', async () => {
    usersReturn(localUser({ auth_type: 'ad', password_hash: null }));
    await expect(
      AuthService.completeRequiredPasswordChange('ana.souza', { currentPassword: CURRENT, newPassword: NEXT }),
    ).rejects.toMatchObject({ status: 403, message: AD_PASSWORD_MESSAGE });
  });
});

describe('AuthController — contrato HTTP', () => {
  const usersReturn = (user: unknown) =>
    mockFirst.mockImplementation((table: string) => Promise.resolve(table === 'users' ? user : undefined));

  const mockRes = () => {
    const res: any = { locals: {} };
    res.status = jest.fn(() => res);
    res.json = jest.fn(() => res);
    return res;
  };
  const request = (body: unknown, user?: unknown) =>
    ({ body, user, ip: '10.0.0.1', headers: {}, get: () => 'jest' }) as any;

  it('POST /auth/login com senha provisória → 409 PASSWORD_CHANGE_REQUIRED com a política e sem tokens', async () => {
    usersReturn(localUser({ must_change_password: 1 }));
    const res = mockRes();
    await AuthController.login(request({ login: 'ana.souza', password: CURRENT }), res);

    expect(res.status).toHaveBeenCalledWith(409);
    const body = res.json.mock.calls[0][0];
    expect(body).toMatchObject({
      success: false,
      error: {
        code: 'PASSWORD_CHANGE_REQUIRED',
        details: [{ code: 'PASSWORD_CHANGE_REQUIRED', passwordPolicy: { strong: true, minLength: 8, maxLength: 64 } }],
      },
    });
    expect(JSON.stringify(body)).not.toMatch(/accessToken|refreshToken/);
  });

  it('PUT /auth/me/password com senha atual errada → 400 com o erro no campo', async () => {
    usersReturn(localUser());
    const res = mockRes();
    await AuthController.changeOwnPassword(request({ currentPassword: 'Errada@123', newPassword: NEXT }, { id: 7 }), res);

    expect(res.status).toHaveBeenCalledWith(400);
    expect(res.json.mock.calls[0][0]).toMatchObject({
      success: false,
      error: { code: 'CURRENT_PASSWORD_INVALID', details: [{ field: 'currentPassword', message: 'A senha atual está incorreta.' }] },
    });
  });

  it('PUT /auth/me/password de conta de rede (AD) → 403 com a mensagem do AD', async () => {
    usersReturn(localUser({ auth_type: 'ad', password_hash: null }));
    const res = mockRes();
    await AuthController.changeOwnPassword(request({ currentPassword: 'x', newPassword: NEXT }, { id: 7 }), res);

    expect(res.status).toHaveBeenCalledWith(403);
    expect(res.json.mock.calls[0][0]).toMatchObject({ error: { code: 'PASSWORD_CHANGE_NOT_ALLOWED', message: AD_PASSWORD_MESSAGE } });
  });

  it('PUT /auth/me/password com sucesso → 200 com o par novo de tokens', async () => {
    usersReturn(localUser());
    const res = mockRes();
    await AuthController.changeOwnPassword(request({ currentPassword: CURRENT, newPassword: NEXT }, { id: 7 }), res);

    expect(res.status).toHaveBeenCalledWith(200);
    expect(res.json.mock.calls[0][0]).toMatchObject({
      success: true,
      data: { accessToken: expect.any(String), refreshToken: expect.any(String), expiresIn: 900 },
    });
  });
});
