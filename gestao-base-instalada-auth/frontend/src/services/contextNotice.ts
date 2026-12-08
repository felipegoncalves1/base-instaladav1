/**
 * Aviso do contexto da sessão (bloco B04, CTX-02): quando o servidor ajusta a empresa ou o Projeto ativos (deixaram de valer) ou a empresa do
 * administrador global passa a somente consulta, a resposta traz o erro 409 context_invalidated ou o cabeçalho x-context-notice; o api.ts
 * transforma isso neste evento, que o AuthContext escuta (mostra a mensagem e recarrega o contexto).
 */
export const CONTEXT_NOTICE_EVENT = 'techub:context-notice';

export interface ContextNotice {
  code: string;
  message: string;
  target: string;
}

export function emitContextNotice(notice: ContextNotice): void {
  if (!notice.message) return;
  try {
    window.dispatchEvent(new CustomEvent<ContextNotice>(CONTEXT_NOTICE_EVENT, { detail: notice }));
  } catch {
    /* ambiente sem CustomEvent */
  }
}
