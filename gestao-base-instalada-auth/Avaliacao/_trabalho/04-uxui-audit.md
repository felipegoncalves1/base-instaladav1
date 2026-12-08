# Auditoria UX/UI — Gestão Base Instalada (25/11/2026)

## 1. Cabeçalho

| Item | Valor |
|---|---|
| Skill | `uxui-audit` (fases Scope → Analyze → Report; Capture fornecida; Guard só descritivo) |
| Data | 25/11/2026 |
| Sistema | Gestão Base Instalada (Techub). SPA React 19 + Vite 6 + TS + Tailwind 3 (`frontend/src`) |
| Público / idioma | Usuários internos (administradores, operadores de base instalada, aprovadores de acesso). Interface 100% pt-BR. Uso principal no desktop, com acesso também pelo mobile, e contexto multi-BU |
| Referência de marca | Design System Techub: verde `#168a42`, sidebar `#1a3829`, fonte Inter, Tailwind v3 |
| Escopo | 21 telas × 2 viewports (desktop 1440×900, mobile 390×844) = 42 capturas, mais 12 estados interativos em desktop = **54 capturas + 54 árvores de acessibilidade** (usuário admin, BU TECNOSET) |
| Método | Método C (capturas fornecidas em `Avaliacao/evidencias/`). Cada imagem foi aberta e avaliada nas 13 dimensões, com comparação desktop × mobile e com os estados. Cada achado foi cruzado com o código em `frontend/src`: os arquivos foram lidos e as linhas conferidas. As razões de contraste foram calculadas a partir dos tokens Tailwind (fórmula WCAG), sem medição com axe |
| Suprimidos | 0 (não existe `.uxui-audit/accepted.tsv`) |
| Limitações | (a) Capturas **só do viewport**: o shell usa rolagem interna em `<main>` (`AuthenticatedLayout.tsx:145,511`), então o `fullPage` do script não captura o conteúdo abaixo da dobra. (b) Não há viewport tablet. (c) Os estados foram capturados só em desktop. (d) Os estados 04 (detalhe de ativo) e 09 (novo contrato) **não chegaram ao estado-alvo** (ver Cobertura). (e) `/settings/ldap` não é a rota real de "Autenticação AD" (`/settings/auth`). (f) Só o perfil admin foi visto. (g) Teclado, foco, leitor de tela, contraste medido e métricas reais ficam pendentes de teste ao vivo. (h) Os dados de teste ("Validacao", "HLG…", BUs de teste) não foram avaliados como problema de UI |

### Veredito
No desktop, a interface é coerente, fiel à marca e funcional, com bons estados vazios e drawers padronizados. Porém o **shell autenticado não tem layout mobile**: a sidebar fixa ocupa metade da tela, e o seletor de BU e as ações primárias ficam inacessíveis (S4). Além disso, as **bases de acessibilidade** (rótulos associados, contraste, tipografia de 9–10px, alvos de toque) estão abaixo do WCAG AA. Prioridade: (1) shell responsivo, (2) corrigir a rota quebrada "Aprovar Usuários" na Início, (3) associar rótulos e subir contraste/tipografia.

### Resumo

| Severidade | Qtde |
|---|---|
| 4 catastrófico 🔴 | 1 |
| 3 grave 🟡 | 9 |
| 2 menor 🟢 | 27 |
| 1 cosmético 🟢 | 7 |
| **Total** | **44** |

| Dimensão | Achados | Dimensão | Achados |
|---|---|---|---|
| 1 Usabilidade (Nielsen) | 1 | 8 Design de interação | 2 |
| 2 Acessibilidade | 7 | 9 Jornada / fluxo | 2 |
| 3 Design visual | 8 | 10 Carga cognitiva | 2 |
| 4 Conteúdo e linguagem | 7 | 11 Confiança | 1 |
| 5 Estados e dados | 4 | 12 Prevenção e recuperação de erros | 5 |
| 6 Responsivo | 1 | 13 Percepção de desempenho | 1 |
| 7 Arquitetura de informação | 3 | | |

---

## 2. Tabela de achados (ordenada por severidade)

Convenções: evidência = `evidencias/<pasta>/<arquivo>` (relativo a `Avaliacao/`). Código = `frontend/src/...:linha`, salvo quando indicado `backend/...`.

