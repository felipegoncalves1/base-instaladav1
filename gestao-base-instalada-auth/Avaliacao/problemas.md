# Problemas de UX/UI — Gestão Base Instalada (consolidação)

## 1. Cabeçalho

| Item | Valor |
|---|---|
| Título | Problemas de UX/UI — consolidação das auditorias de 25/11/2026 |
| Data | 25/11/2026 |
| Aplicação | Gestão Base Instalada (Techub), projeto `gestao-base-instalada-auth`. Frontend em `frontend/src`: React 19 + Vite + TypeScript + TailwindCSS 3 + react-router-dom 6 + lucide-react |
| Design System de referência | Techub: verde `#168a42`, sidebar `#1a3829`, Inter + Unbounded, raiz em 75% (`frontend/src/index.css:10`). A raiz de 75% é decisão registrada do DS: qualquer mudança exige validação do dono do Design System e do PO |
| Escopo | Login e 20 telas autenticadas, shell (`AuthenticatedLayout`), componentes compartilhados (diálogos, seletores, toasts, favoritos) e páginas de operação, cadastros, configurações e integrações |
| Método | Quatro auditorias independentes sobre o código e sobre capturas do navegador: `frontend-design-audit` (FDA), `ux-audit` (UXA), `uxui-audit` (UXUI) e `ui-audit` em modo diagnóstico com `ui-ux-pro-max` e `frontend-design` (UIA). Os 132 achados brutos foram deduplicados em 50 achados únicos. As evidências citadas foram reconferidas no código durante a consolidação |
| Cobertura | 21 telas × 2 viewports (desktop 1440×900 e mobile 390×844) = 42 capturas, mais 12 estados interativos em desktop. Cada captura tem `.png` e árvore de acessibilidade `.aria.txt` em `Avaliacao/evidencias/` (`desktop/`, `mobile/`, `estados/`). Capturas de 25/11/2026, usuário admin, BU TECNOSET |
| Restrições cumpridas | Somente leitura no projeto: nenhum arquivo da aplicação foi alterado. O login foi feito pelo próprio usuário. As gravações na API ficaram bloqueadas durante a captura (ex.: `POST /api/v1/favorites/toggle`, registrado em `evidencias/estados/resumo-estados.json`). A sessão temporária foi apagada ao final |
| Limitações | (1) Só o perfil admin foi capturado; o comportamento de Operador, Visualizador e perfis restritos foi inferido do código. (2) As capturas mostram só a área visível, porque o app rola num contêiner interno (`<main className="flex-1 overflow-y-auto">`, `AuthenticatedLayout.tsx:511`); o conteúdo abaixo da dobra não aparece. (3) Não há viewport de tablet. (4) Lacunas de captura conhecidas: a tela de Autenticação AD/LDAP (a captura usou `/settings/ldap`, mas a rota real é `/settings/auth`), o dossiê de ativo (`estados/04` ficou igual à lista) e o formulário de novo contrato (`estados/09` registrou o clique em "Favoritar"). Essas telas estão sendo recapturadas e este documento pode ser atualizado depois. (5) Teclado, ordem de foco e leitor de tela não foram testados ao vivo: foram avaliados pelo código e pelas árvores `.aria.txt`. (6) As razões de contraste foram calculadas pela fórmula WCAG a partir das cores do código, sem medição em pixel. (7) Os dados de homologação ("Validacao", "Role Scope…") não foram contados como problema |

### Como ler

- **Severidade (0–4):** 4 catastrófico (impede a tarefa) · 3 grave (o usuário sofre, há risco de erro ou de desistência) · 2 menor (o usuário percebe e contorna) · 1 cosmético · 0 não é problema.
- **Classificação da evidência:** Confirmado no código · Confirmado na tela · Confirmado no código e na tela · Inferência fundamentada · Pendente de validação.
- **Caminhos:** código relativo à raiz do projeto (`frontend/src/...:linha`, `backend/src/...:linha`); capturas relativas a `Avaliacao/` (`evidencias/...png`).
- **Origem:** IDs brutos dos relatórios em `Avaliacao/_trabalho/` (FDA-nn, UXA-nn, UXUI-nn, UIA-nn). Um "(p)" indica que só parte do achado bruto foi absorvida naquele ACH.

### Como a consolidação foi feita

1. **Mesma causa e mesma correção viram um achado.** Ex.: ACH-08 reúne FDA-05, UXA-03, UXUI-03 e UIA-02 (rótulos sem `htmlFor`); ACH-01 reúne os quatro achados de shell não responsivo.
2. **Separado quando a correção, o risco ou o público mudam.** Ex.: tipografia (ACH-30, decisão do DS) ficou separada de contraste (ACH-09, tokens de cor); enums crus (ACH-38, conteúdo) ficaram separados dos badges divergentes (ACH-35, componente); o descarte genérico em drawers (ACH-15) ficou separado do "Gerenciar Conta" (ACH-17), que tem risco de acesso não revogado.
3. **Severidade consolidada = a maior entre as fontes.** As divergências estão justificadas no detalhamento (seção 3.2).
4. **Achados brutos que misturam problemas distintos** foram ligados a um ACH principal e citados como parciais nos demais (ex.: FDA-11, UXA-10, UIA-10, UIA-13, UIA-16).
5. **Causa no backend:** o efeito visível para o usuário ficou como ACH; a causa foi registrada como observação fora do escopo de UX (seção 6). Ex.: UXUI-02 → ACH-26 (tela vazia) + OBS-02 (rota errada no backend).
6. **Nenhum ID bruto foi descartado.** Os 132 achados brutos estão na matriz da seção 7.

---

## 2. Resumo

### 2.1 Achados únicos por severidade

| Severidade | Achados únicos |
|---|---|
| 4 — catastrófico | 1 |
| 3 — grave | 16 |
| 2 — menor | 31 |
| 1 — cosmético | 3 |
| 0 — não é problema | 0 |
| **Total** | **51** (50 de 132 achados brutos + ACH-51, análise da paleta feita depois; ver seção 8) |

### 2.2 Achados únicos por tema

| # | Tema | Achados | Sev. 4 | Sev. 3 | Sev. 2 | Sev. 1 |
|---|---|---|---|---|---|---|
| 1 | Layout responsivo, shell e navegação | ACH-01 a ACH-07 (7) | 1 | 0 | 5 | 1 |
| 2 | Acessibilidade | ACH-08 a ACH-14 (7) | 0 | 5 | 1 | 1 |
| 3 | Formulários, validação e proteção de dados digitados | ACH-15 a ACH-24 (10) | 0 | 5 | 5 | 0 |
| 4 | Feedback, estados e mensagens | ACH-25 a ACH-29 (5) | 0 | 2 | 2 | 1 |
| 5 | Consistência visual e Design System | ACH-30 a ACH-37 e ACH-51 (9) | 0 | 2 | 7 | 0 |
| 6 | Conteúdo e terminologia | ACH-38 a ACH-42 (5) | 0 | 1 | 4 | 0 |
| 7 | Jornadas operacionais e arquitetura de informação | ACH-43 a ACH-50 (8) | 0 | 1 | 7 | 0 |
| | **Total** | **51** | **1** | **16** | **31** | **3** |

**Convergência entre as skills:** 23 dos 50 achados foram apontados, integral ou parcialmente, pelas quatro auditorias (ACH-01, 02, 03, 04, 08, 09, 10, 12, 13, 16, 17, 19, 20, 24, 25, 26, 28, 30, 31, 39, 40, 42 e 48). Nenhum achado de severidade 3 ou 4 depende de uma única fonte sem confirmação no código.

### 2.3 Top 10

| # | Achado | Sev. | Por que está no topo |
|---|---|---|---|
| 1 | ACH-01 — Shell sem layout mobile | 4 | No celular o menu ocupa metade da tela e o seletor de BU fica fora da área visível nas 20 telas autenticadas: não dá para trocar o contexto de trabalho nem alcançar as ações principais |
| 2 | ACH-08 — Campos sem nome acessível | 3 | Todos os formulários, inclusive o login: o leitor de tela anuncia "caixa de texto" sem dizer qual (WCAG 1.3.1 e 4.1.2, nível A) |
| 3 | ACH-09 — Contraste insuficiente | 3 | Texto secundário com 2,56:1 em 229 ocorrências, inclusive nos dados de identificação do equipamento (SN, patrimônio, projeto) |
| 4 | ACH-30 — Tipografia de 9–10,5 px | 3 | A raiz de 75% deixa o corpo de texto em 9–10,5 px em todas as telas e agrava todos os problemas de contraste; correção depende do DS |
| 5 | ACH-15 — Descarte sem aviso | 3 | Um clique fora do drawer ou um Esc apaga o Novo Ciclo (cerca de 25 campos, com o XML da NF-e) sem confirmação |
| 6 | ACH-17 — "Gerenciar Conta" com três salvamentos | 3 | O admin remove uma BU, clica em "Fechar" e acredita ter revogado o acesso, que continua ativo |
| 7 | ACH-16 — Validação um erro por vez | 3 | Ciclo "corrige, salva, descobre o próximo erro"; o banner fica no topo de um corpo rolável e o leitor de tela não anuncia |
| 8 | ACH-26 — Aba inexistente = cartão vazio | 3 | O atalho "Aprovar Usuários" e a pendência de aprovação da Início levam o aprovador a uma tela em branco, sem mensagem nem saída |
| 9 | ACH-19 — Ações destrutivas ambíguas | 3 | Lixeira para inativar e cancelar, "Confirmar ação" genérico, "não pode ser desfeita" numa inativação e `window.confirm` na exclusão de usuário |
| 10 | ACH-31 — Matriz de permissões cortada | 3 | O admin marca a permissão "Excluir" sem ver o cabeçalho da coluna, que aparece como "EXCLU" a 1440 px |

---

## 3. Achados consolidados

### 3.1 Tabela-resumo por tema

#### Tema 1 — Layout responsivo, shell e navegação

| ID | Título | Sev. | Telas / viewport | Evidência | Classificação | Impacto no usuário | Recomendação resumida | Origem |
|---|---|---|---|---|---|---|---|---|
| ACH-01 | Shell autenticado sem layout mobile: menu lateral fixo ocupa metade da tela e esconde o seletor de BU | 4 | 20 telas autenticadas / mobile 390×844 | `frontend/src/layouts/AuthenticatedLayout.tsx:183-186`, `:145`, `:455`, `:457`, `:470-480`; `evidencias/mobile/home.png`, `evidencias/mobile/dashboard.png` (detalhe em 3.2) | Confirmado no código e na tela | Não dá para trocar de BU, ler KPIs, aprovar usuário ou alcançar "Novo" no celular | Menu off-canvas abaixo de 1024 px, botão de menu no cabeçalho, BU compacta sempre visível, tabelas com rolagem sinalizada ou cartões | FDA-26, UXA-01, UXUI-01, UIA-01 |
| ACH-02 | Largura útil limitada a 960 px no desktop: truncamentos com faixas vazias | 2 | Ativos, Base Instalada geral, Contratos, Webhooks, Home / desktop | `frontend/src/layouts/AuthenticatedLayout.tsx:512` (`max-w-7xl` = 80 rem × 12 px = 960 px) + `frontend/src/index.css:10`; `frontend/src/pages/BaseInstalada.tsx:1045`; `frontend/src/pages/Ativos.tsx:447`; `evidencias/desktop/ativos.png`, `evidencias/desktop/base-instalada-geral.png`, `evidencias/estados/12-teclado-foco-tab.png` | Confirmado no código e na tela | Localidade e descrição truncam ou quebram em 3 linhas enquanto cerca de 25–30% da tela fica vazia; o mestre-detalhe parece "flutuar" | Largura fluida nas telas de dados (ex.: limite em px coerente com a raiz) e 960 px só para formulários | FDA-17, UXA-22, UXUI-22, UIA-14 |
| ACH-03 | A página não se identifica: cabeçalho fixo "Administração do Sistema", dois h1 e título da aba estático | 2 | Todas as autenticadas (exceto Início) / ambos | `frontend/src/layouts/AuthenticatedLayout.tsx:459-461`; segundo h1 em `frontend/src/pages/Ativos.tsx:330`; `frontend/index.html:18`; nenhum `document.title` em `frontend/src`; Usuários sem título `frontend/src/pages/Settings.tsx:903-913`; voltar sem rótulo e com `navigate(-1)` em `frontend/src/pages/AtivoDossie.tsx:141-146`; `evidencias/desktop/ativos.png`, `evidencias/desktop/settings-users.png` (+ `.aria.txt`) | Confirmado no código e na tela | O operador em Base Instalada lê "Administração do Sistema"; abas e histórico do navegador têm todos o mesmo nome; leitor de tela encontra dois h1 | Cabeçalho com o nome da tela (ou trilha "Configurações › Usuários"), um único h1 e `document.title` por rota | FDA-09, UXUI-12, UXA-10 (p), UIA-10 (p) |
| ACH-04 | Menu lateral: item ativo some fora de `/settings`, sem `aria-current` e itens que não são links | 2 | Eventos de Domínio, Webhooks, Aprovação de Usuários, dossiê de ativo; menu em todas / desktop | `frontend/src/layouts/AuthenticatedLayout.tsx:91` (grupo só abre com `/settings`), `:332` (só destaca com `/settings`), `:226` (Ativos com comparação exata), `:203-206` e `:108` (`<button>` + `navigate`), `:381-400`; `evidencias/desktop/eventos-dominio.png`, `evidencias/desktop/webhooks-eventos.png`, `evidencias/desktop/aprovacoes-usuarios.png` | Confirmado no código e na tela | O usuário perde a referência de onde está; não dá para abrir módulo em nova aba (Ctrl+clique) nem ver a URL; leitor de tela não anuncia a página atual | Itens como `NavLink` (ganham `href` e `aria-current="page"`) e mapa rota → grupo que inclua `/eventos-dominio`, `/webhooks`, `/aprovacoes` e `/ativos/:id/dossie` | UXUI-11, FDA-23, UXA-10, UIA-10 |
| ACH-05 | Seletor de BU sem semântica de menu, sem fechar por Esc/clique fora e sem confirmação da troca | 2 | Cabeçalho de todas as telas / desktop | `frontend/src/layouts/AuthenticatedLayout.tsx:473-480` (sem `aria-expanded`/`aria-haspopup`), `:482-504` (sem Esc nem clique fora), `:128-139` (a troca só fecha o menu); `evidencias/desktop/home.png` ("BU: TECNOSET" em 9 px) | Confirmado no código (abertura do menu não capturada) | O menu pode ficar aberto sobre o conteúdo; a troca de contexto, a mais consequente do multi-BU, não tem confirmação visível nem anúncio | Botão de menu acessível (Esc, clique fora, foco devolvido) e aviso "BU ativa: X" após a troca | UXA-13, UXUI-33, FDA-21 (p) |
| ACH-06 | Estado da Base Instalada (ativo selecionado, aba, filtros) fora do endereço | 2 | Base Instalada geral e por projeto, Webhooks / desktop | `frontend/src/pages/BaseInstalada.tsx:1257` (seleção em estado local), `:1440` (aba), `:1153` (filtro de status); `frontend/src/pages/WebhooksEventos.tsx:510`; único uso de parâmetros é `?action=new` (`frontend/src/pages/Ativos.tsx:177`); `evidencias/estados/01-base-instalada-detalhe-ativo.png` | Confirmado no código | Voltar ou recarregar perde filtros e seleção; não dá para enviar o link de um ativo ou de uma aba a um colega | Sincronizar `?ativo=`, `?aba=` e filtros com a URL | UIA-11 |
| ACH-07 | Menu recolhido: marca vira "T" e subitens só com ícone e `title` | 1 | Todas, com o menu recolhido / desktop | `frontend/src/layouts/AuthenticatedLayout.tsx:192-193`, `:117-120`, `:203`, `:243-245`; `evidencias/estados/11-sidebar-recolhida.png` | Confirmado no código e na tela | Cadastros e Configurações (19 itens) viram colunas de ícones parecidos; o tooltip nativo não aparece no foco nem no toque | Tooltip acessível no foco e no hover, ou flyout com rótulos ao abrir o grupo; marca reduzida coerente com o logo | FDA-30, UIA-25 |

