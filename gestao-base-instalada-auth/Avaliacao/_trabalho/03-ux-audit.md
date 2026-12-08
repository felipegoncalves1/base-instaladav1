# Auditoria de UX — Gestão Base Instalada (Techub)

## 1. Cabeçalho

| Item | Valor |
|---|---|
| Skill | `ux-audit` (método: contexto → frameworks → severidade → relatório + fix-plan) |
| Data | 25/11/2026 |
| Escopo | SPA `frontend/src` (React 19 + Vite 6 + Tailwind 3). 21 telas em desktop (1440×900) e mobile (390×844), 12 estados interativos, árvores de acessibilidade (`.aria.txt`) e resumos de captura. Código lido para confirmar comportamento e localizar o fix-plan. |
| Perfil de contexto | **web-app** (primário: ferramenta interna de operação e administração, uso frequente, desktop) + **mobile-app** (secundário: o app também é acessado no celular). Usuário-alvo: administradores do sistema, operadores de base instalada e aprovadores de acesso da Techub, multi-BU. Tarefas principais: gerir ciclos (pendente → implantação → ativo → devolução → encerrado), manter cadastros, aprovar usuários e configurar acessos/BUs/LDAP. Maturidade: produto em homologação com dados de teste → severidade calibrada para produto entregue, não para wireframe. |
| Método | **Modo estático** sobre as capturas (sem navegador, sem `agent-browser`). Lentes: Nielsen (10), Shneiderman (8), Gerhardt-Powals, leis comportamentais (Hick, Fitts, Miller, Jakob), Gestalt, Norman, Tognazzini, checklists FTU/TRUST/COG, WCAG 2.2 AA (subconjunto da skill), heurísticas de conteúdo, detector de padrões genéricos e padrões de componente (sidebar, forms, tables, modals, buttons, empty states). Contrastes **calculados** (fórmula WCAG) a partir das cores do código, não estimados a olho. |
| Escala de severidade | 0 = não é problema · 1 = cosmético · 2 = menor (atrito, usuário conclui) · 3 = maior (usuário sofre, alguns desistem, risco de erro) · 4 = catastrófico (bloqueia tarefa ou acessibilidade). |
| Limitações | Sem teste ao vivo: operação por teclado além de 6×Tab, foco em drawers, anúncios de leitor de tela, zoom 200%/320 px e tempos de resposta **não testados** (ver §5). Três capturas não mostram o que o nome indica (`settings-ldap`, `04-ativos-detalhe`, `09-contratos-novo`). Dados de homologação (ex.: "HLT BU1 VWR", "Role Scope 018819") não foram contados como problema de UX. |

**Resumo.** O sistema tem identidade visual coerente com o Design System Techub e boas proteções na transição de status do ciclo e na aprovação de usuários. O principal problema é o **layout não responsivo**: no celular o menu lateral fixo ocupa metade da tela e esconde o seletor de BU (UXA-01). No desktop, os problemas mais caros são **legibilidade e contraste** em todo o app (UXA-02), **formulários sem nome acessível** (UXA-03) e **perda silenciosa de dados** em drawers, na expiração de sessão e no drawer "Gerenciar Conta" (UXA-04, UXA-08, UXA-09). O Dashboard mostra **números que parecem contraditórios** na mesma tela (UXA-06).

---

## 2. Achados

### 2.1 Tabela de achados (ordenada por severidade)

