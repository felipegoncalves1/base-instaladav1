import React, { useCallback, useEffect, useState } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { Building2, ChevronRight, Database, FolderOpen, Layers, Search } from 'lucide-react';
import { SkeletonList } from '../components/ui/SkeletonList';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { Badge, Button, EmptyState, ErrorState, Field, PageHeader } from '../components/ui';
import { useAuth } from '../context/AuthContext';
import { baseInstaladaService } from '../services/baseInstaladaService';
import { statusLabel, statusTone } from '../utils/statusRegistry';
import { matchesSearch } from '../utils/search';
import { normalizeCNPJ } from '../utils/masks';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { pluralize } from '../utils/format';
import { useRestorableState } from '../hooks/useRestorableState';

// ─── Tipos ────────────────────────────────────────────────────────────────────

interface ProjetoComAtivos {
  id: number;
  codigo_projeto: string;
  nome_projeto: string;
  projeto_status: string;
  cnpjs: string[]; // CNPJs dos clientes vinculados (só dígitos)
  clientes_nomes: string | null;
  contagem: {
    pendente: number;
    em_implantacao: number;
    ativo: number;
    em_processo_devolucao: number;
    total: number;
  };
}


const CONTAGEM_STATUS: { key: keyof Omit<ProjetoComAtivos['contagem'], 'total'>; status: string }[] = [
  { key: 'ativo', status: 'ATIVO' },
  { key: 'em_implantacao', status: 'EM_IMPLANTACAO' },
  { key: 'pendente', status: 'PENDENTE' },
  { key: 'em_processo_devolucao', status: 'EM_PROCESSO_DEVOLUCAO' },
];

// ─── Cartão do projeto ────────────────────────────────────────────────────────

const ProjectCard: React.FC<{ projeto: ProjetoComAtivos }> = ({ projeto }) => {
  const { contagem } = projeto;
  return (
    <Link
      to={`/base-instalada/projeto/${projeto.id}`}
      className="group flex h-full flex-col rounded-xl border border-slate-200 bg-white p-5 transition-colors hover:border-slate-400 hover:shadow-sm"
    >
      <div className="mb-3 flex items-start justify-between gap-3">
        <div className="flex min-w-0 items-center gap-2.5">
          <span aria-hidden="true" className="flex h-9 w-9 flex-shrink-0 items-center justify-center rounded-lg bg-slate-100 text-slate-600">
            <FolderOpen className="h-4 w-4" />
          </span>
          <div className="min-w-0">
            <p className="truncate font-mono text-xs text-slate-600" title={projeto.codigo_projeto}>{projeto.codigo_projeto}</p>
            <h2 className="line-clamp-2 text-sm font-semibold leading-snug text-slate-900" title={projeto.nome_projeto}>
              {projeto.nome_projeto}
            </h2>
          </div>
        </div>
        <ChevronRight aria-hidden="true" className="mt-1 h-4 w-4 flex-shrink-0 text-slate-500 transition-transform group-hover:translate-x-0.5" />
      </div>

      <p className="mb-3 flex items-baseline gap-1.5">
        <span className="text-2xl font-semibold text-slate-900">{contagem.total}</span>
        <span className="text-xs font-medium text-slate-600">{contagem.total === 1 ? 'equipamento' : 'equipamentos'}</span>
      </p>

      <ul className="mb-3 flex flex-wrap gap-1.5" aria-label="Equipamentos por status">
        {CONTAGEM_STATUS.filter(({ key }) => contagem[key] > 0).map(({ key, status }) => (
          <li key={key}>
            <Badge tone={statusTone('ciclo', status)}>{contagem[key]} {statusLabel('ciclo', status).toLowerCase()}</Badge>
          </li>
        ))}
      </ul>

      {projeto.clientes_nomes && (
        <p className="mt-auto flex items-center gap-1.5 border-t border-slate-100 pt-2.5 text-xs text-slate-600">
          <Building2 className="h-3.5 w-3.5 flex-shrink-0 text-slate-500" aria-label="Clientes" />
          <span className="truncate" title={projeto.clientes_nomes}>{projeto.clientes_nomes}</span>
        </p>
      )}
    </Link>
  );
};

// ─── Página ───────────────────────────────────────────────────────────────────

