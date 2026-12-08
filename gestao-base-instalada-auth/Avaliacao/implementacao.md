# Implementação das melhorias de UX/UI — relatório

**Gestão Base Instalada** · 25 e 26/11/2026 · base: `melhorias-epicos-historias.md` (46 histórias) e `decisoes.md` (respostas do usuário)

## 1. Resultado

As 46 histórias foram implementadas: **41 concluídas** e **5 parcialmente**, por depender de backend ou de dado que a API não envia (seção 4). Não houve validação visual no navegador, por decisão D-04; a validação foi feita por build e testes.

| Verificação | Antes | Depois |
|---|---|---|
| Testes do frontend (Vitest) | 629 testes, **27 falhando** | **932 testes, 0 falhando** |
| Testes unitários do backend (Jest, sem banco) | — | 278 testes, 0 falhando (17 novos: Início, Dashboard, Dossiê, Base Instalada) |
| Erros de tipo (frontend e backend) | 0 | 0 |
| Build de produção | ok | ok |
| Pacote JS principal | 510 KB (com aviso de pacote grande) | 404 KB, telas carregadas sob demanda |
| Imagem do login | 875 KB (PNG) | 143 KB (JPG, mesma aparência) |
| Lint | não medido | 5 erros, todos `preserve-manual-memoization` em `BaseInstalada.tsx:171` (aviso do React Compiler, que o projeto não usa; sem efeito em tempo de execução) |

As 27 falhas de antes eram testes desatualizados em relação às telas e às regras do backend. Foram corrigidas sem enfraquecer o que verificam.

**Restrições cumpridas:** nenhum uso de Git, nenhum `.env` lido e regras de negócio preservadas, exceto o que as decisões mandaram mudar. A suíte de integração do backend (`backend/tests/`) não foi rodada, porque grava no banco.

## 2. Bibliotecas incluídas (frontend)

| Biblioteca | Para quê |
|---|---|
| Radix UI (dialog, alert-dialog, dropdown-menu, tabs, tooltip, popover, label, slot, visually-hidden, checkbox, switch) | Diálogos com foco preso e devolvido, menus, abas por teclado, tooltips: acessibilidade de mercado |
| sonner | Avisos anunciados ao leitor de tela, acima dos drawers, com erros persistentes |
| react-hook-form + zod + @hookform/resolvers | Formulários com todos os erros de uma vez, junto ao campo, e foco no primeiro inválido |
| cmdk | Busca de telas com **Ctrl+K** (só as telas permitidas ao usuário) |
| date-fns | Datas em dd/mm/aaaa sem deslocar o dia |
| @tanstack/react-table | Tabela padrão (`DataTable`) com ordenação e coluna de ações alinhada |
| class-variance-authority + clsx + tailwind-merge | Variantes dos componentes do Design System |

O guia de uso dos componentes, com regras de adoção, está em `_trabalho/guia-componentes.md`.

## 3. O que mudou para o usuário

- **Celular e telas menores:** abaixo de 1024 px o menu vira gaveta, e o seletor de BU fica sempre visível.
- **Leitura:** texto mínimo de 12 px (a raiz de 75% foi mantida), contraste AA, verde de ação `#137a3a` (o logo continua `#168a42`), um único cinza e cor só para status. Os indicadores e a linha do tempo da Base Instalada ficaram neutros.
- **Formulários:**
  - todos os erros aparecem de uma vez, junto ao campo, com foco no primeiro inválido;
  - fechar com alterações pergunta "Descartar alterações?";
  - o Novo Ciclo tem seções recolhíveis e ajuda nos campos de domínio.
- **Ações destrutivas:** botões neutros na tela, com o vermelho só no diálogo de confirmação. O diálogo diz o efeito: reversível, definitivo ou "só o suporte recupera". Nenhum `window.confirm` restou.
- **Menu:**
  - "Aprovação de Usuários" virou item próprio, com contador de pendências;
  - "Eventos" e "Webhooks" foram para "Integrações";
  - rota inexistente mostra "Página não encontrada";
  - Ctrl+K abre a busca de telas.
- **Início:** 6 Ações Rápidas com destino direto. "Novo ciclo", "Novo ativo", "Novo contrato", "Novo projeto" e "Novo cliente" abrem o formulário. O atalho "Aprovar usuários" foi corrigido (D-21).
- **Dashboard:** "Ciclos Ativos" conta só o status Ativo (D-15). Os 4 indicadores principais ficam em destaque, todos com definição, e alertas vazios ficam neutros.
- **Login:** rótulos e preenchimento automático, "Mostrar senha", erro anunciado e orientação para usuário de rede (AD).
- **Sessão:** aviso antes de expirar, com "Continuar conectado".
- **Endereço da Base Instalada:** ativo, aba e filtros ficam na URL, e voltar no navegador restaura o filtro.

