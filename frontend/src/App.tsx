import React from 'react';
import { BrowserRouter as Router, Routes, Route, Navigate } from 'react-router-dom';
import { AuthProvider, useAuth } from './context/AuthContext';
import { Login } from './pages/Login';
import { Register } from './pages/Register';
import { ResetPassword } from './pages/ResetPassword';
import { ApproveUser } from './pages/ApproveUser';
import { AuthenticatedLayout } from './layouts/AuthenticatedLayout';
import { Home } from './pages/Home';
import { Settings } from './pages/Settings';
import { CadastrosAuxiliares } from './pages/CadastrosAuxiliares';
import { Ativos } from './pages/Ativos';
import { Projetos } from './pages/Projetos';
import { Contratos } from './pages/Contratos';
import { Clientes } from './pages/Clientes';
import { BaseInstalada } from './pages/BaseInstalada';
import { AprovacaoUsuarios } from './pages/AprovacaoUsuarios';
import { Localidades } from './pages/Localidades';
import { EventosDominio } from './pages/EventosDominio';
import { AtivoDossie } from './pages/AtivoDossie';
import { ContratoDossie } from './pages/ContratoDossie';
import { BaseInstaladaHome } from './pages/BaseInstaladaHome';
import { BaseInstaladaProjeto } from './pages/BaseInstaladaProjeto';
import { Dashboard } from './pages/Dashboard';
import { Filiais } from './pages/Filiais';
import { IntegracoesEscopo } from './pages/IntegracoesEscopo';
import { WebhooksEventos } from './pages/WebhooksEventos';

const ProtectedRoute: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const { token, loading } = useAuth();

  if (loading) {
    return (
      <div className="min-h-screen bg-white flex items-center justify-center text-xs text-muted-foreground">
        Carregando sessão segura...
      </div>
    );
  }

  if (!token) {
    return <Navigate to="/login" replace />;
  }

  return <AuthenticatedLayout>{children}</AuthenticatedLayout>;
};

const AppRoutes: React.FC = () => {
  return (
    <Routes>
      {/* Public Pages */}
      <Route path="/login" element={<Login />} />
      <Route path="/register" element={<Register />} />
      <Route path="/forgot-password" element={<ResetPassword />} />
      <Route path="/reset-password" element={<ResetPassword />} />
      
      {/* Approval Single Link (Public bypass) */}
      <Route path="/approve/:token" element={<ApproveUser />} />

      {/* Protected Area */}
      <Route path="/" element={<ProtectedRoute><Home /></ProtectedRoute>} />
      <Route path="/settings/:tab" element={<ProtectedRoute><Settings /></ProtectedRoute>} />
      <Route path="/cadastros/:tab" element={<ProtectedRoute><CadastrosAuxiliares /></ProtectedRoute>} />
      <Route path="/cadastros" element={<ProtectedRoute><CadastrosAuxiliares /></ProtectedRoute>} />
      <Route path="/ativos" element={<ProtectedRoute><Ativos /></ProtectedRoute>} />
      <Route path="/projetos" element={<ProtectedRoute><Projetos /></ProtectedRoute>} />
      <Route path="/contratos" element={<ProtectedRoute><Contratos /></ProtectedRoute>} />
      <Route path="/clientes" element={<ProtectedRoute><Clientes /></ProtectedRoute>} />
      <Route path="/base-instalada" element={<ProtectedRoute><BaseInstaladaHome /></ProtectedRoute>} />
      <Route path="/base-instalada/projeto/:projectId" element={<ProtectedRoute><BaseInstaladaProjeto /></ProtectedRoute>} />
      {/* Rota da Base Instalada geral (vista completa sem filtro de projeto fixo) */}
      <Route path="/base-instalada/geral" element={<ProtectedRoute><BaseInstalada /></ProtectedRoute>} />
      {/* Tela dedicada de Aprovação de Usuários (autenticada, requer aprovacao_usuarios) */}
      <Route path="/aprovacoes/usuarios" element={<ProtectedRoute><AprovacaoUsuarios /></ProtectedRoute>} />
      <Route path="/localidades" element={<ProtectedRoute><Localidades /></ProtectedRoute>} />
      <Route path="/eventos-dominio" element={<ProtectedRoute><EventosDominio /></ProtectedRoute>} />
      <Route path="/ativos/:id/dossie" element={<ProtectedRoute><AtivoDossie /></ProtectedRoute>} />
      <Route path="/contratos/:id/dossie" element={<ProtectedRoute><ContratoDossie /></ProtectedRoute>} />
      <Route path="/dashboard" element={<ProtectedRoute><Dashboard /></ProtectedRoute>} />
      <Route path="/cadastros/filiais" element={<ProtectedRoute><Filiais /></ProtectedRoute>} />
      <Route path="/integracoes/escopo-contratado" element={<ProtectedRoute><IntegracoesEscopo /></ProtectedRoute>} />
      <Route path="/webhooks/eventos" element={<ProtectedRoute><WebhooksEventos /></ProtectedRoute>} />

      {/* Route Fallbacks */}
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
};

function App() {
  return (
    <Router>
      <AuthProvider>
        <AppRoutes />
      </AuthProvider>
    </Router>
  );
}

export default App;
