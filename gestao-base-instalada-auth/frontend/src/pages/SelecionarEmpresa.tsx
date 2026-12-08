import React, { useEffect, useState } from 'react';
import { useAuth } from '../context/AuthContext';
import TechubLogo from '../components/TechubLogo';
import bgImg from '../assets/Fundopagelogin.jpg';
import { useDocumentTitle } from '../hooks/useDocumentTitle';
import { Button } from '../components/ui/Button';
import { Field, FormAlert } from '../components/ui/Field';
import { SearchableSelect } from '../components/SearchableSelect';
import { contextoService, ordenarPorCodigo, type EmpresaContexto } from '../services/contextoService';
import { toApiError } from '../services/apiError';

/**
 * "Selecione a empresa" (CTX-01): depois do login, com mais de uma empresa disponível, o usuário escolhe a empresa de trabalho numa tela
 * própria, no layout da tela de login — nenhum dado, menu de dados ou contagem aparece antes da escolha. A lista vem do servidor (as Ativas com
 * vínculo vigente; para o administrador global também as Inativas/Encerradas, marcadas "(somente consulta)"; a Bloqueada para ninguém), a busca
 * é por código ou nome, e a escolha é conferida pelo servidor. "Sair" encerra a sessão e volta ao login. Substitui o modal "Escolha a Business
 * Unit de trabalho".
 */
export const SelecionarEmpresa: React.FC = () => {
  useDocumentTitle('Selecione a empresa');
  const { selectBU, logout } = useAuth();
  const [empresas, setEmpresas] = useState<EmpresaContexto[]>([]);
  const [carregando, setCarregando] = useState(true);
  const [escolhida, setEscolhida] = useState('');
  const [erroCampo, setErroCampo] = useState<string | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [enviando, setEnviando] = useState(false);

  useEffect(() => {
    let ativo = true;
    contextoService.empresas()
      .then(lista => { if (ativo) setEmpresas(ordenarPorCodigo(lista)); })
      .catch(err => { if (ativo) setErro(toApiError(err, 'Não foi possível carregar as empresas disponíveis.').message); })
      .finally(() => { if (ativo) setCarregando(false); });
    return () => { ativo = false; };
  }, []);

  const continuar = async (event: React.FormEvent) => {
    event.preventDefault();
    setErro(null);
    if (!escolhida) {
      setErroCampo('Selecione a empresa.');
      return;
    }
    setErroCampo(null);
    setEnviando(true);
    try {
      await selectBU(Number(escolhida));
    } catch (err) {
      setErro(toApiError(err, 'Não foi possível definir a empresa.').message);
    } finally {
      setEnviando(false);
    }
  };

  return (
    <div className="relative flex min-h-screen items-center justify-center overflow-hidden bg-slate-100 px-4 py-8 font-sans antialiased">
      <div className="pointer-events-none absolute inset-0 z-0 select-none" aria-hidden="true">
        <img src={bgImg} alt="" className="h-full w-full object-cover opacity-[0.35] grayscale" />
        <div className="absolute inset-0 bg-gradient-to-b from-slate-100/50 via-transparent to-slate-100/80" />
      </div>

      <main className="relative z-10 w-full max-w-md space-y-6 overflow-hidden rounded-lg border border-slate-200 bg-white p-8 shadow-sm animate-fade-in">
        <div className="absolute left-0 right-0 top-0 h-1.5 bg-brand" aria-hidden="true" />

        <div className="text-center">
          <div className="mb-3 inline-flex items-center justify-center">
            <TechubLogo showBackground={true} className="mb-1" />
          </div>
          <h1 className="text-xl font-bold text-slate-900">Selecione a empresa</h1>
          <p className="mt-1 text-sm text-slate-600">Escolha a empresa em que você vai trabalhar nesta sessão.</p>
        </div>

        {erro && <FormAlert>{erro}</FormAlert>}

        <form onSubmit={continuar} className="space-y-4" noValidate>
          {/* A lista abre por portal: o cartão tem overflow-hidden (a faixa verde do topo) e cortava a lista. Escolha obrigatória: sem "nenhuma". */}
          <Field label="Empresa" required error={erroCampo ?? undefined}>
            <SearchableSelect
              options={empresas.map(e => ({ value: String(e.id), label: e.label, description: `Perfil: ${e.role_name}` }))}
              value={escolhida}
              onChange={valor => { setEscolhida(valor); setErroCampo(null); }}
              placeholder="Selecione a empresa"
              searchPlaceholder="Pesquisar por código ou nome"
              noResultsText="Nenhuma empresa encontrada"
              loading={carregando}
              disabled={enviando}
              clearable={false}
              portal
            />
          </Field>

          <Button type="submit" fullWidth loading={enviando} loadingText="Entrando...">
            Continuar
          </Button>
          <Button type="button" variant="secondary" fullWidth onClick={() => void logout()} disabled={enviando}>
            Sair
          </Button>
        </form>
      </main>
    </div>
  );
};