## 4. Status por história

| História | Status | Observação |
|---|---|---|
| UX-001 a UX-005 (shell, largura, título, menu, seletor de BU) | Concluída | |
| UX-006 (estado no endereço) | Concluída | |
| UX-007, UX-015 (rótulos e validação) | Concluída | |
| UX-008, UX-030, UX-046 (contraste, verde, paleta) | Concluída | |
| UX-009, UX-010, UX-011, UX-012, UX-013 (diálogos, teclado, ações de linha, foco, movimento) | Concluída | |
| UX-014 (descartar alterações) | Concluída | O motivo digitado dentro de "Encerrar/Cancelar ciclo" ainda se perde com Esc (`ConfirmDialog` sem proteção) |
| UX-016 (Gerenciar Conta) | Concluída | Se uma seção falhar, as outras são salvas, e a mensagem diz qual falhou |
| UX-017, UX-019, UX-020, UX-021 | Concluída | |
| UX-018 (ações destrutivas) | Concluída | Ver "Excluir × Inativar" na seção 5 |
| UX-022, UX-023, UX-024, UX-025, UX-026, UX-027 | Concluída | |
| UX-028, UX-029, UX-032, UX-033, UX-034 | Concluída | |
| UX-031 (busca) | **Parcial** | Espera de 300 ms, descarte de respostas antigas e filtro local sem acento feitos; a busca **no servidor** ainda diferencia acentos (backend) |
| UX-035 (rótulos de enum) | **Parcial** | Colunas "Ação" da auditoria e "Tipo de evento" dos dossiês ainda mostram o código (falta dicionário) |
| UX-036 (datas e CNPJ) | Concluída | Em Filiais, a máscara vale ao digitar; na edição, o CNPJ gravado aparece como está |
| UX-037 (glossário) | **Parcial** | Nomes de grupos de permissão sem acento vêm do cadastro no backend (P-23); o tipo de login da Início é convertido na tela, porque o teste de integração espera o texto antigo do backend |
| UX-038, UX-039, UX-040, UX-041, UX-043, UX-045 | Concluída | |
| UX-042 (Ações Rápidas) | **Parcial** | "Sem monitoramento", "Ativos sem ciclo" e "Contratos vencendo" abrem a lista sem filtro exato, porque essas telas não têm esse filtro |
| UX-044 (Business Units) | Concluída | A coluna "Situação" mostra sempre "Ativo": a API não tem campo de situação (D-18 B) |

## 5. Mudanças de comportamento para validar

1. **D-14:** a opção `UBS` virou **USB**; o motivo começa vazio; o Novo Ciclo abre com **Status operacional = "Alocado"**. Interpretamos "pode nascer Alocado" assim porque `ALOCADO` só existe nesse campo. Um ciclo antigo com "UBS" abre como "USB" na edição.
2. **Excluir × Inativar:** em Ativos, Clientes, Localidades, Filiais e cadastros auxiliares, o botão da linha virou **"Excluir"**, com "só o suporte recupera", porque o backend apaga o registro (grava `deleted_at`). O caminho reversível é editar e mudar o status para "Inativo", e o diálogo orienta isso. Para haver um "Inativar" reversível no botão, o backend precisa parar de apagar. Contratos e Projetos usam "Cancelar", com efeito definitivo.
3. **D-15 (B):** os números de "Ciclos Ativos" diminuem, porque agora contam só o status Ativo (Dashboard, visão do projeto e dossiês).
4. **Edição de ciclo:** ID Pricing, Serial lógico e Data de início aparecem bloqueados, com explicação. Antes pareciam editáveis, mas o backend ignorava a alteração.
5. **Troca técnica = "Sim"** passa a exigir o ciclo substituído; antes salvava sem ele, apesar do `*`.
6. **Base Instalada por projeto:**
   - usa o mesmo formulário da visão geral, que mostra também Status operacional, Serial lógico e Parcelas;
   - limpar um campo na edição agora envia vazio;
   - entrou um filtro de cliente;
   - trocar o cliente limpa projeto, contrato e localidade.
7. **Configurações:** as buscas aplicam ao digitar, e o botão "Filtrar" saiu. Trocar de perfil com mudanças não salvas na matriz pede confirmação.
8. **Login:** ficou um único link "Solicitar cadastro".

