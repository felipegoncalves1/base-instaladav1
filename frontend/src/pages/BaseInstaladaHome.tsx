import React, { useCallback, useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Database, Search, ChevronRight, FolderOpen, AlertCircle, Building2 } from 'lucide-react';
import { SkeletonList } from '../components/ui/SkeletonList';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { useAuth } from '../context/AuthContext';
import api from '../services/api';

// ─── Types ────────────────────────────────────────────────────────────────────

interface ProjetoComAtivos {
  id: number;
  codigo_projeto: string;
  nome_projeto: string;
  projeto_status: string;
  cnpjs: string[];            // CNPJs dos clientes vinculados (dígitos puros)
  clientes_nomes: string | null;
  contagem: {
    pendente: number;
    em_implantacao: number;
    ativo: number;
    em_processo_devolucao: number;
    total: number;
  };
}

// Normaliza CNPJ para comparação — remove pontos, barras, traços e espaços
function normalizeCNPJ(value: string): string {
  return value.replace(/[\.\-\/\s]/g, '');
}

// ─── Status badge ─────────────────────────────────────────────────────────────

const StatusChip: React.FC<{ label: string; count: number; color: string }> = ({ label, count, color }) => {
  if (count === 0) return null;
  return (
    <span className={`inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-semibold ${color}`}>
      <span>{count}</span>
      <span>{label}</span>
    </span>
  );
};

// ─── Project Card ─────────────────────────────────────────────────────────────

const ProjectCard: React.FC<{ projeto: ProjetoComAtivos; onClick: () => void }> = ({ projeto, onClick }) => {
  const { contagem } = projeto;

  return (
    <button
      type="button"
      onClick={onClick}
      className="group w-full text-left bg-white border border-slate-200 rounded-xl p-5 hover:border-primary/40 hover:shadow-md transition-all duration-200 focus:outline-none focus:ring-2 focus:ring-primary/30"
    >
      {/* Header */}
      <div className="flex items-start justify-between gap-3 mb-3">
        <div className="flex items-center gap-2.5 min-w-0">
          <div className="w-9 h-9 rounded-lg bg-primary/10 flex items-center justify-center flex-shrink-0 group-hover:bg-primary/15 transition-colors">
            <FolderOpen className="w-4.5 h-4.5 text-primary" size={18} />
          </div>
          <div className="min-w-0">
            <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide truncate">
              {projeto.codigo_projeto}
            </p>
            <p className="text-sm font-semibold text-foreground leading-snug truncate" title={projeto.nome_projeto}>
              {projeto.nome_projeto}
            </p>
          </div>
        </div>
        <ChevronRight className="w-4 h-4 text-muted-foreground flex-shrink-0 mt-1 group-hover:text-primary group-hover:translate-x-0.5 transition-all" />
      </div>

      {/* Equipment count */}
      <div className="flex items-baseline gap-1.5 mb-3">
        <span className="text-2xl font-bold text-foreground">{contagem.total}</span>
        <span className="text-xs text-muted-foreground font-medium">
          {contagem.total === 1 ? 'equipamento' : 'equipamentos'}
        </span>
      </div>

      {/* Status chips */}
      <div className="flex flex-wrap gap-1.5 mb-3">
        <StatusChip label="Ativo"         count={contagem.ativo}                 color="bg-green-100 text-green-700 border border-green-200" />
        <StatusChip label="Em Implant."   count={contagem.em_implantacao}        color="bg-blue-100 text-blue-700 border border-blue-200" />
        <StatusChip label="Pendente"      count={contagem.pendente}              color="bg-yellow-100 text-yellow-700 border border-yellow-200" />
        <StatusChip label="Em Devolução"  count={contagem.em_processo_devolucao} color="bg-orange-100 text-orange-700 border border-orange-200" />
      </div>

      {/* Client info (when available) */}
      {projeto.clientes_nomes && (
        <div className="flex items-center gap-1.5 pt-2.5 border-t border-slate-100">
          <Building2 className="w-3 h-3 text-muted-foreground flex-shrink-0" />
          <p className="text-[11px] text-muted-foreground truncate" title={projeto.clientes_nomes}>
            {projeto.clientes_nomes}
          </p>
        </div>
      )}
    </button>
  );
};