| ID | Título | Sev. | Heurística citada | Tela(s) | Evidência | Classificação | Impacto no usuário | Recomendação |
|---|---|---|---|---|---|---|---|---|
| UXA-01 | Layout não responsivo: menu lateral fixo ocupa metade da tela no celular e esconde o seletor de BU | 4 | WCAG 1.4.10 Reflow (AA); perfil mobile-app (modelo de navegação); Nielsen #1; Fitts | As 21 telas mobile | `frontend/src/layouts/AuthenticatedLayout.tsx:184`, `:455`, `:470-480`; `evidencias/mobile/home.png`, `evidencias/mobile/dashboard.png`, `evidencias/mobile/aprovacoes-usuarios.png`, `evidencias/mobile/ativos.png` | Confirmado no código e na tela | No celular não dá para ver nem trocar a BU, ler KPIs ou aprovar usuário sem rolagem horizontal escondida | Menu off-canvas abaixo de `lg`, botão de menu no cabeçalho, BU compacta sempre visível, tabelas como cartões em telas estreitas |
| UXA-02 | Contraste insuficiente e texto de 9–10 px em todo o app | 3 | WCAG 1.4.3 (AA), 1.4.11 (AA); Gerhardt-Powals #2 | Todas (ex.: dashboard, login, integracoes-escopo, menu lateral, formulários) | `frontend/src/index.css:10`, `:26-29`; `frontend/src/pages/Dashboard.tsx:104`; `frontend/src/layouts/AuthenticatedLayout.tsx:412`, `:440`; `frontend/src/pages/Login.tsx:149`; `frontend/src/pages/Home.tsx:288`; `frontend/tailwind.config.js:12`, `:15`; `evidencias/desktop/dashboard.png`, `evidencias/estados/02-base-instalada-novo-ciclo.png` | Confirmado no código e na tela | Leitura cansativa em uso diário; rótulos de KPI, datas, dicas e placeholders ficam ilegíveis em monitor ruim ou para quem tem baixa visão | Escala tipográfica com mínimo de 12 px sem mudar a base 75% do DS; cinzas informativos ≥4,5:1; borda de input ≥3:1 |
| UXA-03 | Campos de formulário sem nome acessível (label sem `htmlFor`), inclusive no login | 3 | WCAG 1.3.1 (A), 4.1.2 (A), 3.3.2 (A); padrão Forms | login, Novo Ciclo, Novo Ativo, Gerenciar Conta e todos os formulários | `frontend/src/pages/Login.tsx:139-150`, `:159-171`; `frontend/src/pages/BaseInstalada.tsx:1836`, `:1910`; `frontend/src/pages/Ativos.tsx:535`; `evidencias/desktop/login.aria.txt`; `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.aria.txt` (linhas 80–126) | Confirmado no código e na tela | Com leitor de tela, o campo de senha é lido como "••••••••" e os campos do ciclo como "caixa de texto" sem nome: tarefa inviável | Associar `<label htmlFor>` a `id` (React `useId`) em todos os campos; nomear os selects customizados |
| UXA-04 | Drawers e modais descartam dados preenchidos sem aviso (clique fora / Esc) e não gerenciam foco | 3 | Tog: proteger o trabalho do usuário; padrão Modals; Nielsen #3, #5; WCAG 2.4.3 (A) | Novo/Editar Ciclo, Novo Ativo, cadastros, Gerenciar Conta, modais de Configurações | `frontend/src/components/AppDrawer.tsx:34-36`, `:61-66`; `frontend/src/pages/Settings.tsx:1039-1041`, `:1631-1632`; `evidencias/estados/02-base-instalada-novo-ciclo.png` | Confirmado no código | Um clique na área desfocada ou um Esc apaga um formulário de cerca de 20 campos (inclusive o XML colado), sem desfazer | Guard de "alterações não salvas" no `AppDrawer`/`AppModal`, overlay que não fecha formulário sujo, foco que entra, fica preso e volta |
| UXA-05 | Validação mostra um erro por vez num banner fora do campo; erros e toasts não são anunciados | 3 | WCAG 3.3.1 (A), 3.3.3 (AA), 4.1.3 (AA); padrão Forms; Nielsen #9 | Novo Ciclo, Novo Ativo, todos os formulários e toasts | `frontend/src/pages/Ativos.tsx:235-236`, `:527-531`; `frontend/src/pages/BaseInstalada.tsx:811-813`, `:1828`; `frontend/src/components/ui/Toast.tsx:15`, `:21-25`; `evidencias/estados/06-ativos-novo-validacao-vazia.png`, `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.png` | Confirmado no código e na tela | Usuário corrige um campo, salva e só então descobre o próximo erro; com o drawer rolado, "Salvar" parece não fazer nada; toast de erro some em 4 s | Validar tudo de uma vez, erro inline sob cada campo, foco no primeiro erro, região `aria-live`, erro persistente |
| UXA-06 | Dashboard mostra números que parecem contraditórios: "Ciclos Ativos 5" × "Ciclos por Status: ATIVO 1" | 3 | Gerhardt-Powals #2 e #5; Content-7; Nielsen #2 | dashboard (e home / base-instalada como contraponto) | `frontend/src/pages/Dashboard.tsx:416`; `backend/src/services/DashboardService.ts:110` (situação) × `backend/src/services/BaseInstaladaService.ts:488` (status); `evidencias/desktop/dashboard.png`, `evidencias/desktop/home.png`, `evidencias/desktop/base-instalada.png` | Confirmado no código e na tela | O gestor lê 5 ciclos ativos quando 4 estão pendentes; risco de decisão e de relatório errados | Explicitar a dimensão no rótulo e com uma legenda/tooltip (sem mudar a regra; validar o nome com o PO) |
| UXA-07 | Ícone de lixeira para ações diferentes (inativar, cancelar, remover) e confirmações genéricas sem escopo | 3 | TRUST-4, TRUST-6; Content-2, Content-7; Norman: signifiers; Nielsen #4; padrão Modals | ativos, clientes, projetos, contratos, localidades, filiais, cadastros, base-instalada | `frontend/src/pages/Ativos.tsx:320-321`, `:484-488`; `frontend/src/pages/Contratos.tsx:290-291`, `:444-448`; `frontend/src/pages/Projetos.tsx:421-425`; `frontend/src/pages/Filiais.tsx:291-293`; `frontend/src/components/ConfirmDialog.tsx:35`; `evidencias/estados/04-ativos-detalhe.aria.txt` (linha 60, "Inativar"); `evidencias/desktop/ativos.png` | Confirmado no código e na tela | O usuário não sabe se vai excluir, inativar ou cancelar, nem quantos vínculos serão afetados; "Confirmar" vira clique reflexo | Ícone por semântica, botão com o resultado ("Inativar ativo"), reversibilidade e escopo declarados (validar a regra com o PO) |
| UXA-08 | "Gerenciar Conta" tem três botões de salvar independentes e "Fechar" descarta sem aviso; exclusão via `window.confirm` | 3 | TRUST-3; Shneiderman #4; Nielsen #1, #4; COG-2; Tog: proteger o trabalho do usuário | settings-users (drawer de acesso) | `frontend/src/components/UserAccessDrawer.tsx:278-280`, `:397`, `:433-450`, `:482`, `:531`; `evidencias/estados/07-settings-users-acesso.png` | Confirmado no código e na tela | O admin remove uma BU, clica "Fechar" e acha que revogou o acesso: o acesso continua (risco de segurança); edição de dados perdida ao salvar só "Acessos" | Um salvamento único com resumo das mudanças, ou um indicador de pendência por seção e confirmação de descarte; `ConfirmDialog` na exclusão |
| UXA-09 | Sessão expira por inatividade sem aviso nem opção de continuar | 3 | WCAG 2.2.1 Timing Adjustable (A); Tog: proteger o trabalho do usuário; Nielsen #1 | Todas as telas autenticadas | `frontend/src/hooks/useSessionTimeout.ts:61-70`; `frontend/src/layouts/AuthenticatedLayout.tsx:48-53` | Confirmado no código; perda de dados é inferência fundamentada | O operador sai para buscar o XML da NF, volta e foi deslogado com o formulário perdido | Aviso com contagem regressiva e botão "Continuar conectado" antes de expirar (o tempo configurado não muda) |
| UXA-10 | Orientação fraca: o menu perde o item ativo fora de `/settings`, o cabeçalho diz sempre "Administração do Sistema", não há `aria-current` nem skip link | 2 | Nielsen #1; padrão Sidebar (indicador persistente, `aria-current`); WCAG 2.4.1 (A); Jakob | aprovacoes-usuarios, eventos-dominio, webhooks-eventos, dossiê de ativo, todas (cabeçalho) | `frontend/src/layouts/AuthenticatedLayout.tsx:91`, `:109`, `:226`, `:332`, `:381-400`, `:459-461`, `:203`; `evidencias/desktop/aprovacoes-usuarios.png`, `evidencias/desktop/eventos-dominio.png`, `evidencias/estados/12-teclado-foco-tab.png` | Confirmado no código e na tela | O usuário perde a referência de onde está; quem usa teclado precisa de mais de 10 Tabs para chegar ao conteúdo; o item do menu não abre em nova aba | Corrigir a regra de ativo/aberto, título de página real no cabeçalho, `aria-current="page"`, link "Pular para o conteúdo", itens de menu como links |
| UXA-11 | Ações de linha (dossiê, editar, inativar) com alvo de cerca de 19,5 px e 3 px de espaço | 2 | WCAG 2.5.8 (AA); Fitts | ativos, clientes, projetos, contratos, localidades | `frontend/src/pages/Ativos.tsx:462-489` (`p-1.5` + ícone `w-3.5` com base de 12 px; `gap-1`); `evidencias/desktop/ativos.png` | Confirmado no código (cálculo) e na tela | Cliques errados entre "Editar" e a lixeira, sobretudo em notebook/touchpad e no celular | Alvo mínimo de 24×24 px (ex.: `p-2` + `gap-2`) e separação da ação destrutiva |
| UXA-12 | Botões só com ícone e sem nome acessível (Localidades; "Ver" em Eventos de Domínio) | 2 | WCAG 4.1.2 (A), 1.1.1 (A) | localidades, eventos-dominio | `frontend/src/pages/Localidades.tsx:334-343`; `frontend/src/pages/EventosDominio.tsx:308-313`; `evidencias/desktop/localidades.aria.txt` (linhas 62–75); `evidencias/desktop/eventos-dominio.aria.txt` | Confirmado no código e na tela | O leitor de tela anuncia apenas "botão", sem distinguir editar de excluir | `aria-label`/`title` com ação + nome do registro |
| UXA-13 | Seletor de BU sem `aria-expanded`, sem fechar por Esc ou clique fora, e sem confirmação visível da troca | 2 | Padrão Buttons/Menu (ARIA APG); Nielsen #1, #3 | Cabeçalho de todas as telas | `frontend/src/layouts/AuthenticatedLayout.tsx:472-504` | Confirmado no código | O dropdown fica aberto sobre o conteúdo; a troca de contexto, a mais consequente do multi-BU, não tem confirmação | Disclosure acessível (Esc, clique fora, `aria-expanded`) e toast "BU ativa: X" após a troca |
| UXA-14 | "Base Instalada Geral" (lista com filtros por status) só é acessível por um link discreto dentro de um projeto | 2 | Norman: discoverability; Nielsen #6; Tog: anticipation | base-instalada, base-instalada-geral | `frontend/src/layouts/AuthenticatedLayout.tsx:218`; `frontend/src/pages/BaseInstaladaProjeto.tsx:831`; `frontend/src/pages/BaseInstalada.tsx:1084-1086`; `evidencias/desktop/base-instalada.png` | Confirmado no código | A visão mais útil para o operador (todos os ciclos filtráveis por status) fica escondida; favoritar a visão geral grava a rota da grade de projetos | Atalho visível "Ver todos os ciclos" na grade de projetos e rota de favorito própria |
| UXA-15 | Padrões de página inconsistentes: Usuários sem título e com dois botões primários; "Novo" × "Nova Localidade"; botão Buscar só em Filiais; chip "Ativo" × "ATIVO" | 2 | COG-2; Nielsen #4; Shneiderman #1; Content-3 | settings-users, cadastros-filiais, localidades, cadastros-tipos-ativo, ativos | `frontend/src/pages/Settings.tsx:910-945`; `frontend/src/pages/Filiais.tsx:195`; `evidencias/desktop/settings-users.png`, `evidencias/desktop/cadastros-filiais.png`, `evidencias/desktop/localidades.png`, `evidencias/desktop/cadastros-tipos-ativo.png` | Confirmado no código e na tela | O usuário reaprende cada tela; "Filtrar" disputa atenção com "Novo Usuário" | Um componente `PageHeader` + `FilterBar` com um só CTA primário por tela |
| UXA-16 | Datas em formato ISO (2026-06-15) e CNPJ sem máscara em algumas telas; noutras, dd/mm/aaaa e CNPJ formatado | 2 | Nielsen #2, #4; Content-11 (locale); Gerhardt-Powals #2 | projetos, contratos, clientes, detalhe do ciclo × tipos-ativo, filiais, auditoria | `frontend/src/pages/Projetos.tsx:398-399`; `frontend/src/pages/Clientes.tsx:385`; `frontend/src/utils/masks.ts:4` (máscara existe e não é usada); `evidencias/desktop/projetos.png`, `evidencias/desktop/clientes.png`, `evidencias/estados/01-base-instalada-detalhe-ativo.png` | Confirmado no código e na tela | Leitura mais lenta e risco de confundir dia e mês; o CNPJ é difícil de conferir | Helper único `formatDate` (pt-BR) e `maskCNPJ` em todas as tabelas e detalhes |
| UXA-17 | Favoritar mostra "Removido dos favoritos." em verde mesmo quando a requisição falha | 2 | Nielsen #1, #9; Shneiderman #3 | contratos (e todas as telas com "Favoritar") | `frontend/src/hooks/useFavorites.ts:52-53`; `frontend/src/components/FavoritePageButton.tsx:43-53`; `evidencias/estados/09-contratos-novo.png`; `evidencias/estados/resumo-estados.json` (POST bloqueado) | Confirmado no código e na tela | Feedback falso corrói a confiança nas mensagens de sucesso do sistema | Distinguir falha de "removido" e mostrar toast de erro |
| UXA-18 | Campo obrigatório "Motivo" vem pré-preenchido com "UBS" | 2 | Nielsen #5; padrão Forms (defaults) | Novo Ciclo | `frontend/src/pages/BaseInstalada.tsx:61`, `:119`; `evidencias/estados/02-base-instalada-novo-ciclo.png` | Pendente de validação | O operador pode salvar "UBS" sem decidir, o que distorce indicadores de monitoramento | Validar com o PO se o default é intencional; se não for, começar vazio e exigir escolha |
| UXA-19 | Matriz de permissões cortada: coluna "Excluir" truncada a 1440 px; cabeçalho e corpo rolam separados | 2 | Padrão Tables (cabeçalho preserva o contexto); Nielsen #6 | settings-roles | `frontend/src/pages/Settings.tsx:1408-1409`, `:1418`, `:1425`; `evidencias/desktop/settings-roles.png` | Confirmado no código e na tela | O admin edita a permissão de exclusão sem ver o rótulo da coluna | Um único contêiner com `overflow-x-auto` para cabeçalho e corpo, ou colunas mais estreitas |
| UXA-20 | Aba de Configurações inexistente renderiza um cartão vazio, sem mensagem | 2 | Nielsen #9; padrão Empty states (erro ≠ vazio) | settings-ldap | `frontend/src/pages/Settings.tsx:28`, `:903-910`; `frontend/src/layouts/AuthenticatedLayout.tsx:362` (rota real `/settings/auth`); `evidencias/desktop/settings-ldap.png` | Confirmado no código e na tela | Link antigo ou favorito leva a uma tela em branco, sem saída | Redirecionar para a aba padrão ou mostrar "Seção não encontrada" com link |
| UXA-21 | Filtros de data sem rótulo visível (só `title`) e linha de filtros que transborda a largura | 2 | Padrão Forms (rótulo persistente); WCAG 3.3.2 (A); Gestalt: continuidade | projetos, contratos, integracoes-escopo | `frontend/src/pages/Projetos.tsx:321`, `:350-365`; `frontend/src/pages/Contratos.tsx:318`; `evidencias/desktop/projetos.png`, `evidencias/desktop/contratos.png` | Confirmado no código e na tela | Não fica claro se o filtro é de início, fim ou intervalo; o layout desalinha | Rótulos visíveis ("Início de", "Início até") e um grid que reserve 2 colunas para o intervalo |
| UXA-22 | Largura útil desperdiçada no desktop: `max-w-7xl` vira 960 px com a base 75% | 2 | Padrão Tables (dimensionar colunas); Gerhardt-Powals #7; Nielsen #8 | ativos, projetos, clientes, home, dashboard | `frontend/src/index.css:10`; `frontend/src/layouts/AuthenticatedLayout.tsx:512`; `evidencias/desktop/ativos.png` | Confirmado no código e na tela | A descrição do ativo quebra em 3 linhas e a localidade trunca ("Loja Validacao Rio de…") enquanto cerca de 30% da tela fica vazia | Limite em px coerente com a base (ex.: `max-w-[1600px]`) ou largura total em telas de dados |
| UXA-23 | Menu mistura operação e administração: Aprovação, Eventos e Webhooks dentro de "Configurações" (10 itens); "Integrações" no topo | 2 | Padrão Sidebar (agrupar por tarefa/frequência); Nielsen #2; Jakob | settings-users (menu aberto), aprovacoes-usuarios | `frontend/src/layouts/AuthenticatedLayout.tsx:84-86`, `:233-238`, `:381-400`; `evidencias/desktop/settings-users.png` | Confirmado no código e na tela | O aprovador (persona distinta) precisa procurar a tarefa dele dentro de "Configurações" | Reagrupar (ex.: "Acessos" e "Integrações & Eventos"); nomes a validar com o PO |
| UXA-24 | KPIs do Dashboard: rótulo truncado, 10 cartões de mesmo peso com cores e ícones sem significado, "1 itens", alertas zerados redundantes | 2 | Padrão genérico (cartões arco-íris); Gestalt: similaridade; Gerhardt-Powals #9; Nielsen #8 | dashboard | `frontend/src/pages/Dashboard.tsx:104`, `:131`, `:175`, `:415-424`, `:459`; `evidencias/desktop/dashboard.png`, `evidencias/mobile/dashboard.png` | Confirmado no código e na tela | A borda amarela de "Tempo médio" sugere alerta inexistente; 3 KPIs com o mesmo ícone; ruído na leitura | Hierarquia (3–4 KPIs principais), cor só para estado, rótulos completos, plural correto, um só "sem alertas" |
| UXA-25 | Ações Rápidas da Home: 12 botões de mesmo peso, metade duplica o menu lateral | 2 | COG-2; Hick; Nielsen #8 | home | `frontend/src/pages/Home.tsx:244-255`; `evidencias/desktop/home.png` | Confirmado no código e na tela | Mais tempo de escolha; as ações de criação ficam diluídas entre links de navegação | Mostrar só ações de criação (Novo Ciclo, Novo Ativo…) e destacar a mais frequente |
| UXA-26 | Login: dica entre os campos, dois links para o mesmo cadastro, "Esqueceu a senha?" junto de "login de rede", sem `autocomplete` | 2 | Nielsen #2; Content-7; WCAG 1.3.5 (AA); padrão Forms | login | `frontend/src/pages/Login.tsx:142-154`, `:160`, `:187`; `evidencias/desktop/login.png` | Confirmado no código e na tela; fluxo de redefinição para usuário AD pendente de validação | O usuário de rede pode tentar redefinir uma senha de AD por aqui; o gerenciador de senhas não preenche | Dica acima do formulário, um só link de cadastro, `autoComplete="username"`/`"current-password"`, texto do reset por tipo de conta |
| UXA-27 | Códigos crus, inglês e falta de acentos em telas de admin (SUCCESS/ERROR, RECORDED, Retries, "Modulo / Funcao") | 2 | Content-10, Content-11; Nielsen #2; FTU-5 | settings-audit, eventos-dominio, webhooks-eventos, integracoes-escopo, settings-roles | `frontend/src/pages/Settings.tsx:1410`, `:1865`; `frontend/src/pages/IntegracoesEscopo.tsx:206`, `:215`; `frontend/src/pages/WebhooksEventos.tsx:493`, `:574`; `evidencias/desktop/settings-audit.png`, `evidencias/desktop/webhooks-eventos.png` | Confirmado no código e na tela | Auditoria e eventos difíceis de ler para aprovadores e compliance; aparência de produto inacabado | Mapa de rótulos pt-BR para status e ações (manter o código técnico no detalhe); acentuar os rótulos |
| UXA-28 | Business Units: grade de cartões sem busca, sem status e sem editar/inativar | 2 | Nielsen #3, #7; padrão Tables (busca quando passa de uma tela) | settings-bus | `frontend/src/pages/Settings.tsx:1611-1622`; `evidencias/desktop/settings-bus.png` | Confirmado no código e na tela; a ausência de edição é pendente de validação | Com mais de 25 BUs, achar uma exige varredura visual; BU criada com erro não pode ser corrigida pela UI | Tabela com busca e status; edição conforme a regra (validar com o PO) |
| UXA-29 | Truncamento sem tooltip e "Ativo" usado como substantivo e como status no mesmo contexto | 1 | Content-7; Gerhardt-Powals #2 | base-instalada, base-instalada-geral | `frontend/src/pages/BaseInstaladaHome.tsx:62`; `evidencias/desktop/base-instalada.png`, `evidencias/desktop/base-instalada-geral.png` | Confirmado no código e na tela | Código do projeto ilegível no cartão; "5 ativos encontrados" ao lado do chip "Ativo" exige reler | `title` no código truncado; prefixar o chip ("Status: Ativo") — termo a validar com o PO |

