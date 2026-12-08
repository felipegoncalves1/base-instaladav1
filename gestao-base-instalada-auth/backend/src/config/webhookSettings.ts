import { BlockList, isIP } from 'net';

/**
 * Configuração dos webhooks lida do ambiente. Sem efeitos colaterais (não carrega o .env):
 * usada pelo env.ts (validação na subida), pelo despachante e pela proteção de destino
 * (utils/ssrfGuard.ts). Mesmos nomes e semântica do .NET (ADR-025) onde a variável existe lá.
 */

const BOOLEAN_TRUE_VALUES = new Set(['true', '1', 'yes', 'y', 'on']);

export const WEBHOOK_WORKER_DEFAULTS = Object.freeze({
  intervalMs: 5000,
  batchSize: 20,
  /** Entrega IN_FLIGHT há mais que isso = processo caiu no meio do envio (bem acima do timeout da requisição). */
  inFlightTimeoutMs: 600_000,
});

export const WEBHOOK_WORKER_LIMITS = Object.freeze({
  intervalMs: { min: 1000, max: 3_600_000 },
  batchSize: { min: 1, max: 500 },
  inFlightTimeoutMs: { min: 60_000, max: 86_400_000 },
});

/**
 * Inteiro positivo do ambiente: vazio, não numérico ("abc", "1e3", "0x10", "1.5") ou ≤ 0 → padrão;
 * fora da faixa → o limite mais próximo. Antes o `parseInt` NaN virava `setInterval(…, NaN)` (1 ms)
 * e `.limit(NaN)` (lote sem limite).
 */
export function parseBoundedInt(value: unknown, defaultValue: number, min: number, max: number): number {
  const text = String(value ?? '').trim();
  if (!/^\d+$/.test(text)) return defaultValue;
  const parsed = Number(text);
  if (!Number.isSafeInteger(parsed) || parsed <= 0) return defaultValue;
  return Math.min(Math.max(parsed, min), max);
}

/**
 * WEBHOOK_WORKER_ENABLED: só "true" (sem diferenciar maiúsculas e espaços) liga — uma regra
 * só para a validação da subida (env.ts), o despachante e a rota de saúde. Antes o env.ts
 * aceitava "1"/"yes" e o despachante não: com "1" a subida exigia a chave e nada rodava.
 */
export function isWebhookWorkerEnabled(value: unknown): boolean {
  return String(value ?? '').trim().toLowerCase() === 'true';
}

export interface WebhookWorkerSettings {
  enabled: boolean;
  intervalMs: number;
  batchSize: number;
  inFlightTimeoutMs: number;
}

export function resolveWebhookWorkerSettings(source: NodeJS.ProcessEnv = process.env): WebhookWorkerSettings {
  return {
    // Só "true" liga (como antes e como o .NET).
    enabled: isWebhookWorkerEnabled(source.WEBHOOK_WORKER_ENABLED),
    intervalMs: parseBoundedInt(
      source.WEBHOOK_WORKER_INTERVAL_MS,
      WEBHOOK_WORKER_DEFAULTS.intervalMs,
      WEBHOOK_WORKER_LIMITS.intervalMs.min,
      WEBHOOK_WORKER_LIMITS.intervalMs.max,
    ),
    batchSize: parseBoundedInt(
      source.WEBHOOK_WORKER_BATCH_SIZE,
      WEBHOOK_WORKER_DEFAULTS.batchSize,
      WEBHOOK_WORKER_LIMITS.batchSize.min,
      WEBHOOK_WORKER_LIMITS.batchSize.max,
    ),
    inFlightTimeoutMs: parseBoundedInt(
      source.WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS,
      WEBHOOK_WORKER_DEFAULTS.inFlightTimeoutMs,
      WEBHOOK_WORKER_LIMITS.inFlightTimeoutMs.min,
      WEBHOOK_WORKER_LIMITS.inFlightTimeoutMs.max,
    ),
  };
}

