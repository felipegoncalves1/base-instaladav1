# Diagnóstico de UI — Gestão Base Instalada (Techub)

## 1. Cabeçalho

| Item | Valor |
|---|---|
| Skills | `ui-audit` (somente **Fase 1 — DIAGNOSE**), `ui-ux-pro-max` (base de conhecimento, só leitura), `frontend-design` (direção visual da seção 5) |
| Data | 25/11/2026 |
| Projeto | `gestao-base-instalada-auth` — frontend `frontend/src` |
| Stack detectada | SPA React 19 + Vite 6 + TypeScript + TailwindCSS 3.4.19 + react-router-dom 6 + lucide-react; sem biblioteca de componentes (tudo em classes utilitárias) |
| Escopo | 45 arquivos `.tsx` de `pages/`, `components/` e `layouts/` (sem testes), `index.css`, `tailwind.config.js`, `index.html`, hooks e utils relacionados; 21 telas × 2 viewports + 12 estados capturados em `Avaliacao/evidencias/` |
| Método | (1) leitura direta dos arquivos-base (layout, CSS, tokens, componentes compartilhados) e leitura por trechos das páginas grandes; (2) varredura automatizada de padrões JSX/Tailwind (contagens citadas abaixo); (3) inspeção visual das capturas PNG e leitura das árvores de acessibilidade `.aria.txt`; (4) cálculo de contraste WCAG 2.x (luminância relativa, com mistura de alfa) para os pares de cor reais; (5) checagem contra o checklist P1–P10 de `ui-ux-pro-max/references/quick-reference.md` e buscas no buscador local. |
| Escala de severidade | 0 = não é problema · 1 = cosmético · 2 = menor · 3 = grave · 4 = catastrófico (bloqueia tarefa) |
| Prioridade | P1 Acessibilidade · P2 Toque/Interação · P3 Performance · P4 Estilo · P5 Layout/Responsivo · P6 Tipografia/Cor · P7 Animação · P8 Formulários/Feedback · P9 Navegação · P10 Gráficos/Dados |

**Limitações**

- Sem navegador nesta etapa: foco, ordem de Tab e leitores de tela foram inferidos do código e das árvores `.aria.txt`, não testados ao vivo.
- As capturas foram feitas com Playwright; os campos `type="date"` aparecem como `dd/mm/yyyy` (locale do navegador da captura). O formato real no navegador pt-BR está **pendente de validação**.
- Estados que não registraram o que o nome indica: `estados/04-ativos-detalhe.png` mostra a lista, sem o detalhe aberto; `estados/09-contratos-novo.png` registrou o clique em "Favoritar", não o formulário de novo contrato; `desktop/settings-ldap.png` usou `/settings/ldap`, mas a rota real é `/settings/auth`. A tela de Autenticação AD não foi avaliada visualmente.
- A requisição `POST /api/v1/favorites/toggle` foi bloqueada durante a captura (ver `estados/resumo-estados.json`). Isso revelou o achado UIA-17.
- O bundle citado em UIA-23 vem de `frontend/dist` (build de 19/11) e pode estar desatualizado.
- O contraste foi calculado com os hex da paleta padrão do Tailwind 3 e os tokens do projeto. Não houve medição em pixel.
- As telas contêm dados de teste. Nomes e e-mails de usuários não foram reproduzidos neste relatório.
- `ui-ux-pro-max --design-system` foi executado duas vezes ("enterprise admin dashboard data table" e "internal back-office admin panel", `--density 8`) e retornou nas duas um resultado fora do contexto: estilo Glassmorphism escuro, padrão de landing page, fonte Fira. Pelo Query Contract da skill, o resultado foi **descartado** e não houve correspondência verificada de design system. As recomendações da seção 5 vêm de `frontend-design` + identidade Techub + regras P1–P10. As buscas por domínio (`--domain ux`, `--stack react`) retornaram resultados válidos e estão citadas nos achados.

**Pontos positivos já existentes (preservar):** `lang="pt-BR"` e viewport correta, sem bloquear zoom (`frontend/index.html:2,9`); ícones SVG consistentes (lucide), sem emoji como ícone; componentes-base `AppModal`/`AppDrawer`/`ConfirmDialog` com `role="dialog"`/`alertdialog`, `aria-modal` e Esc (`frontend/src/components/AppModal.tsx:60-63`); skeletons de carregamento amplamente usados (104 usos); `prefers-reduced-motion` parcialmente tratado (`frontend/src/index.css:97-101`); formatação monetária pt-BR (`frontend/src/components/MoneyValue.tsx:15`); início de centralização de status (`frontend/src/utils/cicloStatusHelpers.ts`); mensagens de login que não vazam SQL ou detalhes de infraestrutura (`frontend/src/pages/Login.tsx:69-77`).

---

## 2. Tabela de achados

Contagem: **Sev 4: 1 · Sev 3: 8 · Sev 2: 12 · Sev 1: 5 — total 26**