**Contagem por severidade:** 4 → 1 · 3 → 8 · 2 → 19 · 1 → 1 · total 29.

### 2.2 Detalhamento dos achados de severidade 3–4

#### UXA-01 — Layout não responsivo no celular (sev. 4)
- **O que acontece.** O `<aside>` tem largura fixa `w-64`/`w-16` e `flex-shrink-0`, sem nenhum breakpoint (`AuthenticatedLayout.tsx:184`). O layout inteiro tem só duas classes responsivas, ambas de padding (`:457`, `:511`). Em 390 px, o menu ocupa 192 px (49% da largura). A coluna principal tem `overflow-hidden` (`:455`), então o cabeçalho é cortado: o **seletor de BU** e o crachá de perfil ficam fora da tela, embora existam no DOM (`button "BU: TECNOSET"` em `evidencias/mobile/settings-ldap.aria.txt`).
- **O que a tela mostra.** KPIs reduzidos a uma letra ("T.", "C.") em `evidencias/mobile/dashboard.png`; Ações Rápidas "Da…", "No…" em `evidencias/mobile/home.png`; a tabela de aprovação mostra só "Nome/E-mail" e o botão "Analisar" fica numa rolagem horizontal de cerca de 160 px sem pista visual (`evidencias/mobile/aprovacoes-usuarios.png`); filtros e chips de status cortados na borda (`evidencias/mobile/base-instalada-geral.png`).
- **Heurísticas.** WCAG 1.4.10 Reflow (AA): conteúdo deve caber em 320 px sem rolagem bidimensional. Perfil mobile-app: navegação convencional (menu recolhível) e uma ação primária por tela. Nielsen #1: num sistema multi-BU, o contexto ativo precisa estar sempre visível. Fitts: alvos espremidos na borda.
- **Impacto.** No celular o app fica praticamente inutilizável e há risco de operar na BU errada sem perceber. O login, por contraste, é responsivo (`evidencias/mobile/login.png`).
- **Recomendação (ASK).** Abaixo de `lg` (1024 px), esconder o `<aside>` e abri-lo como drawer off-canvas por um botão de menu no cabeçalho (overlay, fecha ao navegar ou com Esc); manter o trilho recolhido a partir de `lg`. No cabeçalho, dar `min-w-0` ao bloco do título e mostrar a BU em formato compacto (ícone + nome curto), sempre visível. Em telas `< md`, renderizar listas como cartões, ou pelo menos fixar a coluna de ações.