// ── Política de destino (proteção contra SSRF) ────────────────────────────────

export const WEBHOOK_ALLOW_PRIVATE_TARGETS = 'WEBHOOK_ALLOW_PRIVATE_TARGETS';
export const WEBHOOK_ALLOWED_TARGET_NETWORKS = 'WEBHOOK_ALLOWED_TARGET_NETWORKS';

export interface ParsedTargetNetwork {
  address: string;
  prefix: number;
  family: 'ipv4' | 'ipv6';
}

/**
 * `WEBHOOK_ALLOWED_TARGET_NETWORKS`: lista separada por vírgula, ponto e vírgula ou espaço;
 * cada item é uma rede CIDR ("10.0.5.0/24", "fd00::/8") ou um IP sozinho (= /32 ou /128).
 * Item inválido vai para `invalid` (o env.ts recusa a subida, como o .NET).
 */
export function parseAllowedTargetNetworks(value: unknown): { networks: ParsedTargetNetwork[]; invalid: string[] } {
  const networks: ParsedTargetNetwork[] = [];
  const invalid: string[] = [];

  for (const item of String(value ?? '').split(/[,;\s]+/).map((s) => s.trim()).filter(Boolean)) {
    const slash = item.indexOf('/');
    const address = slash >= 0 ? item.slice(0, slash) : item;
    const version = isIP(address);
    if (version === 0 || address.includes('%')) {
      invalid.push(item);
      continue;
    }
    const maxPrefix = version === 4 ? 32 : 128;
    const prefixText = slash >= 0 ? item.slice(slash + 1) : String(maxPrefix);
    const prefix = /^\d{1,3}$/.test(prefixText) ? Number(prefixText) : NaN;
    if (!Number.isInteger(prefix) || prefix < 0 || prefix > maxPrefix) {
      invalid.push(item);
      continue;
    }
    networks.push({ address, prefix, family: version === 4 ? 'ipv4' : 'ipv6' });
  }

  return { networks, invalid };
}

export interface WebhookTargetPolicy {
  /** `WEBHOOK_ALLOW_PRIVATE_TARGETS=true`: libera loopback, redes privadas e CGNAT (desenvolvimento/homologação). */
  allowPrivateTargets: boolean;
  /** Redes internas liberadas (assinantes internos legítimos, ex.: o Techub Middleware). */
  allowedNetworks: BlockList;
  /** As redes liberadas como texto (para log). */
  allowedNetworkList: string[];
}

let cachedPolicyKey: string | null = null;
let cachedPolicy: WebhookTargetPolicy | null = null;

/** Política atual (relida do ambiente; o resultado é reaproveitado enquanto as variáveis não mudam). */
export function resolveWebhookTargetPolicy(source: NodeJS.ProcessEnv = process.env): WebhookTargetPolicy {
  const allowRaw = source[WEBHOOK_ALLOW_PRIVATE_TARGETS] ?? '';
  const networksRaw = source[WEBHOOK_ALLOWED_TARGET_NETWORKS] ?? '';
  const key = `${allowRaw}\u0000${networksRaw}`;
  if (cachedPolicy && cachedPolicyKey === key) return cachedPolicy;

  const allowedNetworks = new BlockList();
  const allowedNetworkList: string[] = [];
  const { networks } = parseAllowedTargetNetworks(networksRaw);
  for (const network of networks) {
    try {
      allowedNetworks.addSubnet(network.address, network.prefix, network.family);
      allowedNetworkList.push(`${network.address}/${network.prefix}`);
    } catch {
      // item que o BlockList não aceita: fica de fora (bloqueia mais, nunca menos)
    }
  }

  cachedPolicy = {
    allowPrivateTargets: BOOLEAN_TRUE_VALUES.has(String(allowRaw).trim().toLowerCase()),
    allowedNetworks,
    allowedNetworkList,
  };
  cachedPolicyKey = key;
  return cachedPolicy;
}