| ID | Título | Sev. | Prior. | Tela(s) | Evidência | Classificação | Impacto no usuário | Recomendação |
|---|---|---|---|---|---|---|---|---|
| UIA-01 | Shell não responsivo: sidebar fixa ocupa ~50% da tela no celular, conteúdo cortado e seletor de BU inacessível | 4 | P5 | Todas as autenticadas (mobile) | `frontend/src/layouts/AuthenticatedLayout.tsx:145,184,457-508`; `frontend/src/pages/BaseInstalada.tsx:1045,1064`; `evidencias/mobile/home.png`, `evidencias/mobile/ativos.png`, `evidencias/mobile/base-instalada-geral.png`, `evidencias/mobile/settings-users.png` | Confirmado no código e na tela | No celular, quem usa não troca de BU, não alcança "Novo" e lê tabelas em ~180 px | AppShell com drawer off-canvas abaixo de 1024px, rail recolhido em 1024–1279 e header que quebra linha (detalhe abaixo) |
| UIA-02 | Campos sem rótulo programático: `<label>` nunca associado ao campo; nome acessível vem do placeholder ou não existe | 3 | P1 | Todos os formulários e filtros | 229 `<label>` e 0 `htmlFor`; 185 `<input>`, 51 `<select>` e 22 `<textarea>` sem `id`/`aria-label`; `frontend/src/pages/Ativos.tsx:535-540`; `frontend/src/pages/Login.tsx:139-150`; `evidencias/estados/05-ativos-novo.aria.txt` ("text: Descrição *" separado de "textbox Descrição do ativo"); combobox sem nome em 16 de 21 telas (`evidencias/desktop/*.aria.txt`) | Confirmado no código e na tela | Leitor de tela anuncia "caixa de combinação" sem dizer qual; clicar no rótulo não foca o campo | Componente `Field` com `useId` → `htmlFor`/`id`, `aria-describedby` e `aria-required` |
| UIA-03 | Contraste insuficiente em textos, badges, botões e limites de controles | 3 | P1 | Todas | Branco sobre `#168a42` = **4,42:1** (`frontend/tailwind.config.js:15`); `text-slate-400` 2,56:1 (229 usos, ex. `frontend/src/pages/Dashboard.tsx:104`); "Recolher" `text-white/30` 2,54:1 (`AuthenticatedLayout.tsx:412`); login do usuário `text-white/40` 3,39:1 (`:440`); badge de papel `text-primary` sobre `primary/10` 3,89:1 (`:463`); "Favoritado" âmbar 2,07:1 (`frontend/src/components/FavoritePageButton.tsx:66`); confirmação "warning" branco sobre `amber-500` 2,15:1 (`frontend/src/components/ConfirmDialog.tsx:15`); erro `text-red-500` 3,76:1 (`Ativos.tsx:407`); placeholder de login `slate-300` 1,48:1 (`Login.tsx:149`); foco na sidebar 2,89:1 (`frontend/src/index.css:186`); borda de input `#e2e8f0` 1,23:1 | Confirmado no código e na tela | Metadados, KPIs, datas e botões ficam ilegíveis para baixa visão e em monitores ruins, sobretudo com texto de 9–10,5 px | Tokens `brand-600 #137a3a` (5,42:1) para texto e botão sobre branco; neutro de texto mínimo `#64748b`; borda de controle ≥3:1 (`#8592a5`) |
| UIA-04 | Diálogos sem gestão de foco e 8 overlays ad hoc fora do componente-base | 3 | P1 | Formulários, confirmações, Configurações, Webhooks | Base sem foco inicial, sem trap e sem devolver foco: `frontend/src/components/AppModal.tsx:38-54`, `frontend/src/components/AppDrawer.tsx:34-49`; overlays próprios sem `role="dialog"`: `frontend/src/pages/Settings.tsx:1040,1549,1632,1915`, `frontend/src/pages/WebhooksEventos.tsx:1122`, `frontend/src/components/SearchableMultiSelect.tsx:107`, `frontend/src/components/StatusTransitionModal.tsx:52`, `AuthenticatedLayout.tsx:147`; `window.confirm` em `Settings.tsx:307`, `WebhooksEventos.tsx:331,343`, `frontend/src/components/UserAccessDrawer.tsx:397` | Confirmado no código | Teclado e leitor de tela "vazam" para trás do modal; ao fechar, o foco volta ao topo da página | Um único `Dialog`/`Drawer` com trap, foco inicial, retorno ao gatilho, `inert` no fundo e ids via `useId`; substituir `window.confirm` por `ConfirmDialog` |
| UIA-05 | Controles customizados sem semântica nem teclado (botão dentro de botão, abas, disclosures, chips, linha clicável) | 3 | P1 | Filtros, Base Instalada, Webhooks, Papéis, Integrações | `span role="button"` dentro de `<button>` e não focável: `frontend/src/components/SearchableSelect.tsx:121-128`, `frontend/src/components/AsyncSelect.tsx:122`, `SearchableMultiSelect.tsx:91`; `AsyncSelect` sem `aria-expanded`/listbox (`AsyncSelect.tsx:111-118,151`); `<tr onClick>` sem teclado (`frontend/src/pages/IntegracoesEscopo.tsx:297`); 0 `role="tab"` (`BaseInstalada.tsx:1436-1450`, `Settings.tsx:1384`); grupos do menu e "Filtros avançados" sem `aria-expanded` (`AuthenticatedLayout.tsx:243-259,328-344`, `BaseInstalada.tsx:1167`); chips sem `aria-pressed` (`BaseInstalada.tsx:1142,1153`); `evidencias/desktop/webhooks-eventos.aria.txt` (nenhuma aba exposta) | Confirmado no código e na tela | Não dá para limpar um filtro, abrir uma importação nem saber a aba ativa pelo teclado | Padrões WAI-ARIA: Combobox, Tabs e Disclosure; linha → botão ou link na primeira célula |
| UIA-06 | Alvos de clique/toque abaixo de 24×24 px e colados (3 px) | 3 | P2 | Tabelas, modais, chips, header | Ações de linha ≈19,5 px com `gap-1` de 3 px (`Ativos.tsx:462-489`); fechar modal/drawer ≈21 px (`AppModal.tsx:89`, `AppDrawer.tsx:84`); chips ≈18 px (`BaseInstalada.tsx:1142-1158`); limpar do select ≈13,5 px (`SearchableSelect.tsx:121-128`); fechar toast ≈13,5 px (`frontend/src/components/ui/Toast.tsx:67-73`); sair ≈21 px (`AuthenticatedLayout.tsx:444-450`); `evidencias/desktop/ativos.png` | Confirmado no código e na tela | Cliques errados entre "Editar" e "Inativar"; no celular os alvos ficam quase impossíveis | `IconButton` com área mínima de 32 px no desktop e 44 px no touch, espaçamento ≥8 px; ações raras em menu "Mais ações" (termo novo — validar com o PO) |
| UIA-07 | Escala tipográfica minúscula: raiz 75% (12 px) faz o corpo ficar com 9–10,5 px e a hierarquia se inverte | 3 | P5/P6 | Todas | `frontend/src/index.css:10` (`font-size: 75%`); `text-xs` = 9 px (769 usos); `text-[10px]` (360), `text-[11px]` (57), `text-[9px]` (28); `text-sm` = 10,5 px é o corpo e os inputs; `text-[11px]` (11 px) > `text-sm` (10,5 px); inputs <16 px no mobile; `evidencias/desktop/base-instalada-geral.png`, `evidencias/desktop/webhooks-eventos.png` | Confirmado no código e na tela | Fadiga de leitura, erros de digitação em códigos e seriais; o iOS dá zoom ao focar campos | Decisão do DS "base 75%": validar com Design/PO. Proposta de transição em DS-02 (texto mínimo de 12 px sem migrar classes) |
| UIA-08 | Validação só no topo, um erro por vez, sem marcar o campo nem avisar o leitor de tela | 3 | P8 | Novo ativo, novo ciclo e demais formulários | `Ativos.tsx:235-236` (retorna no primeiro erro); 0 `aria-invalid`, 1 `aria-describedby`, 0 `role="alert"`; `evidencias/estados/06-ativos-novo-validacao-vazia.png` (só "Descrição é obrigatória.", "Modelo *" sem aviso); `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.png` | Confirmado no código e na tela | Ciclos de tentativa e erro em formulários longos (novo ciclo com dados de NF) | Validar tudo no envio; erro abaixo do campo; resumo focável com links (busca ux "error summary validation") |
| UIA-09 | Toasts: erros do drawer ficam escondidos atrás do overlay, sem `aria-live`, e somem em 4 s | 3 | P8 | Configurações > Usuários (Gerenciar conta) e todas com toast | Toast em `z-50` (`Settings.tsx:897`) × drawer em `z-[1000]` (`AppDrawer.tsx:55`); erros de validação do drawer enviados ao toast (`UserAccessDrawer.tsx:284,291,325`); toast sem `role`/`aria-live` (`Toast.tsx:54-61`) e com auto-fechamento de 4 s mesmo para erro (`Toast.tsx:15,22-25`); mais de 10 containers de toast por página (ex. `Ativos.tsx:312`, `CadastrosAuxiliares.tsx:804` no canto inferior) | Inferência fundamentada | A pessoa clica em "Salvar Dados", nada parece acontecer e o erro some sem ser visto | `Toaster` global acima de modais (z-toast), `role="status"`/`alert`; erro persiste até ser fechado; erros de formulário inline no drawer |
| UIA-10 | Navegação sem semântica de link e com orientação fraca (item ativo some, h1 genérico, título da aba fixo) | 2 | P9/P1 | Todas | Itens como `<button onClick={navigate}>` (`AuthenticatedLayout.tsx:203-206`), sem `href` e sem `aria-current`; grupo "Configurações" só abre e destaca com `/settings` (`:91,332`), então não destaca em `/eventos-dominio`, `/webhooks`, `/aprovacoes`; h1 "Administração do Sistema" em todas as páginas (`:459-461`), 2 h1 em 15 telas e nenhum título próprio nas telas de Configurações; 0 `document.title`; sem skip link; `evidencias/desktop/eventos-dominio.png`, `evidencias/desktop/aprovacoes-usuarios.png` | Confirmado no código e na tela | Não dá para abrir em nova aba; a pessoa perde a noção de onde está; todas as abas do navegador têm o mesmo nome | `NavLink` (`<a>`) com `aria-current`; mapa rota→grupo; header com breadcrumb no lugar do h1 duplicado; `PageHeader` define `document.title` |
| UIA-11 | Estado da Base Instalada fora da URL (ativo selecionado, aba, filtros) | 2 | P9 | Base Instalada geral/projeto, Webhooks | `BaseInstalada.tsx:417,1257,1440` (só `useState`); `WebhooksEventos.tsx:186`; páginas que leem a URL usam apenas `?action=new` (`Ativos.tsx:177`) | Confirmado no código | Voltar ou recarregar perde filtros e seleção; não dá para compartilhar o link de um ativo ou de uma aba | Sincronizar `?ativo=&aba=&status=` via `useSearchParams` |
| UIA-12 | Componentes duplicados e fragmentados (botões, inputs, cabeçalhos, drawer × modal, paginação, z-index) | 2 | P4 | Todas | 18 combinações de botão primário em 60 ocorrências; 25 de input em 219; 7 estilos de h1; drawer para criar Ativo/Cliente/Localidade × modal para Contrato/Projeto/Cadastros; paginação própria em `Settings.tsx:1017,1900`; select nativo ao lado de `SearchableSelect` no mesmo formulário (`evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.png`, `evidencias/desktop/ativos.png`) | Confirmado no código e na tela | A interface parece "colcha de retalhos"; cada tela exige reaprendizado; custo alto de manutenção | Biblioteca interna (seção 5) e regra de uso (drawer = criar/editar entidade; modal = confirmação/ação curta) |
| UIA-13 | Status exibidos como enum cru e cores divergentes entre módulos | 2 | P4/P6 | Ativos, Dashboard, Base Instalada, Auditoria, Eventos, Webhooks | `{item.status}` cru (`Ativos.tsx:455`) e opções cruas (`:366`); "ATIVO/ENCERRADO" em filtro (`BaseInstalada.tsx:1178`); ENCERRADO azul em `Contratos.tsx:66` × cinza em `cicloStatusHelpers.ts:28`; PENDENTE `yellow-800` em `AtivoDossie.tsx:87` × `amber-700` no helper; ao menos 11 mapas locais de status; "SUCCESS/ERROR/RECORDED/Retries/Health"; `evidencias/desktop/ativos.png` × `evidencias/desktop/base-instalada-geral.png` | Confirmado no código e na tela | "ATIVO" e "Ativo" com cores diferentes para o mesmo conceito; códigos técnicos em inglês | Registro único de status (rótulo pt-BR + tom + ponto) e `StatusBadge`; traduções novas: validar com o PO |
| UIA-14 | Largura e overflow no desktop: container de 960 px, calha vazia, filtros estourando, cabeçalho da matriz cortado | 2 | P5 | Ativos, Base Instalada, Contratos, Papéis | `max-w-7xl` = 960 px com base de 12 px (`AuthenticatedLayout.tsx:512`); `-m-6` + `calc(100vh - 4rem)` (`BaseInstalada.tsx:1045`); cabeçalho `overflow-hidden` + `min-w-[680px]` fora do scroll do corpo (`Settings.tsx:1408-1418`); `evidencias/desktop/ativos.png` (linhas de 3 linhas com espaço livre), `evidencias/desktop/base-instalada-geral.png` (calha de ~120 px), `evidencias/estados/09-contratos-novo.png` (datas passam da tabela), `evidencias/desktop/settings-roles.png` ("EXCLU" cortado) | Confirmado no código e na tela | Tabelas mais altas que o necessário; coluna "Excluir" da matriz de permissões ambígua | Container fluido para telas de dados (até 1440) e 960 só para formulários; cabeçalho da matriz dentro do mesmo scroll |
| UIA-15 | Datas em ISO cru e formatação duplicada | 2 | P6 | Detalhe do ativo, Contratos, Auditoria | `.substring(0,10)` em `BaseInstalada.tsx:1420,1544,1545,1656,1704,2362`, `BaseInstaladaProjeto.tsx:1150,1294,1295,1402,1444`, `Contratos.tsx:411`; `toLocaleString()` sem locale (`Settings.tsx:1871,1963`); cerca de 10 `formatDate` locais; `evidencias/estados/01-base-instalada-detalhe-ativo.png` ("2026-06-15"), `evidencias/estados/09-contratos-novo.png` | Confirmado no código e na tela | Leitura errada de datas de início, fim e NF | `utils/format.ts` único (`dd/mm/aaaa`, `Intl` pt-BR) |
| UIA-16 | Estados de erro, vazio e rota inválida sem caminho de recuperação | 2 | P8 | Listas, Base Instalada, Configurações | Erro em texto vermelho sem "Tentar novamente" (`Ativos.tsx:407`, `Clientes.tsx:360`, `Contratos.tsx:379`, `Projetos.tsx:373`, `BaseInstalada.tsx:1237`, `BaseInstaladaProjeto.tsx:964`); vazio sem "Limpar filtros" (`Ativos.tsx:409`, `BaseInstalada.tsx:1243-1244`); painel direito diz "Selecione um ativo" sem resultados (`evidencias/estados/10-busca-sem-resultado.png`); aba desconhecida = card em branco (`Settings.tsx:28`, `evidencias/desktop/settings-ldap.png`) | Confirmado no código e na tela | Beco sem saída; a pessoa precisa recarregar ou adivinhar | `EmptyState`/`ErrorState` com ação; aba inválida → mensagem e link para a padrão |
| UIA-17 | Favoritar mostra sucesso quando a requisição falha | 2 | P8 | Cabeçalhos com "Favoritar" | `frontend/src/hooks/useFavorites.ts:52-53` (erro → `false`) + `FavoritePageButton.tsx:52` (`ok: true`, "Removido dos favoritos."); `evidencias/estados/09-contratos-novo.png` com POST bloqueado | Confirmado no código e na tela | Feedback falso corrói a confiança na interface | Diferenciar erro de sucesso; usar o Toaster global |
| UIA-18 | "Gerenciar conta" com três botões de salvar e sem aviso de alterações não salvas | 2 | P8/P4 | Configurações > Usuários | `UserAccessDrawer.tsx:450,482,531` ("Salvar Acessos/Dados/Status"); "Fechar" sem guarda; `window.confirm` para excluir (`:397`); `evidencias/estados/07-settings-users-acesso.png` | Confirmado no código e na tela | Alterações perdidas ao salvar só uma seção e fechar | Um salvar por drawer (ou indicador "alterado" por seção) + confirmação ao fechar com alterações; validar fluxo com o PO |
| UIA-19 | Ação destrutiva com rótulos incoerentes ("Inativar", ícone de lixeira, toast "baixado", "Confirmar ação") | 2 | P8 | Ativos (padrão repetido em cadastros) | `Ativos.tsx:283,320,484-488`; `evidencias/desktop/ativos.png` | Confirmado no código | Dúvida se o ativo será inativado, baixado ou excluído (status distintos INATIVO/BAIXADO) | Mesmo verbo em botão, diálogo e toast; ícone coerente; terminologia: **validar com o PO** |
| UIA-20 | Login: sem autocomplete, sem mostrar senha, sem h1, imagem decorativa anunciada, ordem de Tab invertida | 2 | P1/P8 | Login | `Login.tsx:89-92` (alt "Plano de Fundo"), `:111` (h2), `:123-128` (erro sem `role="alert"`), `:142-172` (sem `autoComplete`), `:160` (link antes do campo senha), `:178` (`focus:outline-none` + anel a 20%); `evidencias/desktop/login.png`, `evidencias/mobile/login.png` | Confirmado no código e na tela | Gerenciador de senhas não preenche; foco fraco no botão Entrar | `autoComplete="username"`/`"current-password"`, alternar visibilidade da senha, `alt=""`, h1, link após o campo |
| UIA-21 | Sessão expira por inatividade sem aviso prévio | 2 | P8 | Todas | `frontend/src/hooks/useSessionTimeout.ts:62-70` (chama `onExpire` direto) | Confirmado no código | Perda do formulário em edição (ex. novo ciclo com XML da NF) | Aviso 60 s antes com "Continuar conectado", mantendo a regra de tempo (validar com o PO) |
| UIA-22 | `prefers-reduced-motion` incompleto e animação de largura | 1 | P7 | Drawers, modais, KPIs, sidebar | `index.css:97-101` não cobre `.animate-slide-in-right`, `.animate-modal-in` e `.card-lift` (`:53-68,110-113`); `transition-all` na largura da sidebar (`AuthenticatedLayout.tsx:184`) | Confirmado no código | Desconforto para quem tem sensibilidade a movimento | Tokens de movimento + bloco global de reduced-motion; animar `transform`, não `width` |
| UIA-23 | Sem code-splitting; fundo do login em PNG de 875 KB; fontes via `@import` | 1 | P3 | Login e primeira carga | `frontend/src/App.tsx:4-27` (importa 23 páginas estaticamente); `frontend/dist/assets/index-BK_e8Obh.js` 933 KB; `Fundopagelogin-*.png` 875 KB; `index.css:1-2` | Confirmado no código | Primeira carga mais lenta em VPN ou 4G | `React.lazy` por rota; WebP/AVIF; `<link preconnect>` + fontes no `index.html` |
| UIA-24 | Cor semântica usada como decoração (KPI vermelho neutro, hover em card não clicável, barras de baixo contraste) | 1 | P10/P4 | Dashboard | `Dashboard.tsx:424` (Saldo Residual em `rose`), `:99` (`card-lift` em card estático), `:151` (barra `primary/40` sobre `slate-100` = 1,57:1); `evidencias/desktop/dashboard.png` | Confirmado no código e na tela | Vermelho sugere alerta onde não há; o card parece clicável sem ser | KPI como "leitura" neutra; vermelho só para risco; barras ≥3:1 |
| UIA-25 | Sidebar recolhida: marca vira "T" e rótulos só em `title` | 1 | P9 | Todas (modo recolhido) | `AuthenticatedLayout.tsx:193,203`; `evidencias/estados/11-sidebar-recolhida.aria.txt`, `evidencias/estados/12-teclado-foco-tab.png` | Confirmado no código e na tela | Ícones ambíguos; tooltip nativo não aparece no foco nem no toque | Marca reduzida (barra·ponto·barra) e tooltip acessível no foco |
| UIA-26 | Microcopy: CTA genérico, plural errado, acentos faltando, PT/EN misturado, caixa-alta em excesso | 1 | P6 | Várias | "Novo" × "Nova Localidade"/"Novo Usuário"; "1 itens" (`Dashboard.tsx:131`); "Modulo / Funcao" (`Settings.tsx:1410`); "Health/Retries/Source system"; 169 linhas com `uppercase` + `tracking`; `evidencias/desktop/dashboard.png`, `evidencias/desktop/settings-roles.png` | Confirmado no código e na tela | Ruído e aparência de produto inacabado | Guia de escrita: verbo + objeto, sentence case, pluralização; traduções: validar com o PO |

