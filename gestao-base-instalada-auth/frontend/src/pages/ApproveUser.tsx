import React, { useState, useEffect } from 'react';
import { useParams } from 'react-router-dom';
import { CheckCircle, UserCheck } from 'lucide-react';
import api from '../services/api';
import { SearchableSelect } from '../components/SearchableSelect';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { Button, Field, FormAlert, Spinner, Textarea } from '../components/ui';
import { useDocumentTitle } from '../hooks/useDocumentTitle';
import { notifyApprovalsChanged } from '../hooks/usePendingApprovalsCount';
import { authTypeLabel } from '../utils/enumLabels';

export const ApproveUser: React.FC = () => {
  const { token } = useParams<{ token: string }>();
  useDocumentTitle('Aprovar cadastro');

  const [loading, setLoading] = useState(true);
  const [approving, setApproving] = useState(false);
  const [errorMsg, setErrorMsg] = useState('');
  const [successMsg, setSuccessMsg] = useState('');

  const [requestData, setRequestData] = useState<any>(null);

  // Seleção inicial de acesso
  const [roles, setRoles] = useState<any[]>([]);
  const [bus, setBus] = useState<any[]>([]);
  const [selectedRole, setSelectedRole] = useState('');
  const [selectedBU, setSelectedBU] = useState('');
  const [fieldErrors, setFieldErrors] = useState<{ bu?: string; role?: string }>({});

  // Rejeição (confirmação com motivo obrigatório)
  const [rejectOpen, setRejectOpen] = useState(false);
  const [rejectionReason, setRejectionReason] = useState('');
  const [rejectError, setRejectError] = useState('');

  useEffect(() => {
    const fetchPrerequisites = async () => {
      setLoading(true);
      try {
        // Valida o token
        const tokenRes = await api.get(`/approval/validate/${token}`);
        if (tokenRes.data && tokenRes.data.success) {
          setRequestData(tokenRes.data.data);
        }

        // Empresas (só código e nome das Ativas — AJ-USR-02) e perfis para a seleção
        const busRes = await api.get('/auth/business-units');
        const rolesRes = await api.get('/roles');

        setBus(busRes.data.data || []);
        setRoles(rolesRes.data.data || []);

        if (busRes.data.data?.length > 0) setSelectedBU(String(busRes.data.data[0].code));
        if (rolesRes.data.data?.length > 0) setSelectedRole(rolesRes.data.data[0].id.toString());
      } catch (err: any) {
        setErrorMsg(err.response?.data?.error || 'Erro ao carregar solicitação de ativação.');
      } finally {
        setLoading(false);
      }
    };

    fetchPrerequisites();
  }, [token]);

  const handleApprove = async () => {
    const nextErrors = {
      bu: selectedBU ? undefined : 'Selecione a empresa inicial.',
      role: selectedRole ? undefined : 'Selecione o perfil inicial.',
    };
    setFieldErrors(nextErrors);
    if (nextErrors.bu || nextErrors.role) return;

    setApproving(true);
    setErrorMsg('');
    setSuccessMsg('');

    try {
      const response = await api.post(`/approval/approve/${token}`, {
        role_id: parseInt(selectedRole, 10),
        business_unit_code: selectedBU,
      });

      if (response.data && response.data.success) {
        setSuccessMsg('O cadastro do usuário foi ativado com sucesso!');
        setRequestData(null);
        notifyApprovalsChanged();
      }
    } catch (err: any) {
      setErrorMsg(err.response?.data?.error || 'Erro ao aprovar o usuário.');
    } finally {
      setApproving(false);
    }
  };

  const handleReject = async () => {
    if (!rejectionReason.trim()) {
      setRejectError('Descreva o motivo da rejeição.');
      document.getElementById('aprovacao-link-motivo')?.focus();
      return;
    }

    setErrorMsg('');
    setSuccessMsg('');

    try {
      const response = await api.post(`/approval/reject/${token}`, {
        rejection_reason: rejectionReason,
      });

      if (response.data && response.data.success) {
        setSuccessMsg('A solicitação de cadastro foi rejeitada.');
        setRequestData(null);
        notifyApprovalsChanged();
      }
      setRejectOpen(false);
    } catch (err: any) {
      setRejectOpen(false);
      setErrorMsg(err.response?.data?.error || 'Erro ao rejeitar o usuário.');
    }
  };

  const requester = requestData?.user;

  return (
    <div className="flex min-h-screen items-center justify-center bg-slate-100 px-4 py-10 font-sans antialiased">
      <main className="relative w-full max-w-lg space-y-6 overflow-hidden rounded-xl border border-slate-200 bg-white p-8 shadow-sm">
        <div className="absolute left-0 right-0 top-0 h-1.5 bg-brand" aria-hidden="true" />

        <header className="text-center">
          <div className="mb-3 inline-flex h-12 w-12 items-center justify-center rounded-lg bg-brand-50 text-brand-700" aria-hidden="true">
            <UserCheck className="h-6 w-6" />
          </div>
          <h1 className="text-2xl font-semibold text-slate-900">Aprovar cadastro</h1>
          <p className="mt-1 text-sm text-slate-600">Ativação segura de novas contas solicitantes.</p>
        </header>

        {loading && (
          <div role="status" className="flex items-center justify-center gap-2 py-6 text-sm text-slate-600">
            <Spinner className="h-5 w-5" />
            Carregando dados da solicitação...
          </div>
        )}

        {errorMsg && <FormAlert>{errorMsg}</FormAlert>}

        {successMsg && (
          <div role="status" className="flex items-start gap-2 rounded-lg border border-success-border bg-success-bg px-3 py-2.5 text-sm text-success-fg">
            <CheckCircle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
            <span>{successMsg}</span>
          </div>
        )}

        {!loading && requester && (
          <div className="space-y-5">
            <section aria-labelledby="aprovacao-link-solicitante" className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4">
              <h2 id="aprovacao-link-solicitante" className="text-base font-semibold text-slate-900">Dados do solicitante</h2>
              <dl className="grid grid-cols-1 gap-x-4 gap-y-2 sm:grid-cols-2">
                {[
                  ['Nome', requester.name],
                  ['E-mail', requester.email],
                  ['Login', requester.login],
                  ['Cargo', requester.position || 'Não informado'],
                  ['Departamento', requester.department || 'Não informado'],
                  ['Tipo de login', authTypeLabel(requester.auth_type)],
                ].map(([label, value]) => (
                  <div key={label} className="min-w-0">
                    <dt className="text-xs font-medium text-slate-600">{label}</dt>
                    <dd className="truncate text-sm font-medium text-slate-900" title={value}>{value}</dd>
                  </div>
                ))}
              </dl>
            </section>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <Field label="Empresa inicial" required error={fieldErrors.bu}>
                <SearchableSelect
                  options={bus.map(b => ({ value: String(b.code), label: `${b.code} - ${b.name}` }))}
                  value={selectedBU}
                  onChange={v => { setSelectedBU(v); setFieldErrors(e => ({ ...e, bu: undefined })); }}
                  placeholder="Selecione a empresa"
                  clearable={false}
                  noResultsText="Nenhuma empresa encontrada"
                />
              </Field>

              <Field label="Perfil inicial" required error={fieldErrors.role}>
                <SearchableSelect
                  options={roles.map(r => ({ value: String(r.id), label: r.name }))}
                  value={selectedRole}
                  onChange={v => { setSelectedRole(v); setFieldErrors(e => ({ ...e, role: undefined })); }}
                  placeholder="Selecione o perfil"
                  clearable={false}
                  noResultsText="Nenhum perfil encontrado"
                />
              </Field>
            </div>

            <div className="flex flex-col-reverse gap-3 sm:flex-row">
              <Button
                variant="secondary"
                fullWidth
                onClick={() => { setRejectError(''); setRejectOpen(true); }}
                disabled={approving}
              >
                Rejeitar cadastro
              </Button>
              <Button fullWidth onClick={handleApprove} loading={approving} loadingText="Aprovando...">
                Aprovar e liberar acesso
              </Button>
            </div>
          </div>
        )}

        <footer className="border-t border-slate-200 pt-3 text-center">
          <p className="text-xs text-slate-600">Central de Acessos — Gestão de Base Instalada</p>
        </footer>
      </main>

      <ConfirmDialog
        open={rejectOpen}
        variant="destructive"
        title="Rejeitar cadastro"
        confirmLabel="Rejeitar cadastro"
        message={`O cadastro de ${requester?.name ?? 'este solicitante'} será rejeitado e o acesso não será liberado.`}
        onConfirm={handleReject}
        onCancel={() => setRejectOpen(false)}
      >
        <Field id="aprovacao-link-motivo" label="Motivo da rejeição" required error={rejectError}>
          <Textarea
            rows={3}
            value={rejectionReason}
            onChange={e => { setRejectionReason(e.target.value); if (rejectError) setRejectError(''); }}
            placeholder="Descreva o motivo para orientação do solicitante"
          />
        </Field>
      </ConfirmDialog>
    </div>
  );
};