#### Tema 2 — Acessibilidade

| ID | Título | Sev. | Telas / viewport | Evidência | Classificação | Impacto no usuário | Recomendação resumida | Origem |
|---|---|---|---|---|---|---|---|---|
| ACH-08 | Campos de formulário sem nome acessível (229 `<label>`, nenhum `htmlFor`) | 3 | Login, Novo Ciclo, Novo Ativo, Gerenciar Conta, filtros, matriz de permissões / ambos | `frontend/src/pages/Login.tsx:139-150`; `frontend/src/pages/BaseInstalada.tsx:1836-1844`; `frontend/src/components/SearchableSelect.tsx:102-107`; `frontend/src/pages/Settings.tsx:1445-1452`; `evidencias/desktop/login.aria.txt` (detalhe em 3.2) | Confirmado no código e na tela (árvores ARIA) | Leitor de tela anuncia "caixa de texto" sem nome ou lê "pontos" no campo de senha; clicar no rótulo não foca o campo | `useId` + `<label htmlFor>` em todo par rótulo/campo; seletores customizados aceitando `id`/`aria-labelledby`; `aria-label` nos checkboxes da matriz | FDA-05, UXA-03, UXUI-03, UIA-02 |
| ACH-09 | Contraste insuficiente em texto secundário, placeholders, bordas de campo e sidebar | 3 | Todas / ambos | `text-slate-400` (229 ocorrências) ex.: `frontend/src/pages/BaseInstalada.tsx:1270-1276`, `frontend/src/pages/Dashboard.tsx:104`; `frontend/src/layouts/AuthenticatedLayout.tsx:412`, `:440`; `frontend/src/index.css:26-29`; `frontend/tailwind.config.js:12`; `evidencias/desktop/dashboard.png` (detalhe em 3.2) | Confirmado no código e na tela (razões calculadas) | Identificadores do equipamento, rótulos de KPI, datas e dicas ficam ilegíveis para baixa visão e em monitores ruins | Piso de `#64748b` (≈4,76:1) para texto informativo, placeholder ≥ `#6b7280`, sidebar ≥ `white/60`, borda de campo ≥ 3:1 | FDA-02, UXA-02, UXUI-05, UIA-03 |
| ACH-10 | Diálogos sem gestão de foco e oito sobreposições próprias fora dos componentes comuns | 3 | Todos os drawers e modais; Configurações, Webhooks, transições de status / desktop | `frontend/src/components/AppModal.tsx:42-54`; `frontend/src/components/AppDrawer.tsx:38-49`; `frontend/src/components/ConfirmDialog.tsx:46-57`; `frontend/src/components/StatusTransitionModal.tsx:52`, `:59`; `frontend/src/pages/Settings.tsx:1040` (detalhe em 3.2) | Confirmado no código (comportamento ao vivo pendente) | O Tab "vaza" para a página atrás do modal; ao fechar, o foco não volta ao botão de origem; transições de status não fecham com Esc | Foco inicial, Tab preso e retorno ao gatilho nos componentes comuns; migrar as sobreposições próprias | FDA-07, UIA-04, UXUI-18, UXA-04 (p) |
| ACH-11 | Controles customizados sem semântica nem teclado (botão dentro de botão, abas, chips, disclosures, linha clicável) | 3 | Seletores em todos os formulários, Base Instalada, Webhooks, Papéis, Integrações, menu / desktop | `frontend/src/components/SearchableSelect.tsx:121-128`; `frontend/src/components/AsyncSelect.tsx:122`; `frontend/src/pages/BaseInstalada.tsx:1433-1455`, `:1140-1160`; `frontend/src/pages/IntegracoesEscopo.tsx:295-298` (detalhe em 3.2) | Confirmado no código e na tela (árvores ARIA) | Não dá para limpar um seletor pelo teclado; leitor de tela não informa a aba ou o filtro ativo; o detalhe da importação só abre com mouse | Padrões WAI-ARIA de abas, botões de alternância e disclosure; "limpar" como botão irmão do gatilho; linha com link ou botão na primeira célula | UIA-05, FDA-21 |
| ACH-12 | Ações de linha só com ícone: alvo de ≈19,5 px colado à ação destrutiva e, em Localidades e Eventos, sem nome | 3 | Ativos, Clientes, Projetos, Contratos, Localidades, Filiais, Cadastros, Eventos, Webhooks / desktop | `frontend/src/pages/Ativos.tsx:460-489`; `frontend/src/pages/Localidades.tsx:333-343`; `frontend/src/pages/EventosDominio.tsx:308-313`; `evidencias/desktop/ativos.png`, `evidencias/desktop/localidades.aria.txt` (detalhe em 3.2) | Confirmado no código e na tela | Clique errado entre "Editar" e a lixeira; em Localidades o leitor de tela não distingue editar de excluir | Alvo ≥ 24×24 px (WCAG 2.5.8) com espaço ≥ 8 px; `aria-label` com ação + registro em todo botão só de ícone | UXUI-04, UIA-06, UXA-11, UXA-12, FDA-11 (p) |
| ACH-13 | Sem "Pular para o conteúdo" e anel de foco fraco na sidebar, nos campos e no login | 2 | Todas; Login / desktop | Nenhum link de salto antes do `<aside>` (`frontend/src/layouts/AuthenticatedLayout.tsx:183-200`); anel `#168a42` sobre `#1a3829` ≈2,89:1 (`frontend/src/index.css:185-188`); foco de campo só por borda e sombra de 12% (`frontend/src/index.css:37-41`); `focus:outline-none` + anel a 20% no "Entrar" (`frontend/src/pages/Login.tsx:178`); `evidencias/estados/12-teclado-foco-tab.png` (6 Tabs e o foco ainda no menu) | Confirmado no código e na tela | Quem usa teclado percorre de 7 a 29 paradas de menu antes do conteúdo e perde o foco no menu escuro | Link "Pular para o conteúdo" como primeiro foco; anel claro sobre a sidebar; `focus-visible` sólido de 2 px em campos e botões | FDA-22, UXUI-19, UXA-10 (p), UIA-10 (p), UIA-03 (p) |
| ACH-14 | `prefers-reduced-motion` cobre só parte das animações | 1 | Drawers, modais, cartões, sidebar / ambos | `frontend/src/index.css:97-101` não inclui `.animate-slide-in-right` (`:53-55`), `.animate-modal-in` (`:62-64`) nem `.card-lift` (`:110-113`); largura da sidebar animada (`frontend/src/layouts/AuthenticatedLayout.tsx:184`) | Confirmado no código | Usuário sensível a movimento ainda vê deslizamentos e elevação de cartões | Bloco global de movimento reduzido; animar `transform`, não largura | FDA-33, UIA-22 |

#### Tema 3 — Formulários, validação e proteção de dados digitados

| ID | Título | Sev. | Telas / viewport | Evidência | Classificação | Impacto no usuário | Recomendação resumida | Origem |
|---|---|---|---|---|---|---|---|---|
| ACH-15 | Drawers e modais descartam alterações sem aviso (clique fora, Esc, Cancelar, troca de papel) | 3 | Novo/Editar Ciclo, Ativo, Cliente, Localidade, Filial, Webhook, Gerenciar Conta, Papéis e Permissões / desktop | `frontend/src/components/AppDrawer.tsx:34-36`, `:61-66`; `frontend/src/pages/BaseInstalada.tsx:771-779`; `frontend/src/pages/Settings.tsx:271-292`, `:1347`; `evidencias/estados/02-base-instalada-novo-ciclo.png` (detalhe em 3.2) | Confirmado no código | Um clique na área esmaecida ou um Esc apaga um formulário de cerca de 25 campos, inclusive o XML colado | Rastrear alterações e pedir "Descartar alterações?" antes de fechar; não fechar formulário pelo clique no fundo | FDA-03, UXA-04, UXUI-07 |
| ACH-16 | Validação mostra um erro por vez, num banner no topo, sem marcar o campo | 3 | Novo Ciclo, Novo Ativo e demais formulários / desktop | `frontend/src/pages/BaseInstalada.tsx:810-815`, `:1828-1832`; `frontend/src/pages/Ativos.tsx:234-236`, `:527-531`; `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.png`, `evidencias/estados/06-ativos-novo-validacao-vazia.png` (detalhe em 3.2) | Confirmado no código e na tela | Várias tentativas até descobrir todos os campos faltantes; com o drawer rolado, "Salvar" parece não reagir | Validar tudo de uma vez, mensagem sob cada campo com `aria-invalid`/`aria-describedby`, foco no primeiro erro e resumo anunciado | FDA-04, UXA-05, UXUI-16, UIA-08 |
| ACH-17 | "Gerenciar Conta": três salvamentos independentes e "Fechar" que descarta sem aviso | 3 | Configurações › Usuários (drawer) / desktop | `frontend/src/components/UserAccessDrawer.tsx:475-483`, `:524-532`, `:443-451`, `:436-442`, `:278-280`; `evidencias/estados/07-settings-users-acesso.png` (detalhe em 3.2) | Confirmado no código e na tela | O admin remove uma BU e fecha achando que revogou o acesso; edições de dados e status se perdem em silêncio | Um único "Salvar alterações" com resumo, ou indicador de pendência por seção com confirmação ao fechar | FDA-06, UXA-08, UXUI-08, UIA-18 |
| ACH-18 | Sessão expira por inatividade sem aviso nem opção de continuar | 3 | Todas as autenticadas / ambos | `frontend/src/hooks/useSessionTimeout.ts:6`, `:61-70`; `frontend/src/layouts/AuthenticatedLayout.tsx:48-53` (detalhe em 3.2) | Confirmado no código (tempo configurado pendente) | O operador sai para buscar o XML da NF, volta e foi deslogado com o formulário perdido | Aviso antes do limite com "Continuar conectado" e "Sair", sem mudar o tempo configurado | UXA-09, FDA-24, UIA-21 |
| ACH-19 | Ações destrutivas ambíguas: lixeira para inativar/cancelar, "Confirmar ação" genérico e `window.confirm` | 3 | Ativos, Clientes, Projetos, Contratos, Localidades, Filiais, Cadastros, Base Instalada, Usuários, Papéis, Webhooks / desktop | `frontend/src/components/ConfirmDialog.tsx:35-36`; `frontend/src/pages/Ativos.tsx:318-324`, `:481-489`; `frontend/src/pages/Filiais.tsx:419-421`; `frontend/src/components/UserAccessDrawer.tsx:397` (detalhe em 3.2) | Confirmado no código e na tela (reversibilidade de "inativar" pendente com o PO) | O usuário não sabe se vai excluir, inativar ou cancelar; o botão "Cancelar" do diálogo colide com a ação "Cancelar contrato"; "Confirmar" vira clique reflexo | Ícone por semântica, título e botão com verbo + objeto, consequência declarada, `ConfirmDialog` no lugar de `window.confirm` | UXA-07, FDA-08, UXUI-35, UXUI-36, UIA-19, FDA-11 (p), UXA-08 (p), UIA-04 (p) |
| ACH-20 | Login sem preenchimento automático, com rótulos soltos, ordem de Tab invertida e imagem decorativa anunciada | 2 | Login / ambos | `frontend/src/pages/Login.tsx:89-93` (`alt="Plano de Fundo"`), `:111` (h2, sem h1), `:123-128` (erro sem `role="alert"`), `:139-150` e `:164-172` (sem `htmlFor` nem `autoComplete`), `:151-154` e `:160-162` (links entre os campos), `:178`, `:187`; `evidencias/desktop/login.png`, `evidencias/desktop/login.aria.txt`, `evidencias/mobile/login.png` | Confirmado no código e na tela | O gerenciador de senhas não preenche; o Tab a partir do login cai em links antes da senha; o leitor anuncia uma imagem irrelevante | `autoComplete="username"`/`"current-password"`, `htmlFor`, `alt=""`, links depois do campo de senha, um único link de cadastro | FDA-25, UXA-26, UXUI-20, UIA-20 |
| ACH-21 | Novo Ciclo: formulário longo em rolagem única e campos de domínio sem ajuda | 2 | Base Instalada › Novo/Editar Ciclo / desktop | `frontend/src/pages/BaseInstalada.tsx:1807-1812` (drawer `xl`), `:1847` (`grid-cols-2` fixo), `:1944-1950` (Status Operacional), `:1979-1988` (ID Pricing e Serial Lógico sem dica), `:1992` (bloco de NF); `evidencias/estados/02-base-instalada-novo-ciclo.png` (+ `.aria.txt`) | Confirmado no código e na tela | Os 2 campos obrigatórios se perdem entre cerca de 23 opcionais; operador novo não sabe o formato do ID Pricing e do Serial Lógico | Seções recolhíveis (Ciclo, NF de envio, Financeiro, Troca técnica) e texto de apoio sob os campos de domínio (conteúdo a validar com o PO) | UXUI-37, FDA-31 |
| ACH-22 | Novo Ciclo: "Motivo" obrigatório já vem preenchido com "UBS" | 2 | Novo Ciclo / desktop | `frontend/src/pages/BaseInstalada.tsx:118-119` (padrão `monitoramento: 'NAO'` e `motivo_monitoramento: 'UBS'`), `:61`, `:1965-1972`; `evidencias/estados/02-base-instalada-novo-ciclo.png` | Pendente de validação (intenção do padrão) | O operador pode salvar "UBS" sem decidir, o que distorce os indicadores de monitoramento | Validar com o PO; se o padrão não for intencional, começar sem seleção e exigir a escolha | UXA-18 |
| ACH-23 | Busca dos seletores diferencia acentos | 2 | Todo `SearchableSelect` (cliente, localidade, filial, projeto) / ambos | `frontend/src/components/SearchableSelect.tsx:40-42` (`toLowerCase().includes()` sem normalização); dados acentuados em `evidencias/desktop/cadastros-filiais.png` | Confirmado no código; efeito é inferência fundamentada | Digitar "sao paulo" não encontra "São Paulo" e o usuário conclui que o registro não existe | Normalizar acentos nos dois lados da comparação | FDA-15 |
| ACH-24 | Filtros de data sem rótulo visível e linha de filtros que extravasa | 2 | Projetos, Contratos, Base Instalada (filtros avançados), Integrações / ambos | `frontend/src/pages/Projetos.tsx:321`, `:353`; `frontend/src/pages/Contratos.tsx:318`, `:356-371`; `frontend/src/pages/BaseInstalada.tsx:1221-1226`; `evidencias/desktop/projetos.png`, `evidencias/desktop/contratos.png`, `evidencias/mobile/projetos.png` | Confirmado no código e na tela | Não se sabe qual data é "de" e qual é "até" (só existe `title`); as datas passam da borda da tabela | Rótulos visíveis e par de datas ocupando duas colunas do grid, com quebra de linha | UXA-21, UXUI-23, FDA-17 (p), UIA-14 (p) |

#### Tema 4 — Feedback, estados e mensagens