| ID | Título | Sev. | Dimensão | Tela(s) / viewport | Evidência | Classificação | Impacto no usuário | Recomendação |
|---|---|---|---|---|---|---|---|---|
| UXUI-01 | Shell autenticado sem layout mobile: sidebar fixa ocupa ~50% da largura | 4 | Responsivo | Todas as 20 telas autenticadas / mobile | `evidencias/mobile/home.png`, `mobile/dashboard.png`, `mobile/aprovacoes-usuarios.png`, `mobile/settings-users.png`; `layouts/AuthenticatedLayout.tsx:184`, `:457-507` | Confirmado no código e na tela | Conteúdo espremido em ~200px, seletor de BU invisível, "Novo"/"Gerenciar"/"Analisar" fora da tela, KPIs truncados a uma letra: uso mobile inviável | Abaixo de `md`, esconder o `<aside>` e abri-lo como drawer por um botão de menu no header; header adaptável; tabelas com rolagem sinalizada ou cards |
| UXUI-02 | "Aprovar Usuários" (Ação Rápida) e a pendência de aprovação levam a `/settings/approvals`, rota sem conteúdo | 3 | Jornada | Início → Aprovação / desktop e mobile | `evidencias/desktop/home.png` (botão e cartão "3 usuários aguardando aprovação"); efeito análogo em `desktop/settings-ldap.png`; `backend/src/services/HomeService.ts:55`, `:234`; `pages/Settings.tsx:28`, `:902-910` (não há aba `approvals`); `App.tsx:73` | Confirmado no código (efeito visual inferido da captura análoga) | O aprovador clica no atalho principal da Início e cai num cartão vazio, sem mensagem nem saída | Apontar as rotas para `/aprovacoes/usuarios` e/ou redirecionar `/settings/approvals`; teste de contrato das rotas da Início |
| UXUI-03 | Rótulos de formulário não associados aos campos (0 `htmlFor` em 229 `<label>`) | 3 | Acessibilidade | Login, filtros do Dashboard, Novo Ciclo, Novo Ativo, Gerenciar Conta, Integrações / ambos | `evidencias/desktop/login.aria.txt` (textbox "Ex: teste.user", textbox "••••••••"); `estados/03-base-instalada-novo-ciclo-validacao-vazia.aria.txt` (14 campos sem nome); `estados/06-ativos-novo-validacao-vazia.png`; `pages/Login.tsx:139-150`, `:159-172`; `pages/BaseInstalada.tsx:1836`, `:1979` | Confirmado no código e na tela | O leitor de tela anuncia "editar texto" sem nome, ou lê "pontos" no campo de senha; clicar no rótulo não foca o campo (WCAG 1.3.1 / 4.1.2) | `id` + `htmlFor` (`useId`) em todo par rótulo/campo; `aria-labelledby` nos `SearchableSelect`/`AsyncSelect` |
| UXUI-04 | Ações de linha em tabelas: ícones de ~20px e, em Localidades e Eventos, sem nome acessível | 3 | Acessibilidade | Ativos, Projetos, Contratos, Clientes, Localidades, Filiais, Tipos de Ativo, Eventos, Webhooks / desktop | `evidencias/desktop/ativos.png`, `desktop/localidades.png` e `desktop/eventos-dominio.png` (`.aria.txt`: `button` sem nome ×4 e ×20); `pages/Ativos.tsx:461-489`; `pages/Localidades.tsx:333-344`; `pages/EventosDominio.tsx:308-313` | Confirmado no código e na tela | Alvos de 19,5px (< 24px, WCAG 2.5.8), com Editar e Excluir colados: clique errado. Em Localidades, o leitor de tela não distingue Editar de Excluir | Alvos ≥ 32px e `aria-label` em todo botão só de ícone; avaliar menu "⋯" por linha |
| UXUI-05 | Contraste insuficiente em texto secundário, placeholders e rodapé da sidebar | 3 | Acessibilidade | Todas / ambos | `evidencias/desktop/dashboard.png` (rótulos de KPI), `desktop/base-instalada-geral.png` (modelo e código do projeto), `desktop/login.png` (placeholder), `desktop/integracoes-escopo.png` (data "Recebido"); `pages/Dashboard.tsx:104`; `pages/BaseInstalada.tsx:1270-1276`; `pages/Login.tsx:149`; `layouts/AuthenticatedLayout.tsx:412`, `:440`; `index.css:26-29` | Confirmado no código e na tela (razões calculadas) | slate-400/gray-400 = 2,5:1 (229 usos); placeholders 2,2:1; slate-300 = 1,5:1; "Recolher" 2,55:1; login do usuário 3,4:1 | Piso de `slate-500` (#64748b, 4,76:1) para texto informativo; placeholders ≥ #6b7280; texto secundário da sidebar ≥ `white/60` |
| UXUI-06 | Escala tipográfica reduzida: base de 12px deixa o corpo de texto em 9–10,5px | 3 | Design visual | Todas / ambos | `evidencias/desktop/settings-users.png`, `desktop/ativos.png`, `desktop/base-instalada-geral.png`; `index.css:10` (`font-size: 75%`); 769× `text-xs` (= 9px), 360× `text-[10px]`, 28× `text-[9px]` | Confirmado no código e na tela | Tabelas, badges e rótulos em 9–10px: fadiga, erro na leitura de seriais e códigos, e o problema de contraste se agrava | **Validar com Design/PO** (decisão registrada do DS): piso de 12px para metadados e 14px para corpo, ou remapear `fontSize` no `tailwind.config.js` |
| UXUI-07 | Drawers de formulário fecham por clique fora ou Esc sem confirmar o descarte | 3 | Prevenção e recuperação de erros | Novo/Editar Ciclo, Ativo, Cliente, Localidade, Filial, Webhook / desktop | `evidencias/estados/02-base-instalada-novo-ciclo.png` (o overlay ocupa ~40% da tela); `components/AppDrawer.tsx:34-36`, `:61-66` | Confirmado no código (comportamento ao vivo pendente) | Um clique acidental na área esmaecida apaga um formulário de ~25 campos | Detectar alterações não salvas e confirmar "Descartar alterações?"; não fechar no clique do overlay em drawers de formulário |
| UXUI-08 | "Gerenciar Conta" tem três salvamentos independentes e "Fechar" sem aviso | 3 | Prevenção e recuperação de erros | Configurações › Usuários / desktop | `evidencias/estados/07-settings-users-acesso.png`; `components/UserAccessDrawer.tsx:476-482` (Salvar Dados), `:531` (Salvar Status), `:443-450` (Salvar Acessos), `:436-441` (Fechar) | Confirmado no código e na tela | O admin edita nome e BU, clica "Salvar Acessos" achando que salvou tudo, e os dados do perfil se perdem em silêncio | Um único "Salvar alterações" no rodapé (ou marcar as seções com pendências) e confirmação ao fechar com alterações |
| UXUI-09 | Matriz de permissões cortada em 1440px: a coluna "Excluir" aparece truncada | 3 | Design visual | Configurações › Papéis e Permissões / desktop e mobile | `evidencias/desktop/settings-roles.png` ("EXCLU"), `mobile/settings-roles.png`; `pages/Settings.tsx:1408-1410` (contêiner `overflow-hidden` com cabeçalho `min-w-[680px]`), `:1418` (só o corpo rola) | Confirmado no código e na tela | O admin concede ou remove "Excluir" sem ver o cabeçalho; ao rolar o corpo, cabeçalho e caixas desalinham, com risco de marcar a permissão errada | Um único `overflow-x-auto` envolvendo cabeçalho e corpo; reduzir a coluna de módulo para caber em ~650px |
| UXUI-10 | Códigos de enum crus em filtros e formulários operacionais | 3 | Conteúdo e linguagem | Ativos (filtro e edição), Novo Ciclo / desktop | `evidencias/desktop/ativos.aria.txt` (option "EM_MANUTENCAO"); `estados/03-…aria.txt` ("EM_MANUTENCAO", "NAO_COMUNICAVEL", "BACKUP", "UBS"); `estados/02-base-instalada-novo-ciclo.png` ("NÃO" × "Não"); `pages/Ativos.tsx:76`, `:368`, `:456`, `:657`; `pages/BaseInstalada.tsx:60-61`, `:813`, `:1947`, `:1960-1961`, `:2125-2126` | Confirmado no código e na tela | A tela parece inacabada; "UBS/REDE" ficam sem explicação; a mensagem "obrigatório quando monitoramento = NAO" expõe lógica interna | Mapa valor→rótulo de exibição (o valor gravado não muda); Sim/Não padronizado. Rótulos de UBS/REDE: **validar com o PO** |
| UXUI-11 | Itens de Configurações fora de `/settings` não ficam visíveis nem destacados no menu | 2 | Arquitetura de informação | Eventos de Domínio, Webhooks, Aprovação de Usuários / desktop | `evidencias/desktop/eventos-dominio.png`, `desktop/webhooks-eventos.png`, `desktop/aprovacoes-usuarios.png` (grupo recolhido, nenhum item ativo); `layouts/AuthenticatedLayout.tsx:91`, `:332`, `:381-400` | Confirmado no código e na tela | O usuário perde a referência de onde está; o aprovador não acha "Aprovação" dentro de "Configurações" | Abrir e destacar o grupo também para `/eventos-dominio`, `/webhooks` e `/aprovacoes`; avaliar levar "Aprovação de Usuários" ao nível principal (**validar com o PO**) |
| UXUI-12 | A página não se identifica: cabeçalho fixo "Administração do Sistema", Configurações sem título, dois H1, título da aba estático | 2 | Arquitetura de informação | Todas exceto Início (Usuários e LDAP sem título nenhum) / ambos | `evidencias/desktop/ativos.png`, `desktop/dashboard.png`, `desktop/settings-users.png` (`.aria.txt`: único H1 "Administração do Sistema"); `layouts/AuthenticatedLayout.tsx:459-461`; `pages/Settings.tsx:902-910`; `index.html:18`; 0 usos de `document.title` | Confirmado no código e na tela | O operador em Ativos lê "Administração do Sistema"; todas as abas do navegador têm o mesmo título; o leitor de tela encontra dois H1 | Cabeçalho com o título da rota ou breadcrumb ("Configurações › Usuários"); `document.title` por rota; um H1 por página |
| UXUI-13 | Aba de Configurações desconhecida mostra cartão vazio | 2 | Estados e dados | `/settings/ldap` (link antigo ou favorito) / ambos | `evidencias/desktop/settings-ldap.png`, `mobile/settings-ldap.png`; `pages/Settings.tsx:28`, `:902-910` | Confirmado no código e na tela | Tela em branco sem mensagem nem caminho; é também o destino do UXUI-02 | Validar `tab` e redirecionar para a primeira aba permitida, ou mostrar "Página não encontrada" com link |
| UXUI-14 | "Novo Ciclo" e as pendências de ciclos levam à lista de projetos, sem abrir o formulário nem aplicar filtro | 2 | Jornada | Início → Base Instalada / desktop | `evidencias/desktop/home.png` ("Novo Ciclo", "4 ciclos pendentes", "4 ciclos sem monitoramento") → `desktop/base-instalada.png`; `backend/src/services/HomeService.ts:46`, `:245-278` | Confirmado no código e na tela | O rótulo promete algo que não entrega; o usuário escolhe o projeto e refaz o filtro para achar os 4 ciclos | Rotas com intenção (`?action=new`, `?status=PENDENTE`) e leitura desses parâmetros na Base Instalada (item já listado em `docs/home-operacional.md:167`) |
| UXUI-15 | A visão "Base Instalada Geral" só é alcançável por um link discreto dentro de um projeto | 2 | Arquitetura de informação | Base Instalada / desktop | `evidencias/desktop/base-instalada.png` (sem acesso à visão geral), `desktop/base-instalada-geral.png`; `pages/BaseInstaladaProjeto.tsx:831-833`; `layouts/AuthenticatedLayout.tsx:218` | Confirmado no código e na tela | A busca por serial em toda a base fica a dois cliques, atrás de um link cinza | Link "Ver toda a base" na tela de projetos e/ou um subitem no menu |
| UXUI-16 | A validação mostra um erro por vez, em banner no topo, sem marcar o campo | 2 | Prevenção e recuperação de erros | Novo Ciclo, Novo Ativo / desktop | `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.png`, `estados/06-ativos-novo-validacao-vazia.png` (só "Descrição", embora "Modelo" também seja obrigatório); `pages/BaseInstalada.tsx:811-813`, `:1828-1832`; `pages/Ativos.tsx:235-236`, `:527` | Confirmado no código e na tela | Várias tentativas de salvar até descobrir todos os campos faltantes; num formulário longo, o banner pode ficar fora de vista | Validar tudo de uma vez; erro junto ao campo (`aria-invalid` + `aria-describedby`); focar o primeiro erro |
| UXUI-17 | Nenhuma região live: toasts e erros não são anunciados | 2 | Acessibilidade | Todas / ambos | `evidencias/estados/09-contratos-novo.png` (mini-toast); `estados/03-…aria.txt` (banner como texto simples); `components/ui/Toast.tsx:54-60`; `components/FavoritePageButton.tsx:83-90`; 0 ocorrências de `aria-live` ou `role="alert"` | Confirmado no código e na tela | O usuário de leitor de tela não sabe se salvou ou se falhou | `role="status"` nos toasts e `role="alert"` nos erros e no banner de validação |
| UXUI-18 | Drawers e modais sem gestão de foco | 2 | Acessibilidade | Todos os drawers / desktop | `evidencias/estados/02-base-instalada-novo-ciclo.png`, `estados/07-settings-users-acesso.png`; `components/AppDrawer.tsx:38-49`; `components/AppModal.tsx` (sem `focus()`, sem trap) | Pendente de validação (confirmado no código; precisa de teste ao vivo) | O foco pode ficar atrás do overlay, o Tab escapa para a página e, ao fechar, o foco não volta ao botão de origem | Foco inicial no título ou no 1º campo, trap de Tab, retorno ao gatilho |
| UXUI-19 | Falta o atalho "Pular para o conteúdo" | 2 | Acessibilidade | Todas / desktop | `evidencias/estados/12-teclado-foco-tab.png` (no 6º Tab o foco ainda está na sidebar); `layouts/AuthenticatedLayout.tsx:200-405` | Confirmado na tela | Quem usa teclado percorre de 7 a 17 itens de menu em cada página | Link "Pular para o conteúdo" como primeiro foco, apontando para `<main id>` |
| UXUI-20 | Login: Tab passa por dois links antes da senha, falta `autocomplete` e a imagem decorativa tem alt | 2 | Acessibilidade | Login / ambos | `evidencias/desktop/login.png`, `desktop/login.aria.txt` (ordem: login → "solicite seu acesso" → "Esqueceu a senha?" → senha; img "Plano de Fundo"); `pages/Login.tsx:89-93`, `:142-172` | Confirmado no código e na tela | O Tab a partir do login cai em links; gerenciadores de senha não preenchem; o leitor anuncia uma imagem irrelevante | Dica e "Esqueceu a senha?" depois do campo de senha; `autoComplete="username"` / `"current-password"`; `alt=""` |
| UXUI-21 | Verde primário com texto branco abaixo de 4,5:1 e botão "Novo Usuário" em outro verde (3,3:1) | 2 | Design visual | Botões primários (todas); Usuários / desktop | `evidencias/desktop/settings-users.png` ("Filtrar" × "Novo Usuário"), `desktop/login.png`; `tailwind.config.js:13`; `pages/Settings.tsx:932`, `:937` | Confirmado no código e na tela (razões calculadas) | #168a42 com branco = 4,42:1 em 9–10,5px; `bg-green-600` = 3,30:1 e quebra a identidade | `bg-green-600` → `bg-primary`; avaliar um token `primary-strong` (#14803d, 5,0:1) para texto e botões (**validar com Design**) |
| UXUI-22 | Conteúdo limitado a 960px e master-detail deslocado, com faixa vazia à esquerda | 2 | Design visual | Base Instalada geral (e todas as páginas) / desktop | `evidencias/desktop/base-instalada-geral.png` (painel começa em x≈312), `estados/12-teclado-foco-tab.png` (faixa de ~190px com a sidebar recolhida), `desktop/home.png`; `layouts/AuthenticatedLayout.tsx:512` (`max-w-7xl` = 960px com base de 12px); `pages/BaseInstalada.tsx:1045` | Confirmado no código e na tela | Tabelas densas espremidas com ~25% da tela vazia; o master-detail parece "flutuar" | Largura total para telas de dados (prop `fullWidth` no layout) e `max-w-screen-2xl` nas demais |
| UXUI-23 | A linha de filtros extravasa o contêiner e as datas não têm rótulo visível | 2 | Design visual | Projetos, Contratos / ambos | `evidencias/desktop/projetos.png` e `desktop/contratos.png` (datas passam da borda da tabela), `mobile/projetos.png`; `pages/Projetos.tsx:321`, `:350-366`; `pages/Contratos.tsx:318`, `:357-371` | Confirmado no código e na tela | Desalinhamento visível; não se sabe qual data é "de" e qual é "até" (só existe `title`) | `col-span-2` para o par de datas, ou empilhar; rótulos visíveis "Início de / até" |
| UXUI-24 | A coluna "Ações" desalinha para perfis somente leitura | 2 | Design visual | Ativos, Contratos / desktop (perfil Visualizador) | Layout de referência: `evidencias/desktop/ativos.png`, `desktop/contratos.png`; `pages/Ativos.tsx:422` × `:458`; `pages/Contratos.tsx:393` × `:418` | Confirmado no código (não capturado com perfil leitor) | A célula de ações sai sem cabeçalho e desloca as colunas para quem só lê | Usar a mesma condição (incluindo `perm.canRead`) no `<th>` e na `<td>` |
| UXUI-25 | Datas em ISO (2026-06-15) misturadas com pt-BR (15/06/2026) | 2 | Conteúdo e linguagem | Projetos, Contratos, detalhe do ciclo × Tipos de Ativo, Auditoria / desktop | `evidencias/desktop/projetos.png`, `desktop/contratos.png`, `estados/01-base-instalada-detalhe-ativo.png` × `desktop/cadastros-tipos-ativo.png`; `pages/Projetos.tsx:398-399`; `pages/Contratos.tsx:411-412`; `pages/BaseInstalada.tsx:1420` | Confirmado no código e na tela | Leitura inconsistente e estranha para usuários brasileiros | Um helper único `toLocaleDateString('pt-BR')` |
| UXUI-26 | Mistura de PT/EN e jargão de sistema nas telas técnicas | 2 | Conteúdo e linguagem | Webhooks, Eventos de Domínio, Auditoria, Integrações / desktop | `evidencias/desktop/webhooks-eventos.png` ("Health", "Retries", "Subscriptions… dispatcher"), `desktop/eventos-dominio.png` ("RECORDED", "WEB_APP"), `desktop/settings-audit.png` ("SUCCESS/ERROR", "business_units"), `desktop/integracoes-escopo.png` ("External ID", "Source system"); `pages/WebhooksEventos.tsx:331`, `:493`, `:517`, `:574`; `pages/EventosDominio.tsx:305`; `pages/Settings.tsx:1856-1866`; `pages/IntegracoesEscopo.tsx:206`, `:215`, `:286` | Confirmado no código e na tela | Aparência inacabada; administradores não técnicos precisam conhecer termos internos | Traduzir os rótulos de UI ("Saúde", "Tentativas", "Assinaturas", "Registrado", "Sucesso/Erro", "ID externo") e manter os códigos como dado. Termos: **validar com o PO** |
| UXUI-27 | Acentuação ausente em rótulos | 2 | Conteúdo e linguagem | Papéis e Permissões, Auditoria / desktop | `evidencias/desktop/settings-roles.png` ("MODULO / FUNCAO", "Administracao", "Configuracoes", "Governanca"), `desktop/settings-audit.png` ("aprovacao"); `pages/Settings.tsx:1410`, `:1826`; os grupos vêm de `parent_label` do backend (`pages/Settings.tsx:358`) | Confirmado no código e na tela | Aspecto de descuido justamente na tela de segurança | "Módulo / Função"; corrigir os `parent_label` no seed do backend e os placeholders |
| UXUI-28 | Terminologia inconsistente para o mesmo conceito | 2 | Conteúdo e linguagem | Papéis, BUs, Usuários, Aprovação, header / desktop | `evidencias/desktop/settings-roles.png` ("Papéis e Permissões" × "Novo Perfil"), `desktop/settings-bus.png` ("Business Units" × "Nova Unidade"), `desktop/settings-users.png` ("Local"), `estados/07-settings-users-acesso.png` ("Manual"), `estados/08-aprovacoes-drawer.png` ("AD / LDAP"; "Senha Local" no código); `pages/Settings.tsx:980`, `:1332`, `:1337`, `:1602`, `:1607`; `components/UserAccessDrawer.tsx:423`, `:577`; `components/ApprovalUserDrawer.tsx:298`; `layouts/AuthenticatedLayout.tsx:485` | Confirmado no código e na tela | O usuário fica em dúvida se "perfil" e "papel" (ou "Local" e "Manual") são coisas diferentes | Glossário único aplicado em menu, títulos, botões e badges (**validar com o PO**) |
| UXUI-29 | Padrões de filtro e do botão "Novo" variam entre telas | 2 | Usabilidade (consistência) | Ativos × Usuários × Filiais × Dashboard × Tipos de Ativo × Localidades / desktop | `evidencias/desktop/ativos.png` (filtra ao digitar; select nativo ao lado de SearchableSelect), `desktop/settings-users.png` ("Filtrar"), `desktop/cadastros-filiais.png` ("Buscar"), `desktop/dashboard.png` ("Aplicar"), `desktop/cadastros-tipos-ativo.png` ("Novo" na linha de filtros), `desktop/localidades.png` ("Nova Localidade" × "Novo"); `pages/Ativos.tsx:360-368`; `pages/Settings.tsx:932-939`; `pages/Filiais.tsx:237` | Confirmado no código e na tela | O usuário reaprende cada tela e não sabe se precisa clicar para aplicar o filtro | Filtro ao digitar (com debounce) e "Limpar"; "Novo <entidade>" sempre no cabeçalho, à direita; um único componente de select |
| UXUI-30 | Alertas operacionais vazios aparecem em âmbar, laranja e vermelho | 2 | Estados e dados | Dashboard / desktop | `evidencias/desktop/dashboard.png` (três cartões "Nenhum item." mais "✓ Nenhum alerta"); `pages/Dashboard.tsx:164-176`, `:450-461` | Confirmado no código e na tela | Cor de alerta sem alerta gera falso alarme; a mensagem aparece duplicada | Com zero itens, cartões neutros (ou só a faixa "✓"); cor só quando houver itens |
| UXUI-31 | Erro de carregamento das listas sem ação de recuperação | 2 | Estados e dados | Ativos, Clientes, Base Instalada, Aprovação / ambos | Referência: `evidencias/desktop/ativos.png` (estado de erro não capturado); `pages/Ativos.tsx:406-407`; `pages/Clientes.tsx:359-360`; `pages/BaseInstalada.tsx:1236-1237`; `pages/AprovacaoUsuarios.tsx:199-200` (a Início tem retry: `pages/Home.tsx:169-171`) | Confirmado no código | Texto vermelho solto; é preciso recarregar a página | Componente comum de erro com mensagem simples e "Tentar novamente" |
| UXUI-32 | A linha da tabela de Ativos parece clicável, mas não abre o detalhe; o dossiê só abre pelo ícone | 2 | Interação | Ativos / desktop | `evidencias/estados/04-ativos-detalhe.png` (idêntico a `desktop/ativos.png`; mesma árvore de acessibilidade); `pages/Ativos.tsx:429`, `:461-469` | Confirmado no código e na tela | O clique na linha não faz nada; o único caminho é um ícone de livro de 20px | Linha ou descrição como link para `/ativos/:id/dossie` |
| UXUI-33 | Seletor de BU sem estado ARIA e sem fechar com clique fora ou Esc | 2 | Interação | Cabeçalho (todas) / desktop | `evidencias/desktop/home.png` ("BU: TECNOSET" em 9px); `layouts/AuthenticatedLayout.tsx:473-504` | Inferência fundamentada (código; abertura do menu não capturada) | O menu pode ficar aberto sobre o conteúdo; o leitor de tela não sabe que é um menu; o contexto multi-BU fica pouco visível | `aria-haspopup` / `aria-expanded`, fechar com Esc ou clique fora, BU ativa com mais destaque |
| UXUI-34 | "Favoritar" mostra sucesso mesmo quando a requisição falha | 2 | Confiança | Contratos (componente presente em todas as páginas) / desktop | `evidencias/estados/09-contratos-novo.png` ("Removido dos favoritos." com o botão ainda em "Favoritar"); `estados/resumo-estados.json` (POST `/favorites/toggle` bloqueado); `hooks/useFavorites.ts:52-53`; `components/FavoritePageButton.tsx:52` | Confirmado no código e na tela | Um feedback verde falso mina a confiança nos demais avisos | Propagar a falha e mostrar "Não foi possível atualizar os favoritos" |
| UXUI-35 | Confirmações destrutivas feitas com `window.confirm` nativo | 2 | Prevenção e recuperação de erros | Excluir usuário, excluir perfil, reprocessar/cancelar entrega / desktop | `evidencias/estados/07-settings-users-acesso.png` ("Excluir usuário"); `components/UserAccessDrawer.tsx:397`; `pages/Settings.tsx:307`; `pages/WebhooksEventos.tsx:331`, `:343` | Confirmado no código (diálogo não capturado) | Diálogo do navegador fora do padrão visual, sem destaque da consequência; "mover para PENDING" é jargão | Usar o `ConfirmDialog` existente (`role="alertdialog"`) com consequência explícita |
| UXUI-36 | "Inativar" ativo usa ícone de lixeira e afirma "não pode ser desfeita" | 2 | Prevenção e recuperação de erros | Ativos / desktop | `evidencias/desktop/ativos.png`, `desktop/ativos.aria.txt` (button "Inativar" com Trash2); `pages/Ativos.tsx:321`, `:484-488`, `:650-658` (a edição permite trocar o status) | Pendente de validação (regra de negócio, **validar com o PO**) | A lixeira sugere exclusão; a mensagem pode ser falsa se o ativo puder ser reativado | Ícone de desativar (Ban/Archive) e texto coerente com a regra real |
| UXUI-37 | Formulário "Novo Ciclo" longo, em rolagem única, sem divulgação progressiva | 2 | Carga cognitiva | Base Instalada › Novo Ciclo / desktop | `evidencias/estados/02-base-instalada-novo-ciclo.png`, `estados/02-…aria.txt` (~25 campos operacionais, fiscais e financeiros); `pages/BaseInstalada.tsx:1807-2300` (`grid-cols-2` fixo) | Confirmado no código e na tela | Os 2 campos obrigatórios se perdem entre ~23 opcionais | Seções recolhíveis (Ciclo / NF de envio / Financeiro / Troca técnica), com os opcionais fechados por padrão |
| UXUI-38 | Plural incorreto "1 itens" | 1 | Conteúdo e linguagem | Dashboard / desktop | `evidencias/desktop/dashboard.png`; `pages/Dashboard.tsx:131` | Confirmado no código e na tela | Polimento | `n === 1 ? 'item' : 'itens'` |
| UXUI-39 | Rótulos e identificadores truncados mesmo havendo espaço | 1 | Design visual | Dashboard, Base Instalada / desktop | `evidencias/desktop/dashboard.png` ("AMORTIZAÇÃO TOT…"), `desktop/base-instalada.png` ("PROJ-CORRECAO-VALIDA…"); `pages/Dashboard.tsx:104`; `pages/BaseInstaladaHome.tsx:62` (sem `title`) | Confirmado no código e na tela | Identificador-chave ilegível sem hover | `line-clamp-2` e `title` nos códigos |
| UXUI-40 | CNPJ sem máscara na lista de Clientes | 1 | Conteúdo e linguagem | Clientes / desktop | `evidencias/desktop/clientes.png` ("99888777000166") × `desktop/cadastros-filiais.png` (formatado); `pages/Clientes.tsx:385`; `utils/masks.ts:4` | Confirmado no código e na tela | Conferência mais difícil; inconsistente com Filiais | `maskCNPJ(item.cnpj)` na célula |
| UXUI-41 | Busca sem resultado: o painel de detalhe continua pedindo "clique na lista" | 1 | Estados e dados | Base Instalada geral / desktop | `evidencias/estados/10-busca-sem-resultado.png`; `pages/BaseInstalada.tsx:1240-1246`, `:1302-1310` | Confirmado no código e na tela | Orientação contraditória; não há atalho para limpar | "Limpar busca e filtros" no estado vazio; painel direito neutro |
| UXUI-42 | Badges de status com caixa e estilo diferentes | 1 | Design visual | Ativos/Projetos ("ATIVO") × Filiais/Base Instalada ("Ativo", com ponto pulsante) / desktop | `evidencias/desktop/ativos.png`, `desktop/cadastros-filiais.png`, `desktop/base-instalada-geral.png`; `pages/Ativos.tsx:456`; `pages/BaseInstalada.tsx:1276-1279` | Confirmado no código e na tela | A mesma informação aparece com visuais diferentes | Componente `StatusBadge` único |
| UXUI-43 | As Ações Rápidas da Início repetem o menu e misturam navegar com criar | 1 | Carga cognitiva | Início / desktop | `evidencias/desktop/home.png` (12 botões de mesmo peso); `pages/Home.tsx:242-255` | Confirmado na tela | Ruído na tela de entrada | 4–6 ações de criação ou pendência por papel; navegação fica no menu |
| UXUI-44 | Fontes carregadas por `@import` no CSS e tela de sessão só em texto | 1 | Percepção de desempenho | Todas (carga inicial) | `evidencias/desktop/login.png`, `evidencias/resumo-captura.json` (login mobile 4.585 ms na 1ª carga; demais 1,6–2,3 s); `index.css:1-2`; `App.tsx:32-37` | Inferência fundamentada | Possível atraso na primeira pintura e troca de fonte; "Carregando sessão segura…" em 9px sem indicador | `preconnect` + `<link>` no `index.html` (ou self-host); spinner ou skeleton do shell |

### 2.1 Detalhamento dos achados de severidade 3–4

#### 🔴 [S4] UXUI-01: Shell autenticado sem layout mobile (Responsivo)
- **Capturas**: as 20 telas autenticadas em `evidencias/mobile/`, com destaque para `home.png` (Ações Rápidas truncadas em "Da…", "Ba…", "No…"), `dashboard.png` (KPIs reduzidos a "T.", "C.", "R."), `settings-users.png` (coluna "Gerenciar" e "Novo Usuário" fora da tela), `aprovacoes-usuarios.png` (só a coluna Nome visível) e `base-instalada-geral.png` ("+ Novo" cortado).
- **Problema**: o `<aside>` tem largura `w-64` fixa (192px com a base de 12px) e nenhum breakpoint (`AuthenticatedLayout.tsx:184`). Em 390px sobram ~200px para o conteúdo. O header (`:457`) não quebra nem rola, então o seletor de BU (`:471-506`) fica fora da área visível nas 20 telas. Ele existe na árvore de acessibilidade, mas não aparece na imagem. As tabelas só rolam dentro do próprio contêiner, sem nenhuma indicação. O botão "Recolher" (48px) é um paliativo escondido no rodapé.
- **Correção**: abaixo de `md`, `<aside>` com `hidden md:flex` e um drawer off-canvas acionado por um botão de menu no header; header com título truncável e BU como ícone/sheet; tabelas principais com rolagem horizontal sinalizada (sombra nas bordas) ou cards no mobile.
- **Verificado**: reproduzido em 20/20 capturas mobile autenticadas, feitas após `networkidle` e 800 ms (não é estado transitório). As capturas desktop das mesmas rotas estão íntegras. O código confirma a ausência de classes responsivas no `<aside>` e no header.

#### 🟡 [S3] UXUI-02: Atalho "Aprovar Usuários" leva a uma tela vazia (Jornada)
- **Capturas**: `evidencias/desktop/home.png` (Ação Rápida "Aprovar Usuários" e pendência "3 usuários aguardando aprovação"); o resultado de uma aba desconhecida de Configurações aparece em `desktop/settings-ldap.png`.
- **Problema**: o backend devolve `route: '/settings/approvals'` para a ação rápida e para a pendência (`backend/src/services/HomeService.ts:55`, `:234`). No front, `/settings/:tab` cai em `Settings.tsx`, que não tem aba `approvals` (abas: users, roles, bus, smtp, audit, security, auth) e renderiza um cartão vazio (`:902-910`). A tela real é `/aprovacoes/usuarios` (`App.tsx:73`). É o principal caminho de trabalho do aprovador a partir da Início.
- **Correção**: corrigir a rota no catálogo da Início e acrescentar um redirect de compatibilidade `/settings/approvals → /aprovacoes/usuarios`; adicionar um guard de contrato (ver §4).
- **Teto S3**: a captura direta de `/settings/approvals` não existe; o efeito foi inferido pelo mesmo caminho de código já visto em `settings-ldap.png`. Confirmar ao vivo.

#### 🟡 [S3] UXUI-03: Rótulos não associados aos campos (Acessibilidade)
- **Capturas**: `evidencias/desktop/login.aria.txt` (os campos se chamam "Ex: teste.user" e "••••••••"); `estados/03-…aria.txt` (14 `textbox`/`combobox` sem nome: ID Pricing, Serial Lógico, Número da NF, Status, Monitoramento…); `estados/06-…png`.
- **Problema**: nenhum dos 229 `<label>` usa `htmlFor`, e os campos não estão aninhados no rótulo (`Login.tsx:139-172`, `BaseInstalada.tsx:1836`, `:1979`). O padrão se repete nas páginas e drawers. Falha WCAG 1.3.1 e 4.1.2 (nível A).
- **Correção**: `const id = useId()` + `<label htmlFor={id}>` / `<input id={id}>`; nos componentes `SearchableSelect`, `AsyncSelect` e `SearchableMultiSelect`, aceitar `id`/`aria-labelledby`.

#### 🟡 [S3] UXUI-04: Ações de linha pequenas e sem nome (Acessibilidade)
- **Capturas**: `evidencias/desktop/ativos.png`, `desktop/localidades.png`, `desktop/eventos-dominio.png` (as `.aria.txt` mostram `button` sem nome: 4 em Localidades e 20 em Eventos).
- **Problema**: `p-1.5` com ícone `w-3.5` dá 19,5px (WCAG 2.5.8 pede 24px), com Editar e Inativar/Excluir separados por 4px (`Ativos.tsx:461-489`). Em `Localidades.tsx:333-344` e `EventosDominio.tsx:308-313`, os botões não têm `title` nem `aria-label`.
- **Correção**: alvo ≥ 32px (`p-2` + ícone `w-4`), `gap-2`, `aria-label` obrigatório; avaliar um componente `IconButton` que exija o rótulo.

#### 🟡 [S3] UXUI-05: Contraste insuficiente (Acessibilidade)
- **Capturas**: `evidencias/desktop/dashboard.png` (rótulos "TOTAL DE ATIVOS", "CICLOS ATIVOS"…), `desktop/base-instalada-geral.png` (modelo e código do projeto na lista), `desktop/login.png` (placeholder "Ex: teste.user"), `desktop/home.png` ("Recolher", login "admin").
- **Problema** (razões calculadas): `text-slate-400` #94a3b8 = 2,56:1 (229 usos); `text-gray-400` = 2,54:1; placeholder global #9ca3af a 85% = 2,16:1 (`index.css:26-29`); `placeholder:text-slate-300` = 1,48:1 (`Login.tsx:149`); `text-white/30` na sidebar = 2,55:1 (`AuthenticatedLayout.tsx:412`); `text-white/40` = 3,41:1 (`:440`).
- **Correção**: tokens semânticos `text-muted` = slate-500 ou superior, placeholders ≥ #6b7280, sidebar secundária ≥ `white/60`; axe no CI (§4).

#### 🟡 [S3] UXUI-06: Tipografia base de 12px (Design visual)
- **Capturas**: `evidencias/desktop/settings-users.png`, `desktop/ativos.png`, `desktop/base-instalada-geral.png` (badges em 9px), e todas as telas mobile.
- **Problema**: `html { font-size: 75% }` (`index.css:10`) faz `text-xs` valer 9px (769 usos) e `text-sm` valer 10,5px; somam-se 360× `text-[10px]` e 28× `text-[9px]`. Em uso prolongado (operação de base instalada), o texto fica abaixo do confortável e amplia o problema de contraste.
- **Correção**: **validar com Design/PO**, porque é uma decisão registrada do DS. Opções: voltar a base para 100% e recalibrar espaçamentos, ou manter 75% e remapear `fontSize.xs/sm` no `tailwind.config.js` (piso de 12px para metadados e 14px para corpo).

#### 🟡 [S3] UXUI-07: Drawer descarta formulário sem confirmar (Prevenção de erros)
- **Captura**: `evidencias/estados/02-base-instalada-novo-ciclo.png`. O overlay clicável ocupa os 580px à esquerda.
- **Problema**: `AppDrawer` chama `onClose` no clique do overlay (`AppDrawer.tsx:61-66`) e no Esc (`:34-36`), sem checar se há alterações. É usado por Novo Ciclo, Ativo, Cliente, Localidade, Filial e Webhook.
- **Correção**: prop `isDirty` (ou `onBeforeClose`) com `ConfirmDialog` "Descartar alterações?"; em drawers de formulário, desligar o fechamento pelo overlay.

#### 🟡 [S3] UXUI-08: Três salvamentos em "Gerenciar Conta" (Prevenção de erros)
- **Captura**: `evidencias/estados/07-settings-users-acesso.png`: "Salvar Dados" (topo), "Salvar Status" (meio), "Salvar Acessos" (rodapé), "Fechar" e "Excluir usuário".
- **Problema**: cada seção persiste separadamente (`UserAccessDrawer.tsx:476-482`, `:531`, `:443-450`). O botão primário do rodapé sugere salvar tudo, e "Fechar" (`:436-441`) não avisa sobre pendências. Observação: o drawer da captura é a conta do próprio admin logado e oferece "Excluir usuário" e troca de status; vale **validar com o PO** se a autoexclusão ou o autobloqueio devem ser impedidos na UI.
- **Correção**: estado único com "Salvar alterações" no rodapé (ou indicadores "alterações não salvas" por seção) e confirmação ao fechar.

#### 🟡 [S3] UXUI-09: Matriz de permissões cortada (Design visual)
- **Capturas**: `evidencias/desktop/settings-roles.png` (cabeçalho "EXCLU", caixas da última coluna cortadas), `mobile/settings-roles.png`.
- **Problema**: contêiner com `overflow-hidden` e cabeçalho com `min-w-[680px]` (`Settings.tsx:1408-1410`), enquanto só o corpo tem `overflow-x-auto` (`:1418`). Em 1440px a área útil tem ~650px; o cabeçalho é cortado e, se o corpo rolar, as colunas desalinham.
- **Correção**: um único wrapper `overflow-x-auto` em volta do cabeçalho e do corpo (cabeçalho `sticky top-0`); coluna de módulo `minmax(160px,1fr)`.

#### 🟡 [S3] UXUI-10: Enums crus na interface operacional (Conteúdo)
- **Capturas**: `evidencias/desktop/ativos.aria.txt` (filtro com "EM_MANUTENCAO"); `estados/03-…aria.txt` (Status Operacional "BACKUP/EM_MANUTENCAO/ALOCADO", Motivo "UBS/REDE/NAO_COMUNICAVEL/OUTRO"); `estados/02-…png` ("NÃO" em Monitoramento × "Não" em Troca Técnica).
- **Problema**: as opções exibem o próprio valor (`Ativos.tsx:368`, `:657`; `BaseInstalada.tsx:1947`); o badge exibe `item.status` cru (`Ativos.tsx:456`); a mensagem de erro expõe "monitoramento = NAO" (`BaseInstalada.tsx:813`).
- **Correção**: dicionário de rótulos de exibição por enum (o valor persistido não muda); mensagem "Informe o motivo quando o monitoramento estiver desativado". O significado de "UBS"/"REDE" deve ser **validado com o PO** antes de definir os rótulos.

---

## 3. Matriz resumida: tela × dimensão

Cada célula conta os achados cuja evidência cita a tela. Achados de padrão global (shell ou componentes compartilhados) aparecem só na linha "Global", então a soma da matriz é maior que 44.

| Tela | Usab | A11y | Visual | Cont. | Estados | Resp. | AI | Inter. | Jorn. | Cogn. | Conf. | Erros | Perf. |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| **Global (shell/componentes)** | 1 | 5 | 2 | — | — | 1 | 1 | 1 | — | — | — | 1 | 1 |
| login | — | 1 | — | — | — | — | — | — | — | — | — | — | — |
| home | — | — | — | — | — | — | — | — | 2 | 1 | — | — | — |
| dashboard | — | — | 1 | 1 | 1 | — | — | — | — | — | — | — | — |
| base-instalada | — | — | 1 | — | — | — | 1 | — | 1 | — | — | — | — |
| base-instalada-geral (+ estados 01/02/03/10) | — | — | 2 | 2 | 2 | — | 1 | — | — | 1 | — | 1 | — |
| ativos (+ estados 04/05/06) | — | 1 | 2 | 1 | 1 | — | — | 1 | — | — | — | 2 | — |
| projetos | — | 1 | 1 | 1 | — | — | — | — | — | — | — | — | — |
| contratos (+ estado 09) | — | 1 | 2 | 1 | — | — | — | — | — | — | 1 | — | — |
| clientes | — | 1 | — | 1 | 1 | — | — | — | — | — | — | — | — |
| localidades | — | 1 | — | — | — | — | — | — | — | — | — | — | — |
| cadastros-filiais | — | 1 | 1 | — | — | — | — | — | — | — | — | — | — |
| cadastros-tipos-ativo | — | 1 | — | — | — | — | — | — | — | — | — | — | — |
| aprovacoes-usuarios (+ estado 08) | — | — | — | 1 | 1 | — | 1 | — | — | — | — | — | — |
| settings-users (+ estado 07) | — | — | — | 1 | — | — | — | — | — | — | — | 2 | — |
| settings-roles | — | — | 1 | 2 | — | — | — | — | — | — | — | 1 | — |
| settings-bus | — | — | — | 1 | — | — | — | — | — | — | — | — | — |
| settings-ldap | — | — | — | — | 1 | — | — | — | — | — | — | — | — |
| settings-audit | — | — | — | 2 | — | — | — | — | — | — | — | — | — |
| eventos-dominio | — | 1 | — | 1 | — | — | 1 | — | — | — | — | — | — |
| integracoes-escopo | — | — | — | 1 | — | — | — | — | — | — | — | — | — |
| webhooks-eventos | — | 1 | — | 1 | — | — | 1 | — | — | — | — | 1 | — |

Leitura rápida: no mobile, as 20 telas autenticadas herdam o UXUI-01 (linha Global / Resp.). As telas de Configurações concentram os problemas de conteúdo e linguagem. Base Instalada geral e Ativos (os fluxos centrais) concentram os achados de erro e estado.

---

## 4. Pontos fortes e regression guards

### ✅ Pontos fortes (não mexer)
1. **Identidade visual consistente com o DS Techub**: verde `#168a42`, sidebar `#1a3829`, Inter, cartões e tabelas no mesmo padrão em Cadastros; status sempre com texto, nunca só cor (`evidencias/desktop/clientes.png`, `desktop/localidades.png`, `desktop/ativos.png`).
2. **Estados vazios que orientam**: "Selecione um ativo — clique em um equipamento…" e "Nenhum ativo encontrado — Tente ajustar os filtros" (`estados/10-busca-sem-resultado.png`). No drawer de aprovação, "Nenhuma BU configurada…" vem com CTA, e "Aprovar" fica desabilitado até haver BU, o que é boa prevenção de erro (`estados/08-aprovacoes-drawer.png`).
3. **Drawers e diálogos padronizados**: `AppDrawer` com título, descrição, rodapé fixo Cancelar/Salvar, `role="dialog"` + `aria-modal` + Esc; `ConfirmDialog` com `role="alertdialog"` e consequência explícita (`estados/05-ativos-novo.png`; `components/ConfirmDialog.tsx:64-67`).
4. **Foco visível e movimento responsável**: anel verde nos botões (`estados/12-teclado-foco-tab.png`; `index.css:185-188`), `prefers-reduced-motion` respeitado (`index.css:97-101`), sidebar recolhível com tooltips (`estados/11-sidebar-recolhida.png`).
5. **Início como hub operacional**: pendências com contagem e explicação, projetos autorizados com busca, favoritos (`desktop/home.png`). Divulgação progressiva nos "Filtros avançados" da Base Instalada.
6. **Robustez técnica percebida**: 0 erros de console ou HTTP nas 54 capturas (só avisos de future flags do React Router); cargas de 1,6–2,3 s; o login nunca exibe SQL nem stack trace (`pages/Login.tsx:69-77`); componentes de skeleton prontos (`components/ui/Skeleton*.tsx`).

### Regression guards sugeridos (Fase Guard: só descrição, nenhum código criado)
O projeto já tem **Vitest + Testing Library** (`frontend/src/tests/`) e **@playwright/test** (raiz). Guards por achado:

| Achado | Guard | Onde / como |
|---|---|---|
| UXUI-01 | Smoke responsivo a 390×844 em cada rota autenticada: `scrollWidth <= innerWidth` no `<main>` e `getByRole('button', { name: /^BU:/ })` com `toBeInViewport()` | Playwright, reaproveitando as rotas do `uxui-audit.config.json` |
| UXUI-02 / 13 | Contrato de rotas: toda `route` de `ALL_QUICK_ACTIONS` e das pendências do `HomeService` precisa existir no `App.tsx` ou nas abas de `Settings`; `/settings/<desconhecida>` deve redirecionar ou mostrar fallback | Teste unitário (backend ou front) + RTL em `Settings` |
| UXUI-03 / 20 | `getByLabelText('Login')`, `getByLabelText('Senha')` no Login; `getByLabelText(/Ativo/)` no Novo Ciclo; `vitest-axe` nos drawers | Estender `pages/__tests__/Login.test.tsx` e `tests/BaseInstalada.test.tsx` |
| UXUI-04 / 05 / 21 | axe-core por rota (regras `color-contrast`, `button-name`, `target-size`), falhando em `serious` | Playwright + `@axe-core/playwright` no CI |
| UXUI-07 | Com o formulário alterado, clicar no overlay deve abrir a confirmação, não fechar | RTL em `tests/AppComponents.test.tsx` |
| UXUI-09 | Em 1440×900, o cabeçalho "Excluir" visível e com bounding box dentro do contêiner | Playwright em `/settings/roles` |
| UXUI-10 | Nenhuma `option` de filtro ou formulário com texto `/^[A-Z_]{3,}$/` | RTL em `tests/Ativos.test.tsx` e `tests/BaseInstalada.test.tsx` |
| UXUI-11 | Em `/eventos-dominio`, `/webhooks/eventos` e `/aprovacoes/usuarios`, o item do menu visível com `aria-current="page"` | `tests/AuthenticatedLayout.test.tsx` |
| UXUI-25 | `data_inicio: '2026-06-15'` renderiza "15/06/2026" | `tests/Projetos.test.tsx`, `tests/Contratos.test.tsx` |
| UXUI-34 | `toggle` rejeitado não mostra "Removido dos favoritos." e mostra o erro | `tests/FavoritePageButton.test.tsx` |

Encaminhamento sugerido: tratar UXUI-01 e UXUI-02 primeiro (um de cada vez, recapturando `<tela>-<viewport>` para comparar antes e depois) e depois o lote de acessibilidade (UXUI-03/04/05). Registrar as decisões aceitas, como a base de 75% caso o DS a mantenha, em `.uxui-audit/accepted.tsv`.

---

## 5. Cobertura

### Revisado
- **42 capturas de rota** (21 telas × desktop e mobile) e **12 estados em desktop**: todas as imagens foram abertas, com árvores de acessibilidade lidas por amostragem dirigida e contagem automática de controles sem nome.
- **Código conferido**: `App.tsx`, `index.css`, `tailwind.config.js`, `index.html`, `layouts/AuthenticatedLayout.tsx`, `components/AppDrawer.tsx`, `AppModal.tsx`, `ConfirmDialog.tsx`, `FavoritePageButton.tsx`, `UserAccessDrawer.tsx`, `ui/Toast.tsx`, `hooks/useFavorites.ts`, além de trechos de `Login`, `Home`, `Dashboard`, `BaseInstalada`, `BaseInstaladaHome`, `BaseInstaladaProjeto`, `Ativos`, `Projetos`, `Contratos`, `Clientes`, `Localidades`, `Filiais`, `Settings`, `EventosDominio`, `WebhooksEventos`, `IntegracoesEscopo`, `AprovacaoUsuarios`, e `backend/src/services/HomeService.ts` (rotas da Início).
- **Dimensões**: as 13 foram percorridas. Responsivo, Confiança e Desempenho tiveram poucos achados porque o desktop está estável e sem padrões enganosos; isso conta como resultado, não como lacuna.

### Não revisado / lacunas
| Lacuna | Motivo |
|---|---|
| Estado 04 (detalhe de ativo) | O clique na linha não abre detalhe; a captura ficou igual à lista (virou o UXUI-32). Dossiê `/ativos/:id/dossie` não capturado |
| Estado 09 (novo contrato) | A captura acionou "Favoritar" em vez de "Novo" (virou o UXUI-34). Formulário de contrato não capturado |
| "Autenticação AD" real (`/settings/auth`), E-mail/SMTP, Segurança/Sessão | Fora do conjunto capturado (`/settings/ldap` não é rota válida) |
| `BaseInstaladaProjeto`, `ContratoDossie`, `CadastrosAuxiliares` (Fabricantes, Tecnologias, Modelos), páginas públicas (Register, ResetPassword, Approve) | Não capturadas |
| Conteúdo abaixo da dobra | Capturas só do viewport (rolagem interna no `<main>`) |
| Tablet (768px) e estados no mobile (drawers em 390px; o `grid-cols-2` fixo do Novo Ciclo merece checagem) | Não capturados |
| Perfis não-admin (Operador, Visualizador, Restrito) | Só o admin foi capturado (UXUI-24 deduzido do código) |
| `/settings/approvals` renderizado | Inferido pelo código + captura análoga (UXUI-02, mantido em S3) |

### Precisa de verificação ao vivo / automatizada
- Contraste medido (axe-core/pa11y) em todas as rotas: UXUI-05, 21.
- Ordem de foco, trap e retorno de foco nos drawers; anúncio de toasts e erros com leitor de tela (NVDA): UXUI-17, 18, 19.
- Fechamento dos drawers por overlay ou Esc com dados preenchidos; comportamento de "Fechar" no Gerenciar Conta: UXUI-07, 08.
- Abertura e fechamento do seletor de BU e efeito visual da troca de BU (recarga de contexto, feedback): UXUI-33.
- Rolagem horizontal das tabelas no mobile (há rolagem interna, mas sem sinal visual): UXUI-01.
- Métricas reais (Lighthouse: LCP/CLS/INP) e impacto do `@import` de fontes: UXUI-44.