### 2.1 Detalhamento — Severidade 4

#### UIA-01 — Shell não responsivo (Sev 4 · P5)
- **O que acontece:** `<aside>` tem largura fixa `w-64`/`w-16` (`AuthenticatedLayout.tsx:184`) sem nenhum breakpoint. O wrapper raiz é `flex h-screen ... overflow-hidden` (`:145`), então tudo que ultrapassa a largura é **cortado**, sem rolagem horizontal. O header (`:457-508`) é `justify-between` sem quebra de linha, e o botão de BU sai da tela. Em 390 px, a sidebar ocupa 192 px (≈49%) e sobram ~198 px para o conteúdo.
- **Na tela:** `evidencias/mobile/home.png` (ações rápidas "Da…", "Ba…", título cortado, BU invisível); `evidencias/mobile/ativos.png` (tabela comprimida, descrição quebrando palavra a palavra, botão "+ Novo" no limite); `evidencias/mobile/base-instalada-geral.png` (painel `w-80` = 240 px, `BaseInstalada.tsx:1064`, maior que o espaço disponível; o "+ Novo" fica cortado); `evidencias/mobile/settings-users.png` (paginação e ações fora da área visível).
- **Agravantes:** `h-screen` (100vh) e `calc(100vh - 4rem)` (`BaseInstalada.tsx:1045`) sofrem com a barra de endereço móvel (regra `viewport-units`). O estado recolhido é salvo no `localStorage` e não varia por dispositivo.
- **Por que é 4:** o brief diz que o sistema é acessado no mobile, e no celular a troca de BU (contexto obrigatório de todos os dados) fica inalcançável.
- **Recomendação:** AppShell em três faixas: ≥1280 sidebar expandida; 1024–1279 rail de 64 px com tooltip acessível; <1024 drawer off-canvas acionado por botão "Menu" no header (`aria-expanded`, trap, Esc, backdrop). Header com duas linhas no mobile (marca + menu | contexto/BU). A lista mestre-detalhe da Base Instalada vira lista em tela cheia com o detalhe em rota ou drawer de tela cheia. Usar `min-h-dvh` e `100dvh`.

### 2.2 Detalhamento — Severidade 3

#### UIA-02 — Rótulos não associados (Sev 3 · P1 `form-labels`, P8 `input-labels`)
- **Código:** padrão repetido em todo o projeto: `<label className="block text-xs ...">Descrição *</label>` seguido de `<input placeholder="Descrição do ativo" .../>` (`Ativos.tsx:535-540`), sem `htmlFor`/`id`. A varredura encontrou **0 `htmlFor`** para 229 `<label>`, e nenhum dos 258 campos tem `id`, `aria-label` ou `aria-labelledby`. O asterisco não vem acompanhado de `aria-required` (0 ocorrências). `SearchableSelect` (53 usos) não aceita `id` nem `aria-labelledby`.
- **Tela/árvore:** `evidencias/estados/05-ativos-novo.aria.txt` mostra `text: Descrição *` como texto solto e o campo nomeado pelo placeholder. Os filtros de status de 16 telas aparecem como `combobox` **sem nome**. `evidencias/desktop/dashboard.aria.txt` e `evidencias/desktop/integracoes-escopo.aria.txt` têm `textbox` de data sem nome, embora o rótulo visível "Data início (de)" exista.
- **ui-ux-pro-max:** `--stack react "form accessibility labels errors"` → "Label form controls — htmlFor matching input id — Severity High"; `--domain ux "form labels placeholder"` → "Inputs must have associated labels".
- **Recomendação:** componente `Field` (`label`, `hint`, `error`, `required`) que gera o id com `useId()`, injeta `id`, `aria-describedby`, `aria-invalid` e `aria-required` no filho e expõe `labelId` para `Combobox`. Filtros sem rótulo visível recebem `aria-label` ("Filtrar por status").

