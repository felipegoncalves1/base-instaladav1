import api from './api';
import { toApiError } from './apiError';

// ─── Download de arquivo gerado pela API (ex.: exportação .xlsx) ──────────────
// Nome do arquivo vem do Content-Disposition. Em erro, a resposta chega como
// Blob: é lida como JSON para mostrar a mensagem da API (ex.: limite de linhas).

export function fileNameFromDisposition(header: string | undefined | null, fallback: string): string {
  if (!header) return fallback;
  const star = /filename\*=UTF-8''([^;]+)/i.exec(header);
  if (star) {
    try { return decodeURIComponent(star[1].trim()); } catch { /* segue */ }
  }
  const plain = /filename="?([^";]+)"?/i.exec(header);
  return plain ? plain[1].trim() : fallback;
}

/** Converte o corpo Blob de um erro em objeto, para o ApiError ler a mensagem. */
async function readBlobError(err: any): Promise<unknown> {
  const data = err?.response?.data;
  if (typeof Blob !== 'undefined' && data instanceof Blob) {
    try {
      const parsed = JSON.parse(await data.text());
      const flat = parsed?.error && typeof parsed.error === 'object'
        ? { ...parsed, error: parsed.error.message, errorCode: parsed.error.code, errorDetails: parsed.error.details }
        : parsed;
      return { ...err, response: { ...err.response, data: flat } };
    } catch { /* corpo não é JSON */ }
  }
  return err;
}

/** Baixa o arquivo; em falha lança o ApiError (mensagem para o usuário). */
export async function downloadFile(url: string, params: Record<string, unknown>, fallbackName: string): Promise<string> {
  try {
    const res = await api.get(url, { params, responseType: 'blob', timeout: 120000 });
    const name = fileNameFromDisposition(res.headers?.['content-disposition'], fallbackName);
    const href = URL.createObjectURL(res.data as Blob);
    const a = document.createElement('a');
    a.href = href;
    a.download = name;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(href), 1000);
    return name;
  } catch (err) {
    throw toApiError(await readBlobError(err), 'Não foi possível gerar o arquivo.');
  }
}
