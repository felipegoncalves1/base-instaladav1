import dns from 'dns';
import type { LookupAddress, LookupOptions } from 'dns';
import { BlockList, isIP } from 'net';
import type { LookupFunction } from 'net';
import { AppError } from '../api/errors/AppError';
import { resolveWebhookTargetPolicy, type WebhookTargetPolicy } from '../config/webhookSettings';

const ALLOWED_PROTOCOLS = new Set(['http:', 'https:']);

export const WEBHOOK_TARGET_MESSAGES = Object.freeze({
  urlInvalida: 'URL de destino inválida. Informe uma URL completa.',
  protocoloInvalido: 'URL de destino deve usar protocolo http:// ou https://',
  ipBloqueado: 'URL de destino aponta para um endereço de rede não permitido (link-local/metadata/multicast).',
  hostBloqueado: (host: string) =>
    `URL de destino ("${host}") resolve para um endereço de rede não permitido (link-local/metadata/multicast).`,
  // Destino interno (loopback, redes privadas, CGNAT) fora da política — mesmos textos do .NET (ADR-025).
  ipInterno: 'URL de destino aponta para um endereço de rede interno não permitido (loopback/rede privada).',
  hostInterno: (host: string) =>
    `URL de destino ("${host}") resolve para um endereço de rede interno não permitido (loopback/rede privada).`,
});

/**
 * Destino de webhook recusado: 400 no campo `targetUrl` (o controller responde pelo
 * `sendServiceError`; antes o status saía do texto da mensagem e o bloqueio de link-local dava 500).
 */
export class WebhookTargetError extends AppError {
  constructor(message: string) {
    super(message, { code: 'VALIDATION_ERROR', status: 400, details: [{ field: 'targetUrl', message }] });
    this.name = 'WebhookTargetError';
  }
}

export function isWebhookTargetError(err: unknown): err is WebhookTargetError {
  return err instanceof WebhookTargetError;
}

// Bloqueados sempre (os do Node desde o início): "this network", link-local/metadados de nuvem
// (169.254.169.254), multicast, reservados/broadcast; IPv6 não especificado, link-local e multicast.
const NEVER_ALLOWED = new BlockList();
NEVER_ALLOWED.addSubnet('0.0.0.0', 8, 'ipv4');
NEVER_ALLOWED.addSubnet('169.254.0.0', 16, 'ipv4');
NEVER_ALLOWED.addSubnet('224.0.0.0', 4, 'ipv4');
NEVER_ALLOWED.addSubnet('240.0.0.0', 4, 'ipv4');
NEVER_ALLOWED.addAddress('::', 'ipv6');
NEVER_ALLOWED.addSubnet('fe80::', 10, 'ipv6');
NEVER_ALLOWED.addSubnet('ff00::', 8, 'ipv6');

// Internos: bloqueados por padrão (segurança — SSRF para serviços da rede/da própria máquina),
// liberáveis por WEBHOOK_ALLOW_PRIVATE_TARGETS=true ou WEBHOOK_ALLOWED_TARGET_NETWORKS (como o .NET).
// Antes o Node os liberava sempre.
const INTERNAL = new BlockList();
INTERNAL.addSubnet('127.0.0.0', 8, 'ipv4');
INTERNAL.addSubnet('10.0.0.0', 8, 'ipv4');
INTERNAL.addSubnet('172.16.0.0', 12, 'ipv4');
INTERNAL.addSubnet('192.168.0.0', 16, 'ipv4');
INTERNAL.addSubnet('100.64.0.0', 10, 'ipv4');
INTERNAL.addAddress('::1', 'ipv6');
INTERNAL.addSubnet('fc00::', 7, 'ipv6');
INTERNAL.addSubnet('fec0::', 10, 'ipv6');

/** Os 8 grupos de 16 bits de um IPv6 válido (aceita o final em IPv4 pontuado). */
function ipv6Groups(ip: string): number[] | null {
  let text = ip.toLowerCase();
  const lastColon = text.lastIndexOf(':');
  const tail = text.slice(lastColon + 1);
  if (tail.includes('.')) {
    if (isIP(tail) !== 4) return null;
    const [a, b, c, d] = tail.split('.').map(Number);
    text = `${text.slice(0, lastColon + 1)}${((a << 8) | b).toString(16)}:${((c << 8) | d).toString(16)}`;
  }
  const halves = text.split('::');
  if (halves.length > 2) return null;
  const head = halves[0] ? halves[0].split(':') : [];
  const rest = halves.length === 2 && halves[1] ? halves[1].split(':') : [];
  const missing = 8 - head.length - rest.length;
  if (halves.length === 1 ? head.length !== 8 : missing < 1) return null;
  const groups = [...head, ...Array(halves.length === 2 ? missing : 0).fill('0'), ...rest];
  const numbers = groups.map((g) => (/^[0-9a-f]{1,4}$/.test(g) ? parseInt(g, 16) : NaN));
  return numbers.length === 8 && numbers.every((n) => !Number.isNaN(n)) ? numbers : null;
}

/** IPv4 embutido num IPv6 mapeado (::ffff:a.b.c.d ou ::ffff:xxxx:xxxx), senão nulo. */
function mappedIpv4(ip: string): string | null {
  const groups = ipv6Groups(ip);
  if (!groups || groups.slice(0, 5).some((g) => g !== 0) || groups[5] !== 0xffff) return null;
  return [groups[6] >> 8, groups[6] & 0xff, groups[7] >> 8, groups[7] & 0xff].join('.');
}

