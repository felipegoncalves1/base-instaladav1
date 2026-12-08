import { assertSafeTargetUrl } from '../utils/ssrfGuard';

// Política de destino lida do ambiente a cada chamada: cada teste ajusta o que precisa.
const POLICY_VARS = ['WEBHOOK_ALLOW_PRIVATE_TARGETS', 'WEBHOOK_ALLOWED_TARGET_NETWORKS'] as const;

beforeEach(() => {
  for (const key of POLICY_VARS) delete process.env[key];
});

afterAll(() => {
  for (const key of POLICY_VARS) delete process.env[key];
});

describe('assertSafeTargetUrl', () => {
  describe('protocol validation', () => {
    it('rejects malformed URL', async () => {
      await expect(assertSafeTargetUrl('not-a-url')).rejects.toThrow('URL de destino inválida');
    });

    it('rejects ftp:// protocol', async () => {
      await expect(assertSafeTargetUrl('ftp://example.com/x')).rejects.toThrow('http:// ou https://');
    });

    it('accepts https:// with a public literal IP', async () => {
      await expect(assertSafeTargetUrl('https://93.184.216.34/webhook')).resolves.toBeUndefined();
    });
  });

  describe('literal IP addresses', () => {
    it('blocks link-local / cloud metadata (169.254.169.254)', async () => {
      await expect(assertSafeTargetUrl('http://169.254.169.254/latest/meta-data')).rejects.toThrow('não permitido');
    });

    it('blocks 0.0.0.0', async () => {
      await expect(assertSafeTargetUrl('http://0.0.0.0/x')).rejects.toThrow('não permitido');
    });

    it('blocks multicast (224.0.0.1)', async () => {
      await expect(assertSafeTargetUrl('http://224.0.0.1/x')).rejects.toThrow('não permitido');
    });

    it('blocks IPv6 link-local (fe80::1)', async () => {
      await expect(assertSafeTargetUrl('http://[fe80::1]/x')).rejects.toThrow('não permitido');
    });

    it('blocks IPv4-mapped IPv6 metadata address', async () => {
      await expect(assertSafeTargetUrl('http://[::ffff:169.254.169.254]/x')).rejects.toThrow('não permitido');
    });

    it('blocks loopback (127.0.0.1) by default — etapa 9b, item 1 (antes liberado)', async () => {
      await expect(assertSafeTargetUrl('http://127.0.0.1:4000/webhook/test')).rejects.toThrow('interno não permitido');
    });

    it('blocks private RFC1918 addresses by default', async () => {
      await expect(assertSafeTargetUrl('http://10.10.10.166:3000/webhook')).rejects.toThrow('interno não permitido');
      await expect(assertSafeTargetUrl('http://192.168.1.50/webhook')).rejects.toThrow('interno não permitido');
    });

    it('WEBHOOK_ALLOW_PRIVATE_TARGETS=true allows loopback and RFC1918 (dev/homologação)', async () => {
      process.env.WEBHOOK_ALLOW_PRIVATE_TARGETS = 'true';
      await expect(assertSafeTargetUrl('http://127.0.0.1:4000/webhook/test')).resolves.toBeUndefined();
      await expect(assertSafeTargetUrl('http://10.10.10.166:3000/webhook')).resolves.toBeUndefined();
      await expect(assertSafeTargetUrl('http://192.168.1.50/webhook')).resolves.toBeUndefined();
    });

    it('WEBHOOK_ALLOWED_TARGET_NETWORKS allows only the listed internal networks', async () => {
      process.env.WEBHOOK_ALLOWED_TARGET_NETWORKS = '10.10.10.0/24';
      await expect(assertSafeTargetUrl('http://10.10.10.166:3000/webhook')).resolves.toBeUndefined();
      await expect(assertSafeTargetUrl('http://192.168.1.50/webhook')).rejects.toThrow('interno não permitido');
    });
  });

  describe('DNS-resolved hostnames', () => {
    it('blocks localhost by default; allowed with WEBHOOK_ALLOW_PRIVATE_TARGETS=true (e.g. "Middleware Local")', async () => {
      await expect(assertSafeTargetUrl('http://localhost:3002/api/v1/inbound/base-instalada/events')).rejects.toThrow('interno não permitido');
      process.env.WEBHOOK_ALLOW_PRIVATE_TARGETS = 'true';
      await expect(assertSafeTargetUrl('http://localhost:3002/api/v1/inbound/base-instalada/events')).resolves.toBeUndefined();
    });

    it('does not block on unresolvable hostname (treated as a network-error concern, not SSRF)', async () => {
      await expect(assertSafeTargetUrl('http://this-host-should-not-exist.invalid/x')).resolves.toBeUndefined();
    });
  });
});
