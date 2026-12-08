import { attachVersion, ConcurrencyError, resetVersionColumnCache, versionedUpdate } from '../utils/concurrency';

/** Knex falso: registra as chamadas e devolve o número de linhas afetadas. */
function fakeKnex({ hasVersion, affected = 1, version = 3 }: { hasVersion: boolean; affected?: number; version?: number }) {
  const calls: { where: unknown[]; update?: Record<string, unknown> }[] = [];
  const conn: any = (table: string) => {
    const call: { where: unknown[]; update?: Record<string, unknown> } = { where: [] };
    calls.push(call);
    const qb: any = {
      columnInfo: async () => (hasVersion ? { type: 'int' } : {}),
      where: (w: unknown) => { call.where.push(w); return qb; },
      andWhere: (col: string, val: unknown) => { call.where.push({ [col]: val }); return qb; },
      update: async (u: Record<string, unknown>) => { call.update = u; return affected; },
      first: async () => ({ version }),
    };
    void table;
    return qb;
  };
  conn.raw = (sql: string) => ({ raw: sql });
  return { conn, calls };
}

beforeEach(() => resetVersionColumnCache());

describe('versionedUpdate', () => {
  it('com a versão enviada: grava só se ainda for a atual e soma 1', async () => {
    const { conn, calls } = fakeKnex({ hasVersion: true });
    await versionedUpdate(conn, 'clientes', { id: 5 }, 3, { razao_social: 'Acme SA' });
    const update = calls[calls.length - 1];
    expect(update.where).toEqual([{ id: 5 }, { version: 3 }]);
    expect(update.update).toEqual({ razao_social: 'Acme SA', version: { raw: 'version + 1' } });
  });

  it('outra pessoa salvou antes (0 linhas): 409 CONCURRENCY_CONFLICT', async () => {
    const { conn } = fakeKnex({ hasVersion: true, affected: 0 });
    await expect(versionedUpdate(conn, 'clientes', { id: 5 }, 2, { status: 'INATIVO' })).rejects.toMatchObject({
      status: 409, code: 'CONCURRENCY_CONFLICT',
    });
    await expect(versionedUpdate(conn, 'clientes', { id: 5 }, 2, {})).rejects.toBeInstanceOf(ConcurrencyError);
  });

  it('sem versão no pedido (integração antiga): grava e soma 1, sem conferir', async () => {
    const { conn, calls } = fakeKnex({ hasVersion: true, affected: 0 });
    await versionedUpdate(conn, 'ativos', { id: 1 }, undefined, { descricao: 'x' });
    expect(calls[calls.length - 1].where).toEqual([{ id: 1 }]);
  });

  it('sem a coluna (migração pendente): grava como antes', async () => {
    const { conn, calls } = fakeKnex({ hasVersion: false });
    await versionedUpdate(conn, 'filiais', { id: 2 }, 7, { nome: 'Filial' });
    expect(calls[calls.length - 1].update).toEqual({ nome: 'Filial' });
  });
});

describe('attachVersion', () => {
  it('acrescenta a versão atual ao registro lido', async () => {
    const { conn } = fakeKnex({ hasVersion: true, version: 4 });
    expect(await attachVersion(conn, 'projetos', { id: 9, nome: 'P' })).toEqual({ id: 9, nome: 'P', version: 4 });
  });

  it('sem a coluna, devolve o registro como veio', async () => {
    const { conn } = fakeKnex({ hasVersion: false });
    expect(await attachVersion(conn, 'projetos', { id: 9 })).toEqual({ id: 9 });
  });
});