#### UXA-02 — Contraste insuficiente e texto de 9–10 px (sev. 3)
- **Tipografia.** A base do DS é 75% (`index.css:10`), então `text-xs` = 9 px e `text-[10px]` = 10 px. O código tem 769 usos de `text-xs` e 387 de `text-[9px]`/`text-[10px]` em pages/components/layouts. Não há critério WCAG de tamanho mínimo, mas o tamanho pequeno agrava cada falha de contraste abaixo.
- **Contrastes calculados (WCAG).**
  - `text-slate-400` (#94a3b8) sobre branco: **2,56:1** (217 ocorrências), por exemplo nos rótulos de KPI (`Dashboard.tsx:104`).
  - `text-slate-300`: **1,42:1** (36 ocorrências), por exemplo "— Base Instalada —" no estado vazio (`BaseInstalada.tsx:1310`).
  - "Recolher" `text-white/30` sobre #1a3829: **2,55:1** (`AuthenticatedLayout.tsx:412`); login do usuário `text-white/40`: **3,41:1** (`:440`).
  - Placeholder global #9ca3af a 85%: **2,16:1** (`index.css:26-29`); placeholder do login `slate-300`: **1,48:1** (`Login.tsx:149`). Esses placeholders carregam informação: "(opcional)", "Ex: teste.user" e "Selecione um cliente primeiro".
  - Descrição das Pendências (`opacity-75` sobre fundo âmbar): **3,14:1** (`Home.tsx:288`).
  - Branco sobre o primário #168a42: **4,42:1**, logo abaixo de 4,5:1 nos botões pequenos "Entrar", "Novo" e "Salvar" e nos links verdes.
  - Borda de input #e5e7eb: **1,24:1** (`tailwind.config.js:12`). Campos vazios sem placeholder (ID Pricing, Serial Lógico, Número da NF em `evidencias/estados/02-base-instalada-novo-ciclo.png`) têm só a borda como pista, o que falha WCAG 1.4.11 (AA).
- **Heurísticas.** WCAG 1.4.3 (AA), 1.4.11 (AA); Gerhardt-Powals #2 (exibir dados de forma clara). Perfil mobile: inputs com menos de 16 px provocam zoom automático no iOS.
- **Impacto.** Cansaço em uso diário. Os KPIs (o "o quê" de cada número), as datas e os metadados ficam ilegíveis para baixa visão, em projetor ou em monitor barato.
- **Recomendação (ASK).** Corrigir no token, não por instância, e sem alterar a base 75% do DS (validar com o responsável pelo Design System):
  - redefinir a escala `fontSize` no `tailwind.config.js` para que nenhum texto informativo fique abaixo de 12 px;
  - proibir slate-300/400 em texto informativo e usar slate-500 (#64748b, 4,76:1);
  - placeholder em #6b7280;
  - texto secundário do menu em `white/60` ou mais;
  - borda de input com pelo menos 3:1 (ex.: #8a94a6, 3,06:1);
  - para texto pequeno sobre ou em verde, um tom de apoio como green-700 (#15803d, 5,02:1), mantendo #168a42 nas superfícies e na marca.

#### UXA-03 — Campos sem nome acessível (sev. 3)
- **O que acontece.** Há 229 `<label>` no código e **nenhum** `htmlFor`; os inputs não ficam dentro dos labels. A árvore de acessibilidade confirma:
  - login: `textbox "Ex: teste.user"` e `textbox "••••••••"` (`evidencias/desktop/login.aria.txt`; `Login.tsx:139-150`, `:159-171`);
  - Novo Ciclo: `combobox:` e `textbox` **sem nome** para Status, Status Operacional, Monitoramento, Motivo, ID Pricing, Serial Lógico, Número da NF, Série e outros (`evidencias/estados/03-…aria.txt`, linhas 80–126; labels em `BaseInstalada.tsx:1836`, `:1910`);
  - Novo Ativo: nomes vindos apenas do placeholder (`evidencias/estados/05-ativos-novo.aria.txt`, linhas 126–137).
- **Heurísticas.** WCAG 1.3.1 (A), 4.1.2 (A), 3.3.2 (A); padrão Forms (placeholder não substitui label).
- **Severidade.** A referência da skill classifica inputs críticos sem rótulo como crítico. Mantive 3 porque os rótulos visuais existem e não há evidência de usuários de tecnologia assistiva hoje. **Validar com RH/PO**: se houver, sobe para 4.
- **Recomendação (ASK).** Criar um componente `FormField` que gere `id` com `useId()` e ligue `<label htmlFor>`, `aria-describedby` (ajuda/erro) e `aria-invalid`. `SearchableSelect`/`AsyncSelect`/`SearchableMultiSelect` devem aceitar `id`/`aria-labelledby`.

#### UXA-04 — Drawers e modais descartam dados sem aviso (sev. 3)
- **O que acontece.** No `AppDrawer`, clicar no overlay chama `onClose` (`AppDrawer.tsx:61-66`), Esc também (`:34-36`), e nenhum formulário do projeto tem verificação de "sujo" (não há `isDirty`, "descartar" ou `beforeunload` em `src`). O drawer do Novo Ciclo tem cerca de 20 campos, incluindo o XML da NF colado (`evidencias/estados/02-…png`), e a área clicável que fecha tudo tem cerca de 580 px à esquerda. O componente não move o foco para dentro ao abrir, não prende o Tab e não devolve o foco ao gatilho (não há `.focus()` em `AppDrawer`/`AppModal`). Os modais de Configurações são `div` próprias sem `role="dialog"` (`Settings.tsx:1039-1041`, `:1631-1632`).
- **Heurísticas.** Tog: proteger o trabalho do usuário; padrão Modals (clique no fundo não deve descartar trabalho; foco entra, fica preso e volta, conforme APG Dialog); Nielsen #3 e #5; WCAG 2.4.3 (A). O foco não foi testado ao vivo; a ausência está confirmada no código.
- **Recomendação (ASK).** Adicionar `isDirty` ao `AppDrawer`/`AppModal`: com o formulário sujo, overlay, Esc e "Cancelar" abrem um `ConfirmDialog` "Descartar alterações?" com os botões "Continuar editando" e "Descartar". Ao abrir, focar o primeiro campo; prender o Tab; ao fechar, devolver o foco. Migrar os modais de `Settings.tsx` para `AppModal`.

#### UXA-05 — Validação e mensagens de status (sev. 3)
- **O que acontece.**
  - `handleSave` retorna no primeiro erro (`Ativos.tsx:235-236`; `BaseInstalada.tsx:811-813`). Com Descrição e Modelo vazios, a tela mostra só "Descrição é obrigatória." (`evidencias/estados/06-…png`).
  - O erro aparece num banner no topo do corpo do drawer (`Ativos.tsx:527-531`; `BaseInstalada.tsx:1828`), sem destacar o campo.
  - O corpo do Novo Ciclo rola (o campo XML já está abaixo da dobra em `evidencias/estados/02-…png`). Com o drawer rolado, o banner surge fora da vista e "Salvar" parece não reagir (inferência fundamentada).
  - Não existe `aria-live` nem `role="alert"` em nenhum arquivo; toasts de erro somem em 4 s, como os de sucesso (`Toast.tsx:15`, `:21-25`).
- **Heurísticas.** WCAG 3.3.1 (A), 3.3.3 (AA), 4.1.3 Status Messages (AA); padrão Forms (validação inline, foco no primeiro erro); Nielsen #9.
- **Recomendação (ASK).** Validar todos os campos de uma vez; mostrar a mensagem sob cada campo, com borda e ícone (não só cor), mais um resumo no topo; rolar e focar o primeiro campo inválido. Contêiner de toasts com `role="status"` `aria-live="polite"`; toasts de erro com `role="alert"` e sem auto-dismiss (ou com 10 s ou mais e botão de fechar).

#### UXA-06 — Dashboard com números aparentemente contraditórios (sev. 3)
- **O que acontece.** Na mesma tela:
  - o KPI "Ciclos Ativos = 5" (`Dashboard.tsx:416`) conta `situacao = 'ATIVO'` (`backend/src/services/DashboardService.ts:110`);
  - a distribuição "Ciclos por Status" mostra PENDENTE 4 e ATIVO 1 (campo `status`);
  - a Home diz "4 ciclos pendentes" e a Base Instalada mostra "1 Ativo · 4 Pendente", contando por `status` (`backend/src/services/BaseInstaladaService.ts:488`);
  - "Total de Ativos = 6" contra "5 equipamentos" na Base Instalada. A diferença é explicada só na Home ("1 ativo sem ciclo ativo").
  - Os filtros "Situação" e "Status do ciclo" convivem sem nenhuma explicação (`evidencias/desktop/dashboard.png`).
- **Heurísticas.** Gerhardt-Powals #2 (reduzir incerteza) e #5 (nomes ligados ao contexto); Content-7 (um termo, um significado); Nielsen #2.
- **Impacto.** Quem decide pelo Dashboard pode superestimar a base em operação. "Amortização Total" e "Saldo Residual" também somam por situação; o efeito disso nos valores está pendente de validação.
- **Recomendação (ASK), sem mudar a regra.** Explicitar a dimensão no rótulo, por exemplo "Ciclos em situação ativa" (**termo novo, validar com o PO**). Adicionar legenda ou tooltip acessível ("Inclui ciclos com status Pendente, Em implantação e Ativo") e uma linha de ajuda junto aos filtros explicando situação × status.

#### UXA-07 — Lixeira com semânticas diferentes e confirmações genéricas (sev. 3)
- **O que acontece.** O mesmo `Trash2` significa:
  - "Inativar" em `Ativos.tsx:484-488`, `Clientes.tsx:409-413` e `CadastrosAuxiliares.tsx:264-266`;
  - "Cancelar" em `Contratos.tsx:444-448` e `Projetos.tsx:421-425`;
  - "Remover" em `Filiais.tsx:291-293`;
  - "Cancelar ciclo" em `BaseInstalada.tsx:1577-1579`;
  - nada nomeado em `Localidades.tsx:339-343`.
  
  O diálogo tem título "Confirmar ação" e botão padrão "Confirmar" (`ConfirmDialog.tsx:35`; `Ativos.tsx:320`). A mensagem diz "Esta ação não pode ser desfeita" para uma **inativação** (`Ativos.tsx:321`) e não informa o escopo (ciclos, localidades ou contratos vinculados). "Cancelar" como ação destrutiva na linha colide com o botão "Cancelar" que fecha drawers e diálogos. Exclusão de usuário, exclusão de perfil e ações de entrega de webhook usam `window.confirm` (`UserAccessDrawer.tsx:397`; `Settings.tsx:307`; `WebhooksEventos.tsx:331`, `:343`).
- **Heurísticas.** TRUST-4 (desfazer transparente), TRUST-6 (escala do impacto), Content-2 (rótulo diz o resultado), Content-7, Norman: signifiers, Nielsen #4, padrão Modals.
- **Recomendação (ASK).**
  - Ícone conforme a semântica: `Ban` ou `Archive` para inativar/cancelar; `Trash2` só para exclusão definitiva.
  - Botão de confirmação com o resultado ("Inativar ativo", "Cancelar contrato") e botão de saída "Voltar" quando a ação se chamar "Cancelar…".
  - Reversibilidade declarada conforme a regra real (**validar com o PO** se inativar é reversível) e escopo quando houver vínculos ("3 ciclos vinculados").
  - Trocar todo `window.confirm` por `ConfirmDialog`.

#### UXA-08 — "Gerenciar Conta" com três salvamentos (sev. 3)
- **O que acontece.** O drawer tem "Salvar Dados" (`UserAccessDrawer.tsx:482`), "Salvar Status" (`:531`) e, no rodapé, "Salvar Acessos" (`:450`) ao lado de "Fechar" (`:438-441`). Remover uma BU (`handleRemoveBu`, `:278-280`) só altera o estado local até "Salvar Acessos". "Fechar" e o overlay descartam sem aviso (UXA-04). Nada indica qual seção tem alterações pendentes. "Excluir usuário" é um link vermelho no rodapé (`:433`) que abre `window.confirm` sem dizer se a exclusão é permanente nem o que acontece com sessões e acessos (`:397`). Ver `evidencias/estados/07-settings-users-acesso.png`.
- **Heurísticas.** TRUST-3 (salvo × não salvo), Shneiderman #4 (fechamento), Nielsen #1 e #4, COG-2 (quatro CTAs de peso parecido), Tog: proteger o trabalho do usuário.
- **Impacto.** O admin clica no X da BU, depois em "Fechar", e acredita ter revogado o acesso, que continua ativo. É um **risco de segurança operacional**.
- **Recomendação (ASK).** Preferível: um único "Salvar alterações" com resumo do que muda ("Remover BU ALMAQ; alterar cargo"). Alternativa: um selo "Alterações não salvas" por seção e confirmação ao fechar com pendências. Exclusão via `ConfirmDialog` com consequência e permanência declaradas (validar a regra com o PO).

#### UXA-09 — Expiração de sessão sem aviso (sev. 3)
- **O que acontece.** O hook verifica a inatividade a cada 30 s e, ao atingir o limite, chama `onExpire` direto (`useSessionTimeout.ts:61-70`), que faz logout (`AuthenticatedLayout.tsx:48-53`). Só eventos de clique, tecla, ponteiro e rolagem contam como atividade (`useSessionTimeout.ts:6`); ler um dossiê ou conferir uma NF fora do app não conta. A mensagem só aparece depois, na tela de login (`Login.tsx:116-121`).
- **Heurísticas.** WCAG 2.2.1 Timing Adjustable (A): avisar antes e permitir estender com pelo menos 20 s; Tog: proteger o trabalho do usuário; Nielsen #1.
- **Recomendação (ASK).** Um a dois minutos antes do limite, abrir um diálogo com contagem regressiva e os botões "Continuar conectado" (reinicia o timer e renova o token) e "Sair". Opcional: guardar o rascunho do formulário aberto em `sessionStorage`. O tempo de inatividade configurado é regra de segurança e não muda.

### 2.3 Leitura pelos checklists da skill

- **FTU.** FTU-1 passa nas listas (título + "Novo") e falha em Usuários (sem título) e no Dashboard (10 KPIs de mesmo peso). FTU-2 falha em situação × status (UXA-06). FTU-4 passa: estados vazios instrutivos. FTU-5 é excedido nas telas técnicas (UXA-27), o que é aceitável para admins, mas sem glossário.
- **TRUST.**
  - TRUST-1 e TRUST-4 passam nas transições de status do ciclo e falham em inativar/cancelar (UXA-07).
  - TRUST-3 falha em Gerenciar Conta (UXA-08).
  - TRUST-5 é forte: Auditoria e Eventos de Domínio.
  - TRUST-6 falha: o escopo de impacto não é declarado.
  - TRUST-7: nenhum dark pattern encontrado.
- **COG.** COG-1 passa no Novo Ciclo (1 obrigatório explícito). COG-2 falha em Usuários, Home e Gerenciar Conta. COG-3 e COG-4 passam.

---

## 3. Quick wins e pontos fortes

### 3.1 Quick wins (alto impacto, baixo esforço)
1. **UXA-12 + parte de UXA-03 + UXA-26.** `aria-label` nos botões de Localidades e Eventos; `htmlFor`/`id` e `autoComplete` nos 2 campos do login. Menos de 1 h.
2. **UXA-17.** `useFavorites.toggle` deve devolver `null` em caso de erro, e o botão deve mostrar o toast vermelho "Não foi possível atualizar favoritos". Cerca de 15 min.
3. **Parte de UXA-07.** Passar `title`/`confirmLabel` específicos ao `ConfirmDialog` em Ativos, Clientes, Contratos, Projetos e Base Instalada ("Inativar ativo", "Cancelar contrato"). Cerca de 1 h.
4. **Parte de UXA-10.** Abrir e ativar "Configurações" também em `/eventos-dominio`, `/webhooks` e `/aprovacoes`; ativar "Ativos" com `isUnder('/ativos')`; `aria-current="page"`. Cerca de 1 h.
5. **UXA-16 + "1 itens" (UXA-24).** Usar o `maskCNPJ` que já existe e `toLocaleDateString('pt-BR')` nas tabelas; plural condicional. Cerca de 30 min.

### 3.2 Pontos fortes a preservar
1. **Transições de status seguras.** O modal declara a irreversibilidade ("Esta ação é irreversível…", `StatusTransitionModal.tsx:68`), o botão diz o resultado ("Confirmar devolução", `:180`) e o motivo é obrigatório (`:98`, `:155-157`). A rejeição de cadastro também exige motivo, e "Aprovar" fica desabilitado com a explicação inline "Configure pelo menos uma BU para aprovar" (`ApprovalUserDrawer.tsx:209`, `:242`, `:281`; `evidencias/estados/08-aprovacoes-drawer.png`). Cumpre TRUST-1 e TRUST-4.
2. **Identidade visual própria e coerente com o DS Techub.** Menu #1a3829, primário #168a42, Inter, lucide-react. Nenhum padrão genérico: sem gradientes roxos, sem emoji como ícone, sem cópia vazia. Skeletons e `prefers-reduced-motion` respeitados (`index.css:96-101`).
3. **Estados vazios instrutivos e distintos.**
   - "Selecione um ativo — Clique em um equipamento…" (`BaseInstalada.tsx:1306-1309`);
   - busca sem resultado com "Tente ajustar os filtros aplicados", diferente do primeiro uso (`:1243-1244`; `evidencias/estados/10-busca-sem-resultado.png`);
   - "Nenhuma BU configurada" com a ação ao lado (estado 08). Cumpre FTU-4.
4. **Boa fusão de dados e rastreabilidade.**
   - As Pendências da Home viram contagens acionáveis com severidade e link (Gerhardt-Powals #3).
   - Auditoria e Eventos de Domínio dão trilha (TRUST-5).
   - O menu recolhido é persistido e mantém nomes (`AuthenticatedLayout.tsx:102-104`, `:122-126`; estado 11).
   - O foco de botões é visível (`index.css:185-188`; `evidencias/estados/12-teclado-foco-tab.png`).

---

## 4. Fix-plan

Ranqueado por severidade × impacto. Cada tarefa pode ser entregue sozinha. Não altera regras de negócio, permissões nem nomenclatura de domínio; termos novos estão marcados "validar com o PO".

### P0 — Severidade 4

#### UXA-01 — Layout responsivo com menu off-canvas
- **Onde:** `frontend/src/layouts/AuthenticatedLayout.tsx` (`<aside>` `:183-186`, coluna principal `:455`, cabeçalho `:457-508`); tabelas em `pages/Ativos.tsx`, `pages/AprovacaoUsuarios.tsx`, `pages/Settings.tsx` (usuários).
- **Mudança:** abaixo de `lg`, `<aside>` vira drawer (`fixed`, overlay, fecha ao navegar ou com Esc) aberto por botão "Menu" no cabeçalho, com `aria-label` e `aria-expanded`. Bloco do título com `min-w-0`. Seletor de BU compacto e sempre visível. Em telas `< md`, listas como cartões ou coluna de ações fixa.
- **Pronto quando:** em 390×844 e em 320 px de largura, as 21 telas não têm rolagem horizontal de página; o seletor de BU está visível e operável; os rótulos de KPI aparecem por inteiro; "Analisar" fica acessível sem rolagem oculta (WCAG 1.4.10).

### P1 — Severidade 3

#### UXA-02 — Tokens de contraste e escala tipográfica
- **Onde:** `frontend/tailwind.config.js` (`colors`, `fontSize`), `frontend/src/index.css:26-29`, `AuthenticatedLayout.tsx:412`, `:440`, `Dashboard.tsx:104`, `Home.tsx:288`, `Login.tsx:149`, `:171`.
- **Mudança:** sem mudar a base 75% (validar com o DS):
  - escala `fontSize` com texto informativo de pelo menos 12 px;
  - substituir slate-300/400 informativos por slate-500;
  - placeholder em #6b7280;
  - secundário do menu em `white/60` ou mais;
  - borda de input com pelo menos 3:1;
  - tom de apoio (ex.: #15803d) para texto pequeno em verde.
- **Pronto quando:** axe/Lighthouse "color-contrast" sem violações nas 21 telas; nenhum texto informativo abaixo de 12 px renderizado; bordas de input com pelo menos 3:1.

#### UXA-03 — Rótulos programáticos em todos os campos
- **Onde:** novo `frontend/src/components/ui/FormField.tsx`; `pages/Login.tsx:139-171`; formulários de `BaseInstalada.tsx` (`:1836+`), `Ativos.tsx` (`:535+`), `Clientes`, `Contratos`, `Projetos`, `Localidades`, `Filiais`, `CadastrosAuxiliares`, `Settings`, `UserAccessDrawer`, `ApprovalUserDrawer`, `StatusTransitionModal`; `components/SearchableSelect.tsx`, `AsyncSelect.tsx`, `SearchableMultiSelect.tsx`.
- **Mudança:** `useId()` + `<label htmlFor>` + `id`; `aria-describedby` para ajuda e erro; selects customizados com `aria-labelledby`.
- **Pronto quando:** a árvore de acessibilidade de login, Novo Ciclo, Novo Ativo e Gerenciar Conta mostra cada campo com nome igual ao rótulo visível; axe "label" com 0 violações.

#### UXA-04 — Proteção contra descarte e foco em drawers e modais
- **Onde:** `frontend/src/components/AppDrawer.tsx:34-66`, `AppModal.tsx`; modais próprios em `pages/Settings.tsx:1039`, `:1551`, `:1631`.
- **Mudança:** prop `isDirty` com confirmação "Descartar alterações?" em overlay, Esc, X e "Cancelar"; foco no primeiro campo ao abrir, Tab preso, retorno ao gatilho; migrar modais de Settings para `AppModal`.
- **Pronto quando:** com um campo alterado, clicar fora ou apertar Esc não fecha sem confirmação; o Tab não sai do drawer; ao fechar, o foco volta ao botão de origem; os modais de Settings expõem `role="dialog"` com nome.

#### UXA-05 — Validação completa e mensagens anunciadas
- **Onde:** `pages/Ativos.tsx:234-236`, `:527-531`; `pages/BaseInstalada.tsx:810-815`, `:1828`; demais `handleSave`; `components/ui/Toast.tsx`; contêineres de toast nas páginas.
- **Mudança:** coletar todos os erros num objeto `{campo: mensagem}`; mensagem inline com `aria-invalid`; rolar e focar o primeiro erro; resumo no topo; toasts com `aria-live` e erro persistente até fechar.
- **Pronto quando:** salvar o Novo Ativo vazio mostra Descrição e Modelo de uma vez, sob cada campo, com foco em Descrição; o leitor de tela anuncia o erro; o toast de erro não some sozinho em 4 s.

#### UXA-06 — Rotular as dimensões do Dashboard
- **Onde:** `pages/Dashboard.tsx:415-424` (componente `KpiCard` `:97-112`) e bloco de filtros.
- **Mudança:** rótulo explícito da dimensão (ex.: "Ciclos em situação ativa", **validar com o PO**); tooltip ou legenda acessível por KPI (`aria-describedby`) com a definição; ajuda curta sobre situação × status nos filtros. Sem alterar consultas nem regras.
- **Pronto quando:** cada KPI tem definição acessível por mouse e por teclado; os números da mesma tela podem ser conciliados pela legenda; o PO aprovou os rótulos.

#### UXA-07 — Semântica de ações destrutivas
- **Onde:** botões de linha em `Ativos.tsx:484-488`, `Clientes.tsx:409-413`, `Contratos.tsx:444-448`, `Projetos.tsx:421-425`, `Localidades.tsx:339-343`, `Filiais.tsx:291-293`, `CadastrosAuxiliares.tsx:264`, `:644`, `BaseInstalada.tsx:1577-1579`; diálogos em `Ativos.tsx:318-322`, `Clientes.tsx:297`, `Contratos.tsx:290`, `Projetos.tsx:294`; `components/ConfirmDialog.tsx:35`; `UserAccessDrawer.tsx:397`, `Settings.tsx:307`, `WebhooksEventos.tsx:331`, `:343`.
- **Mudança:** ícone por semântica (lixeira só para exclusão definitiva); `title` e `confirmLabel` com verbo + objeto; botão de saída "Voltar" quando a ação for "Cancelar…"; texto de reversibilidade conforme a regra real e escopo de vínculos quando disponível; remover `window.confirm`.
- **Pronto quando:** nenhum diálogo usa "Confirmar ação"/"Confirmar" genérico; nenhum `window.confirm` no código; a frase de reversibilidade foi validada pelo PO para inativar, cancelar e excluir.

#### UXA-08 — Salvamento coerente em "Gerenciar Conta"
- **Onde:** `components/UserAccessDrawer.tsx` (`:278-280`, `:397`, `:427-531`).
- **Mudança:** um "Salvar alterações" com resumo das mudanças, ou um selo "Alterações não salvas" por seção, com confirmação ao fechar com pendências; exclusão via `ConfirmDialog` com consequência declarada.
- **Pronto quando:** remover uma BU e clicar "Fechar" pede confirmação; o usuário sempre vê o que está salvo e o que não está; não há `window.confirm`.

#### UXA-09 — Aviso de expiração de sessão
- **Onde:** `hooks/useSessionTimeout.ts:55-70`; `layouts/AuthenticatedLayout.tsx:48-53`; novo diálogo (reusar `AppModal`).
- **Mudança:** callback `onWarn` disparado X segundos antes de `onExpire`; diálogo com contagem regressiva e "Continuar conectado" (reinicia o timer e renova o token) / "Sair".
- **Pronto quando:** o aviso aparece pelo menos 60 s antes do logout; "Continuar conectado" mantém a sessão sem recarregar a página; o tempo configurado não mudou.

### P2 — Severidade 2

| ID | Onde | Mudança | Pronto quando |
|---|---|---|---|
| UXA-10 | `layouts/AuthenticatedLayout.tsx:91`, `:109`, `:203-400`, `:459-461` | `settingsOpen`/ativo também para `/eventos-dominio`, `/webhooks`, `/aprovacoes`; `isUnder('/ativos')`; itens como `<Link>`/`<NavLink>` com `aria-current="page"`; link "Pular para o conteúdo" antes do `<aside>`; `<main id>`; h1 do cabeçalho com o título real (ou rebaixar para texto) | Em cada rota, exatamente um item de menu fica ativo; o primeiro Tab mostra "Pular para o conteúdo"; uma única h1 por página |
| UXA-11 | Botões de ação em `Ativos.tsx:462-489`, `Clientes.tsx`, `Contratos.tsx`, `Projetos.tsx`, `Localidades.tsx` | `p-2` (ou mais) e `gap-2`; separar a lixeira das demais | Alvos com pelo menos 24×24 px medidos ou espaçamento que atenda WCAG 2.5.8 |
| UXA-12 | `Localidades.tsx:334-343`; `EventosDominio.tsx:308-313` | `aria-label="Editar {nome}"`, `"Inativar {nome}"`, `"Ver evento {id}"` + `title` | A árvore de acessibilidade não lista `button` sem nome nessas telas |
| UXA-13 | `AuthenticatedLayout.tsx:472-504` | `aria-expanded`/`aria-haspopup`, fechar com Esc e clique fora, foco devolvido; toast "BU ativa: X" após a troca | O dropdown fecha com Esc e clique fora; a troca é confirmada visualmente e para leitor de tela |
| UXA-14 | `pages/BaseInstaladaHome.tsx` (cabeçalho), `BaseInstalada.tsx:1084-1086` | Botão "Ver todos os ciclos" para `/base-instalada/geral`; favorito com chave/rota próprias da visão geral | A visão geral é alcançável em 1 clique a partir do menu "Base Instalada"; favoritá-la leva a ela |
| UXA-15 | Novo `components/ui/PageHeader.tsx` + `FilterBar.tsx`; `Settings.tsx:910-945`, `Filiais.tsx`, `Localidades.tsx`, `CadastrosAuxiliares.tsx` | Título + descrição + um CTA primário por tela; "Filtrar" como secundário ou filtro automático; caixa única nos chips de status | Todas as telas de lista usam o mesmo cabeçalho; nenhuma tela tem dois botões primários sólidos |
| UXA-16 | `Projetos.tsx:398-399`, `Contratos.tsx`, `BaseInstalada.tsx` (início do ciclo), `Clientes.tsx:385`; helper em `utils/` | `formatDate` pt-BR e `maskCNPJ` em listas e detalhes | Nenhuma data ISO nem CNPJ cru renderizados |
| UXA-17 | `hooks/useFavorites.ts:42-57`; `components/FavoritePageButton.tsx:43-53` | Retornar `null` em erro; toast vermelho "Não foi possível atualizar favoritos" | Com o POST falhando, aparece mensagem de erro e o ícone não muda |
| UXA-18 | `BaseInstalada.tsx:61`, `:119` | **Validar com o PO**; se o default não for intencional, começar sem seleção e exigir escolha quando monitoramento = NÃO | Decisão do PO registrada; o comportamento reflete a decisão |
| UXA-19 | `Settings.tsx:1408-1425` | Um contêiner `overflow-x-auto` envolvendo cabeçalho e corpo (ou colunas menores); acentuar "Módulo / Função" | Em 1440 px a coluna "Excluir" aparece inteira; o cabeçalho rola junto com o corpo |
| UXA-20 | `Settings.tsx:28`, `:903-910` | Lista de abas válidas; aba desconhecida redireciona para `/settings/users` ou mostra "Seção não encontrada" | `/settings/ldap` não exibe cartão vazio |
| UXA-21 | `Projetos.tsx:321`, `:350-365`; `Contratos.tsx:318+`; `IntegracoesEscopo.tsx` | Rótulos visíveis nos filtros de data; o intervalo ocupa 2 colunas do grid | A linha de filtros não ultrapassa a largura da tabela em 1440 px; os rótulos são visíveis sem hover |
| UXA-22 | `AuthenticatedLayout.tsx:512` | Trocar `max-w-7xl` (960 px na base 12 px) por limite em px (ex.: `max-w-[1600px]`) ou largura total nas telas de dados | Em 1440 px, a tabela de Ativos não quebra a descrição em 3 linhas nem trunca a localidade |
| UXA-23 | `AuthenticatedLayout.tsx:84-86`, `:233-238`, `:381-400` | Reagrupar o menu por tarefa (ex.: "Acessos": usuários, papéis, aprovação; "Integrações & Eventos"); **nomes a validar com o PO**; permissões intocadas | O PO aprovou a nova árvore; a visibilidade por permissão continua igual (testes de `MenuVisibilidade` verdes) |
| UXA-24 | `Dashboard.tsx:97-175`, `:415-459` | 3–4 KPIs principais em destaque e o resto agrupado; cor só para estado; ícones distintos; rótulo sem truncar (quebra em 2 linhas); "item"/"itens"; um só "sem alertas" | Nenhum rótulo de KPI truncado em 1440 px; nenhuma borda de alerta em KPI neutro |
| UXA-25 | `Home.tsx:244-255` (+ configuração das ações rápidas no backend, se for de lá) | Manter só ações de criação; destacar "Novo Ciclo" | No máximo 6 ações rápidas, sem duplicar o menu |
| UXA-26 | `Login.tsx:142-190` | Dica acima do formulário; um só link "Solicitar cadastro"; `autoComplete="username"`/`"current-password"`; texto de "Esqueceu a senha?" conforme o tipo de conta (**validar o fluxo AD com o PO**) | Os campos aceitam preenchimento do gerenciador de senhas; há um único link de cadastro |
| UXA-27 | `Settings.tsx:1410`, `:1826`, `:1865`; `IntegracoesEscopo.tsx:206`, `:215`, `:286`; `WebhooksEventos.tsx:493`, `:507`, `:574`; `EventosDominio.tsx` (status) | Mapa de rótulos pt-BR (Sucesso/Erro, Registrado/Processado, Tentativas, Saúde); código técnico mantido no detalhe; acentos | Nenhum status em inglês na listagem; código técnico ainda visível no detalhe |
| UXA-28 | `Settings.tsx:1599-1622` | Tabela com busca e status; edição/inativação conforme a regra (**validar com o PO**) | A busca filtra BUs; a decisão sobre edição está registrada |

### P3 — Severidade 1

| ID | Onde | Mudança | Pronto quando |
|---|---|---|---|
| UXA-29 | `BaseInstaladaHome.tsx:62`; chips de status em `BaseInstalada.tsx` | `title` no código truncado; rótulo do chip com contexto ("Status: Ativo"), **validar com o PO** | Hover mostra o código completo; o PO aprovou o rótulo |

---

## 5. Cobertura

**Revisado**
- 42 capturas (21 telas × desktop e mobile) e 12 estados interativos, todos com `.png` e `.aria.txt`; `resumo-captura.json` e `resumo-estados.json`.
- Código: `App.tsx`, `index.css`, `tailwind.config.js`, `layouts/AuthenticatedLayout.tsx`, `pages/` (Login, Home, Dashboard, BaseInstalada, BaseInstaladaHome, trecho de BaseInstaladaProjeto, Ativos, Projetos, Contratos, Clientes, Localidades, Filiais, trechos de CadastrosAuxiliares, Settings, AprovacaoUsuarios, EventosDominio, IntegracoesEscopo, WebhooksEventos, ResetPassword), `components/` (AppDrawer, ConfirmDialog, FavoritePageButton, UserAccessDrawer, ApprovalUserDrawer, StatusTransitionModal, ui/Toast), `hooks/` (useFavorites, useSessionTimeout), `utils/masks.ts`.
- Backend: `backend/src/services/DashboardService.ts:110` e `BaseInstaladaService.ts:488`, lidos só para explicar o UXA-06.
- Contrastes calculados pela fórmula WCAG a partir das cores do código.

**Não testado (modo estático)**
- Operação completa por teclado, ordem de foco, foco preso e devolvido em drawers: só 6×Tab capturados. A ausência de gestão de foco está confirmada no código, mas não foi exercitada.
- Anúncios reais de leitor de tela, zoom de 200% e reflow em 320 px (inferidos a partir de 390 px).
- Estados de hover, carregamento/skeleton e erro de API, exceto o favorito com POST bloqueado.
- Desempenho percebido / Doherty: os tempos de carga do JSON (cerca de 1,6–2,3 s; primeira carga mobile do login 4,6 s) incluem o ambiente de captura e não foram avaliados como achado. Console sem erros: só avisos de future flags do React Router.

**Lacunas de captura (recomendado recapturar)**
- `settings-ldap`: a captura usou `/settings/ldap`, mas a rota real é `/settings/auth` (`AuthenticatedLayout.tsx:362`). **O formulário AD/LDAP não foi auditado**; a tela vazia gerou o UXA-20.
- `04-ativos-detalhe`: a árvore é idêntica à da lista. Clicar na linha não abre detalhe (o detalhe é o ícone "Ver dossiê", rota `/ativos/:id/dossie`), e **o dossiê não foi capturado**.
- `09-contratos-novo`: capturou o clique em "Favoritar" em vez do formulário. **O formulário de contrato não foi auditado**; o clique gerou o UXA-17.
- Não capturadas: `BaseInstaladaProjeto`, `AtivoDossie`, `ContratoDossie`, `Register`, `ResetPassword`, `ApproveUser`, Configurações SMTP e Segurança, Fabricantes, Tecnologias, Modelos de Ativo, abas "Entregas" e "Health" de Webhooks, modais de transição de status (lidos só no código).
- Dados de homologação: nomes de teste em BUs, papéis e ativos poluem a leitura de densidade e hierarquia. Uma massa realista melhoraria a próxima rodada.