| ID | Título | Sev. | Telas / viewport | Evidência | Classificação | Impacto no usuário | Recomendação resumida | Origem |
|---|---|---|---|---|---|---|---|---|
| ACH-25 | Toasts não anunciados, erros somem em 4 s e podem ficar atrás do drawer | 3 | Todas que usam `Toast`; Gerenciar Conta / ambos | `frontend/src/components/ui/Toast.tsx:15`, `:54-61`; `frontend/src/pages/Settings.tsx:897` × `frontend/src/components/AppDrawer.tsx:55`; `frontend/src/components/UserAccessDrawer.tsx:325`; `evidencias/estados/09-contratos-novo.png` (detalhe em 3.2) | Confirmado no código; toast atrás do drawer é inferência fundamentada | O usuário de leitor de tela não sabe se salvou; o erro some antes de ser lido; no Gerenciar Conta o erro pode nem aparecer | Toaster único acima dos drawers, `role="status"`/`role="alert"`, erro persistente até fechar, erro de formulário junto ao campo | UIA-09, FDA-12, UXUI-17, UXA-05 (p) |
| ACH-26 | Aba ou rota inexistente: cartão vazio em Configurações (destino do atalho "Aprovar Usuários") e redirecionamento silencioso para a Início | 3 | Configurações (`/settings/<desconhecida>`), Início → Aprovação, qualquer rota inválida / ambos | `frontend/src/pages/Settings.tsx:28`, `:903-910`; `frontend/src/App.tsx:84`; `backend/src/services/HomeService.ts:55`, `:234`; `evidencias/desktop/settings-ldap.png` (detalhe em 3.2) | Confirmado no código e na tela (cartão vazio); destino do atalho é inferência fundamentada | O aprovador clica no atalho principal da Início e cai numa tela em branco, sem mensagem nem saída | Aba desconhecida mostra "Página não encontrada" com link; rota inválida com página 404; correção da rota no backend como dependência (OBS-02) | UXUI-02, UXA-20, UXUI-13, FDA-32, UIA-16 (p) |
| ACH-27 | Erro de carregamento e lista vazia sem ação de recuperação | 2 | Ativos, Clientes, Contratos, Projetos, Aprovação, Base Instalada / ambos | `frontend/src/pages/Ativos.tsx:165-166`, `:406-409`; `frontend/src/pages/Clientes.tsx:360`; `frontend/src/pages/Contratos.tsx:379`; `frontend/src/pages/AprovacaoUsuarios.tsx:200`; `frontend/src/pages/BaseInstalada.tsx:1236-1245`, `:1301-1315`; contraponto `frontend/src/pages/Home.tsx:165-173`; `evidencias/estados/10-busca-sem-resultado.png` | Confirmado no código e na tela (vazio); estado de erro não capturado | Diante de falha de rede, só resta recarregar a página; sem resultado, o painel direito ainda pede "clique na lista" | Componentes de estado com "Tentar novamente" (erro) e "Limpar filtros" (vazio filtrado); painel de detalhe neutro sem resultados | FDA-13, UXUI-31, UXUI-41, UIA-16 |
| ACH-28 | "Favoritar" mostra sucesso quando a gravação falha | 2 | Todas com o botão "Favoritar" / desktop | `frontend/src/hooks/useFavorites.ts:52-53`; `frontend/src/components/FavoritePageButton.tsx:52-53`; `evidencias/estados/09-contratos-novo.png`; `evidencias/estados/resumo-estados.json` (POST bloqueado) | Confirmado no código e na tela | Aviso verde falso ("Removido dos favoritos.") mina a confiança nos demais avisos | Propagar a falha e mostrar mensagem de erro; o ícone não muda | FDA-20, UXA-17, UXUI-34, UIA-17 |
| ACH-29 | Primeira carga: fontes por `@import`, todas as páginas no pacote inicial e fundo do login de 875 KB | 1 | Login e primeira carga / ambos | `frontend/src/index.css:1-2`; `frontend/src/App.tsx:4-27` (23 páginas importadas estaticamente), `:32-37` ("Carregando sessão segura..." em texto, sem indicador); `frontend/src/assets/Fundopagelogin.png` (875.091 bytes); `evidencias/resumo-captura.json` (login mobile com `loadMs` 4585 na primeira carga) | Inferência fundamentada (tamanhos confirmados; sem medição Lighthouse) | Primeira pintura mais lenta em VPN ou 4G e troca de fonte visível | `preconnect` + `<link>` no `index.html`, carregamento de páginas por rota, imagem em formato comprimido, indicador no carregamento da sessão | UXUI-44, UIA-23 |

#### Tema 5 — Consistência visual e Design System

| ID | Título | Sev. | Telas / viewport | Evidência | Classificação | Impacto no usuário | Recomendação resumida | Origem |
|---|---|---|---|---|---|---|---|---|
| ACH-30 | Escala tipográfica efetiva de 9–10,5 px na maior parte da interface | 3 | Todas / ambos | `frontend/src/index.css:10`; `frontend/tailwind.config.js:30-32` (sem `fontSize` próprio); `frontend/src/pages/BaseInstalada.tsx:1278`, `:1399`; `evidencias/desktop/settings-users.png` (detalhe em 3.2) | Confirmado no código e na tela | Fadiga de leitura e erro na conferência de seriais, NF e valores; agrava todos os contrastes | Piso de 12 px para metadados e 13–14 px para corpo, remapeando a escala sem mudar a raiz; **validar com o dono do DS e o PO** | FDA-01, UXUI-06, UIA-07, UXA-02 (p) |
| ACH-31 | Matriz de permissões cortada a 1440 px: coluna "Excluir" truncada e cabeçalho fora do rolamento | 3 | Configurações › Papéis e Permissões / ambos | `frontend/src/pages/Settings.tsx:1408-1410`, `:1418`, `:1425`; `evidencias/desktop/settings-roles.png` (detalhe em 3.2) | Confirmado no código e na tela | O admin concede ou remove "Excluir" sem ver o cabeçalho; ao rolar o corpo, cabeçalho e caixas desalinham | Um único contêiner rolável para cabeçalho e corpo; colunas que caibam em cerca de 650 px | UXUI-09, UXA-19, FDA-17 (p), UIA-14 (p) |
| ACH-32 | Verde primário com texto branco a 4,42:1 e verdes paralelos fora do token | 2 | Botões primários (todas); Usuários, Aprovação / desktop | `frontend/tailwind.config.js:15` (`#168a42`; branco ≈4,42:1); `frontend/src/pages/Settings.tsx:936` × `:942` (`bg-green-600`, ≈3,30:1); `frontend/src/components/ApprovalUserDrawer.tsx:243`; `frontend/src/layouts/AuthenticatedLayout.tsx:463` (`text-primary` sobre `primary/10`, ≈3,89:1); `evidencias/desktop/settings-users.png`, `evidencias/desktop/login.png` | Confirmado no código e na tela (razões calculadas) | Texto de 9–10,5 px em botões fica abaixo de 4,5:1; "Filtrar" e "Novo Usuário" aparecem em verdes diferentes | Tom de ação acessível da mesma matiz para texto e botões, mantendo `#168a42` na marca; trocar `bg-green-600` pelo token; **validar com o dono do DS** | UXUI-21, UIA-03 (p), UXA-02 (p) |
| ACH-33 | Cabeçalhos, botões, campos e tokens inconsistentes entre telas | 2 | Ativos, Contratos, Base Instalada, Usuários, Papéis, Dashboard, Webhooks, Integrações / desktop | Título em `text-sm` (`frontend/src/pages/BaseInstalada.tsx:1081`) × `text-xl` (`frontend/src/pages/Ativos.tsx:330`) × `h3` em cartão (`frontend/src/pages/Settings.tsx:1332`); dois botões sólidos em Usuários (`frontend/src/pages/Settings.tsx:936-945`); `<select>` nativo ao lado de `SearchableSelect` (`frontend/src/pages/Ativos.tsx:360-369`); cor fixa da sidebar fora do tema (`frontend/src/layouts/AuthenticatedLayout.tsx:38`); `.card` definida duas vezes (`frontend/src/index.css:71-76`, `:104-109`); `theme-color #000000` (`frontend/index.html:11`); `evidencias/desktop/ativos.png`, `evidencias/desktop/settings-users.png`, `evidencias/desktop/webhooks-eventos.png` | Confirmado no código e na tela | O sistema parece montado de partes; o usuário reaprende cada tela e não reconhece a ação principal | Componentes `PageHeader`, `Button` e `Select`; tokens `sidebar` e de texto no tema; regra de uso drawer × modal | FDA-16, UXA-15, UIA-12, FDA-32 (p) |
| ACH-34 | Quatro padrões de busca e filtro; Ativos consulta a cada tecla sem debounce | 2 | Ativos, Base Instalada, Usuários, Filiais, Integrações, Dashboard / desktop | `frontend/src/pages/Ativos.tsx:351-357` e `:147-174` (requisição por tecla; skeleton substitui a tabela em `:404-405`); `frontend/src/pages/BaseInstalada.tsx:1107-1124` (Enter ou lupa); `frontend/src/pages/Settings.tsx:936` ("Filtrar"); `frontend/src/pages/Filiais.tsx:237` ("Buscar"); `frontend/src/pages/Dashboard.tsx:377-381` ("Aplicar"); `evidencias/desktop/ativos.png`, `evidencias/desktop/cadastros-filiais.png` | Confirmado no código e na tela | O usuário não sabe se precisa clicar para aplicar; em Ativos a tabela pisca a cada letra e pode mostrar resposta fora de ordem | Padrão único: busca com debounce e filtros aplicados na mudança, mantendo a tabela anterior durante o recarregamento | FDA-14, UXUI-29 |
| ACH-35 | Badges de status com rótulo, caixa e cor divergentes entre módulos | 2 | Ativos, Contratos, Projetos, Filiais, Base Instalada, Dossiês / desktop | Status cru com mapa local (`frontend/src/pages/Ativos.tsx:449-455`; `frontend/src/pages/Contratos.tsx:414-415`) × rótulo pt-BR com ponto (`frontend/src/pages/BaseInstalada.tsx:1278-1280`); ENCERRADO azul (`frontend/src/pages/Contratos.tsx:66`) × cinza (`frontend/src/utils/cicloStatusHelpers.ts:28`); `evidencias/desktop/ativos.png` × `evidencias/desktop/base-instalada-geral.png` | Confirmado no código e na tela | "ATIVO" e "Ativo" com cores diferentes parecem estados diferentes | Registro único de status (rótulo, tom, ponto) e componente `StatusBadge` | UXUI-42, UIA-13, UXA-15 (p) |
| ACH-36 | Coluna "Ações" desalinhada para perfil somente leitura | 2 | Ativos, Contratos / desktop (perfil Visualizador) | Cabeçalho com `canUpdate‖canDelete` e célula com `canRead‖…`: `frontend/src/pages/Ativos.tsx:422` × `:458`; `frontend/src/pages/Contratos.tsx:393` × `:418` | Confirmado no código; tela pendente (só admin capturado) | Quem só lê vê a célula de ações sem cabeçalho e as colunas deslocadas | Mesma condição no `<th>` e no `<td>`, sem mudar permissões | FDA-19, UXUI-24 |
| ACH-37 | Identificadores truncados sem texto completo; itens da Base Instalada indistinguíveis | 2 | Base Instalada (projetos, geral) / desktop | Descrição com `truncate` e SN/patrimônio/projeto em 10 px `slate-400` (`frontend/src/pages/BaseInstalada.tsx:1269-1276`); código do projeto truncado sem `title` (`frontend/src/pages/BaseInstaladaHome.tsx:62-64`); `evidencias/desktop/base-instalada-geral.png`, `evidencias/estados/01-base-instalada-detalhe-ativo.png`, `evidencias/desktop/base-instalada.png` | Confirmado no código e na tela | O operador abre item por item para achar o equipamento certo; o código do projeto fica ilegível no cartão | SN/patrimônio como segunda linha legível, descrição em até 2 linhas, `title` com o texto completo | FDA-18, UXUI-39, UXA-29 (p) |

#### Tema 6 — Conteúdo e terminologia

| ID | Título | Sev. | Telas / viewport | Evidência | Classificação | Impacto no usuário | Recomendação resumida | Origem |
|---|---|---|---|---|---|---|---|---|
| ACH-38 | Códigos de enum crus em filtros, formulários e mensagens operacionais | 3 | Ativos (filtro e tabela), Novo Ciclo, Base Instalada (filtros), Contratos / desktop | `frontend/src/pages/Ativos.tsx:366`, `:455`; `frontend/src/pages/BaseInstalada.tsx:60-61`, `:813`, `:1949`, `:1960-1961`, `:1971`; `evidencias/desktop/ativos.aria.txt` (detalhe em 3.2) | Confirmado no código e na tela | A tela parece inacabada; "UBS/REDE" ficam sem explicação; a mensagem "monitoramento = NAO" expõe lógica interna | Dicionário de rótulos de exibição por enum (o valor gravado não muda); Sim/Não padronizado; significado de UBS/REDE validado com o PO | UXUI-10, FDA-10 (p), UIA-13 (p) |
| ACH-39 | Datas em ISO e CNPJ sem máscara misturados com o formato pt-BR | 2 | Projetos, Contratos, detalhe do ciclo, Auditoria, Clientes / desktop | `frontend/src/pages/Contratos.tsx:411-412`; `frontend/src/pages/Projetos.tsx:398-399`; `frontend/src/pages/BaseInstalada.tsx:1420`; `frontend/src/pages/Settings.tsx:1871` (`toLocaleString()` sem locale); contraponto `frontend/src/pages/CadastrosAuxiliares.tsx:247`; CNPJ cru `frontend/src/pages/Clientes.tsx:385` com `maskCNPJ` disponível em `frontend/src/utils/masks.ts:4`; `evidencias/desktop/projetos.png`, `evidencias/desktop/clientes.png`, `evidencias/estados/01-base-instalada-detalhe-ativo.png` | Confirmado no código e na tela | "2026-06-15" exige conversão mental e gera erro de dia/mês; CNPJ cru é difícil de conferir | Utilitário único de formatação pt-BR (data, data e hora) e `maskCNPJ` nas listas e detalhes | FDA-10, UXA-16, UXUI-25, UIA-15, UXUI-40 |
| ACH-40 | Inglês, códigos crus e jargão nas telas técnicas (Webhooks, Eventos, Auditoria, Integrações) | 2 | Webhooks, Eventos de Domínio, Auditoria, Integrações / desktop | `frontend/src/pages/WebhooksEventos.tsx:493`, `:517`, `:574`, `:331`; `frontend/src/pages/IntegracoesEscopo.tsx:206`, `:215`, `:286`; `frontend/src/pages/EventosDominio.tsx:199`, `:305`; `frontend/src/pages/Settings.tsx:1865`; `evidencias/desktop/webhooks-eventos.png`, `evidencias/desktop/eventos-dominio.png`, `evidencias/desktop/settings-audit.png`, `evidencias/desktop/integracoes-escopo.png` | Confirmado no código e na tela | Aprovadores e compliance precisam conhecer termos internos ("Health", "Retries", "PENDING", "SUCCESS") | Rótulos de interface em pt-BR, mantendo o código técnico como dado no detalhe; termos validados com o PO | UXA-27, UXUI-26, FDA-29, UIA-13 (p) |
| ACH-41 | Terminologia inconsistente para o mesmo conceito (papel × perfil, BU × unidade, Local × Manual) | 2 | Papéis, BUs, Usuários, Gerenciar Conta, Aprovação, cabeçalho / desktop | "Papéis e Permissões" (`frontend/src/layouts/AuthenticatedLayout.tsx:357`) × "Novo Perfil" (`frontend/src/pages/Settings.tsx:1337`); "Business Units" (`frontend/src/layouts/AuthenticatedLayout.tsx:367`) × "Unidades de Negócio Autorizadas" (`:485`) × "Nova Unidade" (`frontend/src/pages/Settings.tsx:1607`); "Local" (`frontend/src/pages/Settings.tsx:980`) × "Manual" (`frontend/src/components/UserAccessDrawer.tsx:423`); `evidencias/desktop/settings-roles.png`, `evidencias/desktop/settings-bus.png`, `evidencias/estados/07-settings-users-acesso.png` | Confirmado no código e na tela | O usuário fica em dúvida se "perfil" e "papel" (ou "Local" e "Manual") são coisas diferentes | Glossário único aplicado em menu, títulos, botões e badges, validado com o PO | UXUI-28, UXA-29 (p) |
| ACH-42 | Microcopy: acentos ausentes, CTA genérico "Novo" e caixa alta em excesso | 2 | Papéis e Permissões, Auditoria, listas / desktop | "Modulo / Funcao" (`frontend/src/pages/Settings.tsx:1410`); placeholder "aprovacao" (`:1826`); grupos "Administracao", "Configuracoes", "Governanca" vindos do backend (`evidencias/desktop/settings-roles.png`); "Novo" em `frontend/src/pages/Ativos.tsx:342` e `frontend/src/pages/BaseInstalada.tsx:1098` × "Nova Unidade"/"Novo Usuário"; `evidencias/desktop/settings-audit.png`, `evidencias/desktop/localidades.png` | Confirmado no código e na tela | Aspecto de descuido justamente na tela de segurança; o CTA não diz o que cria | Revisão de acentos (inclusive no cadastro de grupos do backend, como dependência), CTA com verbo + objeto, sentence case | UXUI-27, UIA-26, UXA-27 (p), UXA-19 (p), FDA-10 (p) |

