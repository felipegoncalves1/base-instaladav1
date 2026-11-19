const dbChain: any = {
  insert: jest.fn().mockResolvedValue([1]),
};

jest.mock('../../src/config/db', () => {
  const fn: any = jest.fn(() => dbChain);
  return fn;
});

import { IntegracaoEscopoService } from '../../src/services/IntegracaoEscopoService';

describe('IntegracaoEscopoService.writeLog', () => {
  beforeEach(() => {
    jest.clearAllMocks();
  });

  it('masks api keys in technical summaries before persisting', async () => {
    await IntegracaoEscopoService.writeLog({
      sourceSystem: 'ERP',
      requestSummary: 'api_key=123456 itens=10',
      responseSummary: 'authorization=Bearer abc',
      errorMessage: 'token=secret',
      startedAt: new Date(),
    });

    const payload = dbChain.insert.mock.calls[0][0];
    expect(payload.request_summary).toContain('api_key=***MASKED***');
    expect(payload.response_summary).toContain('authorization=***MASKED***');
    expect(payload.error_message).toContain('token=***MASKED***');
  });
});
