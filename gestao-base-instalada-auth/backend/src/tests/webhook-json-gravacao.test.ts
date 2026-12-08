/**
 * JSON das assinaturas gravado uma vez só (a tela manda texto JSON; antes ia em dobro).
 */
import { readStoredJson, toStoredJson } from '../utils/storedJson';
import { WebhookRetryService } from '../services/WebhookRetryService';

describe('toStoredJson', () => {
  it('texto JSON da tela e objeto gravam igual (uma camada)', () => {
    expect(toStoredJson('{"X-Token":"abc"}', 'headersJson')).toBe('{"X-Token":"abc"}');
    expect(toStoredJson({ 'X-Token': 'abc' }, 'headersJson')).toBe('{"X-Token":"abc"}');
  });

  it('vazio, espaços e null → null', () => {
    expect(toStoredJson('', 'filterJson')).toBeNull();
    expect(toStoredJson('   ', 'filterJson')).toBeNull();
    expect(toStoredJson('null', 'filterJson')).toBeNull();
    expect(toStoredJson(null, 'filterJson')).toBeNull();
    expect(toStoredJson(undefined, 'filterJson')).toBeNull();
  });

  it('texto que não é JSON ou não é objeto → 400 no campo', () => {
    const noCampo = (field: string) => expect.objectContaining({ status: 400, details: [expect.objectContaining({ field })] });
    expect(() => toStoredJson('{x', 'headersJson')).toThrow(noCampo('headersJson'));
    expect(() => toStoredJson('5', 'retryStrategyJson')).toThrow(noCampo('retryStrategyJson'));
    expect(() => toStoredJson(5, 'filterJson')).toThrow(noCampo('filterJson'));
    // Lista não é objeto (a mensagem já dizia "Informe um objeto JSON.").
    expect(() => toStoredJson('[1,2]', 'headersJson')).toThrow(noCampo('headersJson'));
    expect(() => toStoredJson(['a'], 'filterJson')).toThrow(noCampo('filterJson'));
  });
});

describe('readStoredJson', () => {
  it('lê o gravado certo e o gravado em dobro pelas versões anteriores', () => {
    expect(readStoredJson('{"a":1}')).toEqual({ a: 1 });
    expect(readStoredJson(JSON.stringify('{"a":1}'))).toEqual({ a: 1 });
    expect(readStoredJson('{x')).toBeNull();
    expect(readStoredJson(null)).toBeNull();
  });

  it('estratégia de tentativas gravada em dobro passa a valer', () => {
    const emDobro = JSON.stringify(JSON.stringify({ delays: [0, 1000, 2000] }));
    const antes = Date.now();
    const quando = WebhookRetryService.nextRetryAt(1, emDobro, null).getTime();
    expect(quando - antes).toBeGreaterThanOrEqual(1000);
    expect(quando - antes).toBeLessThan(1500);
  });
});
