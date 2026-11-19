import React, { useState, useEffect } from 'react';
import api from '../services/api';
import { SearchableSelect } from '../components/SearchableSelect';
import { useParams } from 'react-router-dom';
import { ShieldAlert, CheckCircle, UserCheck } from 'lucide-react';

export const ApproveUser: React.FC = () => {
  const { token } = useParams<{ token: string }>();

  const [loading, setLoading] = useState(true);
  const [loadingMessage, setLoadingMessage] = useState('Carregando dados da solicitação...');
  const [errorMsg, setErrorMsg] = useState('');
  const [successMsg, setSuccessMsg] = useState('');
  
  const [requestData, setRequestData] = useState<any>(null);
  
  // Selection states
  const [roles, setRoles] = useState<any[]>([]);
  const [bus, setBus] = useState<any[]>([]);
  const [selectedRole, setSelectedRole] = useState('');
  const [selectedBU, setSelectedBU] = useState('');
  
  const [rejecting, setRejecting] = useState(false);
  const [rejectionReason, setRejectionReason] = useState('');

  const triggerLoading = (msg: string) => {
    setLoadingMessage(msg);
    setLoading(true);
  };

  const stopLoading = () => {
    setLoading(false);
    setLoadingMessage('');
  };

  useEffect(() => {
    const fetchPrerequisites = async () => {
      triggerLoading('Aguarde, validando link de aprovação e carregando dados corporativos...');
      try {
        // Validate Token
        const tokenRes = await api.get(`/approval/validate/${token}`);
        if (tokenRes.data && tokenRes.data.success) {
          setRequestData(tokenRes.data.data);
        }

        // Fetch BUs and Roles for selection
        const busRes = await api.get('/auth/business-units');
        const rolesRes = await api.get('/roles');
        
        setBus(busRes.data.data || []);
        setRoles(rolesRes.data.data || []);
        
        if (busRes.data.data?.length > 0) setSelectedBU(busRes.data.data[0].id.toString());
        if (rolesRes.data.data?.length > 0) setSelectedRole(rolesRes.data.data[0].id.toString());
      } catch (err: any) {
        setErrorMsg(err.response?.data?.error || 'Erro ao carregar solicitação de ativação.');
      } finally {
        stopLoading();
      }
    };

    fetchPrerequisites();
  }, [token]);

  const handleApprove = async () => {
    if (!selectedRole || !selectedBU) {
      setErrorMsg('Por favor, selecione a Business Unit e Perfil iniciais.');
      return;
    }

    triggerLoading('Aguarde, aprovando usuário e configurando acessos corporativos...');
    setErrorMsg('');
    setSuccessMsg('');

    try {
      const response = await api.post(`/approval/approve/${token}`, {
        role_id: parseInt(selectedRole, 10),
        business_unit_id: parseInt(selectedBU, 10)
      });

      if (response.data && response.data.success) {
        setSuccessMsg('O cadastro do usuário foi ativado com sucesso!');
        setRequestData(null);
      }
    } catch (err: any) {
      setErrorMsg(err.response?.data?.error || 'Erro ao aprovar o usuário.');
    } finally {
      stopLoading();
    }
  };

  const handleReject = async () => {
    if (!rejectionReason) {
      setErrorMsg('Por favor, descreva o motivo da rejeição.');
      return;
    }

    triggerLoading('Aguarde, processando a rejeição do cadastro...');
    setErrorMsg('');
    setSuccessMsg('');

    try {
      const response = await api.post(`/approval/reject/${token}`, {
        rejection_reason: rejectionReason
      });

      if (response.data && response.data.success) {
        setSuccessMsg('A solicitação de cadastro foi rejeitada.');
        setRequestData(null);
        setRejecting(false);
      }
    } catch (err: any) {
      setErrorMsg(err.response?.data?.error || 'Erro ao rejeitar o usuário.');
    } finally {
      stopLoading();
    }
  };

  return (
    <div className="min-h-screen bg-[#f3f4f6] flex items-center justify-center font-sans antialiased px-4 relative">
      {/* Premium Circular Loading Overlay */}
      {loading && (
        <div className="fixed inset-0 bg-white/80 backdrop-blur-sm flex flex-col items-center justify-center z-50 space-y-4">
          <div className="w-12 h-12 border-4 border-primary border-t-transparent rounded-full animate-spin"></div>
          <p className="text-xs font-bold text-foreground animate-pulse">{loadingMessage}</p>
        </div>
      )}

      <div className="max-w-md w-full bg-white border border-border rounded-lg shadow-sm p-8 space-y-6 relative overflow-hidden animate-fade-in">
        <div className="absolute top-0 left-0 right-0 h-1.5 bg-primary"></div>

        {/* Header */}
        <div className="text-center">
          <div className="inline-flex items-center justify-center w-12 h-12 rounded-lg bg-primary/10 text-primary mb-3">
            <UserCheck className="w-6 h-6" />
          </div>
          <h2 className="text-xl font-bold text-foreground">Aprovação de Login</h2>
          <p className="text-xs text-muted-foreground mt-1">Ativação segura de novas contas solicitantes</p>
        </div>

        {/* Alerts */}
        {errorMsg && (
          <div className="p-3 bg-red-50 border border-red-200 rounded-lg text-xs font-medium text-danger flex items-start">
            <ShieldAlert className="w-4 h-4 mr-2 flex-shrink-0" />
            <span>{errorMsg}</span>
          </div>
        )}

        {successMsg && (
          <div className="p-3 bg-green-50 border border-green-200 rounded-lg text-xs font-medium text-success flex items-start">
            <CheckCircle className="w-4 h-4 mr-2 flex-shrink-0" />
            <span>{successMsg}</span>
          </div>
        )}

        {/* Main Details block if valid request */}
        {requestData && (
          <div className="space-y-4">
            <div className="p-4 bg-secondary rounded-lg border border-border space-y-2">
              <h3 className="text-xs font-bold text-foreground uppercase tracking-wider border-b border-border pb-1">
                Ficha do Solicitante
              </h3>
              <p className="text-xs text-foreground font-medium"><span className="text-muted-foreground">Nome:</span> {requestData.user.name}</p>
              <p className="text-xs text-foreground font-medium"><span className="text-muted-foreground">E-mail:</span> {requestData.user.email}</p>
              <p className="text-xs text-foreground font-medium"><span className="text-muted-foreground">Login:</span> {requestData.user.login}</p>
              <p className="text-xs text-foreground font-medium"><span className="text-muted-foreground">Cargo:</span> {requestData.user.position || 'Não informado'}</p>
              <p className="text-xs text-foreground font-medium"><span className="text-muted-foreground">BU / Departamento:</span> {requestData.user.department || 'Não informado'}</p>
              <p className="text-xs text-foreground font-medium"><span className="text-muted-foreground">Origem:</span> {requestData.user.auth_type === 'ad' ? 'AD / LDAP Corporativo' : 'Cadastro Manual'}</p>
            </div>

            {!rejecting ? (
              <div className="space-y-4">
                <div className="grid grid-cols-2 gap-4">
                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">Business Unit Inicial</label>
                    <SearchableSelect
                      options={bus.map(b => ({ value: String(b.id), label: b.name }))}
                      value={selectedBU}
                      onChange={setSelectedBU}
                      placeholder="Selecione a BU"
                      emptyLabel="Nenhuma BU encontrada"
                    />
                  </div>

                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">Perfil / Papel Funcional</label>
                    <SearchableSelect
                      options={roles.map(r => ({ value: String(r.id), label: r.name }))}
                      value={selectedRole}
                      onChange={setSelectedRole}
                      placeholder="Selecione o papel"
                      emptyLabel="Nenhum papel encontrado"
                    />
                  </div>
                </div>

                <div className="flex space-x-3 pt-2">
                  <button
                    type="button"
                    onClick={() => setRejecting(true)}
                    className="flex-1 bg-white hover:bg-red-50 text-danger border border-red-200 py-2 rounded-lg text-xs font-bold transition-all"
                  >
                    Rejeitar Cadastro
                  </button>
                  <button
                    type="button"
                    onClick={handleApprove}
                    disabled={loading}
                    className="flex-1 bg-primary hover:bg-primary/95 text-white py-2 rounded-lg text-xs font-bold transition-all shadow-sm flex items-center justify-center"
                  >
                    Aprovar e Liberar
                  </button>
                </div>
              </div>
            ) : (
              <div className="space-y-4 animate-fade-in">
                <div className="space-y-1">
                  <label className="text-xs font-bold text-foreground block">Motivo da Rejeição</label>
                  <textarea
                    rows={3}
                    required
                    value={rejectionReason}
                    onChange={(e) => setRejectionReason(e.target.value)}
                    placeholder="Descreva o motivo para orientação do solicitante"
                    className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary"
                  />
                </div>

                <div className="flex space-x-3">
                  <button
                    type="button"
                    onClick={() => { setRejecting(false); setErrorMsg(''); }}
                    className="flex-1 bg-white hover:bg-secondary text-foreground border border-border py-2 rounded-lg text-xs font-bold transition-all"
                  >
                    Voltar
                  </button>
                  <button
                    type="button"
                    onClick={handleReject}
                    disabled={loading}
                    className="flex-1 bg-danger hover:bg-danger/95 text-white py-2 rounded-lg text-xs font-bold transition-all shadow-sm flex items-center justify-center"
                  >
                    Confirmar Rejeição
                  </button>
                </div>
              </div>
            )}
          </div>
        )}

        <div className="text-center pt-2 border-t border-border">
          <p className="text-[10px] text-muted-foreground">
            Central de Acessos — Gestão de Base Instalada
          </p>
        </div>
      </div>
    </div>
  );
};