## 6. Textos sugeridos para o PO validar

- Ajudas dos campos do Novo Ciclo (ID Pricing, Serial lógico, Status operacional, Monitoramento).
- "Ver toda a base"; "Ciclos com status Ativo" (definição do indicador).
- "Você não pode excluir ou bloquear a própria conta." (D-12).
- "Usuários de rede (AD) alteram a senha pelo procedimento da TI." (D-19) — dizer se há link ou canal específico.
- "Informe o motivo quando o monitoramento for “Não”."
- Frases das ações rápidas da Início e textos de "Descartar alterações?".

## 7. Pendências e recomendações

**Backend (fora do escopo de UX, decisões já registradas):**
- **D-12 só na interface:** o backend ainda permite excluir ou bloquear a própria conta. Recomendamos uma trava no servidor.
- **Inativar reversível:** só existe se o DELETE dos cadastros deixar de gravar `deleted_at`.
- **Campo de situação da BU:** se o PO quiser que a coluna mostre mais que "Ativo".
- **Busca no servidor:** ignorar acentos.
- **Grupos de permissão:** acentuar os nomes no cadastro (P-23).
- **Suíte de integração:** rodar `backend/tests/` num banco de teste. Duas linhas de `base-instalada.test.ts` foram ajustadas ao novo texto da mensagem de motivo; `home.test.ts` continua esperando "Senha Local" e "AD / LDAP".

**Frontend (dívida técnica pequena):**
- **Componentes:** criar `Switch` (hoje há um `FormToggle` local em Configurações), tom de sucesso no `FormAlert`, texto visível opcional no `Spinner` e proteção `isDirty` no `ConfirmDialog`.
- **Utilitários e tabelas:**
  - `apiErrorMessage` hoje está local em `components/baseInstalada/shared.ts`;
  - as opções de layout do `DateRangeFilter` não dependem do espaço disponível;
  - o `Pagination` não mostra contagem com uma página só;
  - o `TabsTrigger` não aceita contador em texto ("50+").
- **Rótulos:** dicionários de enum que estão locais (tipos de localidade, ações de auditoria, tipos de evento) podem ir para `utils/enumLabels.ts`.
- **Lint:** o aviso do React Compiler em `BaseInstalada.tsx:171` (memoização do carregamento da lista) continua.

**Banco local (D-05):** `hlg_operador` (Operador) e `hlg_viewer` (Visualizador) foram vinculados à BU TECNOSET para testar perfis restritos.

## 8. Principais arquivos alterados

- **Fundação:**
  - `frontend/tailwind.config.js`, `index.html`, `vite.config.ts`;
  - em `src/`: `index.css`, `App.tsx`, `setupTests.ts`, `layouts/` (shell, `navigation.ts`, seletor de BU, aviso de sessão), `context/AuthContext.tsx`;
  - `hooks/` (8 hooks), `utils/` (`format`, `enumLabels`, `search`, `statusRegistry`), `lib/utils.ts`;
  - `components/ui/` (Button, IconButton, Field, form, StatusBadge, PageHeader, States, Tabs, DropdownMenu, DateRangeFilter, DataTable, Tooltip, Spinner);
  - `components/` (AppDrawer, AppModal, ConfirmDialog, Toast, selects, CommandPalette, NotFoundPage, PageLoader).
- **Base Instalada:** `pages/BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `BaseInstaladaHome.tsx`, `components/StatusTransitionModal.tsx`, `components/baseInstalada/` (formulário, painéis, linha do tempo e diálogos compartilhados entre as duas visões); backend `BaseInstaladaService.ts`.
- **Configurações e acessos:** `pages/Settings.tsx`, `AprovacaoUsuarios.tsx`, `ApproveUser.tsx`, `components/UserAccessDrawer.tsx`, `ApprovalUserDrawer.tsx`.
- **Cadastros e dossiês:** `pages/Ativos.tsx`, `Projetos.tsx`, `Contratos.tsx`, `Clientes.tsx`, `Localidades.tsx`, `Filiais.tsx`, `CadastrosAuxiliares.tsx`, `AtivoDossie.tsx`, `ContratoDossie.tsx`; backend `DossieService.ts`.
- **Início, Dashboard, acesso e integrações:** `pages/Home.tsx`, `Dashboard.tsx`, `Login.tsx`, `Register.tsx`, `ResetPassword.tsx`, `EventosDominio.tsx`, `WebhooksEventos.tsx`, `IntegracoesEscopo.tsx`; backend `HomeService.ts`, `DashboardService.ts`, `AtivosService.ts` (texto do erro 409).