#### UIA-03 — Contraste (Sev 3 · P1 `color-contrast`, `color-accessible-pairs`)
Medições (WCAG 2.x):

| Par | Razão | Uso | Exigido |
|---|---|---|---|
| Branco sobre `#168a42` (primário) | 4,42 | Todos os botões primários (texto de 9–10,5 px) | 4,5 |
| `#168a42` sobre branco | 4,42 | Links, "Gerenciar", abas ativas | 4,5 |
| `#168a42` sobre `primary/10` | 3,89 | Badge de papel no header, chips selecionados | 4,5 |
| `slate-400 #94a3b8` sobre branco | 2,56 | 229 usos (rótulos de KPI, datas, metadados) | 4,5 |
| `text-white/30` sobre sidebar | 2,54 | "Recolher" | 4,5 |
| `text-white/40` sobre sidebar | 3,39 | Login do usuário | 4,5 |
| Foco `#168a42` sobre sidebar `#1a3829` | 2,89 | Anel de foco no menu | 3,0 (não texto) |
| `amber-500` sobre `amber-50` | 2,07 | "Favoritado" | 4,5 |
| Branco sobre `amber-500` | 2,15 | `ConfirmDialog` warning | 4,5 |
| Branco sobre `red-500` | 3,76 | `ConfirmDialog` danger | 4,5 |
| `red-500` sobre branco | 3,76 | Mensagens de erro de lista | 4,5 |
| `slate-300` sobre branco | 1,48 | Placeholder do login | ≈4,5 (placeholder serve de exemplo) |
| Borda `#e2e8f0` / `#e5e7eb` | 1,23 | Limite de inputs e selects | 3,0 (1.4.11) |
| `primary/40` sobre `slate-100` | 1,57 | Barras do dashboard | 3,0 |

- **Agravante:** quase todo o texto tem 9–10,5 px (UIA-07), então nunca se aplica a exceção de "texto grande" (3:1).
- **Recomendação:** manter `#168a42` como cor de marca (logo, superfícies grandes, ícones) e introduzir `brand-600 #137a3a` (5,42:1 com branco, mesma matiz) para texto verde e fundo de botão primário, com hover `brand-700 #0f6b34` (6,62:1). Neutro de texto com piso em `#64748b` (4,76:1). Na sidebar, texto ≥ `white/65` (6,36:1) e anel de foco com o verde do logo `#00D83A` (6,63:1). Borda de controle `#8592a5` (3,16:1). Tons semânticos na seção 5.

#### UIA-04 — Gestão de foco em diálogos e overlays ad hoc (Sev 3 · P1 `dialog-focus`, `escape-routes`)
- `AppModal`/`AppDrawer` tratam Esc e travam o scroll, mas não fazem `focus()` na abertura, não prendem Tab e não devolvem o foco ao gatilho (`AppModal.tsx:38-54`, `AppDrawer.tsx:34-49`; só 2 chamadas `.focus()` em todo o frontend). Os ids fixos `app-modal-title`/`app-drawer-title` se duplicam quando há modais aninhados.
- Oito overlays próprios repetem o padrão com overlays diferentes (`bg-black/30`, `bg-black/40`, `bg-[#111827]/40`, `bg-slate-950/40`), z-index diferentes (`z-40`, `z-50`, `z-[1000]`) e, em geral, sem `role`, sem Esc e sem nome no botão fechar (`SearchableMultiSelect.tsx:115`, `StatusTransitionModal.tsx:59`). O modal obrigatório de BU (`AuthenticatedLayout.tsx:147`) também não tem `role="dialog"`.
- `SearchableMultiSelect` dentro de `AppDrawer` (`WebhooksEventos.tsx:837`): o painel mantém `transform` por causa de `animation-fill-mode: forwards` (`AppDrawer.tsx:70`, `index.css:53-58`), o que torna o painel o bloco de contenção do `fixed inset-0` interno. O overlay pode ficar confinado ao drawer (**pendente de validação**).
- `window.confirm` (4 ocorrências) quebra a identidade visual e não segue o padrão `ConfirmDialog`, já usado em 10 lugares.
- **ui-ux-pro-max:** `--domain ux "modal dialog focus trap"` → "Move focus into the dialog… trap Tab… return focus to its opener — Severity High".

#### UIA-05 — Controles customizados sem semântica (Sev 3 · P1 `keyboard-nav`, `aria-labels`)
- **Botão aninhado:** o "Limpar" do select é `<span role="button" onClick>` **dentro** do `<button>` gatilho, sem `tabIndex` nem teclado (`SearchableSelect.tsx:121-128`, `AsyncSelect.tsx:122`, `SearchableMultiSelect.tsx:91`). Elementos interativos aninhados são HTML inválido e ficam inalcançáveis pelo teclado.
- **Combobox:** `SearchableSelect` tem `aria-haspopup`/`aria-expanded`, mas a busca interna não tem nome (`:141-149`) nem usa `aria-activedescendant`. `AsyncSelect` não tem nenhuma das duas propriedades, nem `role="listbox"`/`option` ou navegação por setas (`AsyncSelect.tsx:111-170`).
- **Abas:** 0 `role="tablist"`/`tab` e 1 `aria-selected` no projeto inteiro. As abas do detalhe do ativo (`BaseInstalada.tsx:1436-1450`), de Papéis (`Settings.tsx:1384`) e de Webhooks não são anunciadas como abas.
- **Disclosure:** grupos "Cadastros"/"Configurações" e "Filtros avançados" sem `aria-expanded`/`aria-controls`.
- **Chips de status:** o estado selecionado é só cor (`bg-primary`), sem `aria-pressed` (`BaseInstalada.tsx:1142,1153`), o que também falha `color-not-only`.
- **Linha clicável:** em `IntegracoesEscopo.tsx:297` a única forma de abrir o detalhe é clicar com o mouse; o chevron é decorativo (`:330`).
- **Checkbox oculto:** em `SearchableMultiSelect.tsx:158` (`sr-only`) o foco cai num elemento invisível e não aparece no quadrado visual.

#### UIA-06 — Alvos pequenos (Sev 3 · P2 `touch-target-size`, P1 `web-target-size`)
Com a raiz em 12 px, `p-1.5` = 4,5 px e `w-3.5` = 10,5 px, o que dá ícones clicáveis de ≈19,5 px. Medidas estimadas pelo código:

| Controle | Altura/área | Evidência |
|---|---|---|
| Ações de linha (dossiê, editar, inativar) | ≈19,5 px, gap de 3 px | `Ativos.tsx:462-489` |
| Fechar modal/drawer | ≈21 px | `AppModal.tsx:89`, `AppDrawer.tsx:84` |
| Chips de status | ≈18 px | `BaseInstalada.tsx:1142-1158` |
| Limpar seleção do select | ≈13,5 px | `SearchableSelect.tsx:121-128` |
| Fechar toast | ≈13,5 px | `Toast.tsx:67-73` |
| Sair (logout) | ≈21 px | `AuthenticatedLayout.tsx:444-450` |
| Botão primário "Novo" | ≈27 px | `Ativos.tsx:336-344` |
| Inputs | ≈32 px | padrão `px-3 py-2.5 text-sm` (86 ocorrências) |

Os seis primeiros ficam abaixo de 24×24 (WCAG 2.5.8 AA) sem espaçamento compensatório. Nada atinge 44 px (touch).

#### UIA-07 — Escala tipográfica (Sev 3 · P5 `readable-font-size`, P6 `font-scale`)
- `html { font-size: 75% }` (`index.css:10`) reduz todas as utilidades em rem. Mapa efetivo: `text-xs` 9 px · `text-sm` 10,5 px · `text-base` 12 px · `text-lg` 13,5 px · `text-xl` 15 px.
- Os 445 tamanhos arbitrários em px **não** escalam (`text-[10px]` = 10 px > `text-xs` = 9 px; `text-[11px]` = 11 px > `text-sm` = 10,5 px). A hierarquia se inverte: um rótulo "secundário" fica maior que o texto de corpo.
- O espaçamento passa a usar uma grade de **3 px** (`p-1` = 3 px, `p-4` = 12 px), não a de 4/8 px (regra `spacing-scale`).
- Em `evidencias/desktop/webhooks-eventos.png` e `evidencias/desktop/base-instalada-geral.png`, nomes de ativo, códigos e URLs ficam com ~9 px.
- **ui-ux-pro-max:** `--domain ux "readable font size body text"` → "Minimum 16px body text on mobile… Don't: text-xs for body text — Severity High".
- **Observação:** a memória do projeto registra "base 75%" como decisão do Design System Techub. A recomendação mantém a densidade visual, mas eleva o piso de leitura (DS-02). **Validar com Design/PO.**

#### UIA-08 — Validação de formulário (Sev 3 · P8 `error-placement`, `error-summary`, `focus-management`, `aria-live-errors`)
- `handleSave` interrompe no primeiro erro (`Ativos.tsx:235-236`) e escreve num banner no topo do drawer. Não há destaque no campo, `aria-invalid`, `aria-describedby` nem foco no erro.
- Em `evidencias/estados/06-ativos-novo-validacao-vazia.png` aparece só "Descrição é obrigatória."; "Modelo *" também está vazio e não é sinalizado. Em `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.png` o banner fica no topo de um formulário longo, com campos de NF e XML.
- **ui-ux-pro-max:** `--domain ux "error summary validation"` → "Focusable Error Summary… link each item to its invalid field; retain inline errors — Severity High". `keep-input-on-error` é atendido (valores preservados).

