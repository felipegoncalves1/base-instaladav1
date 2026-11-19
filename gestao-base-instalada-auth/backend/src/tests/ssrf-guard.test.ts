import { assertSafeTargetUrl } from '../utils/ssrfGuard';

describe('assertSafeTargetUrl', () => {
  describe('protocol validation', () => {
    it('rejects malformed URL', async () => {
      await expect(assertSafeTargetUrl('not-a-url')).rejects.toThrow('URL de destino inválida');
    });

    it('rejects ftp:// protocol', async () => {
      await expect(assertSafeTargetUrl('ftp://example.com/x')).rejects.toThrow('http:// ou https://');
    });

    it('accepts https://', async () => {
      await expect(assertSafeTargetUrl('https://example.com/webhook')).resolves.toBeUndefined();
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

    it('allows loopback (127.0.0.1) — used by real local subscriptions today', async () => {
      await expect(assertSafeTargetUrl('http://127.0.0.1:4000/webhook/test')).resolves.toBeUndefined();
    });

    it('allows private RFC1918 addresses (typical internal deployment)', async () => {
      await expect(assertSafeTargetUrl('http://10.10.10.166:3000/webhook')).resolves.toBeUndefined();
      await expect(assertSafeTargetUrl('http://192.168.1.50/webhook')).resolves.toBeUndefined();
    });
  });

  describe('DNS-resolved hostnames', () => {
    it('allows localhost — used by the active "Middleware Local" subscription today', async () => {
      await expect(assertSafeTargetUrl('http://localhost:3002/api/v1/inbound/base-instalada/events')).resolves.toBeUndefined();
    });

    it('does not block on unresolvable hostname (treated as a network-error concern, not SSRF)', async () => {
      await expect(assertSafeTargetUrl('http://this-host-should-not-exist.invalid/x')).resolves.toBeUndefined();
    });
  });
});
