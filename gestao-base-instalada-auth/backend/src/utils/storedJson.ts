import { fieldError } from '../api/errors/AppError';

/**
 * Colunas JSON das assinaturas de webhook (filter_json, headers_json, retry_strategy_json).
 *
 * A tela manda esses campos como TEXTO JSON e o backend fazia `JSON.stringify` de novo:
 * gravava `"{\"X-Token\":\"abc\"}"` (texto dentro de texto). Efeito: os cabeçalhos
 * personalizados viravam lixo ("0", "1", …) e a estratégia de tentativas era ignorada.
 */

/** Valor recebido da API → texto JSON gravado UMA vez (objeto ou texto JSON de um objeto). */
export function toStoredJson(value: unknown, field: string): string | null {
  if (value === undefined || value === null) return null;
  if (typeof value === 'string') {
    const text = value.trim();
    if (!text) return null;
    let parsed: unknown;
    try {
      parsed = JSON.parse(text);
    } catch {
      throw fieldError(field, 'JSON inválido.');
    }
    if (parsed === null) return null;
    // Só objeto: lista não serve para cabeçalhos, filtro nem estratégia de tentativas.
    if (!isJsonObject(parsed)) throw fieldError(field, 'Informe um objeto JSON.');
    return JSON.stringify(parsed);
  }
  if (isJsonObject(value)) return JSON.stringify(value);
  throw fieldError(field, 'Informe um objeto JSON.');
}

/** Texto gravado → valor. Tolera as linhas gravadas em dobro pelas versões anteriores. */
export function readStoredJson(raw: string | null | undefined): unknown {
  if (raw === null || raw === undefined || !String(raw).trim()) return null;
  try {
    let parsed: unknown = JSON.parse(String(raw));
    if (typeof parsed === 'string' && parsed.trim()) parsed = JSON.parse(parsed);
    return parsed;
  } catch {
    return null;
  }
}

export function isJsonObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}