#### UIA-09 — Toasts (Sev 3 · P8 `toast-accessibility`, `persistent-errors`; P5 `z-index-management`)
- **Camadas:** cada página monta seu próprio container (`fixed top-4 right-4 z-50`; em `CadastrosAuxiliares.tsx:804`, `bottom-6 right-6`). `AppDrawer`/`AppModal` usam `z-[1000]`. `UserAccessDrawer` envia erros de validação ("Nome, e-mail e login são obrigatórios.", `UserAccessDrawer.tsx:325`) para o toast da página (`Settings.tsx:897`), que fica **embaixo** do painel opaco do drawer, no mesmo canto superior direito.
- **Leitor de tela:** 0 `aria-live`/`role="status"`/`role="alert"`; o toast (`Toast.tsx:54-61`) não é anunciado.
- **Tempo:** auto-fechamento fixo de 4 s (`Toast.tsx:15,22-25`) também para erros, sem pausar no hover ou no foco.
- **Classificação:** inferência fundamentada a partir de z-index e posição. Confirmar na tela disparando um erro com o drawer aberto.

---

## 3. Checklist de regras aplicáveis (ui-ux-pro-max)

| Prioridade | Regra | Situação | Evidência |
|---|---|---|---|
| P1 | `color-contrast` | Não atende | UIA-03 |
| P1 | `focus-states` | Parcial | Anel global em botões (`index.css:185-188`) e borda verde em inputs (`:37-41`) aparecem em `evidencias/estados/12-teclado-foco-tab.png`; porém botões de auth removem o outline (`Login.tsx:178`), o foco na sidebar fica em 2,89:1 e o checkbox `sr-only` não mostra foco (`SearchableMultiSelect.tsx:158`) |
| P1 | `alt-text` | Parcial | Logo com `role="img" aria-label` (`TechubLogo.tsx:42-43`); fundo decorativo anunciado (`Login.tsx:91`) |
| P1 | `aria-labels` / `icon-context` | Parcial | 14 `aria-label`; 47 botões só com `title`; fechar sem nome em `SearchableMultiSelect.tsx:115` e `StatusTransitionModal.tsx:59` |
| P1 | `keyboard-nav` | Parcial | Botões nativos OK; falhas em UIA-05; dropdown de BU não fecha com Esc nem clique fora (`AuthenticatedLayout.tsx:482-504`) |
| P1 | `form-labels` | Não atende | UIA-02 |
| P1 | `skip-links` | Não atende | Inexistente no layout |
| P1 | `heading-hierarchy` | Não atende | 2 h1 em 15 telas; Configurações sem h1 próprio; login sem h1 (`*.aria.txt`) |
| P1 | `color-not-only` | Parcial | Badges têm texto; chips selecionados e item ativo do menu dependem só de cor |
| P1 | `reduced-motion` | Parcial | UIA-22 |
| P1 | `escape-routes` / `modal-escape` | Parcial | Base com Esc e fechar; overlays ad hoc sem Esc (UIA-04) |
| P1 | `web-target-size` (24 px) | Não atende | UIA-06 |
| P1 | `dialog-focus` | Não atende | UIA-04 |
| P1 | `contextual-live-badge-updates` | Não atende | 0 regiões live (UIA-09) |
| P1 | `accessible-authentication` | Parcial | Colar é permitido; sem `autoComplete` (UIA-20) |
| P2 | `touch-target-size` (44) / `touch-spacing` (8 px) | Não atende | UIA-06 |
| P2 | `hover-vs-tap` | Parcial | Ações de ícone só nomeadas por `title` (tooltip só no hover) |
| P2 | `loading-buttons` | Parcial | "Aguarde..." no `ConfirmDialog`; "Autenticando..." e overlay no login; sem `aria-busy` (0) |
| P2 | `error-feedback` | Não atende | UIA-08 e UIA-09 |
| P2 | `cursor-pointer` | Atende | Preflight do Tailwind 3 nos botões; `cursor-pointer` na linha clicável |
| P3 | `bundle-splitting` / `lazy-loading` | Não atende | UIA-23 |
| P3 | `image-optimization` | Não atende | PNG de 875 KB no login |
| P3 | `font-loading` | Parcial | `display=swap`, mas carregado via `@import` encadeado |
| P3 | `progressive-loading` | Atende | `SkeletonTable`/`SkeletonCard` (104 usos) |
| P3 | `debounce-throttle` | Atende | `AsyncSelect` com debounce; throttle na sessão |
| P4 | `consistency` | Não atende | UIA-12 |
| P4 | `no-emoji-icons` / `icon-style-consistent` | Atende | lucide em todo o projeto (só "✓" textual em `Dashboard.tsx:459`) |
| P4 | `elevation-consistent` | Parcial | 5 sombras utilitárias + 3 arbitrárias + `.card` customizado |
| P4 | `primary-action` | Parcial | 3 primárias em "Gerenciar conta" (UIA-18) |
| P4 | `state-clarity` (disabled) | Parcial | Opacidade de disabled em 35/50/60% |
| P5 | `viewport-meta` | Atende | `index.html:9` |
| P5 | `mobile-first` / `adaptive-navigation` | Não atende | UIA-01 |
| P5 | `horizontal-scroll` | Não atende | `overflow-hidden` corta conteúdo; tabelas têm `overflow-x-auto` (18) |
| P5 | `readable-font-size` | Não atende | UIA-07 |
| P5 | `spacing-scale` | Não atende | Grade de 3 px por causa da raiz de 75% |
| P5 | `container-width` | Parcial | `max-w-7xl` = 960 px (UIA-14) |
| P5 | `z-index-management` | Não atende | `z-10`…`z-[1000]` sem escala; toast abaixo do modal |
| P5 | `viewport-units` | Parcial | `100dvh` nos overlays; `h-screen`/`100vh` no layout |
| P6 | `font-scale` / `text-styles-system` | Não atende | 3 tamanhos arbitrários + escala rem reduzida |
| P6 | `color-semantic` | Parcial | Tokens existem, mas 111 hex arbitrários, 1174 classes slate + 161 gray, 155 `green-*` em paralelo ao `primary` |
| P6 | `number-tabular` | Parcial | 2 `tabular-nums` (KPI); tabelas de seriais e valores sem |
| P6 | `truncation-strategy` | Parcial | `truncate` + `title`; rótulo de KPI cortado ("AMORTIZAÇÃO TOT…", `evidencias/desktop/dashboard.png`) |
| P6 | `weight-hierarchy` | Parcial | `font-bold` em rótulos, cabeçalhos e badges sem distinção |
| P7 | `motion-consistency` / `duration-timing` | Parcial | 150–500 ms variados, sem tokens |
| P7 | `transform-performance` | Parcial | Largura da sidebar animada; barra do toast anima `width` (`index.css:171-174`) |
| P8 | `input-labels` | Não atende | UIA-02 |
| P8 | `error-placement` / `error-summary` / `focus-management` | Não atende | UIA-08 |
| P8 | `required-indicators` | Parcial | "*" visual em parte dos campos; 0 `aria-required` |
| P8 | `empty-states` / `error-recovery` | Parcial | UIA-16 |
| P8 | `toast-accessibility` / `persistent-errors` | Não atende | UIA-09 |
| P8 | `confirmation-dialogs` | Parcial | `ConfirmDialog` (10) + `window.confirm` (4) |
| P8 | `destructive-emphasis` | Parcial | Botão vermelho separado nos drawers; rótulos incoerentes (UIA-19) |
| P8 | `autofill-support` / `password-toggle` | Não atende | 0 `autoComplete`; sem alternar senha |
| P8 | `input-type-keyboard` | Parcial | `type="email"` (6), `inputMode` (8), `type="tel"` (0) |
| P8 | `unsaved-changes-guard` / `sheet-dismiss-confirm` | Não atende | UIA-18 |
| P8 | `timeout-feedback` | Não atende | UIA-21 |
| P8 | `keep-input-on-error` | Atende | Estado do formulário mantido após erro (`Ativos.tsx:267-268`) |
| P9 | `nav-state-active` | Parcial | Destaque some fora de `/settings` (UIA-10) |
| P9 | `deep-linking` / `state-preservation` | Parcial | Rotas por entidade existem; estado da Base Instalada fora da URL (UIA-11) |
| P9 | `breadcrumb-web` | Não atende | Só "Voltar para Projetos" (`BaseInstalada.tsx:1068-1076`, texto na linha 1075) |
| P9 | `focus-on-route-change` | Não atende | Sem foco em `<main>` ao trocar de rota |
| P9 | `destructive-nav-separation` | Atende | Logout separado no rodapé da sidebar |
| P10 | `direct-labeling` / `empty-data-state` | Atende | Rótulo + valor nas barras; "Sem dados disponíveis" |
| P10 | `contrast-data` | Não atende | 1,57:1 (UIA-24) |
| P10 | `number-formatting` | Parcial | Moeda pt-BR; datas ISO (UIA-15) |

---

## 4. Inconsistências de Design System

### 4.1 Tokens e cores fora do sistema
- **Hex arbitrário em classes:** 111 ocorrências, das quais `bg-[#f9fafb]` 44, `bg-[#f8fafc]` 17, `border-[#e5e7eb]` 15, `text-[#111827]` 8, `bg-[#f3f4f6]` 8, `text-[#9ca3af]` 5. Mais 9 hex em constantes e `style` (ex. `AuthenticatedLayout.tsx:38` `SIDEBAR_BG`). Exemplos em classes: `AuthenticatedLayout.tsx:494` (`text-[#374151] hover:bg-[#f9fafb]`), `Dashboard.tsx:108,126-128`.
- **Duas escalas de neutro concorrentes:** `slate-*` (1.174 usos) × `gray-*` (161) × tokens `border`/`foreground`/`secondary` (que são valores gray). Exemplo: `border-border` (355) × `border-slate-*` (236) × `border-gray-*` (32) para a mesma função.
- **Verde da marca duplicado:** `bg/text/border-primary` (486) × `bg/text/border-green-*` (174) × `text-success` (12). Badges "Ativo" usam `green-700` sobre `green-100`, e não o token.
- **Tokens órfãos:** `warning` e `bg-muted` com 0 usos; `accent #1cca5b` (2,18:1 sobre branco) não deve virar texto.
- **Opacidade inexistente no Tailwind 3:** `bg-primary/8` (`SearchableSelect.tsx:179`, `SearchableMultiSelect.tsx:89`) não é gerada (ausente em `frontend/dist/assets/index-DO7AeFY5.css`). A opção selecionada e o chip ficam sem fundo.
- **Paleta de KPI com 9 matizes** (verde, azul, laranja, roxo, teal, âmbar, índigo, rose, slate) em `Dashboard.tsx:415-424`. O acento lateral só reconhece 4 matizes, e cards roxos ou teal recebem borda verde.

