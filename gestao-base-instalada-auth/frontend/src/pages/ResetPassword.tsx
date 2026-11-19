import React, { useState } from 'react';
import api from '../services/api';
import { useNavigate, useSearchParams, Link } from 'react-router-dom';
import { ShieldAlert, CheckCircle, ArrowLeft, Key } from 'lucide-react';
import TechubLogo from '../components/TechubLogo';

export const ResetPassword: React.FC = () => {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const token = searchParams.get('token');

  // Loading overlay states
  const [loading, setLoading] = useState(false);
  const [loadingMessage, setLoadingMessage] = useState('');

  // Forgot password states
  const [email, setEmail] = useState('');
  const [forgotSuccess, setForgotSuccess] = useState('');
  const [forgotError, setForgotError] = useState('');

  // Reset password states
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [resetSuccess, setResetSuccess] = useState('');
  const [resetError, setResetError] = useState('');

  const triggerLoading = (msg: string) => {
    setLoadingMessage(msg);
    setLoading(true);
  };

  const stopLoading = () => {
    setLoading(false);
    setLoadingMessage('');
  };

  const handleForgotSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!email) return;

    triggerLoading('Aguarde, enviando e-mail de redefinição de senha...');
    setForgotError('');
    setForgotSuccess('');

    try {
      const response = await api.post('/auth/forgot-password', { email });
      if (response.data && response.data.success) {
        setForgotSuccess('Instruções encaminhadas com sucesso. Verifique sua caixa de e-mail.');
        setEmail('');
      }
    } catch (err: any) {
      setForgotError(err.response?.data?.error || 'Erro ao processar solicitação de redefinição.');
    } finally {
      stopLoading();
    }
  };

  const handleResetSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newPassword || !confirmPassword) return;

    if (newPassword !== confirmPassword) {
      setResetError('As senhas digitadas não coincidem.');
      return;
    }

    const regex = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&#])[A-Za-z\d@$!%*?&#]{8,}$/;
    if (!regex.test(newPassword)) {
      setResetError('A senha deve possuir pelo menos 8 caracteres, incluindo uma letra maiúscula, uma minúscula, um número e um caractere especial (ex: !, @, #, $, %).');
      return;
    }

    triggerLoading('Aguarde, salvando sua nova senha...');
    setResetError('');
    setResetSuccess('');

    try {
      const response = await api.post('/auth/reset-password', {
        token,
        new_password: newPassword
      });

      if (response.data && response.data.success) {
        setResetSuccess('Sua senha foi redefinida com sucesso! Você será redirecionado para o login.');
        setTimeout(() => {
          navigate('/login');
        }, 3000);
      }
    } catch (err: any) {
      setResetError(err.response?.data?.error || 'Erro ao redefinir a senha. O link pode ser inválido ou expirado.');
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

        {/* Back Link */}
        <Link to="/login" className="inline-flex items-center text-xs font-bold text-muted-foreground hover:text-foreground transition-colors">
          <ArrowLeft className="w-4 h-4 mr-1" />
          Voltar para o Login
        </Link>

        {/* IF TOKEN IS PRESENT: RESET PASSWORD MODE */}
        {token ? (
          <>
            <div className="text-center">
              <div className="inline-flex items-center justify-center w-12 h-12 rounded-lg bg-primary/10 text-primary mb-3">
                <Key className="w-6 h-6" />
              </div>
              <h2 className="text-xl font-bold text-foreground">Definir Nova Senha</h2>
              <p className="text-xs text-muted-foreground mt-1">Crie uma senha de acesso forte</p>
            </div>

            {resetError && (
              <div className="p-3 bg-red-50 border border-red-200 rounded-lg text-xs font-medium text-danger flex items-start">
                <ShieldAlert className="w-4 h-4 mr-2 flex-shrink-0" />
                <span>{resetError}</span>
              </div>
            )}

            {resetSuccess && (
              <div className="p-3 bg-green-50 border border-green-200 rounded-lg text-xs font-medium text-success flex items-start">
                <CheckCircle className="w-4 h-4 mr-2 flex-shrink-0" />
                <span>{resetSuccess}</span>
              </div>
            )}

            <form onSubmit={handleResetSubmit} className="space-y-4">
              <div className="space-y-1">
                <label className="text-xs font-bold text-foreground block">Nova Senha</label>
                <input
                  type="password"
                  required
                  disabled={loading}
                  value={newPassword}
                  onChange={(e) => setNewPassword(e.target.value)}
                  placeholder="Mínimo de 8 caracteres"
                  className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:opacity-50"
                />

                {/* Indicadores de requisitos de senha forte */}
                <div className="mt-2 space-y-1 p-2.5 bg-slate-50 border border-slate-200 rounded-lg text-[9px] leading-tight">
                  <span className="font-bold text-slate-500 block mb-1">Requisitos da Senha:</span>
                  <div className="grid grid-cols-1 gap-1">
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${newPassword.length >= 8 ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${newPassword.length >= 8 ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Mínimo de 8 caracteres</span>
                    </div>
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${/[A-Z]/.test(newPassword) ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[A-Z]/.test(newPassword) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Pelo menos uma letra maiúscula</span>
                    </div>
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${/[a-z]/.test(newPassword) ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[a-z]/.test(newPassword) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Pelo menos uma letra minúscula</span>
                    </div>
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${/[0-9]/.test(newPassword) ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[0-9]/.test(newPassword) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Pelo menos um número</span>
                    </div>
                    <div className={`flex items-center font-semibold transition-colors duration-150 ${/[@$!%*?&#]/.test(newPassword) ? 'text-green-600' : 'text-slate-400'}`}>
                      <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[@$!%*?&#]/.test(newPassword) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                      <span>Pelo menos um caractere especial (ex: !, @, #, $, %)</span>
                    </div>
                  </div>
                </div>
              </div>

              <div className="space-y-1">
                <label className="text-xs font-bold text-foreground block">Confirmar Senha</label>
                <input
                  type="password"
                  required
                  disabled={loading}
                  value={confirmPassword}
                  onChange={(e) => setConfirmPassword(e.target.value)}
                  placeholder="Repita a nova senha"
                  className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:opacity-50"
                />

                {/* Confirmação de senha coincidente */}
                <div className="mt-2 space-y-1 p-2 bg-slate-50 border border-slate-200 rounded-lg text-[9px] leading-tight">
                  <div className={`flex items-center font-semibold transition-colors duration-150 ${confirmPassword && confirmPassword === newPassword ? 'text-green-600' : 'text-slate-400'}`}>
                    <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${confirmPassword && confirmPassword === newPassword ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                    <span>As senhas digitadas devem coincidir</span>
                  </div>
                </div>
              </div>

              <button
                type="submit"
                disabled={loading}
                className="w-full bg-primary hover:bg-primary/95 text-white py-2.5 px-4 rounded-lg text-xs font-bold transition-all shadow-sm focus:outline-none focus:ring-2 focus:ring-primary/20 disabled:opacity-50 flex items-center justify-center"
              >
                Atualizar Minha Senha
              </button>
            </form>
          </>
        ) : (
          /* OTHERWISE: REQUEST RECOVERY MODE */
          <>
            <div className="text-center">
              <div className="inline-flex items-center justify-center mb-3">
                <TechubLogo showBackground={true} className="mb-1" />
              </div>
              <h2 className="text-xl font-bold text-foreground">Recuperar Minha Senha</h2>
              <p className="text-xs text-muted-foreground mt-1">Nós enviaremos instruções de redefinição</p>
            </div>

            {forgotError && (
              <div className="p-3 bg-red-50 border border-red-200 rounded-lg text-xs font-medium text-danger flex items-start">
                <ShieldAlert className="w-4 h-4 mr-2 flex-shrink-0" />
                <span>{forgotError}</span>
              </div>
            )}

            {forgotSuccess && (
              <div className="p-3 bg-green-50 border border-green-200 rounded-lg text-xs font-medium text-success flex items-start">
                <CheckCircle className="w-4 h-4 mr-2 flex-shrink-0" />
                <span>{forgotSuccess}</span>
              </div>
            )}

            <form onSubmit={handleForgotSubmit} className="space-y-4">
              <div className="space-y-1">
                <label className="text-xs font-bold text-foreground block">E-mail Corporativo</label>
                <input
                  type="email"
                  required
                  disabled={loading}
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  placeholder="felipe.goncalves@tecnoset.com.br"
                  className="w-full text-xs font-medium border border-border rounded-lg px-4 py-2.5 bg-white text-foreground focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary disabled:opacity-50"
                />
              </div>

              <button
                type="submit"
                disabled={loading}
                className="w-full bg-primary hover:bg-primary/95 text-white py-2.5 px-4 rounded-lg text-xs font-bold transition-all shadow-sm focus:outline-none focus:ring-2 focus:ring-primary/20 disabled:opacity-50 flex items-center justify-center"
              >
                Enviar Link de Redefinição
              </button>
            </form>
          </>
        )}
      </div>
    </div>
  );
};