// ─── Main Page ────────────────────────────────────────────────────────────────

export const BaseInstaladaHome: React.FC = () => {
  const { activeBU } = useAuth();
  const navigate = useNavigate();

  const [projetos, setProjetos] = useState<ProjetoComAtivos[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [search, setSearch] = useState('');

  const buId = activeBU?.business_unit_id;

  const loadProjetos = useCallback(async () => {
    if (!buId) return;
    setLoading(true);
    setError(null);
    try {
      const res = await api.get('/v1/base-instalada/projetos-ativos');
      setProjetos(res.data?.data ?? []);
    } catch (err: any) {
      setError('Erro ao carregar projetos. Tente novamente.');
    } finally {
      setLoading(false);
    }
  }, [buId]);

  useEffect(() => { loadProjetos(); }, [loadProjetos]);

  const filtered = projetos.filter(p => {
    if (!search.trim()) return true;
    const q = search.toLowerCase();
    const qNorm = normalizeCNPJ(search); // remove máscara para comparar com CNPJ armazenado sem formatação
    return (
      p.nome_projeto.toLowerCase().includes(q) ||
      p.codigo_projeto.toLowerCase().includes(q) ||
      (p.clientes_nomes?.toLowerCase().includes(q) ?? false) ||
      (qNorm.length >= 3 && p.cnpjs.some(cnpj => cnpj.includes(qNorm)))
    );
  });

  return (
    <div className="space-y-6">
      {/* Page header */}
      <div className="flex items-center justify-between">
        <div>
          <div className="flex items-center gap-2.5 mb-1">
            <Database className="w-5 h-5 text-primary" />
            <h1 className="text-xl font-bold text-foreground">Base Instalada</h1>
            <FavoritePageButton moduleName="base_instalada" favoriteKey="base_instalada" label="Base Instalada" route="/base-instalada" icon="database" />
          </div>
          <p className="text-sm text-muted-foreground">
            Selecione um projeto para visualizar os equipamentos instalados e seus ciclos.
          </p>
        </div>

        <div className="text-right">
          <p className="text-xs text-muted-foreground">
            {!loading && `${filtered.length} ${filtered.length === 1 ? 'projeto' : 'projetos'} com equipamentos`}
          </p>
        </div>
      </div>

      {/* Search */}
      <div className="relative max-w-md">
        <Search className="w-4 h-4 text-muted-foreground absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
        <input
          type="text"
          value={search}
          onChange={e => setSearch(e.target.value)}
          placeholder="Buscar por nome, código ou CNPJ do cliente..."
          className="w-full pl-9 pr-4 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
        />
      </div>

      {/* States */}
      {loading ? (
        <SkeletonList variant="project" items={4} gridCols="grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4" />
      ) : error ? (
        <div className="flex items-center justify-center py-20">
          <div className="text-center space-y-3">
            <AlertCircle className="w-10 h-10 text-danger mx-auto" />
            <p className="text-sm font-semibold text-foreground">{error}</p>
            <button
              type="button"
              onClick={loadProjetos}
              className="text-xs font-semibold text-primary hover:underline"
            >
              Tentar novamente
            </button>
          </div>
        </div>
      ) : filtered.length === 0 ? (
        <div className="flex flex-col items-center justify-center py-20 space-y-3">
          <Database className="w-10 h-10 text-muted-foreground/40" />
          <p className="text-sm font-semibold text-foreground">
            {search ? 'Nenhum projeto encontrado para essa busca.' : 'Nenhum projeto com equipamentos.'}
          </p>
          {search && (
            <button
              type="button"
              onClick={() => setSearch('')}
              className="text-xs font-semibold text-primary hover:underline"
            >
              Limpar busca
            </button>
          )}
        </div>
      ) : (
        /* Project grid */
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-4">
          {filtered.map(p => (
            <ProjectCard
              key={p.id}
              projeto={p}
              onClick={() => navigate(`/base-instalada/projeto/${p.id}`)}
            />
          ))}
        </div>
      )}
    </div>
  );
};