### 4.2 Tipografia e espaçamento
- **Tamanhos:** `text-[10px]` (360), `text-[11px]` (57), `text-[9px]` (28) × `text-xs` (769), `text-sm` (400), `text-base` (18).
- **Estilos de h1 (7):** `text-xl font-bold text-slate-800` (7), `text-xl font-bold text-foreground` (5), `text-lg font-semibold text-gray-900` (2), `text-xl font-bold text-[#111827]`, `text-sm font-bold` (`BaseInstalada.tsx:1081`), `text-lg font-bold leading-tight`, `font-semibold text-lg` (header).
- **Caixa-alta + tracking:** 169 linhas, com 5 trackings diferentes (`wide` 131, `wider` 63, `widest` 30, `[0.18em]` 7, `[0.24em]` 1).
- **Raio:** `lg` foi sobrescrito para `0.75rem`, igual ao `xl` padrão (`tailwind.config.js:33-36`). `rounded-lg` (518) e `rounded-xl` (101) renderizam iguais (9 px), e `rounded-2xl` (11) dá 12 px.
- **Sombras:** `shadow-sm` 108, `md` 4, `lg` 9, `xl` 2, `2xl` 3, 3 arbitrárias (`shadow-[0_24px_80px_…]`) e `.card` customizado. A classe `.card` está **definida duas vezes** (`index.css:71-76` e `:104-109`).
- **Fontes:** Unbounded só no logo (`TechubLogo.tsx:60`), embora seja carregada em 2 pesos (`index.css:2`). Inter carrega 5 pesos.

### 4.3 Componentes duplicados (contagem e exemplos)

| Padrão | Implementações | Exemplos |
|---|---|---|
| Botão primário | 18 combinações em 60 ocorrências | `px-4 py-2 text-sm font-semibold` (17) × `px-4 py-2 text-xs font-bold` (6) × `px-6 py-2.5 text-xs font-bold` (4)… |
| Input/select | 25 combinações em 219 | `px-3 py-2.5 text-sm border-slate-200` (86) × `px-3 py-2 text-xs border-border` (50) × `px-3 py-1.5 text-sm rounded-md border-[#e5e7eb]` (4) |
| Overlay/diálogo | 3 componentes-base + 8 ad hoc + `window.confirm` (4) | UIA-04 |
| Container de toast | Mais de 10 (um por página) | `Ativos.tsx:312`, `Settings.tsx:897` (`w-80`), `CadastrosAuxiliares.tsx:804` (inferior) |
| Mapa de status (rótulo/cor) | Helper central + ao menos 11 locais | `AtivoDossie.tsx:75-90`, `ContratoDossie.tsx:73-90`, `Clientes.tsx:66`, `Contratos.tsx:62`, `Projetos.tsx:63`, `Filiais.tsx:172`, `EventosDominio.tsx:143`, `IntegracoesEscopo.tsx:25,37,58`, `WebhooksEventos.tsx:49`, inline em `Ativos.tsx:450-453` |
| Formatação de data | Cerca de 10 helpers + `substring` | `AprovacaoUsuarios.tsx:32`, `AtivoDossie.tsx:67,72`, `BaseInstalada.tsx:191`, `ContratoDossie.tsx:65,70`, `EventosDominio.tsx:46`, `WebhooksEventos.tsx:43`, `ApprovalUserDrawer.tsx:59` |
| Paginação | Componente (16 usos) + 2 próprias | `Settings.tsx:1017,1900` (`evidencias/desktop/settings-users.png`) |
| Cabeçalho de página | Pelo menos 5 variantes | Tile de ícone + título (`evidencias/desktop/dashboard.png`), título + badge favorito (`evidencias/desktop/ativos.png`), ícone solto (`evidencias/desktop/webhooks-eventos.png`), título com travessão sem ícone (`evidencias/desktop/integracoes-escopo.png`), sem cabeçalho, só card (`evidencias/desktop/settings-users.png`) |
| Seleção | `<select>` nativo (51) × `SearchableSelect` (53) × `AsyncSelect` × `SearchableMultiSelect` | Lado a lado no mesmo formulário (`evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.png`) |
| Loading bloqueante de tela cheia | 5 cópias | `Login.tsx:98`, `Register.tsx:170`, `ResetPassword.tsx:100`, `ApproveUser.tsx:123`, `Settings.tsx:890` |
| Criar/editar entidade | Drawer (Ativos, Clientes, Filiais, Localidades, Ciclo, Webhooks) × modal (Contratos, Projetos, Cadastros, Novo Usuário inline) | `Ativos.tsx:506` × `Contratos.tsx:466` |

### 4.4 Outros resíduos
- `frontend/src/App.css` (184 linhas, template do Vite) não é importado.
- `index.html:11` usa `theme-color #000000`, diferente da sidebar `#1a3829`.
- O componente `TruncatedText` existe e tem 0 usos.
- Z-index sem escala: `z-10` (7), `z-20` (1), `z-30` (3), `z-40` (3), `z-50` (24), `z-[1000]` (3).

---

## 5. Propostas de Design System (frontend-design) — priorizadas

### 5.1 Plano de direção (passo 1 do `frontend-design`)

**Assunto, público e tarefa principal.** Inventário vivo de equipamentos instalados em clientes (POS e terminais), com ciclos de implantação, devolução e encerramento, contratos e notas fiscais. Quem usa: operadores de base instalada, administradores e aprovadores, em sessões longas, no desktop, com consultas pontuais no celular, em campo ou em trânsito. A tarefa principal é **encontrar um ativo, entender em que estado do ciclo ele está e agir sobre ele com segurança**.

**Conceito: "painel de instrumento de campo".** Superfícies neutras e silenciosas, leitura densa porém legível, e o verde Techub reservado a dois significados: **ação** (botão primário) e **em operação** (ativo e ciclo ativos). O elemento memorável, onde a ousadia se concentra, é o **sinal da marca barra·ponto·barra** (`TechubLogo.tsx:76-94`) transformado em linguagem de status: o ponto verde do logo vira o indicador "em operação", o marcador do item ativo na sidebar escura e o nó atual de um trilho de ciclo de vida no detalhe do ativo. Todo o resto fica quieto.

**Cor (base, preservando a identidade):**

| Nome | Hex | Papel |
|---|---|---|
| Verde Techub (marca) | `#168a42` | Logo, ícones de marca, superfícies grandes, anel de foco sobre fundo claro (4,42:1 ≥ 3:1) |
| Verde ação | `#137a3a` | Botão primário (branco 5,42:1), links e texto verde, tom "sucesso" |
| Mata (sidebar) | `#1a3829` | Navegação lateral e header mobile (branco 12,79:1) |
| Ponto de sinal | `#00D83A` | Somente sobre a mata: item ativo, foco (6,63:1), indicador "em operação" |
| Grafite | `#1e293b` | Texto principal (slate) |
| Névoa | `#f8fafc` | Fundo da área de trabalho |

**Tipografia:** Inter para toda a interface (400 corpo, 500 rótulos, 600 títulos e cabeçalhos de tabela), com `font-variant-numeric: tabular-nums` em colunas de serial, patrimônio, valores e datas. Unbounded 400 só na marca e no título de módulo (h1), em sentence case, até cerca de 32 caracteres. Proposta a **validar com Design**, porque a memória do DS cita "Unbounded em títulos/marca".

**Layout:** conteúdo alinhado à esquerda; telas de dados fluidas até 1440 px; formulários e configurações com 960 px; mestre-detalhe na Base Instalada.

```
Desktop ≥1280                          Tablet 1024–1279          Mobile <1024
┌────────┬──────────────────────────┐  ┌──┬──────────────────┐   ┌──────────────────┐
│ TEC|•|UB│ Breadcrumb · BU ▾ · 👤   │  │▮ │ Breadcrumb · BU ▾│   │ ☰  TEC|•|UB  BU ▾│
│        ├──────────────────────────┤  │▮ ├──────────────────┤   ├──────────────────┤
│ • Início│ H1 Ativos      [+ Novo ativo]│▮ │ H1        [+ Novo]│   │ H1 Ativos        │
│   Dash  │ Filtros: [Busca][Status▾]…│  │▮ │ Filtros (wrap)   │   │ [Filtros (3)] [+]│
│   Base  │ ─────────────────────────│  │  │ Tabela           │   │ Card do ativo    │
│   …     │ Tabela (densa, 13 px)    │  │  │                  │   │ Card do ativo    │
│ ─────── │ Paginação                │  │  │                  │   │ (drawer de menu  │
│ Usuário │                          │  │  │                  │   │  sobre o conteúdo)│
└────────┴──────────────────────────┘  └──┴──────────────────┘   └──────────────────┘
Base Instalada (≥1280): [lista 360px | detalhe fluido com trilho do ciclo ●━━○━━○]
Base Instalada (<1280): lista em tela cheia → detalhe em rota própria com "Voltar"
```

**Princípios.** (1) Uma ação primária por tela, com verbo e objeto ("Novo ativo", "Salvar ciclo"). (2) Status sempre como texto + ponto, nunca só cor. (3) Densidade com piso: texto ≥12 px, alvo ≥32 px no desktop e ≥44 px no touch. (4) Toda falha diz o que houve e oferece a saída. (5) A URL guarda onde a pessoa está.

