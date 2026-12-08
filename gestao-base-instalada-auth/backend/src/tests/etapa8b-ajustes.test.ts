/**
 * Ajustes depois das correções da etapa 8b: TRUST_PROXY e motivo da rejeição pela gaveta.
 */
import { parseTrustProxy } from '../config/env';
import { ApprovalController } from '../api/controllers/ApprovalController';

describe('TRUST_PROXY', () => {
  it('desligado por padrão; liga, nº de saltos ou lista de redes', () => {
    expect(parseTrustProxy(undefined)).toBe(false);
    expect(parseTrustProxy('')).toBe(false);
    expect(parseTrustProxy('false')).toBe(false);
    expect(parseTrustProxy('true')).toBe(true);
    expect(parseTrustProxy('1')).toBe(1);
    expect(parseTrustProxy('loopback, 10.0.0.0/8')).toBe('loopback, 10.0.0.0/8');
  });
});

describe('rejeição administrativa: motivo', () => {
  const run = async (body: unknown) => {
    const json = jest.fn();
    const res: any = { status: jest.fn(() => res), json, locals: {} };
    const req: any = { params: { userId: '7' }, body, user: { id: 1 }, ip: '127.0.0.1', get: () => 'jest' };
    return { req, res, json };
  };

  it('sem motivo (nem rejection_reason nem reason) → 400 no campo', async () => {
    const { req, res, json } = await run({ reason: '   ' });
    await ApprovalController.adminReject(req, res);
    expect(res.status).toHaveBeenCalledWith(400);
    expect(json.mock.calls[0][0].error.details).toEqual([{ field: 'rejection_reason', message: 'Informe o motivo da rejeição.' }]);
  });
});
