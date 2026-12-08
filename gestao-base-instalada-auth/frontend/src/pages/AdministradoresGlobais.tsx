import React, { useCallback, useEffect, useState } from 'react';
import { ShieldCheck } from 'lucide-react';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { Button, DataTable, EmptyState, ErrorState, PageHeader, StatusBadge, notify, type DataTableColumn } from '../components/ui';
import { adminGlobalService, type AdministradorSemPrivilegio } from '../services/adminGlobalService';
import { toApiError } from '../services/apiError';
import { GlobalAdminOnly } from './Empresas';

// ─── Relatório dos Administradores (bloco B01 — AJ-USR-01) ────────────────────
// Quem tem o perfil Administrador em alguma empresa e não tem o privilégio de
// administrador global (os que usavam a passagem sem empresa). O administrador
// global concede o privilégio a quem precisar.

export const AdministradoresGlobais: React.FC = () => (
  <GlobalAdminOnly title="Relatório de administradores">
    <Relatorio />
  </GlobalAdminOnly>
);

const Relatorio: React.FC = () => {
  const [rows, setRows] = useState<AdministradorSemPrivilegio[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [target, setTarget] = useState<AdministradorSemPrivilegio | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await adminGlobalService.relatorioAdministradores();
      setRows(res.data.data);
    } catch (err) {
      setError(toApiError(err, 'Verifique sua conexão e tente novamente.').message);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { void load(); }, [load]);

  const conceder = async () => {
    if (!target) return;
    try {
      await adminGlobalService.definir(target.user_id, true);
      notify.success(`Privilégio de administrador global concedido a ${target.name}.`);
      setTarget(null);
      await load();
    } catch (err) {
      setTarget(null);
      notify.error(toApiError(err, 'Erro ao alterar o privilégio de administrador global.').message);
    }
  };

  const columns: DataTableColumn<AdministradorSemPrivilegio>[] = [
    {
      id: 'usuario',
      header: 'Usuário',
      cell: r => (
        <div className="min-w-0">
          <div className="font-medium text-slate-900">{r.name}</div>
          <div className="mt-0.5 text-xs text-slate-600">{r.login} · {r.email}</div>
        </div>
      ),
    },
    { id: 'status', header: 'Situação', cell: r => <StatusBadge domain="usuario" status={r.status} /> },
    {
      id: 'empresas',
      header: 'Empresas com o perfil Administrador',
      cell: r => <span className="text-slate-700">{r.empresas.map(e => `${e.code} — ${e.name}`).join('; ')}</span>,
    },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: r => (
        <Button variant="ghost" size="sm" aria-label={`Conceder o privilégio de administrador global a ${r.name}`} onClick={() => setTarget(r)}>
          Conceder privilégio
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-5">
      <PageHeader
        title="Relatório de administradores"
        description="Usuários com o perfil Administrador em alguma empresa e sem o privilégio de administrador global."
      />
      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar o relatório." description={error} onRetry={() => void load()} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption="Administradores sem o privilégio de administrador global"
          data={rows}
          columns={columns}
          getRowId={r => String(r.user_id)}
          loading={loading && rows.length === 0}
          busy={loading && rows.length > 0}
          emptyState={<EmptyState icon={<ShieldCheck className="h-6 w-6" />} title="Nenhum administrador sem o privilégio." />}
        />
      )}
      <ConfirmDialog
        open={target !== null}
        title="Conceder privilégio"
        confirmLabel="Conceder privilégio"
        message={`${target?.name ?? ''} passará a ter o privilégio de administrador global.`}
        description="Todas as permissões de todos os módulos, em qualquer empresa, sem vínculo. A concessão vai para a auditoria."
        onConfirm={conceder}
        onCancel={() => setTarget(null)}
      />
    </div>
  );
};