#### Tema 7 — Jornadas operacionais e arquitetura de informação

| ID | Título | Sev. | Telas / viewport | Evidência | Classificação | Impacto no usuário | Recomendação resumida | Origem |
|---|---|---|---|---|---|---|---|---|
| ACH-43 | Dashboard: indicadores sem definição da dimensão (situação × status) e números que parecem contraditórios | 3 | Dashboard (Início e Base Instalada como contraponto) / desktop | `frontend/src/pages/Dashboard.tsx:416`, `:434`; `backend/src/services/DashboardService.ts:110` × `backend/src/services/BaseInstaladaService.ts:488`; `evidencias/desktop/dashboard.png` (detalhe em 3.2) | Confirmado no código e na tela (divergência); regra pendente com o PO | O gestor lê "Ciclos Ativos 5" e "ATIVO 1" na mesma tela; risco de decisão e de relatório errados | Explicitar a dimensão no rótulo e uma definição acessível por indicador, sem mudar a regra (ver OBS-03) | UXA-06 |
| ACH-44 | Menu mistura operação e administração (Aprovação, Eventos e Webhooks dentro de Configurações) | 2 | Menu lateral; Aprovação de Usuários / desktop | `frontend/src/layouts/AuthenticatedLayout.tsx:84-86`, `:233-238` (Integrações no topo), `:381-400`; `evidencias/desktop/settings-users.png` (menu aberto), `evidencias/desktop/aprovacoes-usuarios.png` | Confirmado no código e na tela (agrupamento ideal pendente com o PO) | O aprovador, persona distinta, procura a tarefa dele dentro de "Configurações" (10 itens) | Reagrupar por tarefa (ex.: "Acessos", "Integrações e eventos"), com nomes e árvore validados com o PO, sem mudar permissões | UXA-23, UXUI-11 (p) |
| ACH-45 | "Base Instalada Geral" só acessível por link discreto dentro de um projeto | 2 | Base Instalada / desktop | `frontend/src/layouts/AuthenticatedLayout.tsx:218`; `frontend/src/pages/BaseInstaladaProjeto.tsx:831-833`; favorito da visão geral grava a rota da grade (`frontend/src/pages/BaseInstalada.tsx:1082-1088`); `evidencias/desktop/base-instalada.png`, `evidencias/desktop/base-instalada-geral.png` | Confirmado no código e na tela | A busca por serial em toda a base fica a dois cliques, atrás de um link cinza; favoritar a visão geral leva à grade de projetos | Atalho visível "Ver toda a base" na grade de projetos e favorito com chave e rota próprias | UXA-14, UXUI-15 |
| ACH-46 | Atalhos da Início sem intenção: "Novo Ciclo" e pendências levam à lista de projetos | 2 | Início → Base Instalada / desktop | `backend/src/services/HomeService.ts:46` ("Novo Ciclo" → `/base-instalada`), `:245-278` (pendências → `/base-instalada`); `frontend/src/pages/Home.tsx:249`, `:282`; padrão `?action=new` já usado em `backend/src/services/HomeService.ts:48` e lido em `frontend/src/pages/Ativos.tsx:177`; `evidencias/desktop/home.png` → `evidencias/desktop/base-instalada.png` | Confirmado no código e na tela | O rótulo promete algo que não entrega: o usuário escolhe o projeto e refaz o filtro para achar os 4 ciclos pendentes | Rotas com intenção e leitura desses parâmetros na Base Instalada (depende do backend) | UXUI-14 |
| ACH-47 | Ações Rápidas com 12 botões de mesmo peso, metade duplicando o menu | 2 | Início / ambos | `frontend/src/pages/Home.tsx:239-260`; catálogo em `backend/src/services/HomeService.ts:44-55`; `evidencias/desktop/home.png`, `evidencias/mobile/home.png` | Confirmado no código e na tela | Mais tempo de escolha; as ações de criação ficam diluídas entre links de navegação | Separar "Criar" de "Ir para" ou manter só criação e pendências; catálogo validado com o PO | UXA-25, FDA-27, UXUI-43 |
| ACH-48 | Dashboard: 10 indicadores de mesmo peso, cor sem significado, alertas vazios coloridos e "1 itens" | 2 | Dashboard / ambos | `frontend/src/pages/Dashboard.tsx:97-99` (borda de alerta e elevação em cartão estático), `:104` (rótulo truncado), `:131` ("itens"), `:151` (barra `primary/40`), `:164-176` (alertas vazios em âmbar, laranja e vermelho), `:415-424` (10 KPIs, 9 matizes), `:455-461` (mensagem "sem alertas" duplicada); `evidencias/desktop/dashboard.png`, `evidencias/mobile/dashboard.png` | Confirmado no código e na tela | A borda amarela de "Tempo médio" sugere alerta inexistente; cor de alerta sem alerta gera falso alarme | 3–4 indicadores principais em destaque, cor só para estado, rótulos completos, plural correto, um único "sem alertas" | UXA-24, FDA-28, UXUI-30, UXUI-38, UIA-24, UXUI-39 (p), UIA-26 (p) |
| ACH-49 | Business Units em grade de cartões sem busca, situação nem ações | 2 | Configurações › Business Units / desktop | `frontend/src/pages/Settings.tsx:1611-1622`, `:1602-1608`; `evidencias/desktop/settings-bus.png` | Confirmado no código e na tela; edição pendente com o PO | Com dezenas de BUs, achar uma exige varredura visual; BU criada com erro não pode ser corrigida pela interface | Tabela com busca e situação; edição e inativação conforme a regra (validar com o PO) | UXA-28 |
| ACH-50 | Linha da tabela de Ativos (e Contratos) não abre o dossiê; só o ícone de 20 px | 2 | Ativos, Contratos / desktop | `frontend/src/pages/Ativos.tsx:429` (linha sem ação), `:461-469` (dossiê só pelo ícone); `frontend/src/pages/Contratos.tsx:421-429`; contraponto: item inteiro clicável em `frontend/src/pages/BaseInstalada.tsx:1254-1257`; `evidencias/estados/04-ativos-detalhe.png` (igual à lista) | Confirmado no código e na tela | O clique na linha não faz nada; o único caminho é um ícone de livro de 20 px | Descrição (ou número do contrato) como link para o dossiê, com `href` real | UXUI-32, FDA-11 (p), FDA-23 (p) |

### 3.2 Detalhamento dos achados de severidade 3 e 4

#### ACH-01 — Shell autenticado sem layout mobile (sev. 4 · Tema 1)
- **Telas / viewport:** as 20 telas autenticadas em mobile 390×844. O login é responsivo (`evidencias/mobile/login.png`) e serve de contraponto.
- **Severidade:** 4. Divergência: FDA-26 classificou como 2 ("3 se houver uso em campo ou tablet"); UXA-01, UXUI-01 e UIA-01 classificaram como 4. Mantida a maior: o sistema é acessado também pelo celular, o seletor de BU (contexto obrigatório de todos os dados) fica fora da área visível e o problema se repete em 20 de 20 capturas mobile, feitas após a carga completa (não é estado transitório).
- **Evidência no código:** `<aside>` com largura fixa `w-64`/`w-16` e nenhum breakpoint (`frontend/src/layouts/AuthenticatedLayout.tsx:183-186`); wrapper raiz `flex h-screen … overflow-hidden` (`:145`) e coluna principal `overflow-hidden` (`:455`), que cortam o que passa da largura; cabeçalho `justify-between` sem quebra (`:457`), com o seletor de BU em `:470-480`. Na Base Instalada, o painel da lista tem `w-80` (`frontend/src/pages/BaseInstalada.tsx:1064`) e a altura usa `calc(100vh - 4rem)` (`:1045`).
- **Evidência na tela:** `evidencias/mobile/home.png` (Ações Rápidas truncadas em "Da…", "No…"; cabeçalho cortado), `evidencias/mobile/dashboard.png` (KPIs reduzidos a uma letra), `evidencias/mobile/aprovacoes-usuarios.png` (só a coluna Nome visível; "Analisar" numa rolagem horizontal sem pista), `evidencias/mobile/settings-users.png`, `evidencias/mobile/base-instalada-geral.png` ("+ Novo" cortado). O botão "BU: TECNOSET" existe nas árvores `.aria.txt`, mas não aparece nas imagens.
- **Classificação:** Confirmado no código e na tela.
- **Impacto:** no celular o app fica praticamente inutilizável: não dá para trocar de BU, ler indicadores, aprovar usuário nem alcançar "Novo". Há risco de operar na BU errada sem perceber.
- **Recomendação:** abaixo de 1024 px, esconder o `<aside>` e abri-lo como drawer off-canvas por um botão "Menu" no cabeçalho (com `aria-expanded`, Esc, foco preso e devolvido); cabeçalho com título truncável e BU compacta sempre visível; tabelas com rolagem horizontal sinalizada ou cartões abaixo de 768 px; mestre-detalhe da Base Instalada em tela cheia. A mudança de raiz para 100% no mobile, sugerida por UIA, altera a decisão do DS e exige validação.
- **Origem:** FDA-26, UXA-01, UXUI-01, UIA-01.

#### ACH-08 — Campos de formulário sem nome acessível (sev. 3 · Tema 2)
- **Telas / viewport:** login, Novo Ciclo, Novo Ativo, Gerenciar Conta, filtros de todas as listas, matriz de permissões / ambos.
- **Severidade:** 3 nas quatro fontes. UXA-03 registra que subiria para 4 se houver usuários de tecnologia assistiva hoje (validar com RH/PO).
- **Evidência no código:** há 229 `<label>` e nenhum `htmlFor` em `frontend/src` (busca na consolidação), e nenhum `aria-invalid`. Exemplos: `frontend/src/pages/Login.tsx:139-150` e `:159-172`; `frontend/src/pages/BaseInstalada.tsx:1836-1844` e `:1979-1988`; `frontend/src/pages/Ativos.tsx:535-540`; `frontend/src/components/UserAccessDrawer.tsx:496-504`. O `SearchableSelect` não aceita `id` nem `aria-labelledby`: o nome do gatilho vira o valor ou o placeholder (`frontend/src/components/SearchableSelect.tsx:102-107`). Os checkboxes da matriz não têm rótulo (`frontend/src/pages/Settings.tsx:1445-1452`, `:1466-1472`).
- **Evidência na tela:** `evidencias/desktop/login.aria.txt` (campos nomeados "Ex: teste.user" e "••••••••"); `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.aria.txt` (`textbox`/`combobox` sem nome para Status, Monitoramento, ID Pricing, Serial Lógico, Número da NF); `evidencias/estados/05-ativos-novo.aria.txt` (rótulo "Descrição *" como texto solto).
- **Classificação:** Confirmado no código e na tela (árvores ARIA).
- **Impacto:** com leitor de tela, a tarefa fica inviável: o campo de senha é lido como "pontos" e os campos do ciclo como "caixa de texto". Para quem usa mouse, clicar no rótulo não foca o campo. Na matriz, as quatro caixas de cada linha são indistinguíveis. Falha WCAG 1.3.1, 4.1.2 e 3.3.2 (nível A).
- **Recomendação:** componente de campo que gere `id` com `useId()` e ligue `<label htmlFor>`, `aria-describedby` e `aria-required`; seletores customizados aceitando `id`/`aria-labelledby`; `aria-label` "<ação> — <módulo>" nos checkboxes da matriz; filtros sem rótulo visível com `aria-label`.
- **Origem:** FDA-05, UXA-03, UXUI-03, UIA-02.

