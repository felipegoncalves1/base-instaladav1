import api from './api';

// ─── Contexto da sessão (bloco B04 — CTX-01 a CTX-04) ────────────────────────
// A empresa e o Projeto ativos ficam na sessão do servidor: a tela escolhe e troca por estas rotas e nunca envia a empresa nas outras.

/** Empresa disponível para a sessão ("CÓDIGO - Nome", com "(somente consulta)" para o administrador global na Inativa/Encerrada). */
export interface EmpresaContexto {
  id: number;
  codigo: string;
  nome: string;
  status: string;
  somente_consulta: boolean;
  role_name: string;
  label: string;
}

/** Projeto disponível (Ativo, da abrangência) ou o Projeto ativo da sessão. */
export interface ProjetoContexto {
  id: number;
  codigo: string;
  nome: string;
  label: string;
}

/** Texto do contexto sem Projeto ativo: os Projetos da abrangência do usuário. */
export const TODOS_OS_PROJETOS = 'Todos os Projetos';

/** Empresas e Projetos na ordem do código, com os números em ordem numérica ("01 - TecnoSet" antes de "10 - Almaq"; "2" antes de "10"). */
export function ordenarPorCodigo<T extends { codigo: string; nome?: string }>(lista: T[]): T[] {
  return [...lista].sort((a, b) =>
    String(a.codigo ?? '').localeCompare(String(b.codigo ?? ''), 'pt-BR', { numeric: true, sensitivity: 'base' })
    || String(a.nome ?? '').localeCompare(String(b.nome ?? ''), 'pt-BR', { sensitivity: 'base' }));
}

export const contextoService = {
  /** Empresas disponíveis (CTX-01). */
  empresas: async (): Promise<EmpresaContexto[]> => (await api.get('/auth/context/empresas')).data?.data ?? [],

  /** Projetos disponíveis de uma empresa disponível (CTX-03). */
  projetos: async (businessUnitId: number): Promise<ProjetoContexto[]> =>
    (await api.get('/auth/context/projetos', { params: { business_unit_id: businessUnitId } })).data?.data ?? [],

  /** Escolha da empresa (com "Todos os Projetos") — a tela "Selecione a empresa". Devolve o contexto do usuário. */
  escolherEmpresa: async (businessUnitId: number) => (await api.post('/v1/auth/active-business-unit', { businessUnitId })).data?.data,

  /** Troca da empresa e do Projeto juntos (CTX-03/CTX-04). Devolve o contexto do usuário e a mensagem ("Contexto mantido." = nada mudou). */
  definir: async (businessUnitId: number, projetoId: number | null) => {
    const response = await api.put('/auth/context', { business_unit_id: businessUnitId, projeto_id: projetoId });
    return { user: response.data?.data, message: String(response.data?.message ?? '') };
  },
};

/**
 * Descarte dos filtros guardados no navegador do contexto anterior (CTX-04): os retratos das listas (filtros, busca, página e seleção do
 * useRestorableState — bi.lista.*) e a pilha do "Voltar" (bi.navegacao), que reabriria uma tela do contexto anterior. Preferências da conta
 * (tema, menu, colunas da tabela) e os filtros salvos no servidor ficam.
 */
export const RESTORABLE_STATE_PREFIXES = ['bi.lista.', 'bi.navegacao'];

export function descartarFiltrosDoContexto(): void {
  for (const storage of [safeStorage('sessionStorage'), safeStorage('localStorage')]) {
    if (!storage) continue;
    const keys: string[] = [];
    for (let i = 0; i < storage.length; i++) {
      const key = storage.key(i);
      if (key && RESTORABLE_STATE_PREFIXES.some(prefix => key.startsWith(prefix))) keys.push(key);
    }
    keys.forEach(key => storage.removeItem(key));
  }
}

function safeStorage(name: 'sessionStorage' | 'localStorage'): Storage | null {
  try {
    return window[name];
  } catch {
    return null;
  }
}
