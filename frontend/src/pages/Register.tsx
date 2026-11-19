import React, { useState } from 'react';
import api from '../services/api';
import { Link, useSearchParams } from 'react-router-dom';
import { ShieldAlert, CheckCircle, ArrowLeft } from 'lucide-react';
import TechubLogo from '../components/TechubLogo';
import bgImg from '../assets/Fundopagelogin.png';

const DEPARTAMENTOS_LISTA = ['Operações', 'Comercial', 'TI', 'Backoffice', 'Financeiro', 'Compras', 'RH', 'Administração', 'Auditoria', 'Outro'];
const CARGOS_LISTA = ['Estagiário', 'Assistente', 'Analista', 'Especialista', 'Coordenador', 'Supervisor', 'Gestor', 'Gerente', 'Diretor', 'Administrador', 'Outro'];

export const Register: React.FC = () => {
  const [searchParams] = useSearchParams();
  const initialLogin = searchParams.get('login') || '';

  const [step, setStep] = useState<'check' | 'form'>('check');
  const [existsInAd, setExistsInAd] = useState(false);

  const [name, setName] = useState('');
  const [email, setEmail] = useState('');
  const [login, setLogin] = useState(initialLogin);
  const [authType, setAuthType] = useState('local');
  const [password, setPassword] = useState('');
  const [department, setDepartment] = useState('');
  const [position, setPosition] = useState('');

  const [loading, setLoading] = useState(false);
  const [loadingMessage, setLoadingMessage] = useState('');
  const [errorMsg, setErrorMsg] = useState('');
  const [successMsg, setSuccessMsg] = useState('');
  const [adWarningMsg, setAdWarningMsg] = useState('');

  const triggerLoading = (msg: string) => {
    setLoadingMessage(msg);
    setLoading(true);
  };

  const stopLoading = () => {
    setLoading(false);
    setLoadingMessage('');
  };

  const checkADUser = async (username: string) => {
    const typedLogin = String(username || '').trim();
    if (!typedLogin) {
      setErrorMsg('Informe o login corporativo para consulta no Active Directory.');
      return;
    }

    triggerLoading('Aguarde, consultando usuário no domínio AD/LDAP...');
    setErrorMsg('');
    setSuccessMsg('');
    setAdWarningMsg('');
    try {
      const res = await api.post('/auth/check-ad', { login: typedLogin });
      if (res.data?.success && res.data.data.existsInAd) {
        const normalized = res.data.data || {};
        const fullName = normalized.fullName || normalized.name || '';
        const usernameFromAd = normalized.username || normalized.login || typedLogin;
        const corporateEmail = normalized.email || '';
        const dept = normalized.department || '';
        const role = normalized.position || normalized.title || '';

        setName(fullName);
        setEmail(corporateEmail);
        setLogin(usernameFromAd);
        setDepartment(dept);
        setPosition(role);
        setAuthType('ad');
        setExistsInAd(true);
        setStep('form');

        const missingFields: string[] = [];
        if (!fullName) missingFields.push('Nome Completo');
        if (!corporateEmail) missingFields.push('E-mail Corporativo');
        if (!dept) missingFields.push('Departamento / Setor');
        if (!role) missingFields.push('Cargo / Função');

        if (missingFields.length > 0) {
          setAdWarningMsg(`Alguns campos não vieram do AD (${missingFields.join(', ')}). Você pode completar manualmente antes de solicitar.`);
        }

        setSuccessMsg('Usuário AD localizado com sucesso. Confira os dados e clique em "Solicitar Meu Acesso".');
      } else {
        setName('');
        setEmail('');
        setLogin(typedLogin);
        setDepartment('');
        setPosition('');
        setAuthType('ad');
        setExistsInAd(false);
        setStep('check');
        setErrorMsg('Usuário não localizado no Active Directory. Corrija o login de rede e tente novamente.');
      }
    } catch (err: any) {
      setErrorMsg(
        err.response?.data?.message ||
        err.response?.data?.error ||
        'Erro ao consultar login no Active Directory corporativo.'
      );
    } finally {
      stopLoading();
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();

    const requiredBase = Boolean(name && email && login && authType);
    const requiredLocal = authType === 'local' ? Boolean(password) : true;

    if (!requiredBase || !requiredLocal) {
      setErrorMsg('Por favor, preencha todos os campos obrigatórios.');
      return;
    }

    if (authType === 'local') {
      const regex = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&#])[A-Za-z\d@$!%*?&#]{8,}$/;
      if (!regex.test(password)) {
        setErrorMsg('A senha deve possuir pelo menos 8 caracteres, incluindo uma letra maiúscula, uma minúscula, um número e um caractere especial (ex: !, @, #, $, %).');
        return;
      }
    }

    triggerLoading('Aguarde, processando sua solicitação de cadastro...');
    setErrorMsg('');
    setSuccessMsg('');

    try {
      const response = await api.post('/auth/register', {
        name: String(name).trim(),
        email: String(email).trim(),
        login: String(login).trim(),
        auth_type: authType,
        password: authType === 'local' ? password : null,
        position: position || null,
        department: department || null
      });

      if (response.data && response.data.success) {
        setSuccessMsg(response.data.data.message || 'Solicitação de cadastro enviada para análise.');
        setName('');
        setEmail('');
        setLogin('');
        setPassword('');
        setDepartment('');
        setPosition('');
        setStep('check');
        setAdWarningMsg('');
      }
    } catch (err: any) {
      setErrorMsg(err.response?.data?.error || 'Erro ao submeter solicitação de cadastro.');
    } finally {
      stopLoading();
    }
  };

  return (
    <div className="min-h-screen bg-[#f3f4f6] flex items-center justify-center font-sans antialiased px-4 relative overflow-hidden">
      {/* Background Image Esmaecido com Contraste */}
      <div className="absolute inset-0 z-0 select-none pointer-events-none">
        <img
          src={bgImg}
          alt="Plano de Fundo"
          className="w-full h-full object-cover opacity-[0.35] grayscale"
        />
        <div className="absolute inset-0 bg-gradient-to-b from-[#f3f4f6]/50 via-transparent to-[#f3f4f6]/80"></div>
      </div>

      {loading && (
        <div className="fixed inset-0 bg-white/80 backdrop-blur-sm flex flex-col items-center justify-center z-50 space-y-4">
          <div className="w-12 h-12 border-4 border-primary border-t-transparent rounded-full animate-spin"></div>
          <p className="text-xs font-bold text-foreground animate-pulse">{loadingMessage}</p>
        </div>
      )}

      <div className="max-w-md w-full bg-white border border-border rounded-lg shadow-sm p-8 space-y-6 relative z-10 overflow-hidden animate-fade-in">
        <div className="absolute top-0 left-0 right-0 h-1.5 bg-primary"></div>

        <Link to="/login" className="inline-flex items-center text-xs font-bold text-muted-foreground hover:text-foreground transition-colors">
          <ArrowLeft className="w-4 h-4 mr-1" />
          Voltar para o Login
        </Link>

        <div className="text-center">
          <div className="inline-flex items-center justify-center mb-3">
            <TechubLogo showBackground={true} className="mb-1" />
          </div>
          <h2 className="text-xl font-bold text-foreground">Solicitar Acesso</h2>
          <p className="text-xs text-muted-foreground mt-1">Preencha sua ficha para liberação do cadastro corporativo</p>
        </div>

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

        {adWarningMsg && (
          <div className="p-3 bg-amber-50 border border-amber-200 rounded-lg text-xs font-medium text-amber-700 flex items-start">
            <span>{adWarningMsg}</span>
          </div>
        )}

        {step === 'check' ? (
          <div className="space-y-4">
            <form onSubmit={(e) => { e.preventDefault(); checkADUser(login); }} className="space-y-4">
              <div className="space-y-1">
                <label className="text-xs font-bold text-foreground block">Login Corporativo / Rede</label>
                <input
                  type="text"
                  required
                  disabled={loading}
                  value={login}
                  onChange={(e) => setLogin(e.target.value)}
                  placeholder="Ex: teste.user"
                  className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground placeholder:text-slate-300 focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:opacity-50"
                />
                <p className="text-[10px] text-muted-foreground">A consulta usa a conta de serviço LDAP configurada no sistema.</p>
              </div>
              <button
                type="submit"
                disabled={loading || !login}
                className="w-full bg-primary hover:bg-primary/95 text-white py-2.5 px-4 rounded-lg text-xs font-bold transition-all shadow-sm focus:outline-none focus:ring-2 focus:ring-primary/20 disabled:opacity-50 flex items-center justify-center"
              >
                Consultar Dados no AD
              </button>
            </form>

            {errorMsg && (
              <div className="pt-4 border-t border-border mt-2 flex flex-col items-center">
                <p className="text-[11px] text-muted-foreground mb-2 text-center leading-normal">
                  Não possui conta de rede corporativa (AD) ou deseja solicitar o cadastro manual?
                </p>
                <button
                  type="button"
                  onClick={() => {
                    setAuthType('local');
                    setExistsInAd(false);
                    setStep('form');
                    setErrorMsg('');
                    setSuccessMsg('');
                    setName('');
                    setEmail('');
                    setDepartment('');
                    setPosition('');
                    setPassword('');
                  }}
                  className="w-full bg-white border border-primary text-primary hover:bg-primary/5 py-2 px-4 rounded-lg text-xs font-bold transition-all flex items-center justify-center"
                >
                  Solicitar Cadastro Manual
                </button>
              </div>
            )}
          </div>
        ) : (
          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="space-y-1">
              <label className="text-xs font-bold text-foreground block">Nome Completo</label>
              <input
                type="text"
                required
                disabled={loading || (existsInAd && !!name)}
                value={name}
                onChange={(e) => setName(e.target.value)}
                placeholder="Ex: Teste User"
                className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground placeholder:text-slate-300 focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:bg-[#f9fafb] disabled:text-muted-foreground disabled:cursor-not-allowed"
              />
            </div>

            <div className="space-y-1">
              <label className="text-xs font-bold text-foreground block">E-mail Corporativo</label>
              <input
                type="email"
                required
                disabled={loading || (existsInAd && !!email)}
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                placeholder="Ex: teste.user@empresa.local"
                className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground placeholder:text-slate-300 focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:bg-[#f9fafb] disabled:text-muted-foreground disabled:cursor-not-allowed"
              />
            </div>

            <div className="space-y-1">
              <label className="text-xs font-bold text-foreground block">Tipo de Autenticação</label>
              <select
                disabled
                value={authType}
                className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-[#f9fafb] text-muted-foreground cursor-not-allowed"
              >
                <option value="local">Senha Local (Manual)</option>
                <option value="ad">Conta AD (Corporativo)</option>
              </select>
            </div>

            <div className="grid grid-cols-2 gap-4">
              <div className="space-y-1">
                <label className="text-xs font-bold text-foreground block">Departamento / Setor</label>
                <select
                  disabled={loading}
                  value={department}
                  onChange={(e) => setDepartment(e.target.value)}
                  className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:opacity-50"
                >
                  <option value="">Selecione...</option>
                  {DEPARTAMENTOS_LISTA.map(d => <option key={d} value={d}>{d}</option>)}
                </select>
              </div>

              <div className="space-y-1">
                <label className="text-xs font-bold text-foreground block">Cargo / Função</label>
                <select
                  disabled={loading}
                  value={position}
                  onChange={(e) => setPosition(e.target.value)}
                  className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:opacity-50"
                >
                  <option value="">Selecione...</option>
                  {CARGOS_LISTA.map(c => <option key={c} value={c}>{c}</option>)}
                </select>
              </div>
            </div>

            {!existsInAd && (
              <div className="space-y-1">
                <label className="text-xs font-bold text-foreground block">Nova Senha</label>
                <input
                  type="password"
                  required
                  disabled={loading}
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  placeholder="Mínimo 8 caracteres"
                  className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground placeholder:text-slate-300 focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary"
                />
                
                {/* Indicadores de requisitos de senha forte */}
                <div className="mt-2 space-y-1 p-2.5 bg-slate-50 border border-slate-200 rounded-lg text-[9px] leading-tight">
                  <span className="font-bold text-slate-500 block mb-1">Requisitos da Senha:</span>
                  <div className="grid grid-cols-1 gap-1">
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${password.length >= 8 ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${password.length >= 8 ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Mínimo de 8 caracteres</span>
                    </div>
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${/[A-Z]/.test(password) ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[A-Z]/.test(password) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Pelo menos uma letra maiúscula</span>
                    </div>
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${/[a-z]/.test(password) ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[a-z]/.test(password) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Pelo menos uma letra minúscula</span>
                    </div>
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${/[0-9]/.test(password) ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[0-9]/.test(password) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Pelo menos um número</span>
                    </div>
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${/[@$!%*?&#]/.test(password) ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[@$!%*?&#]/.test(password) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Pelo menos um caractere especial (ex: !, @, #, $, %)</span>
                    </div>
                  </div>
                </div>
              </div>
            )}

            <div className="flex flex-col space-y-3 pt-2">
              <button
                type="submit"
                disabled={loading}
                className="w-full bg-primary hover:bg-primary/95 text-white py-2.5 px-4 rounded-lg text-xs font-bold transition-all shadow-sm focus:outline-none focus:ring-2 focus:ring-primary/20 disabled:opacity-50 flex items-center justify-center"
              >
                Solicitar Meu Acesso
              </button>

              <button
                type="button"
                onClick={() => { setStep('check'); setSuccessMsg(''); setErrorMsg(''); setAdWarningMsg(''); }}
                className="text-xs text-primary font-bold hover:underline"
              >
                Voltar e alterar Login de Rede
              </button>
            </div>
          </form>
        )}
      </div>
    </div>
  );
};
