import { promises as dns } from 'dns';
import { isIP } from 'net';

const ALLOWED_PROTOCOLS = new Set(['http:', 'https:']);

// Ranges that are never a legitimate webhook target, regardless of deployment
// topology (on-prem vs cloud). Deliberately does NOT block loopback or private
// RFC1918 ranges: this system runs on an internal corporate network and its
// real subscribers (e.g. Techub Middleware) commonly live on private IPs or
// even localhost in dev/homologation — blocking those would break legitimate
// subscriptions, not just attacks.
function isBlockedIp(ip: string): boolean {
  const version = isIP(ip);

  if (version === 4) {
    const octets = ip.split('.').map(Number);
    const [a, b] = octets;
    if (a === 0) return true; // 0.0.0.0/8 — "this network"
    if (a === 169 && b === 254) return true; // 169.254.0.0/16 — link-local (cloud metadata: 169.254.169.254)
    if (a >= 224 && a <= 239) return true; // 224.0.0.0/4 — multicast
    if (a >= 240) return true; // 240.0.0.0/4 — reserved + 255.255.255.255 broadcast
    return false;
  }

  if (version === 6) {
    const normalized = ip.toLowerCase();
    if (normalized === '::') return true; // unspecified
    if (normalized.startsWith('fe8') || normalized.startsWith('fe9') ||
        normalized.startsWith('fea') || normalized.startsWith('feb')) return true; // fe80::/10 link-local
    if (normalized.startsWith('ff')) return true; // ff00::/8 multicast

    // IPv4-mapped IPv6 — check the embedded IPv4 address. Node's URL parser
    // normalizes these to hex groups (::ffff:a9fe:a9fe), not the dotted form
    // (::ffff:169.254.169.254), so both representations must be handled.
    const dotted = normalized.match(/^::ffff:(\d+\.\d+\.\d+\.\d+)$/);
    if (dotted) return isBlockedIp(dotted[1]);

    const hex = normalized.match(/^::ffff:([0-9a-f]{1,4}):([0-9a-f]{1,4})$/);
    if (hex) {
      const high = parseInt(hex[1], 16);
      const low = parseInt(hex[2], 16);
      const embeddedIpv4 = [
        (high >> 8) & 0xff, high & 0xff,
        (low >> 8) & 0xff, low & 0xff,
      ].join('.');
      return isBlockedIp(embeddedIpv4);
    }

    return false;
  }

  return false;
}

/**
 * Throws if the URL is structurally invalid, uses a disallowed protocol, or
 * resolves to an address that should never be a webhook destination (link-local
 * /cloud-metadata, multicast, unspecified). Safe to call repeatedly (e.g. on
 * every dispatch attempt) — DNS lookups use the OS resolver/cache.
 *
 * On DNS resolution failure, does NOT block: an unresolvable host is a normal
 * network-error case that the HTTP client already handles as retryable, not
 * an SSRF concern.
 */
export async function assertSafeTargetUrl(url: string): Promise<void> {
  let parsed: URL;
  try {
    parsed = new URL(url);
  } catch {
    throw new Error('URL de destino inválida. Informe uma URL completa.');
  }

  if (!ALLOWED_PROTOCOLS.has(parsed.protocol)) {
    throw new Error('URL de destino deve usar protocolo http:// ou https://');
  }

  const hostname = parsed.hostname.replace(/^\[|\]$/g, ''); // strip IPv6 brackets

  if (isIP(hostname)) {
    if (isBlockedIp(hostname)) {
      throw new Error('URL de destino aponta para um endereço de rede não permitido (link-local/metadata/multicast).');
    }
    return;
  }

  try {
    const addresses = await dns.lookup(hostname, { all: true });
    for (const { address } of addresses) {
      if (isBlockedIp(address)) {
        throw new Error(`URL de destino ("${hostname}") resolve para um endereço de rede não permitido (link-local/metadata/multicast).`);
      }
    }
  } catch (err: any) {
    if (err instanceof Error && err.message.startsWith('URL de destino')) throw err;
    // DNS lookup failed (ENOTFOUND, etc.) — not an SSRF concern, let the
    // caller's own network call surface and classify the real error.
  }
}
