import React, { Suspense, lazy } from 'react';
import { BrowserRouter as Router, Routes, Route, Navigate, Outlet } from 'react-router-dom';
import { AuthProvider, useAuth } from './context/AuthContext';
import { AppToaster } from './components/ui/Toast';
import { NewVersionNotice } from './version/NewVersionNotice';
import { TooltipProvider } from './components/ui/Tooltip';
import { NotFoundPage } from './components/NotFoundPage';
import { FullPageLoader, PageSkeleton } from './components/PageLoader';

// ─── Telas carregadas sob demanda (UX-027) ───────────────────────────────────
// Cada tela vira um pedaço separado do build: o login não baixa Configurações.
const page = <K extends string>(loader: () => Promise<Record<K, React.ComponentType>>, name: K) =>
  lazy(() => loader().then(mod => ({ default: mod[name] })));

// O shell autenticado também é carregado sob demanda: o login não baixa menu,
// paleta de comando e diálogos.
const AuthenticatedLayout = lazy(() =>
  import('./layouts/AuthenticatedLayout').then(mod => ({ default: mod.AuthenticatedLayout })),
);

const Login = page(() => import('./pages/Login'), 'Login');
const SelecionarEmpresa = page(() => import('./pages/SelecionarEmpresa'), 'SelecionarEmpresa');
const Register = page(() => import('./pages/Register'), 'Register');
const ResetPassword = page(() => import('./pages/ResetPassword'), 'ResetPassword');
const ApproveUser = page(() => import('./pages/ApproveUser'), 'ApproveUser');
const Home = page(() => import('./pages/Home'), 'Home');
const Settings = page(() => import('./pages/Settings'), 'Settings');
const CadastrosAuxiliares = page(() => import('./pages/CadastrosAuxiliares'), 'CadastrosAuxiliares');
const Ativos = page(() => import('./pages/Ativos'), 'Ativos');
const Projetos = page(() => import('./pages/Projetos'), 'Projetos');
const Contratos = page(() => import('./pages/Contratos'), 'Contratos');
const Clientes = page(() => import('./pages/Clientes'), 'Clientes');
const VinculosClientes = page(() => import('./pages/VinculosClientes'), 'VinculosClientes');
const BaseInstalada = page(() => import('./pages/BaseInstalada'), 'BaseInstalada');
const AprovacaoUsuarios = page(() => import('./pages/AprovacaoUsuarios'), 'AprovacaoUsuarios');
const Localidades = page(() => import('./pages/Localidades'), 'Localidades');
const EventosDominio = page(() => import('./pages/EventosDominio'), 'EventosDominio');
const AtivoDossie = page(() => import('./pages/AtivoDossie'), 'AtivoDossie');
const ContratoDossie = page(() => import('./pages/ContratoDossie'), 'ContratoDossie');
const BaseInstaladaHome = page(() => import('./pages/BaseInstaladaHome'), 'BaseInstaladaHome');
const BaseInstaladaProjeto = page(() => import('./pages/BaseInstaladaProjeto'), 'BaseInstaladaProjeto');
const BaseInstaladaPendenciasOe = page(() => import('./pages/BaseInstaladaPendenciasOe'), 'BaseInstaladaPendenciasOe');
const SolicitacoesOe = page(() => import('./pages/SolicitacoesOe'), 'SolicitacoesOe');
const SolicitacaoOeAnalise = page(() => import('./pages/SolicitacaoOeAnalise'), 'SolicitacaoOeAnalise');
const Dashboard = page(() => import('./pages/Dashboard'), 'Dashboard');
const Filiais = page(() => import('./pages/Filiais'), 'Filiais');
const IntegracoesEscopo = page(() => import('./pages/IntegracoesEscopo'), 'IntegracoesEscopo');
const PendenciasIntegracao = page(() => import('./pages/PendenciasIntegracao'), 'PendenciasIntegracao');
const WebhooksEventos = page(() => import('./pages/WebhooksEventos'), 'WebhooksEventos');
const Empresas = page(() => import('./pages/Empresas'), 'Empresas');
const AdministradoresGlobais = page(() => import('./pages/AdministradoresGlobais'), 'AdministradoresGlobais');
const ConversaoFiliais = page(() => import('./pages/ConversaoFiliais'), 'ConversaoFiliais');
const ConversaoProjetos = page(() => import('./pages/ConversaoProjetos'), 'ConversaoProjetos');
const ConversaoCatalogo = page(() => import('./pages/ConversaoCatalogo'), 'ConversaoCatalogo');
const ConversaoContratosAtivos = page(() => import('./pages/ConversaoContratosAtivos'), 'ConversaoContratosAtivos');
const ConversaoLocalidades = page(() => import('./pages/ConversaoLocalidades'), 'ConversaoLocalidades');

/**
 * Área autenticada: o shell fica montado entre as navegações e só o conteúdo
 * da tela troca (com esqueleto enquanto o código da tela carrega).
 */