### 5.2 Revisão do plano contra o brief (passo 2 do `frontend-design`)

- **Revisado:** a primeira versão mantinha a fileira de 10 cards de KPI com ícone colorido, gradiente e borda lateral. Isso é o "kit de cards SaaS" que o `frontend-design` aponta como padrão genérico, e também o que existe hoje (`index.css:115-213`). Passa a ser uma **faixa única de leituras** com divisórias, rótulo em sentence case, número grande tabular e cor apenas quando houver desvio (ex. "Inconsistências 3" em tom de risco).
- **Revisado:** os rótulos em caixa-alta com tracking acima de cada bloco (169 ocorrências) são marca registrada de template. Ficam rótulos em sentence case, peso 500 e cor `#475569`; caixa-alta só nos cabeçalhos de tabela, se o Design quiser manter.
- **Revisado:** "verde de destaque + cards brancos com sombra suave" serviria para qualquer SaaS. O que torna a proposta deste produto é o **sinal barra·ponto·barra como linguagem de status e navegação**, que vem do próprio logo. Ele fica limitado a três lugares para não virar enfeite.
- **Mantido:** sidebar mata `#1a3829`, verde `#168a42`, Inter e Unbounded. Nada da identidade é trocado; o verde ação `#137a3a` é um passo tonal acessível da mesma cor.

### 5.3 Propostas priorizadas

| # | Proposta | Resolve | Esforço | Prioridade |
|---|---|---|---|---|
| DS-01 | Tokens de cor acessíveis e semânticos | UIA-03, UIA-12, UIA-13, UIA-24 | Baixo | Alta (fase 0) |
| DS-02 | Escala tipográfica com piso de 12 px (transição sem migrar classes) + raiz de 100% no mobile | UIA-07, UIA-06 (parcial), UIA-01 (parcial) | Baixo–médio | Alta (fase 0) |
| DS-03 | AppShell responsivo + NavLink + PageHeader | UIA-01, UIA-10, UIA-25 | Médio | Alta |
| DS-04 | `Field` + `Input`/`Select`/`Combobox`/`MultiSelect` | UIA-02, UIA-05, UIA-08 | Médio | Alta |
| DS-05 | `Dialog`/`Drawer`/`ConfirmDialog` + `Toaster` + escala de z-index | UIA-04, UIA-09, UIA-17, UIA-18 | Médio | Alta |
| DS-06 | `Button`/`IconButton` | UIA-06, UIA-12, UIA-20 | Baixo | Alta |
| DS-07 | Registro de status + `StatusBadge` + `format.ts` | UIA-13, UIA-15 | Baixo | Média |
| DS-08 | `DataTable` + `FilterBar` (URL) + `Pagination` + estados | UIA-11, UIA-14, UIA-16 | Médio–alto | Média |
| DS-09 | `Tabs` e `Disclosure` | UIA-05, UIA-11 | Baixo | Média |
| DS-10 | `KpiReadout` e barras de distribuição | UIA-24 | Baixo | Baixa |
| DS-11 | Tokens de movimento, elevação e raio | UIA-22, 4.2 | Baixo | Baixa |
| DS-12 | Guia de escrita (CTA, status, erros) | UIA-19, UIA-26 | Baixo | Baixa |

#### DS-01 — Tokens de cor (proposta de `theme.extend.colors`, não implementada)
```js
colors: {
  brand:   { 50:'#e8f3ec', 100:'#cfe8d8', 500:'#168a42', 600:'#137a3a', 700:'#0f6b34' }, // 500 = marca; 600 = ação/texto
  sidebar: { DEFAULT:'#1a3829', signal:'#00D83A', text:'rgba(255,255,255,.80)', muted:'rgba(255,255,255,.65)' },
  ink:     { DEFAULT:'#1e293b', soft:'#334155', muted:'#64748b' },      // piso de texto = muted (4,76:1)
  surface: { DEFAULT:'#ffffff', canvas:'#f8fafc', sunken:'#f1f5f9' },
  line:    { DEFAULT:'#e2e8f0', control:'#8592a5' },                    // control = borda de input ≥3:1
  tone: {  // texto sobre fundo (todos ≥4,5:1)
    success:{ fg:'#0f6b34', bg:'#e8f3ec' }, warning:{ fg:'#92400e', bg:'#fef3c7' },
    danger: { fg:'#b91c1c', bg:'#fef2f2', solid:'#b91c1c' }, info:{ fg:'#1d4ed8', bg:'#eff6ff' },
    progress:{ fg:'#c2410c', bg:'#fff7ed' }, neutral:{ fg:'#475569', bg:'#f1f5f9' },
  },
  ring: { DEFAULT:'#168a42', onDark:'#00D83A' },
}
```
Regras: proibir `gray-*` e hex arbitrário em componentes (lint com `eslint-plugin-tailwindcss` ou revisão); `accent #1cca5b` só decorativo sobre fundo escuro.

#### DS-02 — Tipografia
- **Fase 0 (transição, sem migrar as 1.600+ classes):** com a raiz de 12 px, redefinir `fontSize` no `tailwind.config.js` para `xs: 1rem` (12 px), `sm: 1.0833rem` (13 px), `base: 1.1667rem` (14 px), `lg: 1.5rem` (18 px), `xl: 1.8333rem` (22 px), `2xl: 2.3333rem` (28 px). Substituir os 445 `text-[9|10|11px]` pelo token `caption` (12 px). Adicionar `@media (max-width: 767px) { html { font-size: 100% } }`: no celular, inputs passam a 16 px (sem zoom do iOS) e alvos e espaçamentos crescem cerca de 33%. **Validar com Design/PO**, porque altera a decisão "base 75%".
- **Fase 2 (alvo):** raiz em 100% e grade de 4 px real. Papéis: `caption 12/16`, `ui 13/18` (tabelas densas), `body 14/20`, `lead 16/24`, `title 18/26`, `h1 22/28` (Unbounded 400), `display 28/32` (KPI, tabular). Pesos: 400, 500, 600 (sem 700 em rótulos).

#### DS-03 — AppShell, navegação e PageHeader
- **Faixas:** ≥1280 sidebar de 240 px; 1024–1279 rail de 64 px (marca reduzida barra·ponto·barra, tooltip no foco e no hover); <1024 drawer off-canvas com trap, Esc e retorno do foco ao botão "Menu".
- **Itens:** `NavLink` (`<a href>`) com `aria-current="page"`; marcador ativo com barra de 3 px + ponto `#00D83A` (o motivo da marca); grupos com `aria-expanded` e abertura calculada por **mapa rota→grupo** (inclui `/eventos-dominio`, `/webhooks`, `/aprovacoes`, `/ativos/:id/dossie`).
- **Header:** breadcrumb (módulo › entidade), sem h1 duplicado; seletor de BU como *menu button* (fecha com Esc e clique fora, roving focus); menu do usuário com "Sair".
- **`PageHeader`:** `title` (h1 único), `description`, `actions` (uma primária), `favorite`, `breadcrumbs`; define `document.title = "{título} · Gestão Base Instalada"`; após a navegação, foca o h1 (`tabIndex=-1`). Inclui skip link "Ir para o conteúdo" (termo novo — validar com o PO).
- **Organização da navegação (validar com o PO):** "Aprovação de usuários" é tarefa operacional de aprovadores e hoje fica dentro de "Configurações"; "Webhooks" fica separado de "Integrações". Sugestão de agrupamento a discutir, sem alterar permissões.

#### DS-04 — Campos
- `Field`: rótulo visível sempre, `*` + `aria-required`, `hint` persistente, `error` abaixo do campo com ícone, `aria-invalid` e `aria-describedby`; altura de 36 px no desktop e 44 px no mobile; borda `line.control`; foco com borda `brand-500` + anel de 2 px (sem a sombra de 12% atual).
- `Select`: nativo, estilizado igual ao `Combobox` (mesmo chevron, altura e padding), para listas curtas.
- `Combobox`: une `SearchableSelect` e `AsyncSelect` no padrão ARIA 1.2 (input `role="combobox"`, `aria-activedescendant`, listbox, setas, Home/End, Esc); botão "Limpar" como `<button>` irmão, nunca aninhado; estados carregando, vazio e erro na lista.
- `MultiSelect`: popover (não modal) com checkboxes visíveis e focáveis, chips removíveis com `<button aria-label="Remover {x}">` e resumo "+n".
- Formulário: validação completa no envio + resumo focável com links (`role="alert"`, `tabIndex=-1`); revalidação no `blur` depois do primeiro envio.

#### DS-05 — Sobreposições e feedback
- **Escala de z-index:** `base 0 · sticky 10 · sidebar 20 · dropdown 30 · overlay 40 · modal 50 · toast 60 · tooltip 70`.
- **`Dialog`/`Drawer`:** foco inicial no primeiro campo ou no título; trap; `inert` no `#root`; devolve o foco; ids com `useId`; `confirmOnClose` quando `dirty` ("Descartar alterações?"); tamanhos sm, md, lg; drawer em tela cheia abaixo de 640 px; rodapé com destrutiva à esquerda e [Cancelar][Primária] à direita.
- **`ConfirmDialog`:** título e botão com o verbo da ação ("Inativar ativo"), corpo com a consequência; danger `tone.danger.solid` (6,47:1); substitui os 4 `window.confirm`.
- **`Toaster`** global (provider único): `role="status"` (sucesso e info) ou `role="alert"` (erro); sucesso some em 5 s com pausa no hover e no foco; erro persiste com "Fechar"; empilha acima de modais; posição única (canto inferior direito no desktop, topo no mobile). Erros de formulário **nunca** só em toast.

