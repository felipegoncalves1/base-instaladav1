import React, { useEffect, useState } from 'react';
import { useAuth } from '../context/AuthContext';
import { useNavigate, Link } from 'react-router-dom';
import { ShieldAlert, CheckCircle, Info, Clock } from 'lucide-react';
import TechubLogo from '../components/TechubLogo';
import bgImg from '../assets/Fundopagelogin.png';
import { getAndClearSessionExpiredMessage } from '../hooks/useSessionTimeout';

export const Login: React.FC = () => {
  const { login } = useAuth();
  const navigate = useNavigate();

  const [loginVal, setLoginVal] = useState('');
  const [passwordVal, setPasswordVal] = useState('');

  const [loading, setLoading] = useState(false);
  const [loadingMessage, setLoadingMessage] = useState('');
  const [errorMsg, setErrorMsg] = useState('');
  const [successMsg, setSuccessMsg] = useState('');
  const [sessionExpiredMsg, setSessionExpiredMsg] = useState<string | null>(null);

  // Show session expired message when redirected from inactivity logout
  useEffect(() => {
    const msg = getAndClearSessionExpiredMessage();
    if (msg) setSessionExpiredMsg(msg);
  }, []);

  const triggerLoading = (msg: string) => {
    setLoadingMessage(msg);
    setLoading(true);
  };

  const stopLoading = () => {
    setLoading(false);
    setLoadingMessage('');
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!loginVal || !passwordVal) {
      setErrorMsg('Por favor, preencha todos os campos obrigatórios.');
      return;
    }

    triggerLoading('Aguarde, autenticando na rede corporativa...');
    setErrorMsg('');
    setSuccessMsg('');

    try {
      const payloadLogin = String(loginVal || '').trim();
      const response = await login(payloadLogin, passwordVal);
      if (response && response.accessToken) {
        navigate('/');
      } else if (response?.message) {
        setSuccessMsg(response.message);
      }
    } catch (err: any) {
      const isNetworkError =
        err?.message === 'Network Error' ||
        err?.code === 'ERR_NETWORK' ||
        (!err?.response && !err?.status);

      const rawMsg: string =
        err.response?.data?.message ||
        err.response?.data?.error ||
        err.message ||
        '';

      // Nunca exibir SQL, stack trace ou mensagens técnicas ao usuário
      const looksLikeSql = /^(select|insert|update|delete|create|drop|alter)\s/i.test(rawMsg);
      const looksLikeInfra = /ECONNRESET|ETIMEDOUT|ECONNREFUSED|EPIPE|PROTOCOL_|read ECONN/i.test(rawMsg);

      const userMsg = isNetworkError
        ? 'Não foi possível conectar ao servidor. Verifique sua conexão ou contate o suporte.'
        : looksLikeSql || looksLikeInfra
          ? 'Serviço temporariamente indisponível. Tente novamente em instantes.'
          : rawMsg || 'Erro ao efetuar login. Verifique suas credenciais.';

      setErrorMsg(userMsg);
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

        <div className="text-center">
          <div className="inline-flex items-center justify-center mb-3">
            <TechubLogo showBackground={true} className="mb-1" />
          </div>
          <h2 className="text-xl font-bold text-foreground">Gestão de Base Instalada</h2>
          <p className="text-xs text-muted-foreground mt-1">Conecte-se com seu login de rede corporativo</p>
        </div>

        {/* Session expired message — shown when redirected by inactivity logout */}
        {sessionExpiredMsg && (
          <div className="p-3 bg-amber-50 border border-amber-200 rounded-lg text-xs font-medium text-amber-700 flex items-start">
            <Clock className="w-4 h-4 mr-2 flex-shrink-0 mt-0.5" />
            <span>{sessionExpiredMsg}</span>
          </div>
        )}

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

        <form onSubmit={handleSubmit} className="space-y-4">
          <div className="space-y-1.5">
            <label className="text-xs font-bold text-foreground block">
              Login
            </label>
            <input
              type="text"
              required
              disabled={loading}
              value={loginVal}
              onChange={(e) => setLoginVal(e.target.value)}
              placeholder="Ex: teste.user"
              className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground placeholder:text-slate-300 focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:opacity-50"
            />
            <div className="flex items-start text-[10px] text-muted-foreground bg-secondary/50 p-2 rounded border border-border">
              <Info className="w-3.5 h-3.5 mr-2 text-primary flex-shrink-0" />
              <span>Insira seu login e senha de rede, ou <Link to="/register" className="text-primary font-medium hover:underline">solicite seu acesso</Link> para entrar.</span>
            </div>
          </div>

          <div className="space-y-1">
            <div className="flex items-center justify-between">
              <label className="text-xs font-bold text-foreground block">Senha</label>
              <Link to="/forgot-password" className="text-[10px] font-bold text-primary hover:underline">
                Esqueceu a senha?
              </Link>
            </div>
            <input
              type="password"
              required
              disabled={loading}
              value={passwordVal}
              onChange={(e) => setPasswordVal(e.target.value)}
              placeholder="••••••••"
              className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground placeholder:text-slate-300 focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:opacity-50"
            />
          </div>

          <button
            type="submit"
            disabled={loading}
            className="w-full bg-primary hover:bg-primary/95 text-white py-2.5 px-4 rounded-lg text-xs font-bold transition-all shadow-sm focus:outline-none focus:ring-2 focus:ring-primary/20 disabled:opacity-50 flex items-center justify-center"
          >
            {loading ? 'Autenticando...' : 'Entrar'}
          </button>
        </form>

        <div className="text-center pt-2 border-t border-border">
          <p className="text-[10px] text-muted-foreground">
            Ainda não possui acesso?{' '}
            <Link to="/register" className="font-bold text-primary hover:underline">
              Solicitar cadastro
            </Link>
          </p>
        </div>
      </div>
    </div>
  );
};