// AJ-BI-02 (bloco B09): com Projeto ativo, a Base Instalada abre direto nele (sem a escolha do Projeto); com "Todos os Projetos", a tela pede o
// Projeto entre os da abrangência, como antes.
export const BaseInstaladaHome: React.FC = () => {
  const { activeBU, activeProject } = useAuth();
  const [projetos, setProjetos] = useState<ProjetoComAtivos[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [search, setSearch] = useRestorableState('bi-projetos', 'search', '');
  const debouncedSearch = useDebouncedValue(search);

  const buId = activeBU?.business_unit_id;
  const projetoAtivoId = activeProject?.id ?? null;

  const loadProjetos = useCallback(async () => {
    if (!buId || projetoAtivoId) return;
    setLoading(true);
    setError(null);
    try {
      const res = await baseInstaladaService.projetosAtivos();
      setProjetos(res.data?.data ?? []);
    } catch {
      setError('Verifique sua conexão e tente novamente.');
    } finally {
      setLoading(false);
    }
  }, [buId, projetoAtivoId]);

  useEffect(() => { void loadProjetos(); }, [loadProjetos]);

  if (projetoAtivoId) return <Navigate to={`/base-instalada/projeto/${projetoAtivoId}`} replace />;

  // Busca sem acento por nome, código, cliente ou CNPJ (com ou sem máscara).
  const query = search.trim() ? debouncedSearch.trim() : '';
  // CNPJ numérico ou alfanumérico: compara sem máscara quando a busca tem algum dígito.
  const queryCnpj = /\d/.test(query) ? normalizeCNPJ(query) : '';
  const filtered = projetos.filter(p => !query
    || matchesSearch(p.nome_projeto, query)
    || matchesSearch(p.codigo_projeto, query)
    || matchesSearch(p.clientes_nomes, query)
    || (queryCnpj.length >= 3 && p.cnpjs.some(cnpj => normalizeCNPJ(cnpj).includes(queryCnpj))));

  return (
    <div className="space-y-6">
      <PageHeader
        title="Base Instalada"
        description="Selecione um projeto da sua abrangência para ver os equipamentos instalados e seus ciclos, ou consulte toda a base."
        meta={(
          <FavoritePageButton moduleName="base_instalada" favoriteKey="base_instalada" label="Base Instalada" route="/base-instalada" icon="database" />
        )}
        actions={(
          <Button asChild variant="secondary">
            <Link to="/base-instalada/geral">
              <Layers className="h-4 w-4" aria-hidden="true" />
              Ver toda a base
            </Link>
          </Button>
        )}
      />

      <div className="flex flex-wrap items-end justify-between gap-3">
        <Field label="Buscar projetos" hideLabel className="w-full max-w-md">
          {p => (
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
              <input
                {...p}
                type="search"
                value={search}
                onChange={e => setSearch(e.target.value)}
                placeholder="Buscar por nome, código ou CNPJ do cliente..."
                className="h-12 w-full rounded-lg border border-input bg-white pl-9 pr-4 text-sm text-slate-800 placeholder:text-slate-500"
              />
            </div>
          )}
        </Field>
        {!loading && !error && (
          <p className="text-sm text-slate-600" aria-live="polite">
            {pluralize(filtered.length, 'projeto com equipamentos', 'projetos com equipamentos')}
          </p>
        )}
      </div>

      {loading ? (
        <SkeletonList variant="project" items={4} gridCols="grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4" />
      ) : error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar os projetos." description={error} onRetry={() => void loadProjetos()} />
        </div>
      ) : filtered.length === 0 ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <EmptyState
            icon={<Database className="h-6 w-6" />}
            title={query ? 'Nenhum projeto encontrado para essa busca.' : 'Nenhum projeto com equipamentos.'}
            description={query ? undefined : 'Os projetos aparecem aqui quando recebem o primeiro ciclo.'}
            action={query && <Button variant="secondary" onClick={() => setSearch('')}>Limpar busca</Button>}
          />
        </div>
      ) : (
        <ul className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4">
          {filtered.map(p => (
            <li key={p.id}><ProjectCard projeto={p} /></li>
          ))}
        </ul>
      )}
    </div>
  );
};