#### DS-06 — Botões
- Variantes `primary` (`brand-600`/hover `brand-700`, texto branco), `secondary` (branco + `line.control`), `ghost`, `danger`, `link`. Tamanhos `sm` 32 px, `md` 36 px, `lg` 44 px (padrão no mobile). Estado `loading` com spinner, `aria-busy` e rótulo mantido ("Salvando…").
- `IconButton`: `label` obrigatório (vira `aria-label` + tooltip acessível no foco), área mínima de 32 px no desktop e 44 px no touch, espaçamento ≥8 px. Mais de 2 ações por linha → menu "Mais ações" (validar o termo com o PO).
- Foco visível único: `outline 2px ring` + offset de 2 px; sobre a sidebar, `ring.onDark`.

#### DS-07 — Status e formatação
- `statusRegistry.ts`: `{ domínio: { CODIGO: { label, tone, icon? } } }` para ciclo, ativo, contrato, projeto, importação, entrega de webhook, auditoria e evento. `StatusBadge` = ponto + rótulo (12 px, peso 500, tom de DS-01). "Em operação" usa o ponto de sinal verde.
- Rótulos novos que precisam de aprovação (**validar com o PO**): `EM_MANUTENCAO` → "Em manutenção", `RECORDED` → "Registrado", `SUCCESS/ERROR` → "Sucesso/Falha", `Retries` → "Tentativas", `Health` → "Saúde do dispatcher", `WEB_APP/API` → "Aplicação web/API".
- `utils/format.ts`: `formatDate` (`dd/mm/aaaa`), `formatDateTime`, `formatMoney`, `formatNumber`, `pluralize` ("1 item", "2 itens"), sempre com `Intl` em `pt-BR`.

#### DS-08 — Tabela, filtros e estados
- `DataTable`: `<th scope="col">`, ordenação opcional com `aria-sort`, cabeçalho fixo, densidade "compacta" (13 px, linhas de 40 px) e "confortável"; colunas numéricas e códigos com `tabular-nums`; abaixo de 768 px, lista de cards com os 3–4 campos principais + status + ações.
- `FilterBar`: busca + filtros com `aria-label`; botão "Filtros (n)" no mobile abre um drawer; chips de "filtros ativos" com remoção e "Limpar filtros"; estado sincronizado com a URL via `useSearchParams`.
- Estados: `LoadingState` (skeleton existente), `EmptyState` (ícone + frase + ação: "Limpar filtros" ou "Novo ativo"), `ErrorState` (causa + "Tentar novamente"), `NotFoundState` (aba ou rota inválida).
- `Pagination`: `<nav aria-label="Paginação">`, `aria-current="page"`, rótulos nos campos "Itens por página" e "Ir para a página"; substitui as paginações de `Settings.tsx`.

#### DS-09 — Abas e disclosure
- `Tabs`: `tablist`/`tab`/`tabpanel`, setas e Home/End, `aria-selected`; opção `syncToUrl` (`?aba=ciclos`).
- `Disclosure`: `aria-expanded` + `aria-controls` (grupos do menu, "Filtros avançados", "Permissões herdadas").

#### DS-10 — KPI e gráficos
- `KpiReadout`: faixa única com divisórias, rótulo de 12 px em `ink.muted` (sentence case), valor `display` tabular, variação opcional com ícone + texto; versão clicável como `<a>` com estado de foco; sem hover-lift em itens estáticos; cor de tom só quando houver desvio.
- Barras de distribuição em `brand-500` sobre `surface.sunken` (≥3:1), valor rotulado diretamente e `aria-label` com o resumo.

#### DS-11 — Movimento, elevação e raio
- Movimento: `fast 120ms` (hover e press), `base 180ms` (popover), `enter 240ms` / `exit 160ms` (drawer e modal), `ease-out cubic-bezier(.2,0,0,1)`. Bloco global `@media (prefers-reduced-motion: reduce) { *,*::before,*::after { animation-duration:.01ms!important; transition-duration:.01ms!important } }`. Animar `transform` em vez de `width` na sidebar.
- Elevação: `e0` (só borda, para tabelas e cards), `e1` (dropdown e popover), `e2` (drawer e modal).
- Raio: `control 6px` · `card 10px` · `overlay 12px` · `pill 9999px`, com hierarquia em vez de um raio único para tudo.

#### DS-12 — Escrita
- CTA com verbo + objeto e mesma palavra no botão, no diálogo e no toast ("Inativar ativo" → "Ativo inativado").
- Erros com causa + correção ("Selecione o modelo do ativo"), sem "Erro ao salvar" genérico.
- Sentence case; acentuação revisada ("Módulo / Função"); pluralização via `pluralize`.
- Terminologia de domínio (inativar × baixar × excluir) definida pelo PO antes de padronizar.

**Ordem sugerida de execução (para a fase de redesign, fora deste relatório):** DS-01 + DS-02 + DS-06 (ganho imediato de contraste, leitura e alvos com pouca alteração de código) → DS-03 (mobile) → DS-04 + DS-05 (acessibilidade de formulários e diálogos) → DS-07 a DS-12.

---

## 6. Cobertura

### Arquivos lidos integralmente
`frontend/index.html`, `frontend/tailwind.config.js`, `frontend/package.json`, `frontend/src/index.css`, `frontend/src/main.tsx`, `frontend/src/App.tsx`, `frontend/src/layouts/AuthenticatedLayout.tsx`, `frontend/src/components/AppModal.tsx`, `frontend/src/components/AppDrawer.tsx`, `frontend/src/components/ConfirmDialog.tsx`, `frontend/src/components/ui/Toast.tsx`, `frontend/src/components/ui/Pagination.tsx`, `frontend/src/components/TruncatedText.tsx`, `frontend/src/components/SearchableSelect.tsx`, `frontend/src/components/FavoritePageButton.tsx`, `frontend/src/components/TechubLogo.tsx`.

### Arquivos lidos por trechos (linhas citadas) e por busca
`frontend/src/components/AsyncSelect.tsx` (60-175), `frontend/src/components/SearchableMultiSelect.tsx` (60-183), `frontend/src/components/StatusTransitionModal.tsx` (48-70), `frontend/src/components/UserAccessDrawer.tsx` e `frontend/src/components/ApprovalUserDrawer.tsx` (busca), `frontend/src/utils/cicloStatusHelpers.ts` (1-135), `frontend/src/hooks/useSessionTimeout.ts` (25-100), `frontend/src/hooks/useFavorites.ts` (25-60), `frontend/src/pages/Login.tsx` (60-195), `frontend/src/pages/Ativos.tsx` (225-503, 530-660), `frontend/src/pages/BaseInstalada.tsx` (1045-1260, 1432-1450 + busca), `frontend/src/pages/Settings.tsx` (885-900, 1036-1050, 1384-1425 + busca), `frontend/src/pages/Dashboard.tsx` (85-160 + busca), `frontend/src/pages/Clientes.tsx` (60-75), `frontend/src/pages/Contratos.tsx` (60-72, 411), `frontend/src/pages/IntegracoesEscopo.tsx` (290-331), `frontend/src/pages/BaseInstaladaProjeto.tsx` (262-275), `frontend/src/pages/CadastrosAuxiliares.tsx` (540-548), `frontend/src/pages/Home.tsx` (busca), `frontend/src/pages/AtivoDossie.tsx` e `frontend/src/pages/ContratoDossie.tsx` (mapas de status), `frontend/dist/assets/index-DO7AeFY5.css` (verificação de classes geradas), `frontend/src/App.css` (resíduo).

### Varredura automatizada
Todos os 45 `.tsx` de `pages/`, `components/` e `layouts/`, sem testes: rótulos, ids e ARIA, `outline-none` × `focus:ring`, elementos clicáveis não semânticos, tamanhos tipográficos, hex arbitrários, paletas, raios, sombras, z-index, overlays, toasts, mapas de status, datas e combinações de botão e input. O script ficou no scratchpad da sessão, fora do repositório.

### Telas analisadas
- **Desktop, inspeção visual (18/21):** login, home, dashboard, base-instalada, base-instalada-geral, ativos, cadastros-tipos-ativo, localidades, aprovacoes-usuarios, settings-users, settings-roles, settings-bus, settings-ldap, settings-audit, eventos-dominio, integracoes-escopo, webhooks-eventos, contratos (via `evidencias/estados/09-contratos-novo.png`). Projetos, clientes e cadastros-filiais foram avaliados apenas pelos `.aria.txt`.
- **Desktop, árvore de acessibilidade:** os 21 `.aria.txt` processados (h1, campos sem nome, abas).
- **Mobile, inspeção visual (5/21):** login, home, base-instalada-geral, ativos, settings-users. Com o mesmo shell (UIA-01), as demais têm o mesmo comportamento, inferido pelo código.
- **Estados, inspeção visual (9/12):** 01, 03, 04, 06, 07, 08, 09, 10, 12. Os estados 02, 05 e 11 foram avaliados pelos `.aria.txt` (05 e 06 lidos na íntegra).
- **Resumos:** `evidencias/resumo-captura.json` (sem bloqueios; só avisos do React Router) e `evidencias/estados/resumo-estados.json` (POST de favoritos bloqueado).

### Buscas ui-ux-pro-max (só leitura, sem `--persist`, sem dados do projeto)
`--design-system "enterprise admin dashboard data table" --density 8` e `"internal back-office admin panel" --density 8` (fora do contexto, descartadas); `--domain ux "error summary validation"`; `"form labels placeholder"`; `"modal dialog focus trap"`; `"sortable data table"`; `"responsive sidebar navigation mobile"`; `"readable font size body text"`; `"toast screen reader live region"` (resultado parcial, regra complementada por `quick-reference.md` §8 `toast-accessibility`); `--stack react "form accessibility labels errors"`. Referência: `.claude/skills/ui-ux-pro-max/references/quick-reference.md` (P1–P10).

### Fora do escopo desta fase
Redesign, implementação e verificação (Fases 2 e 3 do `ui-audit`). Nenhum arquivo da aplicação foi alterado.