#### ACH-09 — Contraste insuficiente (sev. 3 · Tema 2)
- **Telas / viewport:** todas / ambos.
- **Severidade:** 3 nas quatro fontes.
- **Evidência no código (razões calculadas pela fórmula WCAG):**
  - `text-slate-400` (#94a3b8) sobre branco ≈2,56:1, com 229 ocorrências, inclusive em dados: SN, patrimônio e código do projeto (`frontend/src/pages/BaseInstalada.tsx:1270-1276`), rótulos de KPI (`frontend/src/pages/Dashboard.tsx:104`).
  - `text-slate-300` ≈1,5:1 (36 ocorrências, ex.: `frontend/src/pages/BaseInstalada.tsx:1310`).
  - Sidebar: "Recolher" `text-white/30` ≈2,55:1 (`frontend/src/layouts/AuthenticatedLayout.tsx:412`); login do usuário `text-white/40` ≈3,4:1 em 10 px (`:440`).
  - Placeholder global #9ca3af a 85% ≈2,16:1 (`frontend/src/index.css:26-29`); placeholder do login `slate-300` ≈1,48:1 (`frontend/src/pages/Login.tsx:149`). Esses placeholders carregam informação ("Ex: teste.user", "Selecione um cliente primeiro").
  - Borda de campo `#e5e7eb` ≈1,24:1 (`frontend/tailwind.config.js:12`), abaixo de 3:1 (WCAG 1.4.11) nos campos sem placeholder.
  - "Favoritado" âmbar ≈2,07:1 (`frontend/src/components/FavoritePageButton.tsx:66`); branco sobre `amber-500` ≈2,15:1 e sobre `red-500` ≈3,76:1 no `ConfirmDialog` (`frontend/src/components/ConfirmDialog.tsx:14-15`); erro de lista `text-red-500` ≈3,76:1 (`frontend/src/pages/Ativos.tsx:407`).
- **Evidência na tela:** `evidencias/desktop/dashboard.png` (rótulos de KPI), `evidencias/desktop/base-instalada-geral.png` (modelo e código do projeto apagados), `evidencias/desktop/login.png` (placeholder), `evidencias/desktop/home.png` (rodapé da sidebar), `evidencias/estados/02-base-instalada-novo-ciclo.png` (campos vazios só com a borda).
- **Classificação:** Confirmado no código e na tela (razões calculadas, não medidas em pixel).
- **Impacto:** somado ao tamanho de 9–10 px (ACH-30), o identificador do equipamento é a informação mais difícil de ler justamente onde mais importa. Falha WCAG 1.4.3 (AA).
- **Recomendação:** corrigir no token, não por instância: piso `#64748b` (≈4,76:1) para todo texto informativo; `slate-300/400` só em ícones decorativos; placeholder ≥ `#6b7280`; texto secundário da sidebar ≥ `white/60`; borda de campo ≥ 3:1; variantes de perigo e aviso do `ConfirmDialog` com texto ≥ 4,5:1. O verde primário é tratado em ACH-32.
- **Origem:** FDA-02, UXA-02, UXUI-05, UIA-03.

#### ACH-10 — Diálogos sem gestão de foco e sobreposições próprias (sev. 3 · Tema 2)
- **Telas / viewport:** todos os drawers e modais; modais de Configurações, Webhooks e transições de status / desktop.
- **Severidade:** 3. Divergência: FDA-07 e UXUI-18 deram 2 (UXUI-18 como pendente de teste ao vivo); UIA-04 deu 3. Mantida 3: a falta de foco gerenciado está nos três componentes-base (WCAG 2.4.3, nível A) e oito sobreposições próprias não têm `role="dialog"` nem Esc, inclusive o modal das transições de status do ciclo.
- **Evidência no código:** `AppModal`, `AppDrawer` e `ConfirmDialog` tratam Esc e travam a rolagem, mas não movem o foco, não prendem o Tab e não o devolvem (`frontend/src/components/AppModal.tsx:42-54`, `frontend/src/components/AppDrawer.tsx:38-49`, `frontend/src/components/ConfirmDialog.tsx:46-57`). Os ids fixos `app-drawer-title`/`app-modal-title` (`AppDrawer.tsx:58`, `AppModal.tsx:63`) se repetem quando há diálogos aninhados. Sobreposições próprias: `frontend/src/pages/Settings.tsx:1040`, `:1549`, `:1632`, `:1915`; `frontend/src/pages/WebhooksEventos.tsx:1122`; `frontend/src/components/StatusTransitionModal.tsx:52` (com o "X" sem nome em `:59`); `frontend/src/components/SearchableMultiSelect.tsx:107`; modal obrigatório de BU em `frontend/src/layouts/AuthenticatedLayout.tsx:147`.
- **Evidência na tela:** `evidencias/estados/02-base-instalada-novo-ciclo.png`, `evidencias/estados/07-settings-users-acesso.png` (o foco não foi registrado nas capturas).
- **Classificação:** Confirmado no código; o comportamento com teclado e leitor de tela precisa de teste ao vivo.
- **Impacto:** o Tab "vaza" para a página atrás do modal; ao fechar, o foco volta ao topo; as transições de status não fecham com Esc; o leitor de tela não anuncia as sobreposições próprias como diálogo.
- **Recomendação:** nos componentes comuns, foco inicial no primeiro campo (ou no título), Tab preso, retorno ao gatilho, fundo inerte e ids gerados com `useId`; migrar as oito sobreposições para os componentes comuns. Os `window.confirm` são tratados em ACH-19.
- **Origem:** FDA-07, UIA-04, UXUI-18, UXA-04 (p).

#### ACH-11 — Controles customizados sem semântica nem teclado (sev. 3 · Tema 2)
- **Telas / viewport:** seletores de todos os formulários, Base Instalada, Webhooks, Papéis, Integrações, menu / desktop.
- **Severidade:** 3. Divergência: FDA-21 deu 2; UIA-05 deu 3. Mantida 3: o "limpar" dos seletores fica inalcançável pelo teclado em três componentes usados em praticamente todos os formulários e filtros.
- **Evidência no código:**
  - "Limpar" como `<span role="button">` dentro do `<button>` gatilho, sem foco nem teclado: `frontend/src/components/SearchableSelect.tsx:121-128`, `frontend/src/components/AsyncSelect.tsx:122`, `frontend/src/components/SearchableMultiSelect.tsx:92`.
  - Abas sem `role="tab"`/`aria-selected` (nenhum `role="tab"` no projeto): `frontend/src/pages/BaseInstalada.tsx:1433-1455`, `frontend/src/pages/WebhooksEventos.tsx:506-519`, `frontend/src/pages/Settings.tsx:1381-1404`.
  - Chips de status com estado só por cor, sem `aria-pressed`: `frontend/src/pages/BaseInstalada.tsx:1140-1160`.
  - Disclosures sem `aria-expanded`: "Filtros avançados" (`frontend/src/pages/BaseInstalada.tsx:1165-1172`) e grupos do menu (`frontend/src/layouts/AuthenticatedLayout.tsx:243-259`, `:328-344`).
  - Linha clicável só com mouse: `<tr onClick>` em `frontend/src/pages/IntegracoesEscopo.tsx:295-298`.
- **Evidência na tela:** `evidencias/desktop/webhooks-eventos.aria.txt` (nenhuma aba exposta como aba).
- **Classificação:** Confirmado no código e na tela (árvores ARIA).
- **Impacto:** não dá para limpar um filtro, abrir o detalhe de uma importação nem saber a aba ou o filtro ativo pelo teclado ou pelo leitor de tela. Elementos interativos aninhados também são HTML inválido.
- **Recomendação:** padrões WAI-ARIA de abas (tablist/tab/tabpanel, setas), botões de alternância (`aria-pressed`) e disclosure (`aria-expanded` + `aria-controls`); "limpar" como `<button>` irmão do gatilho; linha com botão ou link na primeira célula.
- **Origem:** UIA-05, FDA-21.

#### ACH-12 — Ações de linha só com ícone (sev. 3 · Tema 2)
- **Telas / viewport:** Ativos, Clientes, Projetos, Contratos, Localidades, Filiais, Cadastros, Eventos de Domínio, Webhooks / desktop.
- **Severidade:** 3. Divergência: UXA-11, UXA-12 e FDA-11 deram 2; UXUI-04 e UIA-06 deram 3. Mantida 3: os alvos ficam abaixo de 24×24 px e colados à ação destrutiva, e em Localidades editar e excluir são indistinguíveis para o leitor de tela.
- **Evidência no código:** com a raiz de 12 px, `p-1.5` + ícone `w-3.5` dão ≈19,5 px e `gap-1` dá 3 px entre "Ver dossiê", "Editar" e "Inativar", nomeados só por `title` (`frontend/src/pages/Ativos.tsx:460-489`). Em Localidades os botões não têm `title` nem `aria-label` (`frontend/src/pages/Localidades.tsx:333-343`); o "Ver" de Eventos também não (`frontend/src/pages/EventosDominio.tsx:308-313`). Outros alvos pequenos: fechar drawer/modal ≈21 px (`frontend/src/components/AppDrawer.tsx:84`, `frontend/src/components/AppModal.tsx:89`), fechar toast ≈13,5 px (`frontend/src/components/ui/Toast.tsx:67-73`), chips ≈18 px (`frontend/src/pages/BaseInstalada.tsx:1143`).
- **Evidência na tela:** `evidencias/desktop/ativos.png`; `evidencias/desktop/localidades.aria.txt` e `evidencias/desktop/eventos-dominio.aria.txt` (`button` sem nome).
- **Classificação:** Confirmado no código (medidas calculadas) e na tela.
- **Impacto:** cliques errados entre "Editar" e a lixeira, sobretudo em touchpad; no celular os alvos ficam quase impossíveis. Falha WCAG 2.5.8 (AA) e 4.1.2 (A).
- **Recomendação:** componente de botão de ícone com rótulo obrigatório (vira `aria-label` e dica acessível no foco), área mínima de 24×24 px (32 px recomendado no desktop) e espaço ≥ 8 px; ação destrutiva separada; com mais de duas ações por linha, avaliar menu "Mais ações" (texto sugerido, validar com o PO).
- **Origem:** UXUI-04, UIA-06, UXA-11, UXA-12, FDA-11 (p).

#### ACH-15 — Drawers e modais descartam alterações sem aviso (sev. 3 · Tema 3)
- **Telas / viewport:** Novo/Editar Ciclo, Ativo, Cliente, Localidade, Filial, Webhook, Gerenciar Conta, Papéis e Permissões / desktop.
- **Severidade:** 3 nas três fontes.
- **Evidência no código:** o `AppDrawer` chama `onClose` no Esc (`frontend/src/components/AppDrawer.tsx:34-36`) e no clique do fundo, sem prop para desligar (`:61-66`); o `AppModal` fecha no fundo por padrão (`frontend/src/components/AppModal.tsx:35`). No Novo Ciclo, `closeModal` zera o formulário sem perguntar (`frontend/src/pages/BaseInstalada.tsx:771-779`), e o "Cancelar" do rodapé chama o mesmo (`:1815-1817`). No Gerenciar Conta, "Fechar" chama `onClose` direto (`frontend/src/components/UserAccessDrawer.tsx:436-442`). Em Papéis, clicar em outro papel (`frontend/src/pages/Settings.tsx:1347`) recarrega a matriz e descarta as marcações (`:271-292`). Não há `beforeunload` nem `useBlocker` no projeto.
- **Evidência na tela:** `evidencias/estados/02-base-instalada-novo-ciclo.png` (o fundo clicável ocupa cerca de 580 px à esquerda do drawer de 860 px).
- **Classificação:** Confirmado no código (o fechamento com dados preenchidos não foi exercitado ao vivo).
- **Impacto:** um clique de 1 px fora do drawer, um Esc reflexo ou a troca de papel para comparar apagam trabalho, inclusive o XML da NF-e colado. Como não há aviso, o usuário pode nem perceber.
- **Recomendação:** rastrear alterações ("sujo"); com alterações, fundo, Esc, "X" e "Cancelar" abrem "Descartar alterações?" com "Continuar editando" e "Descartar" (texto sugerido, validar com o PO); drawers de formulário não fecham pelo fundo; confirmar antes de trocar de papel com a matriz alterada; aviso do navegador ao sair da página com alterações.
- **Origem:** FDA-03, UXA-04, UXUI-07.

#### ACH-16 — Validação um erro por vez, em banner no topo (sev. 3 · Tema 3)
- **Telas / viewport:** Novo Ciclo, Novo Ativo e demais formulários / desktop.
- **Severidade:** 3. Divergência: UXUI-16 deu 2; FDA-04, UXA-05 e UIA-08 deram 3. Mantida 3: o padrão se repete em todos os `handleSave` e afeta o formulário mais longo do sistema.
- **Evidência no código:** `handleSave` retorna no primeiro erro e grava uma única string (`frontend/src/pages/BaseInstalada.tsx:810-815`; `frontend/src/pages/Ativos.tsx:234-236`); a mensagem aparece num banner no topo do corpo rolável (`frontend/src/pages/BaseInstalada.tsx:1828-1832`; `frontend/src/pages/Ativos.tsx:527-531`); nenhum campo recebe destaque; não existe `aria-invalid`, `role="alert"` nem `aria-live` no projeto. A mensagem expõe o enum ("monitoramento = NAO", `BaseInstalada.tsx:813`).
- **Evidência na tela:** `evidencias/estados/06-ativos-novo-validacao-vazia.png` (só "Descrição é obrigatória.", embora "Modelo *" também esteja vazio); `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.png` (banner no topo de um formulário longo).
- **Classificação:** Confirmado no código e na tela. Que o banner fica fora da vista com o drawer rolado é inferência fundamentada (não há rolagem até o topo no código).
- **Impacto:** o ciclo "corrige, salva, descobre o próximo erro" se repete; com o drawer rolado, "Salvar" parece não reagir; o leitor de tela não anuncia o erro. Falha WCAG 3.3.1 (A) e 3.3.3 (AA).
- **Recomendação:** validar todos os obrigatórios de uma vez; mensagem sob cada campo, com borda e ícone (não só cor), `aria-invalid` e `aria-describedby`; rolar e focar o primeiro inválido; resumo anunciado no topo; mensagens sem enum.
- **Origem:** FDA-04, UXA-05, UXUI-16, UIA-08.

#### ACH-17 — "Gerenciar Conta" com três salvamentos (sev. 3 · Tema 3)
- **Telas / viewport:** Configurações › Usuários › Gerenciar Conta / desktop.
- **Severidade:** 3. Divergência: UIA-18 deu 2; FDA-06, UXA-08 e UXUI-08 deram 3. Mantida 3: além de perda de dados, há risco de segurança operacional (acesso que parece revogado continua ativo).
- **Evidência no código:** "Salvar Dados" como link no canto da seção (`frontend/src/components/UserAccessDrawer.tsx:475-483`); "Salvar Status" (`:524-532`); "Salvar Acessos" como único botão primário, no rodapé (`:443-451`); "Fechar" sem verificação (`:436-442`). Remover uma BU só altera o estado local até "Salvar Acessos" (`:278-280`). A validação dos dados vai para toast (`:324-327`) e a exclusão usa `window.confirm` (`:397`).
- **Evidência na tela:** `evidencias/estados/07-settings-users-acesso.png`.
- **Classificação:** Confirmado no código e na tela.
- **Impacto:** o fluxo natural (editar, clicar no botão verde do rodapé e fechar) perde em silêncio as edições de dados e de status; o admin clica no "X" da BU, depois em "Fechar", e acredita ter revogado um acesso que continua ativo.
- **Recomendação:** preferível um único "Salvar alterações" que chame, em sequência, os salvamentos existentes das seções alteradas e mostre um resumo; alternativa: indicador "Alterações não salvas" por seção e confirmação ao fechar com pendências. Nenhuma regra de permissão muda.
- **Origem:** FDA-06, UXA-08, UXUI-08, UIA-18.

#### ACH-18 — Sessão expira sem aviso (sev. 3 · Tema 3)
- **Telas / viewport:** todas as autenticadas / ambos.
- **Severidade:** 3. Divergência: FDA-24 e UIA-21 deram 2; UXA-09 deu 3. Mantida 3: falha WCAG 2.2.1 (A) e, combinada com ACH-15, causa perda de formulário longo sem chance de reação.
- **Evidência no código:** o hook verifica a inatividade a cada 30 s e, ao atingir o limite, chama `onExpire` direto (`frontend/src/hooks/useSessionTimeout.ts:61-70`), que faz logout (`frontend/src/layouts/AuthenticatedLayout.tsx:48-53`). Só clique, tecla, ponteiro e rolagem contam como atividade (`useSessionTimeout.ts:6`). A explicação aparece só depois, na tela de login (`frontend/src/pages/Login.tsx:116-121`).
- **Evidência na tela:** não capturada (o tempo de inatividade não foi atingido).
- **Classificação:** Confirmado no código; a perda de dados é inferência fundamentada; o tempo configurado está pendente de validação.
- **Impacto:** o operador sai para buscar o XML da NF, volta e foi deslogado com o formulário perdido.
- **Recomendação:** um a dois minutos antes do limite, diálogo com contagem regressiva, "Continuar conectado" (reinicia o contador) e "Sair". O tempo configurado é regra de segurança e não muda; renovar o token, se necessário, é dependência a confirmar com o backend.
- **Origem:** UXA-09, FDA-24, UIA-21.

#### ACH-19 — Ações destrutivas ambíguas (sev. 3 · Tema 3)
- **Telas / viewport:** Ativos, Clientes, Projetos, Contratos, Localidades, Filiais, Cadastros, Base Instalada, Usuários, Papéis, Webhooks / desktop.
- **Severidade:** 3. Divergência: FDA-08, UXUI-35, UXUI-36 e UIA-19 deram 2; UXA-07 deu 3. Mantida 3: o padrão afeta ações sobre registros de operação e de acesso em mais de dez telas, e o diálogo afirma irreversibilidade que pode não ser verdadeira.
- **Evidência no código:**
  - Padrão do diálogo "Confirmar"/"Cancelar" (`frontend/src/components/ConfirmDialog.tsx:35-36`), usado sem rótulos próprios: "Confirmar ação" + "Deseja inativar o ativo…? Esta ação não pode ser desfeita." (`frontend/src/pages/Ativos.tsx:318-324`); "Confirmar ação" + "Deseja cancelar o contrato…?" (`frontend/src/pages/Contratos.tsx:288-294`), em que o botão "Cancelar" aborta.
  - O mesmo ícone `Trash2` para "Inativar" (`frontend/src/pages/Ativos.tsx:481-489`, `frontend/src/pages/Clientes.tsx:409-413`, `frontend/src/pages/CadastrosAuxiliares.tsx:264-266`), "Cancelar" (`frontend/src/pages/Contratos.tsx:444`, `frontend/src/pages/Projetos.tsx:421`), "Remover" (`frontend/src/pages/Filiais.tsx:291`) e "Cancelar ciclo" (`frontend/src/pages/BaseInstalada.tsx:1577-1579`).
  - Verbos trocados no mesmo fluxo: título "Remover Filial" com botão "Inativar" (`frontend/src/pages/Filiais.tsx:419-421`); botão "Inativar" com toast "Ativo baixado com sucesso." (`frontend/src/pages/Ativos.tsx:283`).
  - `window.confirm` na exclusão de usuário (`frontend/src/components/UserAccessDrawer.tsx:397`), na exclusão de perfil (`frontend/src/pages/Settings.tsx:307`) e nas entregas de webhook, com o jargão "mover para PENDING" (`frontend/src/pages/WebhooksEventos.tsx:331`, `:343`).
- **Evidência na tela:** `evidencias/desktop/ativos.png`, `evidencias/desktop/ativos.aria.txt` (botão "Inativar" com lixeira), `evidencias/estados/07-settings-users-acesso.png` ("Excluir usuário").
- **Classificação:** Confirmado no código e na tela. Se "inativar" é reversível é pendente de validação com o PO (a edição do ativo permite trocar o status).
- **Impacto:** o usuário não sabe se vai excluir, inativar, baixar ou cancelar, nem o alcance; "Cancelar" como ação destrutiva colide com o "Cancelar" que fecha diálogos; "Confirmar" vira clique reflexo; o diálogo do navegador foge do padrão visual.
- **Recomendação:** ícone por semântica (lixeira só para exclusão definitiva); título e botão com verbo + objeto ("Inativar ativo", "Cancelar contrato") e saída "Voltar" quando a ação se chamar "Cancelar…"; mesma palavra no botão, no diálogo e no toast; reversibilidade declarada conforme a regra real (validar com o PO); `ConfirmDialog` no lugar dos quatro `window.confirm`; passar `loading` para evitar clique duplo.
- **Origem:** UXA-07, FDA-08, UXUI-35, UXUI-36, UIA-19, FDA-11 (p), UXA-08 (p), UIA-04 (p).

#### ACH-25 — Toasts não anunciados e erros que somem (sev. 3 · Tema 4)
- **Telas / viewport:** todas que usam `Toast`; Gerenciar Conta / ambos.
- **Severidade:** 3. Divergência: FDA-12 e UXUI-17 deram 2; UIA-09 deu 3. Mantida 3: no Gerenciar Conta, os erros de validação vão só para o toast, que pode ficar atrás do drawer e some em 4 s, então o admin clica em salvar e nada parece acontecer.
- **Evidência no código:** duração fixa de 4000 ms para todos os tipos, inclusive erro (`frontend/src/components/ui/Toast.tsx:15`, `:20-30`); contêiner sem `role` nem `aria-live` (`:54-61`). Cada página monta o próprio contêiner, em `z-50` (`frontend/src/pages/Settings.tsx:897`, `frontend/src/pages/Ativos.tsx:312`, `frontend/src/pages/BaseInstalada.tsx:1050`) ou no canto inferior (`frontend/src/pages/CadastrosAuxiliares.tsx:804`), enquanto o drawer fica em `z-[1000]` (`frontend/src/components/AppDrawer.tsx:55`). Validações do drawer enviadas ao toast: `frontend/src/components/UserAccessDrawer.tsx:284`, `:291`, `:325`. Mini toast de 2 s no favorito (`frontend/src/components/FavoritePageButton.tsx:52-53`, `:83-90`).
- **Evidência na tela:** `evidencias/estados/09-contratos-novo.png` (mini toast); `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.aria.txt` (banner de erro como texto simples).
- **Classificação:** Confirmado no código (sem anúncio e com 4 s); o toast atrás do drawer é inferência fundamentada pelas camadas e precisa ser confirmado disparando um erro com o drawer aberto.
- **Impacto:** quem usa leitor de tela não sabe se salvou ou se falhou; o erro some antes de ser lido. Falha WCAG 4.1.3 (AA).
- **Recomendação:** um único provedor de toasts acima dos drawers, com `role="status"` para sucesso e `role="alert"` para erro; erro persistente até o usuário fechar; sucesso com pausa no hover e no foco; erros de formulário sempre junto ao campo (ACH-16), nunca só em toast.
- **Origem:** UIA-09, FDA-12, UXUI-17, UXA-05 (p).

#### ACH-26 — Aba ou rota inexistente: tela vazia e redirecionamento silencioso (sev. 3 · Tema 4)
- **Telas / viewport:** Configurações (`/settings/<desconhecida>`), Início → Aprovação, qualquer rota inválida / ambos.
- **Severidade:** 3. Divergência: UXA-20, UXUI-13 e UIA-16 deram 2 e FDA-32 deu 1 (rota `*`); UXUI-02 deu 3. Mantida 3: o caminho principal do aprovador a partir da Início (atalho "Aprovar Usuários" e pendência "usuários aguardando aprovação") termina nessa tela vazia.
- **Evidência no código:** `Settings` lê `tab` da URL (`frontend/src/pages/Settings.tsx:28`) e só renderiza `users`, `roles`, `bus`, `smtp`, `audit`, `security` e `auth` (`:910`, `:1329`, `:1599`, `:1682`, `:1811`, `:2065`, `:2128`), sem caso padrão; o resultado é o cartão vazio de `:903-905`. O backend devolve `/settings/approvals` para a ação rápida e para a pendência (`backend/src/services/HomeService.ts:55`, `:234`), mas a tela real é `/aprovacoes/usuarios` (`frontend/src/App.tsx:73`). Rotas inválidas vão para a Início sem aviso (`frontend/src/App.tsx:84`).
- **Evidência na tela:** `evidencias/desktop/settings-ldap.png` e `evidencias/mobile/settings-ldap.png` (cartão vazio em `/settings/ldap`, rota antiga; a real é `/settings/auth`, `frontend/src/layouts/AuthenticatedLayout.tsx:362`); `evidencias/desktop/home.png` (atalho e pendência de aprovação).
- **Classificação:** Confirmado no código e na tela (cartão vazio). O destino do atalho é inferência fundamentada: `/settings/approvals` não foi capturado, mas segue o mesmo caminho de código de `settings-ldap.png`.
- **Impacto:** o aprovador clica no atalho principal e cai numa tela em branco, sem mensagem nem saída; links antigos e favoritos também.
- **Recomendação:** aba desconhecida mostra "Página não encontrada" (texto sugerido, validar com o PO) com link para a primeira aba permitida; rota inválida com página 404 e "Voltar ao início". A correção da rota no catálogo da Início é do backend (OBS-02) e fica como dependência; um redirecionamento de compatibilidade no frontend pode ser avaliado com o time técnico.
- **Origem:** UXUI-02, UXA-20, UXUI-13, FDA-32, UIA-16 (p).

#### ACH-30 — Escala tipográfica efetiva de 9–10,5 px (sev. 3 · Tema 5)
- **Telas / viewport:** todas / ambos.
- **Severidade:** 3 nas fontes (UXA-02 tratou junto com contraste).
- **Evidência no código:** `html { font-size: 75% }` (`frontend/src/index.css:10`) e nenhuma escala `fontSize` própria (`frontend/tailwind.config.js:30-32`). Com isso, `text-xs` = 9 px (770 ocorrências), `text-sm` = 10,5 px (400), e os tamanhos arbitrários não escalam: `text-[10px]` (360), `text-[11px]` (57), `text-[9px]` (28). A hierarquia se inverte (`text-[11px]` > `text-sm`). Exemplos: badge de status em 9 px (`frontend/src/pages/BaseInstalada.tsx:1278`), rótulos dos KPIs do ativo em 9 px (`:1399`), subitens do menu em `text-xs` (`frontend/src/layouts/AuthenticatedLayout.tsx:118`).
- **Evidência na tela:** `evidencias/desktop/settings-users.png`, `evidencias/desktop/ativos.png`, `evidencias/desktop/base-instalada-geral.png`, `evidencias/desktop/webhooks-eventos.png`.
- **Classificação:** Confirmado no código e na tela.
- **Impacto:** sistema de uso diário para conferir números de série, NF, chaves e valores: texto de 9–10 px aumenta a fadiga e os erros de leitura (0/O, 1/l em códigos) e exclui quem tem baixa visão. No celular, campos abaixo de 16 px provocam zoom automático no iOS.
- **Recomendação:** **decisão do DS — validar com o dono do Design System e o PO.** Opção sem mudar a raiz: remapear `theme.extend.fontSize` relativo aos 12 px (ex.: `xs` = 12 px, `sm` = 13 px, `base` = 14 px) e substituir `text-[9|10|11px]` por um token de 12 px; mínimos de 13–14 px para corpo de tabela e formulário e 12 px para metadados. Mudar a raiz (para 100% em todas as larguras ou só no mobile) é alternativa que também exige a decisão do DS.
- **Origem:** FDA-01, UXUI-06, UIA-07, UXA-02 (p).

#### ACH-31 — Matriz de permissões cortada (sev. 3 · Tema 5)
- **Telas / viewport:** Configurações › Papéis e Permissões / desktop 1440 e mobile.
- **Severidade:** 3. Divergência: UXA-19 deu 2; UXUI-09 deu 3. Mantida 3: é a tela que concede permissões, e a coluna cortada é justamente "Excluir".
- **Evidência no código:** contêiner com `overflow-hidden` (`frontend/src/pages/Settings.tsx:1408`) e cabeçalho com `min-w-[680px]` (`:1409`) fora do rolamento; só o corpo tem `overflow-x-auto` (`:1418`, linhas com `min-w-[680px]` em `:1425`). Rótulo sem acento "Modulo / Funcao" (`:1410`).
- **Evidência na tela:** `evidencias/desktop/settings-roles.png` (cabeçalho "EXCLU" e caixas da última coluna cortadas), `evidencias/mobile/settings-roles.png`.
- **Classificação:** Confirmado no código e na tela.
- **Impacto:** o admin concede ou remove "Excluir" sem ver o rótulo da coluna; se o corpo rolar, cabeçalho e caixas desalinham, com risco de marcar a permissão errada.
- **Recomendação:** um único contêiner `overflow-x-auto` envolvendo cabeçalho e corpo (cabeçalho fixo no topo), ou colunas que caibam em cerca de 650 px; acentuar "Módulo / Função".
- **Origem:** UXUI-09, UXA-19, FDA-17 (p), UIA-14 (p).

#### ACH-38 — Códigos de enum crus em telas operacionais (sev. 3 · Tema 6)
- **Telas / viewport:** Ativos (filtro e tabela), Novo Ciclo, filtros avançados da Base Instalada, Contratos / desktop.
- **Severidade:** 3. Divergência: FDA-10 e UIA-13 deram 2 (junto com outros temas); UXUI-10 deu 3. Mantida 3: os códigos aparecem nos formulários e filtros dos fluxos centrais (ciclo e ativo) e na mensagem de erro.
- **Evidência no código:** opções do filtro de status com o próprio valor (`frontend/src/pages/Ativos.tsx:366`) e badge com `item.status` cru (`:455`); listas `STATUS_OPERACIONAL_OPTIONS` e `MOTIVO_MONITORAMENTO_OPTIONS` exibidas como valor (`frontend/src/pages/BaseInstalada.tsx:60-61`, `:1949`, `:1971`); "SIM"/"NÃO" em caixa alta no Monitoramento (`:1960-1961`); mensagem "obrigatório quando monitoramento = NAO" (`:813`); filtro de situação "ATIVO"/"ENCERRADO" (`:1178`); tipo e status crus em Contratos (`frontend/src/pages/Contratos.tsx:404`, `:415`).
- **Evidência na tela:** `evidencias/desktop/ativos.aria.txt` (opção "EM_MANUTENCAO"); `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.aria.txt` ("EM_MANUTENCAO", "NAO_COMUNICAVEL", "UBS"); `evidencias/estados/02-base-instalada-novo-ciclo.png` ("NÃO" × "Não").
- **Classificação:** Confirmado no código e na tela.
- **Impacto:** a tela parece inacabada; "UBS" e "REDE" ficam sem explicação; a mensagem de erro expõe a lógica interna.
- **Recomendação:** dicionário de rótulos de exibição por enum, como o `cicloStatusLabel` já existente (`frontend/src/utils/cicloStatusHelpers.ts`); o valor gravado não muda; Sim/Não padronizado; mensagem sem código. O significado de "UBS" e "REDE" deve ser validado com o PO antes de definir os rótulos.
- **Origem:** UXUI-10, FDA-10 (p), UIA-13 (p).

#### ACH-43 — Dashboard com indicadores sem definição da dimensão (sev. 3 · Tema 7)
- **Telas / viewport:** Dashboard; Início e Base Instalada como contraponto / desktop.
- **Severidade:** 3 (fonte única, UXA-06), confirmada no código durante a consolidação.
- **Evidência no código:** o KPI "Ciclos Ativos" (`frontend/src/pages/Dashboard.tsx:416`) soma `situacao = 'ATIVO'` (`backend/src/services/DashboardService.ts:110`), enquanto a distribuição "Ciclos por Status" (`frontend/src/pages/Dashboard.tsx:434`) e a Base Instalada contam por `status` (`backend/src/services/BaseInstaladaService.ts:488`). "Amortização Total" e "Saldo Residual" também somam por situação (`backend/src/services/DashboardService.ts:116-117`).
- **Evidência na tela:** `evidencias/desktop/dashboard.png` ("Ciclos Ativos 5" × "ATIVO 1" na distribuição; filtros "Situação" e "Status do ciclo" lado a lado sem explicação), `evidencias/desktop/home.png` ("4 ciclos pendentes"), `evidencias/desktop/base-instalada.png`.
- **Classificação:** Confirmado no código e na tela (a divergência existe); se a regra está correta é pendente de validação com o PO (OBS-03).
- **Impacto:** quem decide pelo Dashboard pode superestimar a base em operação e levar números divergentes para relatórios.
- **Recomendação:** sem mudar a regra, explicitar a dimensão no rótulo (ex.: "Ciclos em situação ativa", texto sugerido, validar com o PO) e oferecer definição acessível por mouse e teclado em cada indicador, mais uma linha de ajuda sobre situação × status junto aos filtros.
- **Origem:** UXA-06.

---

## 4. Pontos fortes a preservar

| # | Ponto forte | Evidência |
|---|---|---|
| 1 | Identidade visual coerente com o DS Techub: verde `#168a42`, sidebar `#1a3829`, Inter, ícones lucide; status sempre com texto, nunca só cor; nenhum emoji como ícone nem gradiente genérico | `frontend/tailwind.config.js:15`, `frontend/src/layouts/AuthenticatedLayout.tsx:38`; `evidencias/desktop/clientes.png`, `evidencias/desktop/localidades.png` |
| 2 | Base de diálogos correta para evoluir: `AppModal`, `AppDrawer` e `ConfirmDialog` já têm `role="dialog"`/`alertdialog`, `aria-modal`, `aria-labelledby`, Esc e "Fechar" rotulado; rodapé fixo Cancelar/Salvar | `frontend/src/components/AppModal.tsx:59-92`, `frontend/src/components/AppDrawer.tsx:54-87`, `frontend/src/components/ConfirmDialog.tsx:62-68` |
| 3 | Feedback de carregamento consistente: skeletons dedicados, "Salvando..." com botão desabilitado, "Aguarde..." no diálogo de confirmação | `frontend/src/pages/BaseInstalada.tsx:1819-1823`, `frontend/src/components/ConfirmDialog.tsx:107`, `frontend/src/pages/Ativos.tsx:404-405` |
| 4 | Prevenção de erro no domínio: máscaras de CNPJ, CPF, CEP e moeda; selects em cascata no Novo Ciclo; transições de status com irreversibilidade declarada e motivo obrigatório; "Aprovar" desabilitado até haver BU e rejeição com motivo obrigatório | `frontend/src/utils/masks.ts:4`, `frontend/src/components/StatusTransitionModal.tsx:68`, `frontend/src/components/ApprovalUserDrawer.tsx:241-243`, `:281`; `evidencias/estados/08-aprovacoes-drawer.png` |
| 5 | Estados vazios que orientam e distinguem primeiro uso de busca sem resultado | `frontend/src/pages/BaseInstalada.tsx:1243-1244`, `:1306-1308`; `evidencias/estados/10-busca-sem-resultado.png` |
| 6 | Eficiência para uso frequente: menu filtrado por permissão de leitura, favoritos na Início, atalhos que abrem o formulário via `?action=new`, menu recolhível com preferência salva, busca da Base Instalada com Enter e botão de limpar | `frontend/src/layouts/AuthenticatedLayout.tsx:56-86`, `:102-104`, `:122-126`; `frontend/src/pages/Ativos.tsx:177`; `frontend/src/pages/BaseInstalada.tsx:1113`, `:1125-1134` |
| 7 | Login higienizado: nunca exibe SQL nem erro de infraestrutura e explica o logout por inatividade na volta; `lang="pt-BR"` e viewport sem bloquear zoom | `frontend/src/pages/Login.tsx:116-121`; `frontend/index.html:2`, `:9` |
| 8 | Foco visível nos botões e `prefers-reduced-motion` já respeitado em parte | `frontend/src/index.css:185-188`, `:97-101`; `evidencias/estados/12-teclado-foco-tab.png` |
| 9 | Robustez percebida: nenhum erro de console ou HTTP nas 54 capturas (só avisos de future flags do React Router); Início e Dashboard já oferecem "Tentar novamente"/"Tentar carregar" | `evidencias/resumo-captura.json`; `frontend/src/pages/Home.tsx:170-171`; `frontend/src/pages/Dashboard.tsx:399-405` |
| 10 | Senhas de SMTP e LDAP mascaradas pelo backend antes de chegar à tela (ver OBS-01) | `backend/src/api/controllers/LdapController.ts:87-88`; `backend/src/api/controllers/SmtpController.ts:25` |

---

## 5. Pendências de validação

| # | Pendência | Achados afetados | O que é preciso | Responsável sugerido |
|---|---|---|---|---|
| P-01 | Recaptura da tela de Autenticação AD/LDAP na rota real `/settings/auth` | ACH-08, ACH-26 e possíveis achados novos | Capturar desktop e mobile e auditar o formulário | Auditoria / QA |
| P-02 | Recaptura do dossiê de ativo (`/ativos/:id/dossie`) e do dossiê de contrato | ACH-03 (voltar com `navigate(-1)`), ACH-04 (item ativo), ACH-50 | Capturar com um ativo real e verificar orientação e navegação | Auditoria / QA |
| P-03 | Recaptura do formulário de novo contrato | ACH-08, ACH-15, ACH-16, ACH-33 (modal × drawer) | Capturar `/contratos?action=new` | Auditoria / QA |
| P-04 | Telas não capturadas: Base Instalada por projeto, Register, ResetPassword, ApproveUser, SMTP, Segurança/Sessão, Fabricantes, Tecnologias, Modelos de Ativo, abas "Entregas" e "Health" de Webhooks, modais de transição de status, `/settings/approvals` renderizado | ACH-26, ACH-10, ACH-40 | Capturar e confirmar | Auditoria / QA |
| P-05 | Perfis não admin (Operador, Visualizador, perfil restrito por projeto) | ACH-36 (coluna "Ações"), ACH-04/ACH-44 (menu), ACH-26 (usuário sem permissão de aprovação) | Capturar as mesmas rotas com cada perfil | QA |
| P-06 | Teste ao vivo de teclado e leitor de tela (NVDA): foco preso e devolvido, ordem de Tab, anúncios | ACH-08, ACH-10, ACH-11, ACH-13, ACH-25 | Roteiro de teclado por jornada | QA / Acessibilidade |
| P-07 | Toast atrás do drawer e fechamento por fundo/Esc com dados preenchidos | ACH-15, ACH-17, ACH-25 | Disparar erro com o drawer aberto; preencher e clicar fora | QA |
| P-08 | Seletor de múltipla escolha dentro de drawer: o fundo pode ficar confinado ao painel por causa do `transform` da animação | ACH-10 | Abrir o seletor de eventos no drawer de Webhooks | QA |
| P-09 | Contraste medido (axe/Lighthouse) em todas as rotas; zoom de 200% e reflow em 320 px; tablet 768 px | ACH-01, ACH-09, ACH-32 | Medição automatizada e manual | QA / Acessibilidade |
| P-10 | Raiz de 75% e escala tipográfica | ACH-30 | Decisão do dono do DS e do PO | DS / PO |
| P-11 | Tom de verde de ação acessível (ex.: `#137a3a` ou `#15803d`) mantendo `#168a42` na marca | ACH-32, ACH-09 | Decisão do dono do DS | DS |
| P-12 | Unbounded nos títulos de módulo (hoje só no logo) | ACH-33 | Decisão do dono do DS | DS |
| P-13 | Valor padrão "UBS" no Motivo e significado de "UBS"/"REDE" | ACH-22, ACH-38 | Decisão do PO | PO |
| P-14 | "Inativar" é reversível? Diferença entre inativar, baixar, cancelar e excluir | ACH-19, ACH-41 | Regra do PO antes de redigir os diálogos | PO |
| P-15 | Situação × status no Dashboard e rótulos dos indicadores | ACH-43, OBS-03 | Confirmação da regra e aprovação dos rótulos | PO |
| P-16 | Glossário (papel × perfil, BU × unidade, Local × Manual, termos das telas técnicas) | ACH-40, ACH-41, ACH-42 | Decisão do PO | PO |
| P-17 | Reorganização do menu e posição de "Aprovação de Usuários" | ACH-44 | Decisão do PO, idealmente com teste de árvore | PO |
| P-18 | Edição e inativação de Business Units pela interface | ACH-49 | Regra do PO; pode depender de API | PO / Backend |
| P-19 | Autoexclusão e autobloqueio no "Gerenciar Conta" (a captura mostra a conta do próprio admin com "Excluir usuário") | ACH-17 | Decisão do PO sobre impedir na interface | PO |
| P-20 | Fluxo de "Esqueceu a senha?" para usuário de rede (AD) | ACH-20 | Decisão do PO | PO |
| P-21 | Catálogo de Ações Rápidas e rotas com intenção (`?action=new`, filtro de status) | ACH-46, ACH-47 | Decisão do PO e mudança no backend | PO / Backend |
| P-22 | Tempo de inatividade configurado e renovação do token ao "Continuar conectado" | ACH-18 | Confirmar com o backend (o tempo não muda) | Backend |
| P-23 | Acentos dos grupos de permissão (vêm do cadastro no backend) e busca sem acentos no servidor | ACH-42, ACH-23 | Confirmar com o backend | Backend |

---

## 6. Observações fora do escopo de UX

Registradas para encaminhamento. Não geram história de UX.

| ID | Observação | Situação | Evidência | Origem |
|---|---|---|---|---|
| OBS-01 | Possível exposição das senhas de SMTP e LDAP nos campos da tela de configurações (`frontend/src/pages/Settings.tsx:497`, `:712`, `:714` preenchem os campos com o valor devolvido pela API) | **Verificado — não se confirma.** O backend mascara as senhas antes de devolvê-las e só grava uma nova senha quando o valor recebido é diferente da máscara | Máscara na leitura: `backend/src/api/controllers/LdapController.ts:87-88` (`ldap_bind_password` e `ldap_auth_password` = `'********'`) e `backend/src/api/controllers/SmtpController.ts:25` (`smtp_password` = `'********'`). Gravação só com valor novo: `LdapController.ts:235-240` e `SmtpController.ts:52-53` | Observação final de `02-frontend-design-audit.md` |
| OBS-02 | Rota errada do atalho "Aprovar Usuários" e da pendência de aprovação, vinda do backend: aponta para `/settings/approvals`, aba que não existe; a tela real é `/aprovacoes/usuarios` | Confirmado no código. Correção no catálogo da Início (backend). O efeito visível (tela vazia) está em ACH-26 | `backend/src/services/HomeService.ts:55`, `:234`; `frontend/src/App.tsx:73` | UXUI-02 |
| OBS-03 | Números do Dashboard que parecem contraditórios ("Ciclos Ativos 5" × "ATIVO 1"): o KPI conta por `situacao` e a distribuição por `status`. Pode ser regra de negócio | Pendente de validação com o PO. A parte de UX (rótulo e definição da dimensão) está em ACH-43 | `backend/src/services/DashboardService.ts:110`; `backend/src/services/BaseInstaladaService.ts:488`; `evidencias/desktop/dashboard.png` | UXA-06 |
| OBS-04 | Resíduos técnicos sem efeito para o usuário: `frontend/src/App.css` (template do Vite) não importado; componente `TruncatedText` sem uso; classe `.card` definida duas vezes (`frontend/src/index.css:71-76` e `:104-109`) | Registrado para limpeza pelo time; a duplicidade da `.card` também aparece em ACH-33 | Relatório UIA, seção 4.4; `frontend/src/index.css:71-76`, `:104-109` | UIA (seção 4, sem ID) |

---

## 7. Matriz de rastreabilidade (132 IDs brutos)

Legenda: "ACH principal" é o achado que absorve o ID; "Também em" indica achados que absorvem parte dele. Nenhum ID foi descartado.

### 7.1 `02-frontend-design-audit.md` (FDA, 33)

| ID bruto | Resumo | Sev. bruta | ACH principal | Também em | Sev. consolidada |
|---|---|---|---|---|---|
| FDA-01 | Escala tipográfica de 9–10,5 px | 3 | ACH-30 | — | 3 |
| FDA-02 | Contraste em texto secundário | 3 | ACH-09 | — | 3 |
| FDA-03 | Formulários descartam alterações sem aviso | 3 | ACH-15 | — | 3 |
| FDA-04 | Validação por banner, um erro por vez | 3 | ACH-16 | — | 3 |
| FDA-05 | Campos sem nome acessível | 3 | ACH-08 | — | 3 |
| FDA-06 | Três salvar no Gerenciar Conta | 3 | ACH-17 | — | 3 |
| FDA-07 | Diálogos sem foco; modais paralelos | 2 | ACH-10 | — | 3 |
| FDA-08 | "Cancelar/Confirmar" ambíguos | 2 | ACH-19 | — | 3 |
| FDA-09 | Título fixo, dois h1, `document.title` estático | 2 | ACH-03 | — | 2 |
| FDA-10 | Datas ISO e enums crus | 2 | ACH-39 | ACH-38 (enums), ACH-42 (acentos) | 2 |
| FDA-11 | Ações de linha só por ícone; lixeira; linha não clicável | 2 | ACH-12 | ACH-19 (lixeira), ACH-50 (linha) | 3 |
| FDA-12 | Toasts sem `aria-live`, 4 s | 2 | ACH-25 | — | 3 |
| FDA-13 | Erro de carregamento sem recuperação | 2 | ACH-27 | — | 2 |
| FDA-14 | Quatro padrões de busca; Ativos por tecla | 2 | ACH-34 | — | 2 |
| FDA-15 | Busca sensível a acento | 2 | ACH-23 | — | 2 |
| FDA-16 | Inconsistência visual entre telas | 2 | ACH-33 | ACH-32 (verde paralelo) | 2 |
| FDA-17 | Largura de 960 px, truncamentos e estouros | 2 | ACH-02 | ACH-31 (matriz), ACH-24 (filtros) | 2 |
| FDA-18 | Itens da Base Instalada indistinguíveis | 2 | ACH-37 | — | 2 |
| FDA-19 | Coluna "Ações" desalinhada | 2 | ACH-36 | — | 2 |
| FDA-20 | Favoritar mostra sucesso na falha | 2 | ACH-28 | — | 2 |
| FDA-21 | Componentes sem semântica de estado | 2 | ACH-11 | ACH-05 (seletor de BU) | 3 |
| FDA-22 | Sem skip link; anel de foco fraco | 2 | ACH-13 | — | 2 |
| FDA-23 | Navegação com `<button>` em vez de links | 2 | ACH-04 | ACH-50 (dossiê) | 2 |
| FDA-24 | Sessão expira sem aviso | 2 | ACH-18 | — | 3 |
| FDA-25 | Login sem `autocomplete` | 2 | ACH-20 | — | 2 |
| FDA-26 | Layout não responsivo | 2 | ACH-01 | — | 4 |
| FDA-27 | Ações Rápidas com 12 botões | 1 | ACH-47 | — | 2 |
| FDA-28 | Dashboard: "1 itens", vazios redundantes | 1 | ACH-48 | — | 2 |
| FDA-29 | Jargão e mistura de idiomas | 1 | ACH-40 | — | 2 |
| FDA-30 | Sidebar recolhida sem rótulos | 1 | ACH-07 | — | 1 |
| FDA-31 | Campos de domínio sem ajuda no Novo Ciclo | 1 | ACH-21 | — | 2 |
| FDA-32 | Rota inexistente vai para a Início; `theme-color` | 1 | ACH-26 | ACH-33 (`theme-color`) | 3 |
| FDA-33 | `prefers-reduced-motion` parcial | 1 | ACH-14 | — | 1 |

### 7.2 `03-ux-audit.md` (UXA, 29)

| ID bruto | Resumo | Sev. bruta | ACH principal | Também em | Sev. consolidada |
|---|---|---|---|---|---|
| UXA-01 | Layout não responsivo, BU escondida | 4 | ACH-01 | — | 4 |
| UXA-02 | Contraste e texto de 9–10 px | 3 | ACH-09 | ACH-30 (tipografia), ACH-32 (verde primário) | 3 |
| UXA-03 | Campos sem nome acessível | 3 | ACH-08 | — | 3 |
| UXA-04 | Drawers descartam dados; sem foco | 3 | ACH-15 | ACH-10 (foco) | 3 |
| UXA-05 | Validação um erro por vez; toasts não anunciados | 3 | ACH-16 | ACH-25 (toasts) | 3 |
| UXA-06 | Dashboard com números contraditórios | 3 | ACH-43 | OBS-03 (regra) | 3 |
| UXA-07 | Lixeira para ações diferentes; confirmações genéricas | 3 | ACH-19 | — | 3 |
| UXA-08 | Gerenciar Conta: três salvar; `window.confirm` | 3 | ACH-17 | ACH-19 (`window.confirm`) | 3 |
| UXA-09 | Sessão expira sem aviso | 3 | ACH-18 | — | 3 |
| UXA-10 | Item ativo, cabeçalho genérico, sem `aria-current`, sem skip link | 2 | ACH-04 | ACH-03 (cabeçalho), ACH-13 (skip link) | 2 |
| UXA-11 | Ações de linha com alvo de 19,5 px | 2 | ACH-12 | — | 3 |
| UXA-12 | Botões só com ícone sem nome | 2 | ACH-12 | — | 3 |
| UXA-13 | Seletor de BU sem `aria-expanded`/Esc | 2 | ACH-05 | — | 2 |
| UXA-14 | Base Instalada Geral escondida | 2 | ACH-45 | — | 2 |
| UXA-15 | Padrões de página inconsistentes | 2 | ACH-33 | ACH-35 (chip "Ativo" × "ATIVO") | 2 |
| UXA-16 | Datas ISO e CNPJ sem máscara | 2 | ACH-39 | — | 2 |
| UXA-17 | Favoritar mostra sucesso na falha | 2 | ACH-28 | — | 2 |
| UXA-18 | Motivo pré-preenchido com "UBS" | 2 | ACH-22 | — | 2 |
| UXA-19 | Matriz de permissões cortada | 2 | ACH-31 | ACH-42 (acento) | 3 |
| UXA-20 | Aba inexistente = cartão vazio | 2 | ACH-26 | — | 3 |
| UXA-21 | Filtros de data sem rótulo; linha transborda | 2 | ACH-24 | — | 2 |
| UXA-22 | Largura útil desperdiçada | 2 | ACH-02 | — | 2 |
| UXA-23 | Menu mistura operação e administração | 2 | ACH-44 | — | 2 |
| UXA-24 | KPIs do Dashboard sem hierarquia | 2 | ACH-48 | — | 2 |
| UXA-25 | Ações Rápidas duplicam o menu | 2 | ACH-47 | — | 2 |
| UXA-26 | Login: dica entre campos, sem `autocomplete` | 2 | ACH-20 | — | 2 |
| UXA-27 | Códigos crus, inglês e falta de acentos em admin | 2 | ACH-40 | ACH-42 (acentos) | 2 |
| UXA-28 | Business Units sem busca e sem editar | 2 | ACH-49 | — | 2 |
| UXA-29 | Truncamento sem tooltip; "Ativo" ambíguo | 1 | ACH-37 | ACH-41 ("Ativo") | 2 |

### 7.3 `04-uxui-audit.md` (UXUI, 44)

| ID bruto | Resumo | Sev. bruta | ACH principal | Também em | Sev. consolidada |
|---|---|---|---|---|---|
| UXUI-01 | Shell sem layout mobile | 4 | ACH-01 | — | 4 |
| UXUI-02 | "Aprovar Usuários" leva a rota sem conteúdo | 3 | ACH-26 | OBS-02 (rota no backend) | 3 |
| UXUI-03 | Rótulos não associados | 3 | ACH-08 | — | 3 |
| UXUI-04 | Ações de linha pequenas e sem nome | 3 | ACH-12 | — | 3 |
| UXUI-05 | Contraste insuficiente | 3 | ACH-09 | — | 3 |
| UXUI-06 | Tipografia base de 12 px | 3 | ACH-30 | — | 3 |
| UXUI-07 | Drawers fecham sem confirmar descarte | 3 | ACH-15 | — | 3 |
| UXUI-08 | Gerenciar Conta com três salvamentos | 3 | ACH-17 | P-19 (autoexclusão) | 3 |
| UXUI-09 | Matriz de permissões cortada | 3 | ACH-31 | — | 3 |
| UXUI-10 | Enums crus em filtros e formulários | 3 | ACH-38 | — | 3 |
| UXUI-11 | Itens fora de `/settings` sem destaque no menu | 2 | ACH-04 | ACH-44 (posição da Aprovação) | 2 |
| UXUI-12 | Página não se identifica | 2 | ACH-03 | — | 2 |
| UXUI-13 | Aba desconhecida mostra cartão vazio | 2 | ACH-26 | — | 3 |
| UXUI-14 | "Novo Ciclo" e pendências sem intenção | 2 | ACH-46 | — | 2 |
| UXUI-15 | Base Instalada Geral escondida | 2 | ACH-45 | — | 2 |
| UXUI-16 | Validação um erro por vez | 2 | ACH-16 | — | 3 |
| UXUI-17 | Nenhuma região live | 2 | ACH-25 | — | 3 |
| UXUI-18 | Drawers sem gestão de foco | 2 | ACH-10 | — | 3 |
| UXUI-19 | Falta "Pular para o conteúdo" | 2 | ACH-13 | — | 2 |
| UXUI-20 | Login: ordem de Tab, `autocomplete`, alt | 2 | ACH-20 | — | 2 |
| UXUI-21 | Verde primário abaixo de 4,5:1; "Novo Usuário" em outro verde | 2 | ACH-32 | — | 2 |
| UXUI-22 | Conteúdo limitado a 960 px | 2 | ACH-02 | — | 2 |
| UXUI-23 | Filtros extravasam; datas sem rótulo | 2 | ACH-24 | — | 2 |
| UXUI-24 | Coluna "Ações" desalinha para leitura | 2 | ACH-36 | — | 2 |
| UXUI-25 | Datas em ISO | 2 | ACH-39 | — | 2 |
| UXUI-26 | Mistura PT/EN e jargão | 2 | ACH-40 | — | 2 |
| UXUI-27 | Acentuação ausente | 2 | ACH-42 | — | 2 |
| UXUI-28 | Terminologia inconsistente | 2 | ACH-41 | — | 2 |
| UXUI-29 | Padrões de filtro e "Novo" variam | 2 | ACH-34 | — | 2 |
| UXUI-30 | Alertas vazios coloridos | 2 | ACH-48 | — | 2 |
| UXUI-31 | Erro de lista sem recuperação | 2 | ACH-27 | — | 2 |
| UXUI-32 | Linha de Ativos não abre o detalhe | 2 | ACH-50 | — | 2 |
| UXUI-33 | Seletor de BU sem estado ARIA | 2 | ACH-05 | — | 2 |
| UXUI-34 | Favoritar mostra sucesso na falha | 2 | ACH-28 | — | 2 |
| UXUI-35 | `window.confirm` em ações destrutivas | 2 | ACH-19 | — | 3 |
| UXUI-36 | "Inativar" com lixeira e "não pode ser desfeita" | 2 | ACH-19 | — | 3 |
| UXUI-37 | Novo Ciclo longo sem divulgação progressiva | 2 | ACH-21 | — | 2 |
| UXUI-38 | Plural "1 itens" | 1 | ACH-48 | — | 2 |
| UXUI-39 | Rótulos e identificadores truncados | 1 | ACH-37 | ACH-48 (rótulo de KPI) | 2 |
| UXUI-40 | CNPJ sem máscara em Clientes | 1 | ACH-39 | — | 2 |
| UXUI-41 | Busca sem resultado com painel contraditório | 1 | ACH-27 | — | 2 |
| UXUI-42 | Badges com caixa e estilo diferentes | 1 | ACH-35 | — | 2 |
| UXUI-43 | Ações Rápidas repetem o menu | 1 | ACH-47 | — | 2 |
| UXUI-44 | Fontes por `@import`; sessão só em texto | 1 | ACH-29 | — | 1 |

### 7.4 `05-ui-audit-diagnostico.md` (UIA, 26)

| ID bruto | Resumo | Sev. bruta | ACH principal | Também em | Sev. consolidada |
|---|---|---|---|---|---|
| UIA-01 | Shell não responsivo | 4 | ACH-01 | — | 4 |
| UIA-02 | Campos sem rótulo programático | 3 | ACH-08 | — | 3 |
| UIA-03 | Contraste em textos, badges, botões e bordas | 3 | ACH-09 | ACH-32 (verde primário), ACH-13 (foco na sidebar) | 3 |
| UIA-04 | Diálogos sem foco; 8 overlays próprios | 3 | ACH-10 | ACH-19 (`window.confirm`) | 3 |
| UIA-05 | Controles customizados sem semântica | 3 | ACH-11 | — | 3 |
| UIA-06 | Alvos abaixo de 24×24 px | 3 | ACH-12 | — | 3 |
| UIA-07 | Escala tipográfica minúscula | 3 | ACH-30 | — | 3 |
| UIA-08 | Validação só no topo | 3 | ACH-16 | — | 3 |
| UIA-09 | Toasts escondidos, sem `aria-live`, 4 s | 3 | ACH-25 | — | 3 |
| UIA-10 | Navegação sem links; orientação fraca | 2 | ACH-04 | ACH-03 (h1 e título), ACH-13 (skip link) | 2 |
| UIA-11 | Estado da Base Instalada fora da URL | 2 | ACH-06 | — | 2 |
| UIA-12 | Componentes duplicados e fragmentados | 2 | ACH-33 | — | 2 |
| UIA-13 | Status como enum cru e cores divergentes | 2 | ACH-35 | ACH-38 (enum cru), ACH-40 (termos em inglês) | 2 |
| UIA-14 | Largura e overflow no desktop | 2 | ACH-02 | ACH-31 (matriz), ACH-24 (filtros) | 2 |
| UIA-15 | Datas em ISO | 2 | ACH-39 | — | 2 |
| UIA-16 | Erro, vazio e rota inválida sem saída | 2 | ACH-27 | ACH-26 (aba inválida) | 2 |
| UIA-17 | Favoritar mostra sucesso na falha | 2 | ACH-28 | — | 2 |
| UIA-18 | Gerenciar Conta com três salvar | 2 | ACH-17 | — | 3 |
| UIA-19 | Ação destrutiva com rótulos incoerentes | 2 | ACH-19 | — | 3 |
| UIA-20 | Login sem `autocomplete`, sem h1, ordem de Tab | 2 | ACH-20 | — | 2 |
| UIA-21 | Sessão expira sem aviso | 2 | ACH-18 | — | 3 |
| UIA-22 | `prefers-reduced-motion` incompleto | 1 | ACH-14 | — | 1 |
| UIA-23 | Sem divisão por rota; PNG de 875 KB; `@import` | 1 | ACH-29 | — | 1 |
| UIA-24 | Cor semântica como decoração no Dashboard | 1 | ACH-48 | — | 2 |
| UIA-25 | Sidebar recolhida com "T" e `title` | 1 | ACH-07 | — | 1 |
| UIA-26 | Microcopy: CTA, plural, acentos, PT/EN, caixa alta | 1 | ACH-42 | ACH-48 (plural) | 2 |

**Conferência:** 33 (FDA) + 29 (UXA) + 44 (UXUI) + 26 (UIA) = **132 IDs brutos**, todos ligados a um ACH principal; **0 descartados**. Os 50 ACH têm ao menos um ID bruto como origem principal.

---

## 8. Adendo — Paleta de cores (ACH-51)

Análise feita depois da consolidação, a partir de um print da tela **Base Instalada por projeto** enviado pelo usuário em 25/11/2026 (tela que não estava nas capturas, pendência P-04), cruzado com o código. A sensação relatada foi de tela "colorida demais" e paleta "estranha".

| ID | Título | Sev. | Tema | Tela(s) | Evidência | Classificação |
|---|---|---|---|---|---|---|
| ACH-51 | Cor usada como decoração: muitas famílias de cor sem significado e dois cinzas misturados | 2 | Consistência visual e Design System | Base Instalada por projeto (principal); Dashboard, Início e timelines (mesmo padrão) / desktop | `frontend/src/pages/BaseInstaladaProjeto.tsx:894-906`, `:126-130`, `:1205`, `:1213`, `:1340`, `:853`, `:1289`; print do usuário (25/11/2026) | Confirmado no código e na tela |

**O que causa a impressão de "colorido demais":**

1. **Cartões de indicadores em 7 famílias de cor.** Os 8 KPIs usam verde, amarelo, azul, laranja, cinza, roxo e verde-azulado (`BaseInstaladaProjeto.tsx:894-906`). "Clientes" (roxo) e "Contratos" (verde-azulado) não são estados: a cor não significa nada e compete com os badges de status. É o mesmo padrão do Dashboard (ACH-48).
2. **Linha do tempo com 9 cores de evento.** `TIPO_DOT` (`:126-130`) dá uma cor para cada tipo de evento: azul, âmbar, cinza, vermelho, roxo, verde, índigo, ciano e laranja, sem legenda. Ninguém memoriza 9 códigos de cor.
3. **Barra de ações com 4 cores.** "Novo Ciclo" verde cheio, "Histórico" com contorno verde, "Editar Ciclo" cinza, "Encerrar Ciclo" âmbar (`:1205`) e "Cancelar Ciclo" vermelho (`:1213`) lado a lado. O alerta visual aparece antes de qualquer ação.
4. **Azul como segundo destaque.** O rótulo "Histórico · BI-…" em azul (`:1340`), o badge EM_IMPLANTACAO e os marcadores da linha do tempo trazem um azul que não faz parte da identidade e disputa atenção com o verde da marca.
5. **Mais um verde fora do token.** O cabeçalho do projeto usa degradê de `primary/5` para `emerald-50` (`:853`), um verde-menta diferente do `#168a42`. Ver também ACH-32.
6. **Dois badges verdes "Ativo" iguais.** O cartão do ciclo mostra status "Ativo" e situação "Ativo" (`:1289`) com a mesma cor e o mesmo texto, para dimensões diferentes. Ver ACH-43.
7. **Dois cinzas com temperaturas diferentes.** O projeto mistura `slate` (1.177 usos) com `gray` (161 usos, mais os hex `#f9fafb`, `#f3f4f6`, `#e5e7eb` e `#111827`, 89 usos). Lado a lado, um puxa para o azul e o outro é neutro, e isso produz o efeito de "paleta estranha".
8. **15 famílias de cor no frontend.** Somando as classes Tailwind de cor nos `.tsx`: slate, red, green, gray, blue, amber, orange, yellow, indigo, emerald, purple, violet, teal, rose e cyan. Amarelo, âmbar e laranja são usados indistintamente para "atenção".

**Impacto no usuário:** a cor deixa de sinalizar. Quando tudo é colorido, o pendente que exige ação (âmbar) não se destaca do contador de clientes (roxo). A tela parece carregada e menos profissional, e o olho não sabe onde pousar primeiro.

**Recomendação:** adotar uma regra de paleta sóbria, preservando a identidade (decisão D-08 em `decisoes.md`):
- **Um único cinza** (`slate`) para fundo, borda e texto.
- **O verde da marca só para a ação primária e o item ativo.**
- **Cores semânticas só para status**, com um único mapa: sucesso, atenção, erro, informação e neutro.
- **KPIs, ícones de entidade e marcadores da linha do tempo em neutro.** A cor fica apenas onde o número pede ação, por exemplo Pendentes acima de zero em âmbar.
- **Ações destrutivas em botão neutro**, com o vermelho reservado ao diálogo de confirmação.

**História:** UX-046 (EP-UX-05).