export type TargetAddressKind = 'allowed' | 'never' | 'internal';

/**
 * Classificação de um endereço de destino: `never` (bloqueado sempre), `internal` (loopback,
 * rede privada, CGNAT — bloqueado salvo a política liberar) ou `allowed`. IPv4 mapeado em IPv6
 * é conferido como IPv4. O que não é IP nunca é permitido.
 */
export function classifyTargetAddress(ip: string, policy: WebhookTargetPolicy = resolveWebhookTargetPolicy()): TargetAddressKind {
  let address = String(ip ?? '').replace(/^\[|\]$/g, '');
  const zone = address.indexOf('%');
  if (zone >= 0) address = address.slice(0, zone);

  let version = isIP(address);
  if (version === 6) {
    const v4 = mappedIpv4(address);
    if (v4) {
      address = v4;
      version = 4;
    }
  }
  if (version === 0) return 'never';

  const family = version === 4 ? 'ipv4' : 'ipv6';
  if (NEVER_ALLOWED.check(address, family)) return 'never';
  if (INTERNAL.check(address, family)) {
    if (policy.allowPrivateTargets || policy.allowedNetworks.check(address, family)) return 'allowed';
    return 'internal';
  }
  return 'allowed';
}

function blockedLiteralMessage(kind: TargetAddressKind): string {
  return kind === 'never' ? WEBHOOK_TARGET_MESSAGES.ipBloqueado : WEBHOOK_TARGET_MESSAGES.ipInterno;
}

function blockedHostMessage(host: string, kinds: TargetAddressKind[]): string | null {
  // O bloqueio de sempre primeiro (a mensagem antiga), depois o dos destinos internos.
  if (kinds.includes('never')) return WEBHOOK_TARGET_MESSAGES.hostBloqueado(host);
  if (kinds.includes('internal')) return WEBHOOK_TARGET_MESSAGES.hostInterno(host);
  return null;
}

/** Host da URL sem os colchetes do IPv6. */
export function targetHostname(url: URL): string {
  return url.hostname.replace(/^\[|\]$/g, '');
}

/** URL completa com http/https, senão `WebhookTargetError`. */
export function parseTargetUrl(url: unknown): URL {
  let parsed: URL;
  try {
    parsed = new URL(String(url));
  } catch {
    throw new WebhookTargetError(WEBHOOK_TARGET_MESSAGES.urlInvalida);
  }
  if (!ALLOWED_PROTOCOLS.has(parsed.protocol)) {
    throw new WebhookTargetError(WEBHOOK_TARGET_MESSAGES.protocoloInvalido);
  }
  return parsed;
}

/** IP literal da URL recusado pela política, senão nada (nome de host: quem confere é o DNS). */
export function assertLiteralTargetAllowed(url: URL): void {
  const host = targetHostname(url);
  if (!isIP(host)) return;
  const kind = classifyTargetAddress(host);
  if (kind !== 'allowed') throw new WebhookTargetError(blockedLiteralMessage(kind));
}

/**
 * Lança `WebhookTargetError` (400, campo `targetUrl`) se a URL não é completa, não usa
 * http/https ou aponta para um destino não permitido — o IP da URL ou qualquer endereço do
 * nome. Usada na inclusão/alteração da assinatura e antes de cada tentativa de entrega; a
 * conexão em si também é conferida (`createSafeLookup`), contra DNS trocado entre esta
 * conferência e o envio.
 *
 * Nome que não resolve não é bloqueado: é erro de rede (a tentativa de entrega trata), não SSRF.
 */
export async function assertSafeTargetUrl(url: string): Promise<void> {
  const parsed = parseTargetUrl(url);
  const host = targetHostname(parsed);

  if (isIP(host)) {
    assertLiteralTargetAllowed(parsed);
    return;
  }

  let addresses: LookupAddress[];
  try {
    addresses = await dns.promises.lookup(host, { all: true, verbatim: true });
  } catch {
    return; // ENOTFOUND etc.
  }

  const message = blockedHostMessage(host, addresses.map((a) => classifyTargetAddress(a.address)));
  if (message) throw new WebhookTargetError(message);
}

/**
 * `lookup` para o agente HTTP do envio: resolve o nome uma vez e só devolve os endereços se
 * todos forem permitidos — a conexão é aberta exatamente nesses endereços, então um DNS que
 * troca de resposta entre a conferência e o envio (DNS rebinding) não chega a um destino
 * bloqueado. Com IP literal na URL o Node não chama o `lookup`: confira antes com
 * `assertLiteralTargetAllowed`.
 */
export function createSafeLookup(): LookupFunction {
  return (hostname: string, options: LookupOptions, callback: (...args: any[]) => void) => {
    dns.lookup(hostname, { ...options, all: true }, (err, addresses) => {
      if (err) {
        callback(err);
        return;
      }
      const list = (Array.isArray(addresses) ? addresses : []) as LookupAddress[];
      const message = blockedHostMessage(hostname, list.map((a) => classifyTargetAddress(a.address)));
      if (message) {
        callback(new WebhookTargetError(message));
        return;
      }
      if (list.length === 0) {
        callback(Object.assign(new Error(`getaddrinfo ENOTFOUND ${hostname}`), { code: 'ENOTFOUND' }));
        return;
      }
      if (options?.all) callback(null, list);
      else callback(null, list[0].address, list[0].family);
    });
  };
}
