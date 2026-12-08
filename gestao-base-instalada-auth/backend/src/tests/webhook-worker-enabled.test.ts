/**
 * WEBHOOK_WORKER_ENABLED com uma regra só (subida, despachante e saúde).
 */
import { isWebhookWorkerEnabled, resolveWebhookWorkerSettings } from '../config/webhookSettings';

describe('WEBHOOK_WORKER_ENABLED', () => {
  it('só "true" liga, sem diferenciar maiúsculas e espaços', () => {
    expect(isWebhookWorkerEnabled('true')).toBe(true);
    expect(isWebhookWorkerEnabled(' TRUE ')).toBe(true);
    expect(isWebhookWorkerEnabled('1')).toBe(false);
    expect(isWebhookWorkerEnabled('yes')).toBe(false);
    expect(isWebhookWorkerEnabled(undefined)).toBe(false);
  });

  it('o despachante usa a mesma regra', () => {
    expect(resolveWebhookWorkerSettings({ WEBHOOK_WORKER_ENABLED: 'True' } as any).enabled).toBe(true);
    expect(resolveWebhookWorkerSettings({ WEBHOOK_WORKER_ENABLED: '1' } as any).enabled).toBe(false);
  });
});