export const ProtectedLayout: React.FC = () => {
  const { token, loading, user, requiresBusinessUnitSelection } = useAuth();

  if (loading) {
    return <FullPageLoader message="Carregando sessão segura..." />;
  }

  if (!token) {
    return <Navigate to="/login" replace />;
  }

  // CTX-01: com mais de uma empresa disponível e nenhuma escolhida, a tela "Selecione a empresa" (no layout do login) vem antes de qualquer
  // menu ou dado; com uma só, o servidor já a assumiu.
  if (user && requiresBusinessUnitSelection) {
    return (
      <Suspense fallback={<FullPageLoader message="Carregando..." />}>
        <SelecionarEmpresa />
      </Suspense>
    );
  }

  return (
    <Suspense fallback={<FullPageLoader message="Carregando..." />}>
      <AuthenticatedLayout>
        <Suspense fallback={<PageSkeleton />}>
          <Outlet />
        </Suspense>
      </AuthenticatedLayout>
    </Suspense>
  );
};

const PublicSuspense: React.FC<{ children: React.ReactNode }> = ({ children }) => (
  <Suspense fallback={<FullPageLoader />}>{children}</Suspense>
);

const AppRoutes: React.FC = () => {
  return (
    <Routes>
      {/* Public Pages */}
      <Route path="/login" element={<PublicSuspense><Login /></PublicSuspense>} />
      <Route path="/register" element={<PublicSuspense><Register /></PublicSuspense>} />
      <Route path="/forgot-password" element={<PublicSuspense><ResetPassword /></PublicSuspense>} />
      <Route path="/reset-password" element={<PublicSuspense><ResetPassword /></PublicSuspense>} />

      {/* Approval Single Link (Public bypass) */}
      <Route path="/approve/:token" element={<PublicSuspense><ApproveUser /></PublicSuspense>} />

      {/* Protected Area */}
      <Route element={<ProtectedLayout />}>
        <Route path="/" element={<Home />} />
        {/* Compatibilidade: atalho antigo da Início (OBS-02) */}
        <Route path="/settings/approvals" element={<Navigate to="/aprovacoes/usuarios" replace />} />
        <Route path="/settings/:tab" element={<Settings />} />
        <Route path="/cadastros/:tab" element={<CadastrosAuxiliares />} />
        <Route path="/cadastros" element={<CadastrosAuxiliares />} />
        <Route path="/ativos" element={<Ativos />} />
        <Route path="/projetos" element={<Projetos />} />
        <Route path="/contratos" element={<Contratos />} />
        <Route path="/clientes" element={<Clientes />} />
        <Route path="/vinculos-clientes" element={<VinculosClientes />} />
        <Route path="/base-instalada" element={<BaseInstaladaHome />} />
        <Route path="/base-instalada/projeto/:projectId" element={<BaseInstaladaProjeto />} />
        {/* Rota da Base Instalada geral (vista completa sem filtro de projeto fixo) */}
        <Route path="/base-instalada/geral" element={<BaseInstalada />} />
        {/* Bloco B11 (ABI-10): ciclos com pendência para o OE (segue a abrangência) */}
        <Route path="/base-instalada/pendencias-oe" element={<BaseInstaladaPendenciasOe />} />
        {/* Bloco B13 (ABI-02): a fila das Solicitações de Conciliação do Novo OE (segue a abrangência) */}
        <Route path="/solicitacoes-oe" element={<SolicitacoesOe />} />
        {/* Bloco B14 (ABI-03 e ABI-04): a análise e a decisão de uma Solicitação de Conciliação (segue a abrangência) */}
        <Route path="/solicitacoes-oe/:id" element={<SolicitacaoOeAnalise />} />
        {/* Tela dedicada de Aprovação de Usuários (autenticada, requer aprovacao_usuarios) */}
        <Route path="/aprovacoes/usuarios" element={<AprovacaoUsuarios />} />
        <Route path="/localidades" element={<Localidades />} />
        <Route path="/eventos-dominio" element={<EventosDominio />} />
        <Route path="/ativos/:id/dossie" element={<AtivoDossie />} />
        <Route path="/contratos/:id/dossie" element={<ContratoDossie />} />
        <Route path="/dashboard" element={<Dashboard />} />
        <Route path="/cadastros/filiais" element={<Filiais />} />
        <Route path="/integracoes/escopo-contratado" element={<IntegracoesEscopo />} />
        <Route path="/integracoes/pendencias" element={<PendenciasIntegracao />} />
        <Route path="/webhooks/eventos" element={<WebhooksEventos />} />
        {/* Administração Global (bloco B01): só do administrador global */}
        <Route path="/admin-global/empresas" element={<Empresas />} />
        <Route path="/admin-global/administradores" element={<AdministradoresGlobais />} />
        <Route path="/admin-global/conversao-filiais" element={<ConversaoFiliais />} />
        <Route path="/admin-global/conversao-projetos" element={<ConversaoProjetos />} />
        <Route path="/admin-global/conversao-catalogo" element={<ConversaoCatalogo />} />
        <Route path="/admin-global/conversao-contratos-ativos" element={<ConversaoContratosAtivos />} />
        <Route path="/admin-global/conversao-localidades" element={<ConversaoLocalidades />} />

        {/* Rota inexistente: página "não encontrada" (UX-024), sem redirecionar em silêncio */}
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
};

function App() {
  return (
    <Router>
      <TooltipProvider delayDuration={300}>
        <AuthProvider>
          <AppRoutes />
        </AuthProvider>
        <AppToaster />
        <NewVersionNotice />
      </TooltipProvider>
    </Router>
  );
}

export default App;
