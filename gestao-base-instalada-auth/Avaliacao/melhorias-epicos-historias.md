# Melhorias de UX/UI — épicos e histórias (Gestão Base Instalada)

> **Identificadores provisórios:** EP-UX-NN e UX-NNN **não são chaves do Jira**. Documento gerado a partir de `Avaliacao/problemas.md` (auditoria de 25/11/2026), só para revisão do time (PO, desenvolvimento e QA). **Nada foi criado no Jira.**

## 1. Como ler

- **Fonte única:** cada história cita os achados consolidados `ACH-NN` de `Avaliacao/problemas.md`, que por sua vez rastreiam os 132 achados brutos das quatro auditorias.
- **Estrutura:** 7 épicos temáticos (seção 3), 45 histórias (seção 4), matriz de cobertura achado → história (seção 5) e roadmap em ondas (seção 6).
- **Evidências:** caminhos relativos à raiz do projeto (`frontend/src/...:linha`, `backend/src/...:linha`), conferidos no código durante a consolidação. Capturas relativas a `Avaliacao/` (`evidencias/...png`). Quando a história não tem captura do estado-alvo, isso está dito.
- **Prioridade:**
  - **P0:** severidade 4, ou severidade 3 com risco de segurança ou de bloqueio de jornada crítica e esforço até médio;
  - **P1:** severidade 3;
  - **P2:** severidade 2;
  - **P3:** severidade 1, ou dependente de decisão de produto ou de mudança no backend.
- **Esforço:** estimativa relativa (baixo, médio, alto) pela quantidade de componentes e telas tocados, sem horas.
- **Textos novos para o usuário** aparecem entre aspas e marcados "texto sugerido, validar com o PO". Textos que já existem no sistema são citados sem essa marca.
- **Perfis citados:** Administrador do sistema (único perfil capturado); Operador de base instalada e Visualizador (papéis existentes na tela de Papéis, `evidencias/desktop/settings-roles.png`); Aprovador de acessos (permissão `aprovacao_usuarios`, `frontend/src/layouts/AuthenticatedLayout.tsx:64`); Pessoa usuária de teclado ou leitor de tela (perfil transversal de acessibilidade). Não houve pesquisa com usuários: as jornadas foram inferidas do código e das telas.

## 2. Critérios globais de aceite e Definition of Done

**Critérios globais** (valem para toda história, além dos critérios próprios):
1. Nenhuma regra de negócio, cálculo, permissão, rota ou contrato de API e nenhuma nomenclatura do domínio foi alterada sem aprovação registrada do PO.
2. Quando o problema é comum, a correção foi feita no componente comum e as telas herdam.
3. Contraste medido com ferramenta: texto ≥ 4,5:1; componentes de interface e indicador de foco ≥ 3:1.
4. Teclado: toda ação nova ou alterada é alcançável e operável por teclado, com foco visível e ordem lógica.
5. Leitor de tela: nome, papel e estado corretos, conferidos com NVDA em ao menos uma jornada da história.
6. Estados: carregando, vazio, erro com saída e sucesso tratados em todo bloco alterado.
7. Responsividade: sem perda de conteúdo nem rolagem horizontal da página em 390, 768, 1366 e 1440 px.
8. A raiz de 75% (`frontend/src/index.css:10`) e a identidade Techub (verde `#168a42`, sidebar `#1a3829`, Inter + Unbounded) ficam preservadas, salvo decisão registrada do dono do Design System (ver UX-028 e UX-030).

**Definition of Done:**
- critérios de aceite verificados por QA em homologação;
- testes Vitest/Testing Library atualizados ou criados (suítes em `frontend/src/tests/` e `frontend/src/**/__tests__/`), e suíte verde;
- capturas antes/depois anexadas (1440×900 e 390×844) quando houver mudança visual;
- axe sem violação nova nas telas tocadas e roteiro de teclado executado;
- build do frontend gerado e orientação de recarregar com Ctrl+Shift+R registrada na entrega (prática do projeto);
- PR com o código real do Jira atribuído pelo time.

---

## 3. Épicos

### EP-UX-01 — [Melhoria UX/UI] Layout responsivo, shell e navegação

- **Tipo no Jira:** Épico
- **Título:** [Melhoria UX/UI] Layout responsivo, shell e navegação
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `responsivo`, `navegacao`
- **Contexto e problema:** o shell autenticado (`AuthenticatedLayout`) foi feito para desktop. No celular o menu lateral fixo ocupa metade da tela e esconde o seletor de BU nas 20 telas autenticadas (ACH-01, severidade 4). No desktop, o conteúdo fica preso em 960 px com faixas vazias (ACH-02); o cabeçalho diz sempre "Administração do Sistema" (ACH-03); o menu perde o item ativo fora de `/settings` e não usa links (ACH-04); o seletor de BU não tem semântica nem confirmação da troca (ACH-05); o estado da Base Instalada se perde ao voltar ou recarregar (ACH-06).
- **Objetivo:** que qualquer pessoa saiba onde está, em que BU está trabalhando e consiga navegar e agir em qualquer largura de tela, sem alterar menu, permissões ou rotas.
- **Usuários e jornadas:** operador e aprovador que acessam pelo celular; todos os perfis no desktop. Jornadas: entrar e definir a BU; navegar entre módulos; abrir um registro em nova aba; voltar a um ativo consultado.
- **Escopo:** shell, cabeçalho, menu lateral, largura do conteúdo, título da página e da aba, seletor de BU, estado da Base Instalada na URL.
- **Fora do escopo:** reorganização da árvore do menu (EP-UX-07, UX-043); mudança da raiz de 75% (UX-028); permissões de menu.
- **Achados cobertos:** ACH-01, ACH-02, ACH-03, ACH-04, ACH-05, ACH-06, ACH-07.
- **Resultado esperado:** no celular, menu sob demanda e BU sempre visível; no desktop, telas de dados com largura útil, um título por tela e menu que mostra a página atual.
- **Indicadores (como medir, sem metas inventadas):** rolagem horizontal da página nas 21 rotas a 390 e 320 px (teste automatizado com `scrollWidth`); presença do seletor de BU dentro da viewport nas 20 rotas autenticadas; rotas com um único h1 e `document.title` próprio; teste moderado com operadores no celular (trocar de BU, aprovar usuário) antes e depois.

| Código | Título | Prio | Esforço | Desenvolver depois de |
|---|---|---|---|---|
| UX-001 | Shell: menu off-canvas abaixo de 1024 px e seletor de BU sempre visível | P0 | alto | — |
| UX-002 | Shell: largura útil fluida nas telas de dados | P2 | baixo | — |
| UX-003 | Shell: título da tela no cabeçalho, um único h1 e título da aba por rota | P2 | médio | — |
| UX-004 | Menu lateral: itens como links, item ativo em todas as rotas e rótulos no modo recolhido | P2 | médio | — |
| UX-005 | Cabeçalho: seletor de BU acessível e confirmação da troca | P2 | baixo | — |
| UX-006 | Base Instalada: ativo, aba e filtros preservados no endereço | P3 | médio | — |

### EP-UX-02 — [Melhoria UX/UI] Acessibilidade dos componentes comuns

- **Tipo no Jira:** Épico
- **Título:** [Melhoria UX/UI] Acessibilidade dos componentes comuns
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`
- **Contexto e problema:** a aplicação está abaixo da WCAG 2.2 AA em pontos transversais: 229 rótulos sem `htmlFor` (ACH-08); texto secundário a 2,56:1 (ACH-09); diálogos sem foco gerenciado e oito sobreposições próprias (ACH-10); controles customizados sem semântica (ACH-11); ações de linha com ≈19,5 px e, em parte, sem nome (ACH-12); sem "Pular para o conteúdo" (ACH-13); movimento reduzido parcial (ACH-14).
- **Objetivo:** levar os componentes comuns à WCAG 2.2 AA, para que as telas herdem a correção.
- **Usuários e jornadas:** pessoa usuária de teclado ou leitor de tela (transversal); usuários com baixa visão; todos os perfis em monitores de baixa qualidade. Jornadas: login, Novo Ciclo, Novo Ativo, Gerenciar Conta, Papéis e Permissões, listas.
- **Escopo:** campos e rótulos, tokens de contraste, diálogos e drawers, abas, chips, disclosures, botões de ícone, foco, movimento.
- **Fora do escopo:** escala tipográfica e verde de ação (EP-UX-05, dependem do DS); mensagens e toasts (EP-UX-04).
- **Achados cobertos:** ACH-08, ACH-09, ACH-10, ACH-11, ACH-12, ACH-13, ACH-14.
- **Resultado esperado:** todo campo com nome igual ao rótulo, todo diálogo com foco gerenciado, todo controle operável por teclado e todo texto informativo com contraste AA.
- **Indicadores:** violações axe por regra (`label`, `color-contrast`, `button-name`, `target-size`, `nested-interactive`, `aria-*`) nas 21 rotas, antes e depois; contagem de controles sem nome nas árvores de acessibilidade recapturadas; roteiro NVDA nas jornadas de login, Novo Ciclo e aprovação de usuário.

| Código | Título | Prio | Esforço | Desenvolver depois de |
|---|---|---|---|---|
| UX-007 | Formulários: rótulo programático em todos os campos | P1 | médio | — |
| UX-008 | Design System: contraste AA em texto secundário, placeholders, bordas e sidebar | P1 | baixo | — |
| UX-009 | Diálogos: foco gerenciado e sobreposições próprias migradas para os componentes comuns | P1 | médio | — |
| UX-010 | Componentes: abas, chips, disclosures, "limpar" e linha clicável operáveis por teclado | P1 | médio | — |
| UX-011 | Tabelas: ações de linha com alvo ≥ 24 px e nome acessível | P1 | baixo | — |
| UX-012 | Shell: "Pular para o conteúdo" e foco visível na sidebar, nos campos e no login | P2 | baixo | — |
| UX-013 | Animações: movimento reduzido em drawers, modais e cartões | P3 | baixo | — |

### EP-UX-03 — [Melhoria UX/UI] Formulários, validação e proteção de dados digitados

- **Tipo no Jira:** Épico
- **Título:** [Melhoria UX/UI] Formulários, validação e proteção de dados digitados
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `formularios`
- **Contexto e problema:** quem cadastra ciclos, ativos e acessos perde trabalho e repete tentativas: drawers descartam alterações sem aviso (ACH-15); a validação mostra um erro por vez no topo (ACH-16); o "Gerenciar Conta" tem três salvamentos e "Fechar" descarta em silêncio, com risco de acesso não revogado (ACH-17); a sessão expira sem aviso (ACH-18); as confirmações destrutivas são ambíguas (ACH-19). Há ainda atritos no login (ACH-20), no Novo Ciclo (ACH-21, ACH-22), nos seletores (ACH-23, tratado em UX-031) e nos filtros de data (ACH-24).
- **Objetivo:** nenhum dado digitado se perde sem confirmação; todo erro aparece junto ao campo; toda ação destrutiva diz o que acontece.
- **Usuários e jornadas:** operador (Novo/Editar Ciclo, Novo Ativo, cadastros); administrador (Gerenciar Conta, Papéis); todos (login, sessão).
- **Escopo:** guarda de alterações não salvas, validação inline, salvamento do Gerenciar Conta, aviso de sessão, diálogos destrutivos, login, organização do Novo Ciclo, filtros de data.
- **Fora do escopo:** regras de obrigatoriedade, tempo de sessão, reversibilidade das ações (decisões do PO), APIs de gravação.
- **Achados cobertos:** ACH-15, ACH-16, ACH-17, ACH-18, ACH-19, ACH-20, ACH-21, ACH-22, ACH-24 (ACH-23 em UX-031).
- **Resultado esperado:** formulário longo preenchido nunca fecha por acidente; salvar um formulário inválido mostra todos os problemas de uma vez; o admin sempre sabe o que está salvo.
- **Indicadores:** tentativas de salvar até o sucesso no Novo Ciclo e no Novo Ativo (teste moderado, antes e depois); inventário de diálogos destrutivos com verbo + objeto; ocorrências de `window.confirm` (busca no código); chamados de suporte sobre dados perdidos.

| Código | Título | Prio | Esforço | Desenvolver depois de |
|---|---|---|---|---|
| UX-014 | Drawers e modais: confirmar antes de descartar alterações | P1 | médio | — |
| UX-015 | Formulários: validação completa com erro junto ao campo | P1 | médio | UX-007 |
| UX-016 | Gerenciar Conta: salvamento único e aviso de alterações pendentes | P0 | médio | — |
| UX-017 | Sessão: aviso antes da expiração com "Continuar conectado" | P1 | médio | — |
| UX-018 | Ações destrutivas: ícone, título e botões com o resultado; fim do `window.confirm` | P1 | baixo | — |
| UX-019 | Login: preenchimento automático, rótulos e ordem de Tab | P2 | baixo | — |
| UX-020 | Novo Ciclo: seções recolhíveis e ajuda nos campos de domínio | P2 | médio | — |
| UX-021 | Novo Ciclo: "Motivo" sem valor pré-selecionado, se o PO confirmar | P3 | baixo | — |
| UX-022 | Filtros: intervalos de data com rótulo visível e linha que quebra | P2 | baixo | — |

### EP-UX-04 — [Melhoria UX/UI] Feedback, estados e mensagens

- **Tipo no Jira:** Épico
- **Título:** [Melhoria UX/UI] Feedback, estados e mensagens
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `feedback`
- **Contexto e problema:** o sistema nem sempre diz o que aconteceu: toasts não são anunciados e erros somem em 4 s, podendo ficar atrás do drawer (ACH-25); aba ou rota inexistente mostra tela vazia, inclusive no atalho "Aprovar Usuários" (ACH-26); falhas de carga não oferecem saída (ACH-27); "Favoritar" mostra sucesso na falha (ACH-28); a primeira carga traz mais do que precisa (ACH-29).
- **Objetivo:** todo resultado de ação é visível e anunciado, toda falha oferece saída e nenhuma tela fica em branco.
- **Usuários e jornadas:** todos os perfis; aprovador (Início → Aprovação); usuário de leitor de tela.
- **Escopo:** provedor único de toasts, página e estado de "não encontrado", estados de erro e vazio, feedback do favorito, carregamento inicial.
- **Fora do escopo:** correção da rota no backend (OBS-02, dependência); conteúdo das mensagens de erro da API.
- **Achados cobertos:** ACH-25, ACH-26, ACH-27, ACH-28, ACH-29.
- **Resultado esperado:** o aprovador nunca cai numa tela vazia; falhas de rede têm "Tentar novamente"; o leitor de tela anuncia sucesso e erro.
- **Indicadores:** inventário de telas com "Tentar novamente" (busca no código e teste com falha simulada); verificação NVDA dos toasts; Lighthouse do login (LCP, CLS) antes e depois; telas que renderizam vazias para rotas inválidas (teste automatizado).

| Código | Título | Prio | Esforço | Desenvolver depois de |
|---|---|---|---|---|
| UX-023 | Toaster: notificações anunciadas, erros persistentes e acima dos drawers | P1 | médio | — |
| UX-024 | Configurações e rotas: aba ou rota inexistente com "Página não encontrada" | P0 | baixo | — |
| UX-025 | Listas: erro com "Tentar novamente" e vazio com "Limpar filtros" | P2 | médio | — |
| UX-026 | Favoritar: mensagem de erro quando a gravação falha | P2 | baixo | — |
| UX-027 | Primeira carga: fontes, divisão por rota e imagem do login otimizadas | P3 | médio | — |

### EP-UX-05 — [Melhoria UX/UI] Consistência visual e Design System

- **Tipo no Jira:** Épico
- **Título:** [Melhoria UX/UI] Consistência visual e Design System
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `design-system`
- **Contexto e problema:** a raiz de 75% deixa o corpo de texto em 9–10,5 px (ACH-30); a matriz de permissões corta a coluna "Excluir" (ACH-31); o verde primário com texto branco fica em 4,42:1 e há verdes paralelos (ACH-32); cabeçalhos, botões e campos variam entre telas (ACH-33); há quatro padrões de busca (ACH-34) e badges divergentes (ACH-35); a coluna "Ações" desalinha para quem só lê e identificadores truncam sem texto completo (ACH-36, ACH-37).
- **Objetivo:** consolidar tokens e componentes do DS Techub para que todas as telas tenham a mesma leitura, preservando a identidade.
- **Usuários e jornadas:** todos os perfis, em todas as telas; time de desenvolvimento (manutenção).
- **Escopo:** escala tipográfica, tokens de cor, `PageHeader`, `Button`, `Select`, `StatusBadge`, padrão de busca, tabelas.
- **Fora do escopo:** troca de identidade visual; nova biblioteca de componentes; mudança da raiz sem decisão do DS.
- **Achados cobertos:** ACH-23, ACH-30, ACH-31, ACH-32, ACH-33, ACH-34, ACH-35, ACH-36, ACH-37, ACH-51.
- **Resultado esperado:** nenhum texto informativo abaixo de 12 px, um botão primário por tela, um único estilo por status e um único padrão de busca.
- **Indicadores:** ocorrências de `text-[9px]`, `text-[10px]`, `text-[11px]`, `bg-green-600` e hex arbitrários (busca no código, antes e depois); variantes de botão primário em uso; telas com `PageHeader`; revisão visual dirigida das 21 telas a cada entrega.

| Código | Título | Prio | Esforço | Desenvolver depois de |
|---|---|---|---|---|
| UX-028 | Design System: escala tipográfica com piso de 12 px sem mudar a raiz de 75% | P1 | médio | — (exige decisão do DS) |
| UX-029 | Papéis e Permissões: matriz com cabeçalho e corpo no mesmo rolamento | P1 | baixo | — |
| UX-030 | Design System: verde de ação acessível e fim dos verdes paralelos | P2 | baixo | — (exige decisão do DS) |
| UX-031 | Busca e filtros: padrão único com debounce e sem diferenciar acentos | P2 | médio | — |
| UX-032 | Design System: `PageHeader`, `Button` e `Select` padronizados | P2 | alto | — |
| UX-033 | Design System: `StatusBadge` e registro único de status | P2 | baixo | UX-035 |
| UX-034 | Tabelas: coluna "Ações" alinhada e identificadores legíveis | P2 | baixo | — |
| UX-046 | Design System: paleta sóbria, com cor só onde há significado | P2 | médio | — (exige decisão D-08) |

### EP-UX-06 — [Melhoria UX/UI] Conteúdo e terminologia

- **Tipo no Jira:** Épico
- **Título:** [Melhoria UX/UI] Conteúdo e terminologia
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `conteudo`
- **Contexto e problema:** a interface exibe códigos crus nos fluxos centrais ("EM_MANUTENCAO", "monitoramento = NAO", ACH-38), datas em ISO e CNPJ sem máscara (ACH-39), inglês e jargão nas telas técnicas (ACH-40), termos diferentes para o mesmo conceito (ACH-41) e acentos ausentes (ACH-42).
- **Objetivo:** todo texto visível em pt-BR, com formato brasileiro e um termo por conceito, sem mudar valores gravados nem a API.
- **Usuários e jornadas:** operador (ativos e ciclos), administrador e compliance (auditoria, eventos, webhooks), aprovador.
- **Escopo:** rótulos de exibição de enums, formatação de data e CNPJ, glossário, revisão de microcopy.
- **Fora do escopo:** valores de enum, nomes de campo da API, conteúdo de payloads.
- **Achados cobertos:** ACH-38, ACH-39, ACH-40, ACH-41, ACH-42.
- **Resultado esperado:** nenhuma opção, célula ou mensagem mostra código interno; datas sempre em dd/mm/aaaa.
- **Indicadores:** opções e células com texto `^[A-Z_]{3,}$` (teste automatizado); datas ISO renderizadas (teste); termos fora do glossário (revisão por tela).

| Código | Título | Prio | Esforço | Desenvolver depois de |
|---|---|---|---|---|
| UX-035 | Enums: rótulos de exibição em filtros, formulários e mensagens | P1 | baixo | — |
| UX-036 | Formatação: datas em dd/mm/aaaa e CNPJ com máscara | P2 | baixo | — |
| UX-037 | Glossário: termos únicos e telas técnicas em pt-BR | P2 | médio | — (exige glossário do PO) |
| UX-038 | Microcopy: acentuação, botão "Novo" com objeto e caixa alta moderada | P2 | baixo | — |

### EP-UX-07 — [Melhoria UX/UI] Jornadas operacionais e arquitetura de informação

- **Tipo no Jira:** Épico
- **Título:** [Melhoria UX/UI] Jornadas operacionais e arquitetura de informação
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `jornadas`
- **Contexto e problema:** o Dashboard mostra números que parecem contraditórios sem explicar a dimensão (ACH-43) e trata 10 indicadores com o mesmo peso (ACH-48); o menu mistura operação e administração (ACH-44); a visão geral da Base Instalada fica escondida (ACH-45); os atalhos da Início não levam ao destino prometido e duplicam o menu (ACH-46, ACH-47); as BUs não têm busca (ACH-49); a linha de Ativos não abre o dossiê (ACH-50).
- **Objetivo:** encurtar os caminhos das tarefas frequentes e tornar os indicadores compreensíveis, sem mudar regras de cálculo nem permissões.
- **Usuários e jornadas:** gestor (Dashboard), operador (Início → Base Instalada, Ativos → dossiê), aprovador (Início → Aprovação), administrador (BUs).
- **Escopo:** rótulos e hierarquia do Dashboard, atalhos da Início, acesso à visão geral, agrupamento do menu, lista de BUs, abertura do dossiê.
- **Fora do escopo:** regras de contagem do Dashboard (OBS-03), catálogo de ações rápidas e rotas no backend (dependências), novas funcionalidades.
- **Achados cobertos:** ACH-43, ACH-44, ACH-45, ACH-46, ACH-47, ACH-48, ACH-49, ACH-50.
- **Resultado esperado:** cada indicador tem definição; a visão geral e o dossiê ficam a um clique; o aprovador acha a tarefa dele sem procurar.
- **Indicadores:** cliques da Início até o Novo Ciclo e até a visão geral (roteiro, antes e depois); teste de árvore do menu com aprovadores e operadores antes da UX-043; compreensão dos indicadores (pergunta aberta em teste moderado com gestores).

| Código | Título | Prio | Esforço | Desenvolver depois de |
|---|---|---|---|---|
| UX-039 | Dashboard: definição de cada indicador e da dimensão situação × status | P1 | baixo | — (exige decisão do PO) |
| UX-040 | Dashboard: hierarquia dos indicadores e alertas vazios neutros | P2 | médio | UX-039 |
| UX-041 | Base Instalada: acesso direto à visão geral e favorito próprio | P2 | baixo | — |
| UX-042 | Início: Ações Rápidas com intenção e sem duplicar o menu | P3 | médio | — (depende do backend) |
| UX-043 | Menu: agrupamento por tarefa validado com o PO | P3 | médio | UX-004 |
| UX-044 | Business Units: busca e situação na lista | P3 | baixo | — |
| UX-045 | Ativos e Contratos: linha que abre o dossiê | P2 | baixo | — |

---

## 4. Histórias

### UX-001 — [Melhoria UX/UI] Shell: menu off-canvas abaixo de 1024 px e seletor de BU sempre visível

- **Tipo no Jira:** História
- **Épico:** EP-UX-01 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `responsivo`, `navegacao`
- **Origem/Evidência:** ACH-01 (FDA-26, UXA-01, UXUI-01, UIA-01); `frontend/src/layouts/AuthenticatedLayout.tsx:183-186`, `:145`, `:455`, `:457`, `:470-480`; `frontend/src/pages/BaseInstalada.tsx:1064`; capturas `evidencias/mobile/home.png`, `evidencias/mobile/dashboard.png`, `evidencias/mobile/aprovacoes-usuarios.png`, `evidencias/mobile/base-instalada-geral.png`
- **Prioridade:** P0 · **Severidade:** 4 · **Esforço:** alto (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador ou aprovador que acessa o sistema pelo celular, quero abrir o menu só quando precisar e ver a BU ativa em qualquer tela, para trocar de contexto e alcançar as ações sem rolagem escondida.

#### Descrição
**Situação atual:** o `<aside>` tem largura fixa `w-64`/`w-16` sem breakpoint (`AuthenticatedLayout.tsx:183-186`) e o layout corta o excedente com `overflow-hidden` (`:145`, `:455`). Em 390 px o menu ocupa cerca de 49% da largura; o cabeçalho não quebra (`:457`) e o seletor de BU (`:470-480`) fica fora da área visível. Na Base Instalada, o painel da lista (`w-80`, `BaseInstalada.tsx:1064`) é maior que o espaço restante. Confirmado no código e na tela.
**Impacto:** no celular não dá para trocar de BU, ler indicadores, aprovar usuário ("Analisar" fica numa rolagem horizontal sem pista) nem alcançar "Novo". Há risco de operar na BU errada.
**Solução proposta:** abaixo de 1024 px, o `<aside>` some e abre como drawer sobre o conteúdo por um botão de menu no cabeçalho; de 1024 px para cima, o comportamento atual (expandido/recolhido) se mantém. O cabeçalho trunca o título e mantém um seletor de BU compacto sempre visível. Abaixo de 768 px, as tabelas de Ativos, Aprovação de Usuários e Usuários ganham rolagem horizontal sinalizada (ou cartões). O mestre-detalhe da Base Instalada mostra a lista em tela cheia e o detalhe no lugar dela, com "Voltar à lista".

#### Regras de UX/UI e restrições
- WCAG 1.4.10 (AA): sem rolagem bidimensional da página em 320 px. WCAG 2.4.3 (A): foco entra no menu ao abrir e volta ao botão ao fechar.
- Botão de menu com área ≥ 24×24 px (44 px recomendado no toque), `aria-expanded` e `aria-controls`.
- O drawer do menu fecha ao navegar, com Esc e com clique no fundo.
- Preserva: itens do menu, filtro por permissão de leitura (`AuthenticatedLayout.tsx:56-86`), rotas e preferência de menu recolhido no desktop. A raiz de 75% não muda nesta história (qualquer mudança passa pela UX-028).
- Textos novos: rótulo acessível "Abrir menu" / "Fechar menu" e "Voltar à lista" (texto sugerido, validar com o PO).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário abre `/` no celular. 2. O menu ocupa metade da tela. 3. A BU e as ações ficam cortadas à direita.
**Depois:** 1. O usuário abre `/` no celular. 2. O conteúdo ocupa a largura toda e o cabeçalho mostra o botão de menu e a BU. 3. Ele toca no menu, escolhe "Ativos" e o menu fecha.

#### Critérios de aceite
**Cenário 1 — Menu fechado no celular**
Dado que estou logado numa janela de 390×844
Quando abro qualquer uma das 20 rotas autenticadas
Então o menu lateral não ocupa largura do conteúdo
E existe no cabeçalho um botão com nome acessível "Abrir menu" e `aria-expanded="false"`
E `document.documentElement.scrollWidth` é ≤ 390

**Cenário 2 — Abrir e fechar o menu**
Dado que estou em 390×844
Quando aciono "Abrir menu"
Então o menu aparece sobre o conteúdo com fundo esmaecido, `aria-expanded="true"` e foco no primeiro item
E ao pressionar Esc ou tocar no fundo o menu fecha e o foco volta ao botão
E ao escolher um item o menu fecha e a rota escolhida abre

**Cenário 3 — BU sempre visível**
Dado que tenho ao menos uma BU e estou em 390×844
Quando abro `/`, `/dashboard`, `/ativos` e `/aprovacoes/usuarios`
Então o botão da BU está inteiramente dentro da viewport em cada rota
E seu nome acessível contém o nome completo da BU ativa

**Cenário 4 — Ação principal alcançável**
Dado que tenho permissão de criar ativos e estou em 390×844
Quando abro `/ativos`
Então o botão "Novo" está visível sem rolagem horizontal da página
E em `/aprovacoes/usuarios` a tabela mostra uma indicação visual de rolagem (sombra na borda) enquanto houver coluna oculta, e "Analisar" é alcançável pelo teclado

**Cenário 5 — Desktop preservado**
Dado uma janela de 1440×900
Quando recolho o menu e recarrego a página
Então o menu continua recolhido e os itens são os mesmos de hoje para o meu perfil

**Cenário 6 — Reflow em 320 px**
Dado uma janela de 320 px de largura
Quando abro `/`, `/dashboard` e `/ativos`
Então não há rolagem horizontal da página

#### Não escopo
- Reorganizar a árvore do menu (UX-043) ou mudar a raiz de 75% (UX-028).
- Redesenhar como cartões tabelas além de Ativos, Aprovação de Usuários e Usuários.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/layouts/AuthenticatedLayout.tsx`, `frontend/src/pages/BaseInstalada.tsx`, `frontend/src/pages/BaseInstaladaProjeto.tsx`, `frontend/src/pages/Ativos.tsx`, `frontend/src/pages/AprovacaoUsuarios.tsx`, `frontend/src/pages/Settings.tsx`.
- **Histórias relacionadas:** UX-004, UX-005, UX-012.
- **Riscos de regressão:** `frontend/src/tests/AuthenticatedLayout.test.tsx`, `frontend/src/layouts/__tests__/AuthenticatedLayout.test.tsx`, `frontend/src/tests/MenuVisibilidade.test.tsx`, `frontend/src/tests/OverflowSafety.test.tsx`; telas que dependem de `calc(100vh - 4rem)` (`BaseInstalada.tsx:1045`).

#### Testes sugeridos
- Responsividade em 320, 390, 768, 1024, 1366 e 1440 px nas 21 rotas; teste automatizado com `scrollWidth` e verificação da BU dentro da viewport.
- Teclado e NVDA no menu off-canvas (abrir, navegar, Esc).
- Regressão das suítes citadas.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-01 | `frontend/src/layouts/AuthenticatedLayout.tsx:183-186`; `evidencias/mobile/home.png` | Cenários 1 a 6 |

---

### UX-002 — [Melhoria UX/UI] Shell: largura útil fluida nas telas de dados

- **Tipo no Jira:** História
- **Épico:** EP-UX-01 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `layout`
- **Origem/Evidência:** ACH-02 (FDA-17, UXA-22, UXUI-22, UIA-14); `frontend/src/layouts/AuthenticatedLayout.tsx:512`; `frontend/src/index.css:10`; `frontend/src/pages/BaseInstalada.tsx:1045`; `frontend/src/pages/Ativos.tsx:447`; capturas `evidencias/desktop/ativos.png`, `evidencias/desktop/base-instalada-geral.png`, `evidencias/estados/12-teclado-foco-tab.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador que consulta listas de ativos e ciclos no desktop, quero que as tabelas usem a largura da tela, para ler descrição e localidade sem reticências.

#### Descrição
**Situação atual:** o conteúdo fica em `max-w-7xl` (`AuthenticatedLayout.tsx:512`), que com a raiz de 12 px (`index.css:10`) vale 960 px. Em 1440 px sobram faixas vazias enquanto a localidade trunca (`Ativos.tsx:447`) e a descrição quebra em 3 linhas. O mestre-detalhe da Base Instalada compensa com margem negativa (`BaseInstalada.tsx:1045`). Confirmado no código e na tela.
**Impacto:** leitura mais lenta e mais cliques para ver o texto completo, com cerca de 25–30% da tela sem uso.
**Solução proposta:** o layout passa a aceitar dois modos de largura: telas de dados (listas, Base Instalada, Webhooks, Eventos, Dashboard) com largura fluida até um limite em px definido com o DS; formulários e configurações mantêm 960 px.

#### Regras de UX/UI e restrições
- Limite máximo da largura fluida definido com o dono do DS (sugestão das auditorias: cerca de 1600 px).
- Nenhuma tela ganha rolagem horizontal em 1366 px.
- Preserva a raiz de 75%, a densidade e os espaçamentos atuais.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador abre `/ativos` em 1440 px. 2. A tabela ocupa 960 px. 3. A localidade aparece com "…".
**Depois:** 1. O operador abre `/ativos`. 2. A tabela ocupa a área principal. 3. Descrição e localidade aparecem inteiras na maior parte das linhas.

#### Critérios de aceite
**Cenário 1 — Lista em largura fluida**
Dado uma janela de 1440×900 com o menu expandido
Quando abro `/ativos`
Então a distância entre a borda da tabela e a borda da área principal é ≤ 32 px de cada lado
E nenhuma célula das colunas Descrição e Localidade Atual quebra em mais de 2 linhas com os dados de homologação atuais

**Cenário 2 — Base Instalada sem faixa vazia**
Dado uma janela de 1440×900
Quando abro `/base-instalada/geral`
Então o painel da lista começa colado ao menu lateral, sem faixa vazia à esquerda

**Cenário 3 — Formulários preservados**
Dado uma janela de 1440×900
Quando abro `/settings/smtp`
Então o conteúdo continua limitado a 960 px

**Cenário 4 — Tela muito larga**
Dado uma janela de 1920 px
Quando abro `/ativos`
Então a tabela não passa do limite máximo definido com o DS

#### Não escopo
- Mudar colunas, ordenação ou paginação das tabelas.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/layouts/AuthenticatedLayout.tsx`, `frontend/src/pages/BaseInstalada.tsx`, `frontend/src/pages/BaseInstaladaProjeto.tsx`.
- **Histórias relacionadas:** UX-001, UX-032.
- **Riscos de regressão:** `frontend/src/tests/OverflowSafety.test.tsx`; telas que assumem 960 px.

#### Testes sugeridos
- Revisão visual em 1366, 1440 e 1920 px de todas as listas; regressão de `OverflowSafety.test.tsx`.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-02 | `frontend/src/layouts/AuthenticatedLayout.tsx:512` | Cenários 1 a 4 |

---

### UX-003 — [Melhoria UX/UI] Shell: título da tela no cabeçalho, um único h1 e título da aba por rota

- **Tipo no Jira:** História
- **Épico:** EP-UX-01 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `navegacao`, `acessibilidade`
- **Origem/Evidência:** ACH-03 (FDA-09, UXUI-12, UXA-10, UIA-10); `frontend/src/layouts/AuthenticatedLayout.tsx:459-461`; `frontend/src/pages/Ativos.tsx:330`; `frontend/index.html:18`; `frontend/src/pages/Settings.tsx:903-913`; `frontend/src/pages/AtivoDossie.tsx:141-146`; capturas `evidencias/desktop/ativos.png`, `evidencias/desktop/settings-users.png` (+ `.aria.txt`)
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como qualquer pessoa usuária, quero que cabeçalho, título da página e aba do navegador digam em que tela estou, para não me perder entre módulos e abas.

#### Descrição
**Situação atual:** o cabeçalho tem um h1 fixo "Página Inicial"/"Administração do Sistema" (`AuthenticatedLayout.tsx:459-461`), somado ao h1 de cada página (ex.: `Ativos.tsx:330`). O título da aba é sempre "Gestão Base Instalada" (`index.html:18`) e não há `document.title` no projeto. Usuários não tem título próprio (`Settings.tsx:903-913`). O voltar do dossiê não tem rótulo e usa `navigate(-1)` (`AtivoDossie.tsx:141-146`). Confirmado no código e na tela.
**Impacto:** o operador em Base Instalada lê "Administração do Sistema"; abas e histórico do navegador têm o mesmo nome; o leitor de tela encontra dois h1; o voltar de um link direto sai do sistema.
**Solução proposta:** mapa rota → título derivado dos rótulos do menu. O cabeçalho mostra a trilha ("Configurações › Usuários") como texto, sem h1. Cada página tem um único h1 (as abas de Configurações ganham h1 com o nome da aba). `document.title` por rota. O voltar do dossiê vira "Voltar para Ativos" (e "Voltar para Contratos" no dossiê de contrato) e leva à rota-mãe.

#### Regras de UX/UI e restrições
- WCAG 2.4.2 (A) título da página; 1.3.1 (A) um h1 por página.
- Textos novos: formato do título da aba "<Tela> · Gestão Base Instalada"; "Voltar para Ativos" (texto sugerido, validar com o PO).
- Preserva rotas, permissões e o conteúdo das páginas.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário abre `/ativos`. 2. O cabeçalho diz "Administração do Sistema". 3. A aba do navegador diz "Gestão Base Instalada".
**Depois:** 1. O usuário abre `/ativos`. 2. O cabeçalho diz "Ativos". 3. A aba diz "Ativos · Gestão Base Instalada".

#### Critérios de aceite
**Cenário 1 — Lista**
Dado que abro `/ativos`
Então o cabeçalho mostra "Ativos"
E a árvore de acessibilidade tem exatamente um heading de nível 1, com o texto "Ativos"
E `document.title` é "Ativos · Gestão Base Instalada"

**Cenário 2 — Configurações**
Dado que abro `/settings/users`
Então a trilha mostra "Configurações › Usuários"
E existe um único h1 "Usuários"

**Cenário 3 — Início**
Dado que abro `/`
Então existe um único h1 na página (a saudação)
E o cabeçalho não renderiza outro h1

**Cenário 4 — Voltar do dossiê por link direto**
Dado que abro `/ativos/<id>/dossie` colando o endereço numa aba nova
Quando aciono "Voltar para Ativos"
Então vou para `/ativos` dentro do sistema

#### Não escopo
- Breadcrumb clicável em vários níveis (pode vir com UX-032).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/layouts/AuthenticatedLayout.tsx`, `frontend/src/pages/Settings.tsx`, `frontend/src/pages/AtivoDossie.tsx`, `frontend/src/pages/ContratoDossie.tsx`, páginas com h1 próprio.
- **Histórias relacionadas:** UX-004, UX-032.
- **Riscos de regressão:** testes que procuram "Administração do Sistema" ou o h1 (`frontend/src/tests/AuthenticatedLayout.test.tsx`, `frontend/src/tests/AtivoDossie.test.tsx`, `frontend/src/tests/ContratoDossie.test.tsx`).

#### Testes sugeridos
- Teste por rota: um h1, texto do cabeçalho e `document.title`; NVDA navegando por títulos (tecla H).

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-03 | `frontend/src/layouts/AuthenticatedLayout.tsx:459-461` | Cenários 1 a 4 |

---

### UX-004 — [Melhoria UX/UI] Menu lateral: itens como links, item ativo em todas as rotas e rótulos no modo recolhido

- **Tipo no Jira:** História
- **Épico:** EP-UX-01 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `navegacao`, `acessibilidade`
- **Origem/Evidência:** ACH-04 (UXUI-11, FDA-23, UXA-10, UIA-10) e ACH-07 (FDA-30, UIA-25); `frontend/src/layouts/AuthenticatedLayout.tsx:91`, `:332`, `:226`, `:203-206`, `:243-259`, `:117-120`; capturas `evidencias/desktop/eventos-dominio.png`, `evidencias/desktop/aprovacoes-usuarios.png`, `evidencias/estados/11-sidebar-recolhida.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como qualquer pessoa usuária, quero que o menu mostre sempre a página atual e permita abrir módulos em nova aba, para me orientar e comparar telas.

#### Descrição
**Situação atual:** o grupo Configurações só abre e só destaca com `/settings` (`AuthenticatedLayout.tsx:91`, `:332`), então Eventos, Webhooks e Aprovação ficam sem item ativo. "Ativos" usa comparação exata (`:226`) e perde o destaque no dossiê. Os itens são `<button>` com `navigate` (`:203-206`), sem `href` nem `aria-current`. Os grupos não têm `aria-expanded` (`:243-259`). Recolhido, os itens só têm `title` (`:117-120`) e a marca vira "T" (`:192-193`). Confirmado no código e na tela.
**Impacto:** o usuário perde a referência de onde está; não abre módulos em nova aba (Ctrl+clique); o leitor de tela não anuncia a página atual; no modo recolhido, 19 ícones parecidos sem rótulo no foco.
**Solução proposta:** itens como `NavLink` (`<a href>`) com `aria-current="page"`; mapa rota → grupo que inclua `/eventos-dominio`, `/webhooks/*`, `/aprovacoes/*`, `/ativos/:id/dossie` e `/contratos/:id/dossie`; grupos com `aria-expanded` e `aria-controls`; no modo recolhido, dica acessível com o nome do item no foco e no hover, e marca reduzida definida com o DS.

#### Regras de UX/UI e restrições
- WCAG 2.4.8 (AAA, recomendado) e 4.1.2 (A): estado expandido e página atual expostos.
- A dica do modo recolhido aparece no foco por teclado, não só no hover.
- Preserva itens, ordem, rótulos e a regra de visibilidade por permissão (`AuthenticatedLayout.tsx:56-86`).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário abre `/eventos-dominio`. 2. O grupo Configurações aparece fechado e nada fica destacado.
**Depois:** 1. O usuário abre `/eventos-dominio`. 2. Configurações aparece aberto e "Eventos de Domínio" destacado, anunciado como página atual.

#### Critérios de aceite
**Cenário 1 — Item ativo fora de `/settings`**
Dado que abro `/eventos-dominio`, `/webhooks/eventos` ou `/aprovacoes/usuarios`
Então o grupo Configurações está expandido
E o item correspondente tem `aria-current="page"` e o estilo de ativo
E há exatamente um item com `aria-current` no menu

**Cenário 2 — Dossiê**
Dado que abro `/ativos/<id>/dossie`
Então o item "Ativos" tem `aria-current="page"`

**Cenário 3 — Link real**
Dado o menu expandido
Quando faço Ctrl+clique em "Ativos"
Então `/ativos` abre numa nova aba
E o item tem `href="/ativos"`

**Cenário 4 — Grupos**
Dado o grupo "Cadastros" fechado
Quando o aciono pelo teclado
Então `aria-expanded` passa de "false" para "true"

**Cenário 5 — Modo recolhido**
Dado o menu recolhido
Quando chego ao ícone de "Clientes" com Tab
Então aparece uma dica visível "Clientes" e o nome acessível do item é "Clientes"

**Cenário 6 — Permissões preservadas**
Dado um usuário sem leitura de "webhook_events"
Então o item "Webhooks de Eventos" continua oculto

#### Não escopo
- Mudar a árvore do menu (UX-043).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/layouts/AuthenticatedLayout.tsx`.
- **Histórias relacionadas:** UX-001, UX-003, UX-043.
- **Riscos de regressão:** `frontend/src/tests/MenuVisibilidade.test.tsx`, `frontend/src/tests/VisibilidadePermissoes.test.tsx`, testes do layout que procuram `button` no menu.

#### Testes sugeridos
- Teste de layout por rota (`aria-current`, grupo aberto); NVDA no menu; Ctrl+clique manual.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-04 | `frontend/src/layouts/AuthenticatedLayout.tsx:91`, `:332`, `:203-206` | Cenários 1 a 4, 6 |
| ACH-07 | `frontend/src/layouts/AuthenticatedLayout.tsx:117-120`, `:192-193` | Cenário 5 |

---

### UX-005 — [Melhoria UX/UI] Cabeçalho: seletor de BU acessível e confirmação da troca

- **Tipo no Jira:** História
- **Épico:** EP-UX-01 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`
- **Origem/Evidência:** ACH-05 (UXA-13, UXUI-33, FDA-21); `frontend/src/layouts/AuthenticatedLayout.tsx:473-480`, `:482-504`, `:128-139`; captura `evidencias/desktop/home.png` (menu aberto não capturado)
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como usuário com acesso a mais de uma BU, quero abrir, fechar e trocar a BU pelo teclado e receber a confirmação da troca, para ter certeza do contexto em que estou trabalhando.

#### Descrição
**Situação atual:** o botão não tem `aria-expanded` nem `aria-haspopup` (`AuthenticatedLayout.tsx:473-480`); o menu não fecha com Esc nem com clique fora (`:482-504`); a troca bem-sucedida só fecha o menu (`:128-139`). Confirmado no código; a abertura não foi capturada.
**Impacto:** o menu pode ficar aberto sobre o conteúdo; o leitor de tela não sabe que é um menu; a troca de contexto, a mais consequente do multi-BU, não tem confirmação.
**Solução proposta:** padrão de botão de menu (`aria-haspopup`, `aria-expanded`, Esc e clique fora fecham e devolvem o foco); BU atual marcada; após a troca, mensagem "BU ativa: <nome>" anunciada (texto sugerido, validar com o PO); a mensagem de erro existente passa a ser anunciada.

#### Regras de UX/UI e restrições
- WCAG 4.1.2 (A) e 4.1.3 (AA).
- Preserva a lógica de `selectBU` e o modal obrigatório de seleção.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário abre o menu de BU. 2. Escolhe outra BU. 3. O menu fecha sem aviso.
**Depois:** 1. O usuário abre o menu. 2. Escolhe outra BU. 3. O menu fecha, o botão mostra a nova BU e aparece "BU ativa: <nome>".

#### Critérios de aceite
**Cenário 1 — Abrir e fechar pelo teclado**
Dado o foco no botão da BU
Quando pressiono Enter
Então o menu abre e o botão tem `aria-expanded="true"`
E ao pressionar Esc o menu fecha e o foco volta ao botão

**Cenário 2 — Clique fora**
Dado o menu de BU aberto
Quando clico no conteúdo da página
Então o menu fecha

**Cenário 3 — Troca com confirmação**
Dado o menu aberto
Quando escolho outra BU e a troca dá certo
Então o botão mostra o nome da nova BU
E aparece a mensagem "BU ativa: <nome>", anunciada por leitor de tela (`role="status"`)

**Cenário 4 — Falha na troca**
Dado que a troca falha
Então aparece "Não foi possível definir a Business Unit ativa." (texto existente), anunciado com `role="alert"`

#### Não escopo
- Mudar a regra de seleção de BU ou o modal obrigatório.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/layouts/AuthenticatedLayout.tsx`.
- **Histórias relacionadas:** UX-001, UX-023.
- **Riscos de regressão:** `frontend/src/tests/AuthenticatedLayout.test.tsx`, `frontend/src/context/__tests__/AuthContext.test.tsx`.

#### Testes sugeridos
- Teste de componente (Esc, clique fora, `aria-expanded`); NVDA na troca de BU.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-05 | `frontend/src/layouts/AuthenticatedLayout.tsx:473-504` | Cenários 1 a 4 |

---

### UX-006 — [Melhoria UX/UI] Base Instalada: ativo, aba e filtros preservados no endereço

- **Tipo no Jira:** História
- **Épico:** EP-UX-01 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `navegacao`
- **Origem/Evidência:** ACH-06 (UIA-11); `frontend/src/pages/BaseInstalada.tsx:1257`, `:1440`, `:1153`; `frontend/src/pages/WebhooksEventos.tsx:510`; `frontend/src/pages/Ativos.tsx:177`; captura `evidencias/estados/01-base-instalada-detalhe-ativo.png`
- **Prioridade:** P3 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador, quero que o endereço guarde o ativo, a aba e os filtros que estou vendo, para voltar, recarregar ou enviar o link sem refazer a busca.

#### Descrição
**Situação atual:** a seleção do ativo, a aba do detalhe e os filtros ficam só em estado local (`BaseInstalada.tsx:1257`, `:1440`, `:1153`); o mesmo vale para as abas de Webhooks (`WebhooksEventos.tsx:510`). O único parâmetro lido nas telas é `?action=new` (`Ativos.tsx:177`). Confirmado no código.
**Impacto:** voltar ou recarregar perde filtros e seleção; não dá para compartilhar o link de um ativo ou de uma aba.
**Solução proposta:** sincronizar com a URL `?ativo=`, `?aba=`, `?status=` e `?busca=` na Base Instalada (geral e por projeto) e `?aba=` em Webhooks. Os mesmos filtros já enviados à API continuam sendo enviados.

#### Regras de UX/UI e restrições
- Parâmetro inválido não quebra a tela: é ignorado e removido da URL.
- Preserva permissões (o backend continua decidindo o que o usuário vê) e a API.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador filtra "Pendente" e abre a aba Histórico de um ativo. 2. Recarrega. 3. Volta para a lista sem filtro e sem seleção.
**Depois:** 1. Mesmo caminho. 2. Recarrega. 3. Vê o mesmo filtro, o mesmo ativo e a mesma aba.

#### Critérios de aceite
**Cenário 1 — Recarregar mantém o contexto**
Dado que selecionei o ativo de id 123 e a aba "Histórico" em `/base-instalada/geral`
Então a URL contém `ativo=123` e `aba=historico`
E ao recarregar a página o mesmo ativo e a mesma aba aparecem abertos

**Cenário 2 — Voltar restaura o filtro**
Dado que apliquei o chip "Pendente" e depois o chip "Ativo"
Quando uso o botão voltar do navegador
Então o chip "Pendente" volta a ficar ativo e a lista é refeita

**Cenário 3 — Parâmetro inválido**
Dado que abro `/base-instalada/geral?ativo=999999` e esse ativo não está na lista
Então o painel direito mostra o estado "Selecione um ativo"
E o parâmetro inválido é removido da URL

**Cenário 4 — Webhooks**
Dado que abro `/webhooks/eventos?aba=deliveries`
Então a aba "Entregas" aparece selecionada

#### Não escopo
- Mudar filtros disponíveis ou paginação no servidor.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/BaseInstalada.tsx`, `frontend/src/pages/BaseInstaladaProjeto.tsx`, `frontend/src/pages/WebhooksEventos.tsx`.
- **Histórias relacionadas:** UX-042 (lê `?action=new` e `?status=` na Base Instalada).
- **Riscos de regressão:** `frontend/src/tests/BaseInstalada.test.tsx`, `frontend/src/tests/BaseInstaladaProjeto.test.tsx`.

#### Testes sugeridos
- Testes com `MemoryRouter` e parâmetros iniciais; roteiro manual de voltar e recarregar.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-06 | `frontend/src/pages/BaseInstalada.tsx:1257`, `:1440` | Cenários 1 a 4 |

---

### UX-007 — [Melhoria UX/UI] Formulários: rótulo programático em todos os campos

- **Tipo no Jira:** História
- **Épico:** EP-UX-02 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`, `formularios`
- **Origem/Evidência:** ACH-08 (FDA-05, UXA-03, UXUI-03, UIA-02); `frontend/src/pages/Login.tsx:139-150`; `frontend/src/pages/BaseInstalada.tsx:1836-1844`; `frontend/src/pages/Ativos.tsx:535-540`; `frontend/src/components/SearchableSelect.tsx:102-107`; `frontend/src/pages/Settings.tsx:1445-1452`; capturas `evidencias/desktop/login.aria.txt`, `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.aria.txt`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como pessoa usuária de leitor de tela, quero que cada campo seja anunciado com o nome do seu rótulo, para saber o que preencher em qualquer formulário.

#### Descrição
**Situação atual:** há 229 `<label>` e nenhum `htmlFor` no projeto; os rótulos ficam ao lado dos campos sem associação (`Login.tsx:139-150`, `BaseInstalada.tsx:1836-1844`, `Ativos.tsx:535-540`). O `SearchableSelect` não aceita `id` nem `aria-labelledby` (`SearchableSelect.tsx:102-107`). Os checkboxes da matriz não têm rótulo (`Settings.tsx:1445-1452`, `:1466-1472`). As árvores mostram campos nomeados pelo placeholder ou sem nome. Confirmado no código e na tela.
**Impacto:** o campo de senha é lido como "pontos" e os campos do ciclo como "caixa de texto"; clicar no rótulo não foca o campo; na matriz, as quatro caixas de cada linha são indistinguíveis.
**Solução proposta:** componente comum de campo que gera o `id` com `useId`, liga `<label htmlFor>`, oferece `aria-describedby` para ajuda e erro e marca `aria-required` nos obrigatórios. `SearchableSelect`, `AsyncSelect` e `SearchableMultiSelect` aceitam `id`/`aria-labelledby` e repassam ao gatilho. Checkboxes da matriz com `aria-label` "<Criar|Ler|Editar|Excluir> — <nome do módulo>". Filtros sem rótulo visível com `aria-label` (ex.: "Filtrar por status", texto sugerido, validar com o PO).

#### Regras de UX/UI e restrições
- WCAG 1.3.1 (A), 4.1.2 (A), 3.3.2 (A).
- O nome acessível é igual ao rótulo visível (o asterisco pode ser omitido do nome).
- Preserva layout, valores e validações atuais.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O leitor de tela chega ao campo de senha. 2. Anuncia "editar, pontos".
**Depois:** 1. O leitor de tela chega ao campo. 2. Anuncia "Senha, editar, protegido".

#### Critérios de aceite
**Cenário 1 — Login**
Dado a tela de login
Então a árvore de acessibilidade mostra `textbox "Login"` e um campo de senha com nome "Senha"

**Cenário 2 — Novo Ciclo e Novo Ativo**
Dado o drawer de Novo Ciclo aberto
Então cada campo e seletor tem nome acessível igual ao seu rótulo visível ("Ativo", "Status Operacional", "ID Pricing"…)
E os campos marcados com "*" têm `aria-required="true"`

**Cenário 3 — Clique no rótulo**
Dado o drawer de Novo Ativo aberto
Quando clico no rótulo "Descrição *"
Então o foco vai para o campo de descrição

**Cenário 4 — Matriz de permissões**
Dado `/settings/roles` com um grupo expandido
Então cada checkbox é anunciado como "<ação> — <módulo>", por exemplo "Excluir — Ativos"

**Cenário 5 — Verificação automática**
Dado as telas de login, Novo Ciclo, Novo Ativo, Gerenciar Conta e `/settings/roles`
Quando rodo o axe
Então a regra `label` tem 0 violações

#### Não escopo
- Mensagens de erro junto ao campo (UX-015).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** novo componente de campo em `frontend/src/components/`; `frontend/src/components/SearchableSelect.tsx`, `AsyncSelect.tsx`, `SearchableMultiSelect.tsx`; formulários de `frontend/src/pages/` e `frontend/src/components/UserAccessDrawer.tsx`, `ApprovalUserDrawer.tsx`, `StatusTransitionModal.tsx`.
- **Histórias relacionadas:** UX-015, UX-019.
- **Riscos de regressão:** testes que localizam campos por placeholder; agora podem usar `getByLabelText` (`frontend/src/pages/__tests__/Login.test.tsx`, `frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/BaseInstalada.test.tsx`).

#### Testes sugeridos
- `getByLabelText` nos formulários principais; axe nas telas citadas; NVDA no login e no Novo Ciclo.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-08 | `frontend/src/pages/Login.tsx:139-150`; `frontend/src/components/SearchableSelect.tsx:102-107` | Cenários 1 a 5 |

---

### UX-008 — [Melhoria UX/UI] Design System: contraste AA em texto secundário, placeholders, bordas e sidebar

- **Tipo no Jira:** História
- **Épico:** EP-UX-02 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`, `design-system`
- **Origem/Evidência:** ACH-09 (FDA-02, UXA-02, UXUI-05, UIA-03); `frontend/src/pages/BaseInstalada.tsx:1270-1276`; `frontend/src/pages/Dashboard.tsx:104`; `frontend/src/layouts/AuthenticatedLayout.tsx:412`, `:440`; `frontend/src/index.css:26-29`; `frontend/tailwind.config.js:12`; capturas `evidencias/desktop/dashboard.png`, `evidencias/desktop/base-instalada-geral.png`, `evidencias/desktop/login.png`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador que confere seriais e patrimônios o dia todo, quero que textos secundários, dicas e bordas tenham contraste suficiente, para ler sem esforço em qualquer monitor.

#### Descrição
**Situação atual (razões calculadas):** `text-slate-400` ≈2,56:1 em 229 ocorrências, inclusive em SN, patrimônio e projeto (`BaseInstalada.tsx:1270-1276`) e nos rótulos de KPI (`Dashboard.tsx:104`); sidebar com `white/30` ≈2,55:1 e `white/40` ≈3,4:1 (`AuthenticatedLayout.tsx:412`, `:440`); placeholder ≈2,16:1 (`index.css:26-29`) e ≈1,48:1 no login (`Login.tsx:149`); borda de campo ≈1,24:1 (`tailwind.config.js:12`); `ConfirmDialog` de perigo e aviso com branco sobre `red-500`/`amber-500` (`ConfirmDialog.tsx:14-15`). Confirmado no código e na tela.
**Impacto:** dados de identificação do equipamento e rótulos ficam ilegíveis para baixa visão. Falha WCAG 1.4.3 e 1.4.11 (AA).
**Solução proposta:** tokens no `tailwind.config.js`: texto secundário com piso `#64748b` (ou o `muted-foreground` `#6b7280` já existente), placeholder ≥ `#6b7280`, borda de controle ≥ 3:1, texto secundário da sidebar ≥ `white/60`, variantes de perigo e aviso com texto ≥ 4,5:1. Substituir `slate-300/400` em texto informativo; manter só em ícones decorativos. Os valores finais são validados com o dono do DS.

#### Regras de UX/UI e restrições
- Texto ≥ 4,5:1; bordas de campo e indicadores ≥ 3:1 (WCAG 1.4.3, 1.4.11).
- O verde primário com texto branco fica para a UX-030.
- Preserva a identidade Techub (sidebar `#1a3829`).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador procura o SN na lista. 2. O texto aparece cinza-claro em 10 px.
**Depois:** 1. O operador procura o SN. 2. O texto aparece em cinza médio com contraste AA.

#### Critérios de aceite
**Cenário 1 — Lista da Base Instalada**
Dado `/base-instalada/geral` com itens
Quando meço o contraste de SN, patrimônio e código do projeto contra o fundo
Então todos têm razão ≥ 4,5:1

**Cenário 2 — Dashboard e sidebar**
Dado `/dashboard` e o menu expandido
Então os rótulos dos KPIs, "Recolher" e o login do usuário no rodapé têm razão ≥ 4,5:1

**Cenário 3 — Campos**
Dado o drawer de Novo Ciclo aberto
Então a borda dos campos vazios (ex.: "ID Pricing") tem razão ≥ 3:1 contra o fundo branco
E o placeholder do login tem razão ≥ 4,5:1

**Cenário 4 — Diálogo de perigo**
Dado um `ConfirmDialog` de perigo aberto
Então o texto do botão de confirmação tem razão ≥ 4,5:1

**Cenário 5 — Verificação automática**
Dado as 21 rotas
Quando rodo o axe
Então a regra `color-contrast` não aponta violações fora do verde primário (tratado em UX-030)

#### Não escopo
- Escala tipográfica (UX-028) e verde de ação (UX-030).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/tailwind.config.js`, `frontend/src/index.css`, `frontend/src/layouts/AuthenticatedLayout.tsx`, `frontend/src/components/ConfirmDialog.tsx`, `frontend/src/components/FavoritePageButton.tsx`, páginas com `text-slate-300/400` informativo.
- **Histórias relacionadas:** UX-028, UX-030, UX-033.
- **Riscos de regressão:** testes que verificam classes de cor; revisão visual das 21 telas.

#### Testes sugeridos
- Medidor de contraste nos pares citados; axe nas 21 rotas; capturas antes/depois.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-09 | `frontend/src/pages/BaseInstalada.tsx:1270-1276`; `frontend/src/index.css:26-29` | Cenários 1 a 5 |

---

### UX-009 — [Melhoria UX/UI] Diálogos: foco gerenciado e sobreposições próprias migradas para os componentes comuns

- **Tipo no Jira:** História
- **Épico:** EP-UX-02 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`
- **Origem/Evidência:** ACH-10 (FDA-07, UIA-04, UXUI-18, UXA-04); `frontend/src/components/AppModal.tsx:42-54`; `frontend/src/components/AppDrawer.tsx:38-49`; `frontend/src/components/ConfirmDialog.tsx:46-57`; `frontend/src/components/StatusTransitionModal.tsx:52`, `:59`; `frontend/src/pages/Settings.tsx:1040`; `frontend/src/pages/WebhooksEventos.tsx:1122`; capturas `evidencias/estados/02-base-instalada-novo-ciclo.png`, `evidencias/estados/07-settings-users-acesso.png` (foco não registrado)
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como pessoa usuária de teclado, quero que o foco entre no diálogo ao abrir, fique nele enquanto estiver aberto e volte ao botão de origem ao fechar, para não me perder na página de trás.

#### Descrição
**Situação atual:** os três componentes-base tratam Esc e travam a rolagem, mas não movem o foco, não prendem o Tab e não o devolvem (`AppModal.tsx:42-54`, `AppDrawer.tsx:38-49`, `ConfirmDialog.tsx:46-57`); usam ids fixos. Oito sobreposições próprias não têm `role="dialog"` nem Esc: `Settings.tsx:1040`, `:1549`, `:1632`, `:1915`; `WebhooksEventos.tsx:1122`; `StatusTransitionModal.tsx:52` (X sem nome em `:59`); `SearchableMultiSelect.tsx:107`; modal obrigatório de BU (`AuthenticatedLayout.tsx:147`). Confirmado no código; comportamento ao vivo pendente.
**Impacto:** o Tab "vaza" para trás do modal; ao fechar, o foco vai para o topo; transições de status do ciclo não fecham com Esc.
**Solução proposta:** nos componentes comuns: foco inicial no primeiro campo (ou no título, quando não houver campo), Tab e Shift+Tab presos, retorno ao gatilho, fundo inerte e ids com `useId`. Migrar as oito sobreposições para os componentes comuns; o modal obrigatório de BU ganha `role="dialog"` e nome, sem fechar por Esc (seleção obrigatória).

#### Regras de UX/UI e restrições
- WCAG 2.4.3 (A), 2.1.2 (A) sem armadilha, 4.1.2 (A).
- Preserva conteúdo, botões e regras das transições de status (irreversibilidade e motivo obrigatório).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário abre "Novo" em Ativos. 2. O foco fica no botão "Novo", atrás do drawer. 3. O Tab percorre a página de trás.
**Depois:** 1. O usuário abre "Novo". 2. O foco vai para "Descrição". 3. O Tab circula dentro do drawer; ao fechar, o foco volta a "Novo".

#### Critérios de aceite
**Cenário 1 — Foco inicial**
Dado `/ativos`
Quando aciono "Novo"
Então o foco está no campo de descrição

**Cenário 2 — Tab preso**
Dado o drawer de Novo Ativo aberto
Quando pressiono Tab 20 vezes seguidas
Então o foco nunca sai do drawer

**Cenário 3 — Retorno do foco**
Dado o drawer aberto a partir de "Novo"
Quando pressiono Esc ou aciono "Fechar"
Então o foco volta ao botão "Novo"

**Cenário 4 — Transição de status**
Dado o modal de transição de status de um ciclo aberto
Então ele expõe `role="dialog"` com o título como nome
E fecha com Esc
E o botão "X" tem nome "Fechar"

**Cenário 5 — Modais de Configurações**
Dado os modais "Cadastrar Novo Usuário (Direto)", "Cadastrar Novo Perfil Funcional", nova BU e detalhe do log
Então cada um expõe `role="dialog"` com nome igual ao título e fecha com Esc

**Cenário 6 — Diálogos aninhados**
Dado um `ConfirmDialog` aberto sobre um drawer
Então não há ids duplicados (regra axe `duplicate-id` com 0 violações)

#### Não escopo
- Confirmação de descarte (UX-014) e conteúdo dos diálogos destrutivos (UX-018).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/components/AppModal.tsx`, `AppDrawer.tsx`, `ConfirmDialog.tsx`, `StatusTransitionModal.tsx`, `SearchableMultiSelect.tsx`; `frontend/src/pages/Settings.tsx`, `WebhooksEventos.tsx`; `frontend/src/layouts/AuthenticatedLayout.tsx`.
- **Histórias relacionadas:** UX-014, UX-017, UX-018.
- **Riscos de regressão:** `frontend/src/tests/AppComponents.test.tsx`, `frontend/src/tests/CicloStatusTransition.test.tsx`, `frontend/src/pages/__tests__/SettingsUsers.test.tsx`.

#### Testes sugeridos
- Testes de componente com `userEvent.tab`; roteiro de teclado e NVDA em Novo Ativo, transição de status e Novo Usuário.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-10 | `frontend/src/components/AppDrawer.tsx:38-49`; `frontend/src/components/StatusTransitionModal.tsx:52` | Cenários 1 a 6 |

---

### UX-010 — [Melhoria UX/UI] Componentes: abas, chips, disclosures, "limpar" e linha clicável operáveis por teclado

- **Tipo no Jira:** História
- **Épico:** EP-UX-02 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`
- **Origem/Evidência:** ACH-11 (UIA-05, FDA-21); `frontend/src/components/SearchableSelect.tsx:121-128`; `frontend/src/components/AsyncSelect.tsx:122`; `frontend/src/pages/BaseInstalada.tsx:1433-1455`, `:1140-1160`, `:1165-1172`; `frontend/src/pages/IntegracoesEscopo.tsx:295-298`; captura `evidencias/desktop/webhooks-eventos.aria.txt`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como pessoa usuária de teclado ou leitor de tela, quero limpar seletores, trocar abas, aplicar filtros e abrir detalhes sem mouse, sabendo qual opção está ativa.

#### Descrição
**Situação atual:** o "limpar" dos seletores é um `<span role="button">` dentro do botão gatilho, sem foco nem teclado (`SearchableSelect.tsx:121-128`, `AsyncSelect.tsx:122`, `SearchableMultiSelect.tsx:92`). Não há `role="tab"` no projeto (abas em `BaseInstalada.tsx:1433-1455`, `WebhooksEventos.tsx:506-519`, `Settings.tsx:1381-1404`). Os chips de status indicam a seleção só por cor (`BaseInstalada.tsx:1140-1160`). "Filtros avançados" não tem `aria-expanded` (`:1165-1172`). Em Integrações, o detalhe só abre com clique na linha (`IntegracoesEscopo.tsx:295-298`). Confirmado no código e na tela.
**Impacto:** não dá para limpar filtro, saber a aba ativa nem abrir o detalhe da importação sem mouse.
**Solução proposta:** "limpar" como `<button aria-label="Limpar seleção">` irmão do gatilho (texto sugerido, validar com o PO); componente de abas no padrão WAI-ARIA (tablist/tab/tabpanel, `aria-selected`, setas, Home/End) aplicado às três telas; chips com `aria-pressed`; "Filtros avançados" com `aria-expanded` e `aria-controls`; em Integrações, botão ou link na primeira célula da linha. O `AsyncSelect` ganha `aria-expanded` e semântica de lista como o `SearchableSelect`.

#### Regras de UX/UI e restrições
- WCAG 2.1.1 (A), 4.1.2 (A), 1.4.1 (A) não depender só de cor.
- Os grupos do menu lateral são tratados na UX-004.
- Preserva comportamento com mouse e valores dos filtros.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário preenche o seletor de cliente. 2. Tenta limpar pelo teclado. 3. Não alcança o "X".
**Depois:** 1. O usuário preenche o seletor. 2. Tab chega a "Limpar seleção". 3. Enter limpa o valor.

#### Critérios de aceite
**Cenário 1 — Limpar seletor**
Dado um `SearchableSelect` com valor
Quando navego com Tab
Então alcanço o botão "Limpar seleção" e Enter limpa o valor
E o axe não aponta `nested-interactive` nos seletores

**Cenário 2 — Abas**
Dado o detalhe de um ativo aberto
Então as abas têm `role="tab"`, a ativa tem `aria-selected="true"`
E a seta para a direita move o foco para a próxima aba

**Cenário 3 — Chips de status**
Dado o chip "Pendente" selecionado
Então ele tem `aria-pressed="true"` e "Todos" tem `aria-pressed="false"`

**Cenário 4 — Filtros avançados**
Dado "Filtros avançados" fechado
Quando o aciono
Então `aria-expanded` passa a "true"

**Cenário 5 — Linha de Integrações**
Dado a lista de importações
Quando chego à ação da linha com Tab e pressiono Enter
Então o detalhe da importação abre

#### Não escopo
- Estado das abas na URL (UX-006).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/components/SearchableSelect.tsx`, `AsyncSelect.tsx`, `SearchableMultiSelect.tsx`; novo componente de abas; `frontend/src/pages/BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `WebhooksEventos.tsx`, `Settings.tsx`, `IntegracoesEscopo.tsx`.
- **Histórias relacionadas:** UX-004, UX-006, UX-007.
- **Riscos de regressão:** `frontend/src/tests/IntegracoesEscopo.test.tsx`, `frontend/src/tests/BaseInstalada.test.tsx`, testes que clicam no "X" do seletor.

#### Testes sugeridos
- Testes com `userEvent.keyboard`; axe (`nested-interactive`, `aria-required-children`); NVDA nas abas do detalhe.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-11 | `frontend/src/components/SearchableSelect.tsx:121-128`; `frontend/src/pages/BaseInstalada.tsx:1433-1455` | Cenários 1 a 5 |

---

### UX-011 — [Melhoria UX/UI] Tabelas: ações de linha com alvo ≥ 24 px e nome acessível

- **Tipo no Jira:** História
- **Épico:** EP-UX-02 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`
- **Origem/Evidência:** ACH-12 (UXUI-04, UIA-06, UXA-11, UXA-12, FDA-11); `frontend/src/pages/Ativos.tsx:460-489`; `frontend/src/pages/Localidades.tsx:333-343`; `frontend/src/pages/EventosDominio.tsx:308-313`; `frontend/src/components/AppDrawer.tsx:84`; `frontend/src/components/ui/Toast.tsx:67-73`; capturas `evidencias/desktop/ativos.png`, `evidencias/desktop/localidades.aria.txt`, `evidencias/desktop/eventos-dominio.aria.txt`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador que edita e inativa registros nas listas, quero botões de ação maiores, separados e com nome, para não acionar a ação errada.

#### Descrição
**Situação atual:** com a raiz de 12 px, as ações de linha medem ≈19,5 px e ficam a 3 px umas das outras, nomeadas só por `title` (`Ativos.tsx:460-489`). Em Localidades os botões não têm nome (`Localidades.tsx:333-343`), nem o "Ver" de Eventos (`EventosDominio.tsx:308-313`). Fechar drawer/modal mede ≈21 px (`AppDrawer.tsx:84`) e fechar toast ≈13,5 px (`Toast.tsx:67-73`). Confirmado no código e na tela.
**Impacto:** cliques errados entre "Editar" e a ação destrutiva; em Localidades o leitor de tela não distingue editar de excluir.
**Solução proposta:** componente de botão de ícone com rótulo obrigatório (vira `aria-label` e dica visível no foco e no hover), área mínima de 24×24 px (32 px recomendado no desktop, a confirmar com o DS), espaço ≥ 8 px e ação destrutiva separada. Rótulos com o registro: "Editar <nome>", "Inativar <nome>", "Ver evento <id>" (texto sugerido, validar com o PO; o verbo segue a UX-018). Aplicar em Ativos, Clientes, Projetos, Contratos, Localidades, Filiais, Cadastros, Eventos e Webhooks, e nos botões de fechar.

#### Regras de UX/UI e restrições
- WCAG 2.5.8 (AA) tamanho do alvo; 4.1.2 (A) nome.
- Preserva as ações disponíveis por permissão.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador mira o lápis de 19,5 px. 2. A lixeira está a 3 px.
**Depois:** 1. O operador mira o botão "Editar" de 24 px ou mais. 2. A ação destrutiva fica separada por pelo menos 8 px.

#### Critérios de aceite
**Cenário 1 — Tamanho e espaço**
Dado `/ativos` em 1440×900
Quando inspeciono as ações de uma linha
Então cada botão tem caixa ≥ 24×24 px
E a distância entre "Editar" e a ação destrutiva é ≥ 8 px

**Cenário 2 — Nome em Localidades**
Dado `/localidades`
Então a árvore de acessibilidade não lista nenhum `button` sem nome
E os botões são anunciados como "Editar <nome da localidade>" e com o verbo destrutivo definido na UX-018

**Cenário 3 — Eventos**
Dado `/eventos-dominio`
Então o botão de cada linha é anunciado como "Ver evento <id>"

**Cenário 4 — Fechar**
Dado um drawer e um toast abertos
Então os botões "Fechar" e "Fechar notificação" têm caixa ≥ 24×24 px

**Cenário 5 — Verificação automática**
Dado as listas citadas
Quando rodo o axe
Então as regras `button-name` e `target-size` têm 0 violações

#### Não escopo
- Menu "Mais ações" agrupando ações raras (pode ser avaliado depois, com o PO).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** novo botão de ícone em `frontend/src/components/`; listas em `frontend/src/pages/`; `frontend/src/components/AppDrawer.tsx`, `AppModal.tsx`, `ui/Toast.tsx`.
- **Histórias relacionadas:** UX-018, UX-032.
- **Riscos de regressão:** testes que localizam botões por `title` (`frontend/src/tests/Localidades.test.tsx`, `frontend/src/tests/EventosDominio.test.tsx`, `frontend/src/tests/Ativos.test.tsx`).

#### Testes sugeridos
- Medição no inspetor; axe; NVDA em Localidades.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-12 | `frontend/src/pages/Ativos.tsx:460-489`; `frontend/src/pages/Localidades.tsx:333-343` | Cenários 1 a 5 |

---

### UX-012 — [Melhoria UX/UI] Shell: "Pular para o conteúdo" e foco visível na sidebar, nos campos e no login

- **Tipo no Jira:** História
- **Épico:** EP-UX-02 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`
- **Origem/Evidência:** ACH-13 (FDA-22, UXUI-19, UXA-10, UIA-10, UIA-03); `frontend/src/layouts/AuthenticatedLayout.tsx:183-200`, `:511`; `frontend/src/index.css:185-188`, `:37-41`; `frontend/src/pages/Login.tsx:178`; captura `evidencias/estados/12-teclado-foco-tab.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como pessoa usuária de teclado, quero pular o menu e ver sempre onde está o foco, para chegar ao conteúdo sem dezenas de Tabs.

#### Descrição
**Situação atual:** não há link de salto antes do `<aside>` (`AuthenticatedLayout.tsx:183-200`); na captura, após 6 Tabs o foco ainda está no menu. O anel de foco `#168a42` sobre `#1a3829` fica em ≈2,89:1 (`index.css:185-188`); nos campos o foco é só borda com sombra de 12% (`index.css:37-41`); o "Entrar" usa `focus:outline-none` com anel a 20% (`Login.tsx:178`). Confirmado no código e na tela.
**Impacto:** de 7 a 29 paradas de Tab antes do conteúdo; foco quase invisível no menu escuro.
**Solução proposta:** link "Pular para o conteúdo" (texto sugerido, validar com o PO) como primeiro foco, visível ao receber foco, apontando para `<main id>` com `tabIndex=-1`; anel claro sobre a sidebar (cor definida com o DS, ≥ 3:1 sobre `#1a3829`); `focus-visible` sólido de 2 px em campos e botões; remover o `focus:outline-none` do "Entrar".

#### Regras de UX/UI e restrições
- WCAG 2.4.1 (A) bloco de salto; 2.4.7 (AA) foco visível; 1.4.11 (AA) indicador ≥ 3:1.
- Preserva o anel verde atual nos fundos claros (ponto forte registrado).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário abre a página. 2. Percorre todo o menu com Tab.
**Depois:** 1. O primeiro Tab mostra "Pular para o conteúdo". 2. Enter leva o foco ao conteúdo.

#### Critérios de aceite
**Cenário 1 — Link de salto**
Dado `/base-instalada/geral` recém-carregada
Quando pressiono Tab uma vez
Então aparece "Pular para o conteúdo"
E ao pressionar Enter o foco vai para o `<main>`
E o próximo Tab chega ao campo de busca da lista

**Cenário 2 — Foco na sidebar**
Dado o foco num item do menu
Então o indicador de foco tem razão ≥ 3:1 contra `#1a3829`

**Cenário 3 — Foco em campos**
Dado o foco num campo de texto
Então há indicador de 2 px com razão ≥ 3:1 contra o fundo

**Cenário 4 — Login**
Dado a tela de login
Quando chego ao "Entrar" com Tab
Então o botão mostra indicador de foco com razão ≥ 3:1

#### Não escopo
- Ordem dos elementos do login (UX-019).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/layouts/AuthenticatedLayout.tsx`, `frontend/src/index.css`, `frontend/src/pages/Login.tsx`.
- **Histórias relacionadas:** UX-001, UX-004, UX-019.
- **Riscos de regressão:** `frontend/src/tests/AuthenticatedLayout.test.tsx` (ordem dos elementos).

#### Testes sugeridos
- Roteiro de teclado; medidor de contraste no foco; NVDA.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-13 | `frontend/src/index.css:185-188`; `frontend/src/layouts/AuthenticatedLayout.tsx:183-200` | Cenários 1 a 4 |

---

### UX-013 — [Melhoria UX/UI] Animações: movimento reduzido em drawers, modais e cartões

- **Tipo no Jira:** História
- **Épico:** EP-UX-02 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`
- **Origem/Evidência:** ACH-14 (FDA-33, UIA-22); `frontend/src/index.css:97-101`, `:53-55`, `:62-64`, `:110-113`; `frontend/src/layouts/AuthenticatedLayout.tsx:184`; sem captura (preferência do sistema não emulada)
- **Prioridade:** P3 · **Severidade:** 1 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como pessoa sensível a movimento que ativou "reduzir movimento" no sistema operacional, quero que drawers, modais e cartões não deslizem nem se movam, para usar o sistema sem desconforto.

#### Descrição
**Situação atual:** o bloco de movimento reduzido (`index.css:97-101`) não cobre `.animate-slide-in-right` (`:53-55`), `.animate-modal-in` (`:62-64`) nem `.card-lift` (`:110-113`); a largura da sidebar é animada (`AuthenticatedLayout.tsx:184`). Confirmado no código.
**Impacto:** desconforto para quem tem sensibilidade a movimento.
**Solução proposta:** bloco global sob `prefers-reduced-motion: reduce` que zera a duração das animações e transições de entrada, elevação e largura; com a preferência desligada, nada muda.

#### Regras de UX/UI e restrições
- WCAG 2.3.3 (AAA, recomendado). Indicadores de carregamento continuam comunicando o estado (sem depender de movimento contínuo).

#### Fluxo funcional / proposta de interação
**Antes:** 1. Com "reduzir movimento" ligado, o drawer desliza da direita.
**Depois:** 1. Com a preferência ligada, o drawer aparece sem deslizar.

#### Critérios de aceite
**Cenário 1 — Drawer**
Dado o navegador emulando `prefers-reduced-motion: reduce`
Quando abro o Novo Ativo
Então a duração computada da animação do painel é ≤ 0,01 ms

**Cenário 2 — Cartões e sidebar**
Dado a mesma emulação
Quando passo o mouse sobre um KPI do Dashboard e recolho o menu
Então o cartão não se desloca e a largura do menu muda sem transição

**Cenário 3 — Sem a preferência**
Dado o navegador sem a emulação
Então as animações continuam como hoje

#### Não escopo
- Redefinir tokens de movimento (pode vir com UX-032).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/index.css`, `frontend/src/layouts/AuthenticatedLayout.tsx`.
- **Histórias relacionadas:** UX-032.
- **Riscos de regressão:** `frontend/src/tests/Skeleton.test.tsx` (comportamento já coberto para skeletons).

#### Testes sugeridos
- Emulação no DevTools; inspeção do estilo computado.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-14 | `frontend/src/index.css:97-101` | Cenários 1 a 3 |

---

### UX-014 — [Melhoria UX/UI] Drawers e modais: confirmar antes de descartar alterações

- **Tipo no Jira:** História
- **Épico:** EP-UX-03 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `formularios`
- **Origem/Evidência:** ACH-15 (FDA-03, UXA-04, UXUI-07); `frontend/src/components/AppDrawer.tsx:34-36`, `:61-66`; `frontend/src/components/AppModal.tsx:35`; `frontend/src/pages/BaseInstalada.tsx:771-779`, `:1815-1817`; `frontend/src/pages/Settings.tsx:271-292`, `:1347`; captura `evidencias/estados/02-base-instalada-novo-ciclo.png`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador que preenche um ciclo com dados de NF e valores, quero ser avisado antes de perder o que digitei, para não refazer o trabalho por um clique acidental.

#### Descrição
**Situação atual:** o `AppDrawer` fecha com Esc e com clique no fundo, sem como desligar (`AppDrawer.tsx:34-36`, `:61-66`); o `AppModal` fecha no fundo por padrão (`AppModal.tsx:35`). O `closeModal` do ciclo zera o formulário sem perguntar (`BaseInstalada.tsx:771-779`), e o "Cancelar" chama o mesmo (`:1815-1817`). Em Papéis, trocar de papel (`Settings.tsx:1347`) recarrega a matriz e descarta as marcações (`:271-292`). Não há guarda de saída da página. Confirmado no código.
**Impacto:** um clique na área esmaecida ou um Esc apaga cerca de 25 campos, inclusive o XML colado, sem aviso.
**Solução proposta:** `AppDrawer` e `AppModal` passam a receber a informação de "há alterações"; com alterações, fundo, Esc, "X" e "Cancelar" abrem um `ConfirmDialog` "Descartar alterações?", com a mensagem "As alterações feitas neste formulário serão perdidas." e os botões "Continuar editando" e "Descartar" (texto sugerido, validar com o PO). Drawers de formulário não fecham pelo clique no fundo. Em Papéis, a troca de papel com a matriz alterada pede a mesma confirmação. Com alterações, o navegador avisa ao fechar ou recarregar a aba.

#### Regras de UX/UI e restrições
- Sem alterações, o fechamento continua imediato (sem diálogo).
- O foco do diálogo de descarte inicia em "Continuar editando" (ação segura).
- Aplicar em Novo/Editar Ciclo, Ativo, Cliente, Localidade, Filial, Webhook, modais de Contrato, Projeto e Cadastros, e Papéis. O Gerenciar Conta segue a UX-016.
- Preserva validações, gravação e regras de cada formulário.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador preenche "ID Pricing". 2. Clica fora do drawer. 3. O drawer fecha e os dados somem.
**Depois:** 1. O operador preenche "ID Pricing". 2. Clica fora. 3. O drawer continua aberto; com Esc ou "Cancelar" aparece "Descartar alterações?".

#### Critérios de aceite
**Cenário 1 — Clique no fundo com alteração**
Dado o drawer de Novo Ciclo com "ID Pricing" preenchido
Quando clico no fundo esmaecido
Então o drawer continua aberto e o valor digitado continua no campo

**Cenário 2 — Esc ou Cancelar com alteração**
Dado o mesmo drawer com alteração
Quando pressiono Esc ou aciono "Cancelar"
Então aparece o diálogo "Descartar alterações?" com o foco em "Continuar editando"
E ao acionar "Continuar editando" volto ao drawer com os valores preservados

**Cenário 3 — Descartar**
Dado o diálogo de descarte aberto
Quando aciono "Descartar"
Então o drawer fecha e, ao abrir de novo o Novo Ciclo, os campos estão vazios

**Cenário 4 — Sem alteração**
Dado o drawer de Novo Ativo aberto sem nada digitado
Quando pressiono Esc
Então o drawer fecha sem diálogo

**Cenário 5 — Troca de papel**
Dado `/settings/roles` com um checkbox da matriz alterado e não salvo
Quando clico em outro papel na lista
Então aparece "Descartar alterações?"
E "Continuar editando" mantém o papel atual e a marcação feita

**Cenário 6 — Saída da página**
Dado um formulário com alterações
Quando tento recarregar a aba do navegador
Então o navegador exibe o aviso nativo de saída

#### Não escopo
- Rascunho automático do formulário.
- "Gerenciar Conta" (UX-016).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/components/AppDrawer.tsx`, `AppModal.tsx`, `ConfirmDialog.tsx`; formulários em `frontend/src/pages/` (BaseInstalada, BaseInstaladaProjeto, Ativos, Clientes, Localidades, Filiais, Contratos, Projetos, CadastrosAuxiliares, WebhooksEventos, Settings).
- **Histórias relacionadas:** UX-009, UX-016, UX-017.
- **Riscos de regressão:** testes que fecham drawers depois de digitar (`frontend/src/tests/AppComponents.test.tsx`, `frontend/src/tests/BaseInstalada.test.tsx`, `frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/Clientes.test.tsx`, `frontend/src/tests/Localidades.test.tsx`).

#### Testes sugeridos
- Testes de componente (fundo, Esc, Cancelar com e sem alteração); roteiro manual nos formulários citados.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-15 | `frontend/src/components/AppDrawer.tsx:61-66`; `frontend/src/pages/BaseInstalada.tsx:771-779` | Cenários 1 a 6 |

---

### UX-015 — [Melhoria UX/UI] Formulários: validação completa com erro junto ao campo

- **Tipo no Jira:** História
- **Épico:** EP-UX-03 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `formularios`, `acessibilidade`
- **Origem/Evidência:** ACH-16 (FDA-04, UXA-05, UXUI-16, UIA-08); `frontend/src/pages/BaseInstalada.tsx:810-815`, `:1828-1832`; `frontend/src/pages/Ativos.tsx:234-236`, `:527-531`; capturas `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.png`, `evidencias/estados/06-ativos-novo-validacao-vazia.png`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** UX-007 (o campo precisa de `id` e de `aria-describedby` para ligar a mensagem)

#### História do usuário
Como operador, quero ver de uma vez todos os campos que faltam, junto de cada campo, para corrigir tudo numa única tentativa.

#### Descrição
**Situação atual:** o salvamento para no primeiro erro (`BaseInstalada.tsx:810-815`; `Ativos.tsx:234-236`) e mostra uma frase num banner no topo do corpo rolável (`BaseInstalada.tsx:1828-1832`; `Ativos.tsx:527-531`), sem marcar o campo. Na captura do Novo Ativo vazio aparece só "Descrição é obrigatória.", embora "Modelo *" também esteja vazio. Não há `aria-invalid` nem `role="alert"`. A mensagem expõe "monitoramento = NAO" (`BaseInstalada.tsx:813`). Confirmado no código e na tela.
**Impacto:** ciclo de tentativa e erro; com o drawer rolado, "Salvar" parece não reagir; o leitor de tela não anuncia o erro.
**Solução proposta:** validar todos os obrigatórios de uma vez; mensagem sob cada campo, com borda e ícone, `aria-invalid="true"` e `aria-describedby`; ao salvar, rolar até o primeiro campo inválido e focá-lo; resumo no topo com `role="alert"` (ex.: "2 campos precisam de atenção", texto sugerido, validar com o PO); revalidar ao sair do campo depois da primeira tentativa. Mensagem sem código: "Informe o motivo quando o monitoramento for “Não”." (texto sugerido, validar com o PO). Começar por Novo Ciclo e Novo Ativo e estender aos demais formulários (Clientes, Localidades, Filiais, Contratos, Projetos, Cadastros, Webhooks, Gerenciar Conta).

#### Regras de UX/UI e restrições
- WCAG 3.3.1 (A), 3.3.3 (AA), 4.1.3 (AA), 1.4.1 (A) erro não só por cor.
- As mensagens de obrigatoriedade existentes ("Descrição é obrigatória.", "Modelo é obrigatório.", "Ativo é obrigatório.") são mantidas.
- Erros devolvidos pela API continuam no banner do topo, agora anunciados.
- Preserva regras de obrigatoriedade e valores digitados.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador salva o Novo Ativo vazio. 2. Vê "Descrição é obrigatória.". 3. Corrige, salva e só então vê "Modelo é obrigatório.".
**Depois:** 1. O operador salva vazio. 2. Vê as duas mensagens sob os campos e o foco vai para "Descrição".

#### Critérios de aceite
**Cenário 1 — Todos os erros de uma vez**
Dado o drawer de Novo Ativo vazio
Quando aciono "Salvar"
Então aparecem ao mesmo tempo "Descrição é obrigatória." sob "Descrição *" e "Modelo é obrigatório." sob "Modelo *"
E os dois campos têm `aria-invalid="true"` e `aria-describedby` apontando para a mensagem
E o foco está em "Descrição"
E nenhuma requisição de gravação é enviada

**Cenário 2 — Resumo anunciado**
Dado o cenário anterior
Então um resumo com a quantidade de campos com erro aparece no topo com `role="alert"` e é anunciado pelo NVDA

**Cenário 3 — Formulário rolado**
Dado o Novo Ciclo rolado até o fim com "Ativo *" vazio
Quando aciono "Salvar"
Então o corpo do drawer rola até "Ativo *" e o foco vai para ele

**Cenário 4 — Correção**
Dado um campo com erro
Quando o preencho e saio dele
Então a mensagem do campo some e `aria-invalid` deixa de ser "true"

**Cenário 5 — Erro da API**
Dado um formulário válido e a API respondendo erro
Então a mensagem da API aparece no banner do topo com `role="alert"`

#### Não escopo
- Mudar regras de obrigatoriedade ou validações da API.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** componente de campo da UX-007; `frontend/src/pages/BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `Ativos.tsx` e demais formulários; `frontend/src/components/UserAccessDrawer.tsx`.
- **Histórias relacionadas:** UX-007, UX-016, UX-020, UX-023, UX-035.
- **Riscos de regressão:** testes que procuram o texto do banner (`frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/BaseInstalada.test.tsx`, `frontend/src/tests/BaseInstalada-fiscal.test.tsx`).

#### Testes sugeridos
- Testes de formulário com submissão vazia; NVDA; roteiro com o drawer rolado.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-16 | `frontend/src/pages/Ativos.tsx:234-236`; `frontend/src/pages/BaseInstalada.tsx:1828-1832` | Cenários 1 a 5 |

---

### UX-016 — [Melhoria UX/UI] Gerenciar Conta: salvamento único e aviso de alterações pendentes

- **Tipo no Jira:** História
- **Épico:** EP-UX-03 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `formularios`, `acessos`
- **Origem/Evidência:** ACH-17 (FDA-06, UXA-08, UXUI-08, UIA-18); `frontend/src/components/UserAccessDrawer.tsx:475-483`, `:524-532`, `:443-451`, `:436-442`, `:278-280`, `:324-327`; captura `evidencias/estados/07-settings-users-acesso.png`
- **Prioridade:** P0 · **Severidade:** 3 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como administrador de acessos, quero salvar dados, status e acessos de um usuário com um único comando e ser avisado do que ainda não foi salvo, para não deixar um acesso ativo achando que o revoguei.

#### Descrição
**Situação atual:** o drawer tem "Salvar Dados" (`UserAccessDrawer.tsx:475-483`), "Salvar Status" (`:524-532`) e "Salvar Acessos" no rodapé (`:443-451`), único botão com cara de "salvar tudo". "Fechar" não verifica nada (`:436-442`). Remover uma BU só muda o estado local até "Salvar Acessos" (`:278-280`). A validação dos dados vai para toast (`:324-327`). Confirmado no código e na tela.
**Impacto:** o admin edita nome e status, clica no botão do rodapé e fecha: nome e status se perdem. Ou remove uma BU e fecha: o acesso continua ativo (risco de segurança operacional).
**Solução proposta (opção A, preferida; validar com o PO):** um único "Salvar alterações" no rodapé (texto sugerido, validar com o PO), habilitado só quando algo mudou, que chama em sequência os salvamentos existentes apenas das seções alteradas (dados, status, acessos), sem mudar a API. Cada seção alterada mostra "Alterações não salvas" (texto sugerido). "Fechar" com pendências pede confirmação (padrão da UX-014). Erros de validação aparecem sob o campo, não em toast. Se uma das chamadas falhar, a mensagem diz qual seção falhou e o marcador continua nela. **Opção B:** manter os botões por seção, desabilitados quando a seção está intacta, com o marcador e a confirmação ao fechar.

#### Regras de UX/UI e restrições
- Nenhuma regra de permissão, de acesso por projeto ou de usuário AD muda (campos bloqueados para AD continuam bloqueados).
- A validação existente de acesso por projeto ("Acesso por projetos requer pelo menos 1 projeto…") é mantida.
- A exclusão do usuário segue a UX-018. Impedir autoexclusão ou autobloqueio é decisão pendente do PO (fora desta história).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O admin remove a BU ALMAQ. 2. Clica em "Fechar". 3. O drawer fecha e nada foi salvo.
**Depois:** 1. O admin remove a BU. 2. A seção de acessos mostra "Alterações não salvas". 3. Ao clicar em "Fechar", o sistema pergunta se quer descartar; ao clicar em "Salvar alterações", salva e mostra o resultado.

#### Critérios de aceite
**Cenário 1 — Nada alterado**
Dado o drawer de um usuário recém-aberto
Então "Salvar alterações" está desabilitado

**Cenário 2 — Marcadores de pendência**
Dado que alterei "Cargo / Função" e removi uma BU
Então as seções "Dados do Usuário" e de acessos mostram "Alterações não salvas"
E "Salvar alterações" fica habilitado

**Cenário 3 — Salvar só o que mudou**
Dado o cenário anterior
Quando aciono "Salvar alterações"
Então são enviadas apenas as requisições de dados do usuário e de acessos (a de status não é enviada)
E aparece uma mensagem de sucesso e os marcadores somem

**Cenário 4 — Fechar com pendência**
Dado que removi uma BU e não salvei
Quando aciono "Fechar"
Então aparece "Descartar alterações?"
E ao acionar "Descartar" o drawer fecha sem enviar requisição

**Cenário 5 — Validação junto ao campo**
Dado um usuário local com "Nome" apagado
Quando aciono "Salvar alterações"
Então aparece uma mensagem sob "Nome" e nenhuma requisição é enviada

**Cenário 6 — Falha parcial**
Dado que alterei status e acessos e a requisição de status responde erro
Então a mensagem identifica a seção "Status de Acesso"
E o marcador "Alterações não salvas" continua nessa seção

#### Não escopo
- Impedir autoexclusão/autobloqueio; mudar endpoints ou regras de acesso.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/components/UserAccessDrawer.tsx`, `frontend/src/pages/Settings.tsx`.
- **Histórias relacionadas:** UX-014, UX-015, UX-018, UX-023.
- **Riscos de regressão:** `frontend/src/tests/UserAccessDrawer.test.tsx`, `frontend/src/pages/__tests__/SettingsUsers.test.tsx` (procuram "Salvar Dados", "Salvar Status", "Salvar Acessos").

#### Testes sugeridos
- Testes de componente com chamadas simuladas (quais requisições saem em cada cenário); roteiro manual com usuário local e usuário AD.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-17 | `frontend/src/components/UserAccessDrawer.tsx:436-451`, `:278-280` | Cenários 1 a 6 |

---

### UX-017 — [Melhoria UX/UI] Sessão: aviso antes da expiração com "Continuar conectado"

- **Tipo no Jira:** História
- **Épico:** EP-UX-03 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`
- **Origem/Evidência:** ACH-18 (UXA-09, FDA-24, UIA-21); `frontend/src/hooks/useSessionTimeout.ts:6`, `:61-70`; `frontend/src/layouts/AuthenticatedLayout.tsx:48-53`; `frontend/src/pages/Login.tsx:116-121`; sem captura (tempo de inatividade não atingido)
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador que às vezes sai da tela para buscar documentos, quero ser avisado antes de a sessão expirar e poder continuar, para não perder o formulário que estava preenchendo.

#### Descrição
**Situação atual:** o hook verifica a inatividade a cada 30 s e, no limite, chama o logout direto (`useSessionTimeout.ts:61-70`, `AuthenticatedLayout.tsx:48-53`). Só clique, tecla, ponteiro e rolagem contam como atividade (`useSessionTimeout.ts:6`). A explicação aparece só na tela de login (`Login.tsx:116-121`). Confirmado no código.
**Impacto:** perda do formulário em edição sem chance de reagir. Falha WCAG 2.2.1 (A).
**Solução proposta:** o hook avisa um tempo antes do limite (sugestão: 2 minutos, constante a validar); diálogo "Sua sessão vai expirar" com contagem regressiva ("A sessão será encerrada em 1:59 por inatividade.") e os botões "Continuar conectado" e "Sair" (textos sugeridos, validar com o PO). "Continuar conectado" reinicia o contador. O tempo configurado não muda.

#### Regras de UX/UI e restrições
- WCAG 2.2.1 (A): pelo menos 20 s para reagir. O título é anunciado ao abrir; a contagem não é anunciada a cada segundo.
- Foco inicial em "Continuar conectado".
- Se for preciso renovar o token ao continuar, isso é dependência a confirmar com o backend.
- Preserva o tempo de inatividade configurado e a mensagem atual pós-logout.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador fica inativo. 2. É deslogado sem aviso. 3. Vê a mensagem só no login.
**Depois:** 1. O operador fica inativo. 2. Dois minutos antes, aparece o aviso. 3. Ele aciona "Continuar conectado" e segue no formulário.

#### Critérios de aceite
**Cenário 1 — Aviso antes do limite**
Dado um tempo de inatividade configurado de X minutos
Quando fico X − 2 minutos sem interagir
Então o diálogo de aviso aparece entre 150 s e 90 s antes do logout (a verificação ocorre a cada 30 s)
E o foco está em "Continuar conectado"

**Cenário 2 — Continuar**
Dado o aviso aberto
Quando aciono "Continuar conectado"
Então o diálogo fecha, não há logout no horário anterior e o contador recomeça

**Cenário 3 — Sem reação**
Dado o aviso aberto
Quando não faço nada até o limite
Então sou deslogado e o login mostra "Sua sessão expirou por inatividade. Faça login novamente." (texto existente)

**Cenário 4 — Sair**
Dado o aviso aberto
Quando aciono "Sair"
Então a sessão termina imediatamente

**Cenário 5 — Configuração preservada**
Dado o mesmo usuário
Então o valor de inatividade usado pelo sistema é o mesmo de antes da mudança

#### Não escopo
- Mudar o tempo de inatividade; salvar rascunho automático.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/hooks/useSessionTimeout.ts`, `frontend/src/layouts/AuthenticatedLayout.tsx`, `frontend/src/components/AppModal.tsx`.
- **Histórias relacionadas:** UX-009, UX-014.
- **Riscos de regressão:** `frontend/src/tests/SessionTimeout.test.tsx`.

#### Testes sugeridos
- Testes com temporizadores simulados; homologação com tempo de inatividade reduzido; NVDA no aviso.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-18 | `frontend/src/hooks/useSessionTimeout.ts:61-70` | Cenários 1 a 5 |

---

### UX-018 — [Melhoria UX/UI] Ações destrutivas: ícone, título e botões com o resultado; fim do `window.confirm`

- **Tipo no Jira:** História
- **Épico:** EP-UX-03 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `formularios`, `conteudo`
- **Origem/Evidência:** ACH-19 (UXA-07, FDA-08, UXUI-35, UXUI-36, UIA-19, FDA-11, UXA-08, UIA-04); `frontend/src/components/ConfirmDialog.tsx:35-36`; `frontend/src/pages/Ativos.tsx:318-324`, `:481-489`, `:283`; `frontend/src/pages/Contratos.tsx:288-294`; `frontend/src/pages/Filiais.tsx:419-421`; `frontend/src/components/UserAccessDrawer.tsx:397`; capturas `evidencias/desktop/ativos.png`, `evidencias/desktop/ativos.aria.txt`, `evidencias/estados/07-settings-users-acesso.png`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** — (os textos dependem da decisão P-14 do PO)

#### História do usuário
Como operador ou administrador, quero que cada ação destrutiva diga exatamente o que vai acontecer, com o mesmo verbo no botão, no diálogo e no aviso, para não inativar, cancelar ou excluir por engano.

#### Descrição
**Situação atual:** o diálogo usa "Confirmar"/"Cancelar" por padrão (`ConfirmDialog.tsx:35-36`) e as telas não personalizam: "Confirmar ação" + "Deseja inativar o ativo…? Esta ação não pode ser desfeita." (`Ativos.tsx:318-324`); em Contratos, o botão "Cancelar" do diálogo aborta o "cancelar contrato" (`Contratos.tsx:288-294`). A lixeira significa inativar, cancelar e remover (`Ativos.tsx:481-489`, `Contratos.tsx:444`, `Filiais.tsx:291`). Há verbos trocados: "Remover Filial" com botão "Inativar" (`Filiais.tsx:419-421`), "Inativar" com toast "Ativo baixado com sucesso." (`Ativos.tsx:283`). Quatro `window.confirm` (`UserAccessDrawer.tsx:397`, `Settings.tsx:307`, `WebhooksEventos.tsx:331`, `:343`). Confirmado no código e na tela; reversibilidade de "inativar" pendente com o PO.
**Impacto:** dúvida entre excluir, inativar, baixar e cancelar; clique reflexo em "Confirmar"; diálogo do navegador fora do padrão.
**Solução proposta:** ícone por semântica (lixeira só para exclusão definitiva; inativar e cancelar com ícones próprios do lucide); título e botão com verbo + objeto e saída "Voltar" quando a ação se chamar "Cancelar…"; mesmo verbo no botão da linha, no diálogo e no toast; frase de reversibilidade conforme a regra do PO; `loading` passado ao diálogo; `ConfirmDialog` no lugar dos quatro `window.confirm`. Textos sugeridos (validar com o PO):

| Tela | Botão da linha | Título e botão de confirmação | Saída | Aviso de sucesso |
|---|---|---|---|---|
| Ativos | "Inativar" | "Inativar ativo" | "Voltar" | "Ativo inativado." |
| Clientes, Cadastros | "Inativar" | "Inativar <entidade>" | "Voltar" | "<Entidade> inativado(a)." |
| Contratos, Projetos | "Cancelar contrato" / "Cancelar projeto" | "Cancelar contrato" / "Cancelar projeto" | "Voltar" | "Contrato cancelado." / "Projeto cancelado." |
| Base Instalada | "Cancelar ciclo" | "Cancelar ciclo" | "Voltar" | "Ciclo cancelado." |
| Filiais | verbo único definido pelo PO ("Inativar" ou "Remover") | idem | "Voltar" | idem |
| Usuários | "Excluir usuário" | "Excluir usuário" + consequência definida pelo PO | "Voltar" | "Usuário excluído com sucesso." (texto existente) |
| Papéis | "Excluir perfil" | "Excluir perfil" | "Voltar" | — |
| Webhooks | "Reprocessar entrega" / "Cancelar entrega" | idem, sem "PENDING" na mensagem | "Voltar" | — |

#### Regras de UX/UI e restrições
- O foco inicial do diálogo destrutivo fica na saída segura ("Voltar").
- Variante de perigo com contraste ≥ 4,5:1 (UX-008).
- Preserva as ações, as permissões e as chamadas à API.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador clica na lixeira de um ativo. 2. Vê "Confirmar ação". 3. Clica em "Confirmar" e recebe "Ativo baixado com sucesso.".
**Depois:** 1. O operador clica em "Inativar". 2. Vê "Inativar ativo" com a consequência. 3. Confirma "Inativar ativo" e recebe "Ativo inativado.".

#### Critérios de aceite
**Cenário 1 — Ativos**
Dado `/ativos`
Quando aciono a ação de inativar de uma linha
Então o ícone da ação não é a lixeira
E o diálogo tem título "Inativar ativo", botão de confirmação "Inativar ativo" e saída "Voltar"
E após confirmar o aviso usa o mesmo verbo

**Cenário 2 — Contratos sem ambiguidade**
Dado o diálogo de cancelamento de contrato aberto
Então nenhum botão do diálogo tem o rótulo "Cancelar" isolado
E a saída se chama "Voltar"

**Cenário 3 — Sem `window.confirm`**
Dado o código de `frontend/src`
Então a busca por `window.confirm` retorna 0 ocorrências
E excluir usuário, excluir perfil e reprocessar/cancelar entrega usam o `ConfirmDialog`

**Cenário 4 — Clique duplo**
Dado um diálogo destrutivo aberto
Quando aciono a confirmação duas vezes seguidas
Então só uma requisição é enviada e o botão mostra "Aguarde..." (texto existente)

**Cenário 5 — Reversibilidade**
Dado a decisão do PO registrada para inativar, cancelar e excluir
Então a frase de reversibilidade de cada diálogo corresponde à decisão (ex.: sem "não pode ser desfeita" se inativar for reversível)

#### Não escopo
- Mudar regras de inativação, cancelamento ou exclusão; mostrar contagem de vínculos (depende de API).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/components/ConfirmDialog.tsx`; `frontend/src/pages/Ativos.tsx`, `Clientes.tsx`, `Contratos.tsx`, `Projetos.tsx`, `Localidades.tsx`, `Filiais.tsx`, `CadastrosAuxiliares.tsx`, `BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `Settings.tsx`, `WebhooksEventos.tsx`; `frontend/src/components/UserAccessDrawer.tsx`.
- **Histórias relacionadas:** UX-008, UX-011, UX-016, UX-037.
- **Riscos de regressão:** testes que procuram "Confirmar ação", "Confirmar" ou o toast atual (`frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/Contratos.test.tsx`, `frontend/src/tests/Filiais.test.tsx`, `frontend/src/tests/Clientes.test.tsx`, `frontend/src/tests/UserAccessDrawer.test.tsx`).

#### Testes sugeridos
- Testes por tela (título, botões, aviso); busca automatizada por `window.confirm`; NVDA no diálogo de perigo.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-19 | `frontend/src/pages/Ativos.tsx:318-324`; `frontend/src/components/ConfirmDialog.tsx:35-36`; `frontend/src/components/UserAccessDrawer.tsx:397` | Cenários 1 a 5 |

---

### UX-019 — [Melhoria UX/UI] Login: preenchimento automático, rótulos e ordem de Tab

- **Tipo no Jira:** História
- **Épico:** EP-UX-03 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessibilidade`
- **Origem/Evidência:** ACH-20 (FDA-25, UXA-26, UXUI-20, UIA-20); `frontend/src/pages/Login.tsx:89-93`, `:111`, `:123-128`, `:139-150`, `:151-154`, `:160-162`, `:164-172`, `:187`; capturas `evidencias/desktop/login.png`, `evidencias/desktop/login.aria.txt`, `evidencias/mobile/login.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como qualquer pessoa usuária, quero que o login aceite o gerenciador de senhas e siga a ordem natural dos campos, para entrar mais rápido e sem erros.

#### Descrição
**Situação atual:** sem `autoComplete` e sem `htmlFor` (`Login.tsx:139-150`, `:164-172`); a dica com link fica entre os campos (`:151-154`) e "Esqueceu a senha?" vem antes do campo de senha (`:160-162`), então o Tab passa por dois links antes da senha; imagem decorativa com `alt="Plano de Fundo"` (`:89-93`); título em h2, sem h1 (`:111`); erro sem `role="alert"` (`:123-128`); dois links para o mesmo cadastro (`:153`, `:187`). Confirmado no código e na tela.
**Impacto:** o gerenciador de senhas não preenche; o Tab cai em links; o leitor anuncia uma imagem irrelevante e não anuncia o erro.
**Solução proposta:** `autoComplete="username"` e `"current-password"`; rótulos associados; `alt=""` na imagem; título "Gestão de Base Instalada" como h1 (mesmo visual); erro com `role="alert"`; dica acima do formulário ou depois da senha; "Esqueceu a senha?" depois do campo de senha na ordem do DOM; um único link de cadastro ("Solicitar cadastro", texto existente); botão "Mostrar senha" com `aria-pressed` (texto sugerido, validar com o PO).

#### Regras de UX/UI e restrições
- WCAG 1.3.5 (AA) finalidade da entrada; 2.4.3 (A) ordem do foco; 1.1.1 (A) imagem decorativa; 4.1.3 (AA) mensagem de erro.
- Preserva o fluxo de autenticação, as mensagens de erro higienizadas e a mensagem de sessão expirada.
- O texto de "Esqueceu a senha?" para usuário de rede depende de decisão do PO (P-20).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário digita o login. 2. Tab vai para "solicite seu acesso". 3. Mais um Tab para "Esqueceu a senha?". 4. Só então a senha.
**Depois:** 1. O usuário digita o login. 2. Tab vai para a senha. 3. Tab vai para "Mostrar senha" e depois para "Entrar".

#### Critérios de aceite
**Cenário 1 — Nomes e preenchimento automático**
Dado a tela de login
Então a árvore de acessibilidade mostra `textbox "Login"` e o campo de senha com nome "Senha"
E os campos têm `autocomplete="username"` e `autocomplete="current-password"`

**Cenário 2 — Ordem de Tab**
Dado o foco no campo de login
Quando pressiono Tab repetidamente
Então a ordem é: Senha → Mostrar senha → Entrar → Esqueceu a senha? → Solicitar cadastro

**Cenário 3 — Imagem, título e erro**
Dado a tela de login
Então a imagem de fundo não aparece na árvore de acessibilidade
E existe um heading de nível 1
E ao errar a senha a mensagem de erro é anunciada (`role="alert"`)

**Cenário 4 — Um link de cadastro**
Dado a tela de login
Então existe um único link para `/register`

**Cenário 5 — Celular**
Dado uma janela de 390×844
Então o login não tem rolagem horizontal e todos os elementos continuam visíveis

#### Não escopo
- Mudar o fluxo de redefinição de senha ou a autenticação AD/LDAP.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Login.tsx`.
- **Histórias relacionadas:** UX-007, UX-012.
- **Riscos de regressão:** `frontend/src/pages/__tests__/Login.test.tsx` (procura placeholders e links).

#### Testes sugeridos
- Teste do login com `getByLabelText`; roteiro de Tab; gerenciador de senhas do navegador; NVDA.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-20 | `frontend/src/pages/Login.tsx:139-172` | Cenários 1 a 5 |

---

### UX-020 — [Melhoria UX/UI] Novo Ciclo: seções recolhíveis e ajuda nos campos de domínio

- **Tipo no Jira:** História
- **Épico:** EP-UX-03 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `formularios`
- **Origem/Evidência:** ACH-21 (UXUI-37, FDA-31); `frontend/src/pages/BaseInstalada.tsx:1807-1812`, `:1847`, `:1944-1950`, `:1979-1988`, `:1992`; captura `evidencias/estados/02-base-instalada-novo-ciclo.png` (+ `.aria.txt`)
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador que cadastra ciclos, quero ver primeiro os campos essenciais e abrir os blocos de NF e financeiro quando precisar, com ajuda nos campos de domínio, para preencher sem me perder.

#### Descrição
**Situação atual:** o Novo Ciclo é um drawer `xl` (`BaseInstalada.tsx:1807-1812`) com cerca de 25 campos em rolagem única e grade de duas colunas fixa (`:1847`). ID Pricing e Serial Lógico não têm dica nem exemplo (`:1979-1988`); Status Operacional também não (`:1944-1950`). O bloco de NF começa em `:1992`. Confirmado no código e na tela.
**Impacto:** os 2 campos obrigatórios se perdem entre cerca de 23 opcionais; operador novo não sabe o formato do ID Pricing.
**Solução proposta:** agrupar os campos em seções com título (agrupamento sugerido, validar com o PO: "Ciclo", "NF de envio", "Financeiro", "Troca técnica"); no cadastro, seções opcionais vazias começam recolhidas; na edição, seções com dados começam abertas; seção com erro abre sozinha. Texto de apoio sob ID Pricing e Serial Lógico (conteúdo definido pelo PO), ligado por `aria-describedby`. Abaixo de 640 px, uma coluna. O mesmo vale para `BaseInstaladaProjeto.tsx`, que repete o formulário.

#### Regras de UX/UI e restrições
- Seções como disclosure (`aria-expanded`, `aria-controls`).
- Preserva campos, valores, payload, regras de obrigatoriedade e o preenchimento automático pelo XML da NF-e.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador abre o Novo Ciclo. 2. Rola por 25 campos. 3. Procura o que é obrigatório.
**Depois:** 1. O operador abre o Novo Ciclo. 2. Vê a seção "Ciclo" com "Ativo *" e as demais recolhidas. 3. Abre "NF de envio" quando precisa.

#### Critérios de aceite
**Cenário 1 — Cadastro**
Dado que abro o Novo Ciclo em 1440×900
Então a seção "Ciclo" está aberta
E as seções opcionais estão recolhidas, com `aria-expanded="false"`

**Cenário 2 — Edição**
Dado um ciclo com NF de envio preenchida
Quando abro "Editar Ciclo"
Então a seção "NF de envio" já aparece aberta

**Cenário 3 — Erro em seção recolhida**
Dado um campo obrigatório dentro de uma seção recolhida
Quando aciono "Salvar" com ele vazio
Então a seção abre e o foco vai para o campo (com a UX-015)

**Cenário 4 — Ajuda**
Dado a seção "Ciclo" aberta
Então "ID Pricing" e "Serial Lógico" mostram o texto de apoio aprovado pelo PO, ligado ao campo por `aria-describedby`

**Cenário 5 — Celular**
Dado uma janela de 390 px
Então os campos aparecem em uma coluna, sem rolagem horizontal

**Cenário 6 — XML preservado**
Dado o XML de uma NF-e colado no campo próprio
Então número, série, data e chave continuam preenchidos automaticamente

#### Não escopo
- Mudar campos, regras ou o cálculo de valores.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/BaseInstalada.tsx`, `frontend/src/pages/BaseInstaladaProjeto.tsx`.
- **Histórias relacionadas:** UX-015, UX-021, UX-035.
- **Riscos de regressão:** `frontend/src/tests/BaseInstalada.test.tsx`, `frontend/src/tests/BaseInstalada-fiscal.test.tsx`, `frontend/src/tests/BaseInstaladaProjeto.test.tsx` (campos dentro de seções recolhidas).

#### Testes sugeridos
- Teste moderado com 3 a 5 operadores (tempo para cadastrar um ciclo, antes e depois); testes de formulário; NVDA nas seções.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-21 | `frontend/src/pages/BaseInstalada.tsx:1847`, `:1979-1988` | Cenários 1 a 6 |

---

### UX-021 — [Melhoria UX/UI] Novo Ciclo: "Motivo" sem valor pré-selecionado, se o PO confirmar

- **Tipo no Jira:** História
- **Épico:** EP-UX-03 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `formularios`
- **Origem/Evidência:** ACH-22 (UXA-18); `frontend/src/pages/BaseInstalada.tsx:118-119`, `:61`, `:812`, `:1965-1972`; captura `evidencias/estados/02-base-instalada-novo-ciclo.png`
- **Prioridade:** P3 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** — (exige decisão P-13 do PO)

#### História do usuário
Como gestor que acompanha os indicadores de monitoramento, quero que o operador escolha conscientemente o motivo de um ciclo sem monitoramento, para que os números reflitam a realidade.

#### Descrição
**Situação atual:** o formulário vazio começa com `monitoramento: 'NAO'` e `motivo_monitoramento: 'UBS'` (`BaseInstalada.tsx:118-119`); o campo "Motivo *" já aparece preenchido (`:1965-1972`). A validação existente exige motivo quando o monitoramento é "Não" (`:812`), mas o padrão a satisfaz sempre. Pendente de validação: o padrão pode ser intencional.
**Impacto:** o operador pode salvar "UBS" sem decidir, o que distorce os indicadores.
**Solução proposta:** registrar a decisão do PO. Se o padrão não for intencional, o "Motivo" começa sem seleção, com a opção "Selecione o motivo" (texto sugerido, validar com o PO), e a regra existente passa a exigir a escolha. Se for intencional, a história é encerrada sem mudança de código, com a decisão registrada.

#### Regras de UX/UI e restrições
- Não muda os valores possíveis nem a regra de obrigatoriedade; só o valor inicial.
- O padrão do campo "Monitoramento" só muda se o PO decidir.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador abre o Novo Ciclo. 2. "Motivo" já mostra "UBS". 3. Salva sem perceber.
**Depois:** 1. O operador abre o Novo Ciclo. 2. "Motivo" mostra "Selecione o motivo". 3. Ao salvar sem escolher, recebe a mensagem sob o campo.

#### Critérios de aceite
**Cenário 1 — Sem pré-seleção**
Dado a decisão do PO de que o padrão não é intencional
Quando abro o Novo Ciclo com Monitoramento "Não"
Então "Motivo" mostra "Selecione o motivo" e nenhum valor está selecionado

**Cenário 2 — Escolha obrigatória**
Dado o cenário anterior
Quando aciono "Salvar" sem escolher o motivo
Então aparece a mensagem de obrigatoriedade sob "Motivo" e nenhuma requisição é enviada

**Cenário 3 — Edição preservada**
Dado um ciclo já salvo com motivo "UBS"
Quando abro "Editar Ciclo"
Então o motivo "UBS" continua selecionado

#### Não escopo
- Rótulos de "UBS" e "REDE" (UX-035).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/BaseInstalada.tsx`, `frontend/src/pages/BaseInstaladaProjeto.tsx`.
- **Histórias relacionadas:** UX-015, UX-020, UX-035.
- **Riscos de regressão:** `frontend/src/tests/BaseInstalada.test.tsx` (valores iniciais do formulário).

#### Testes sugeridos
- Teste de formulário com valores iniciais; roteiro manual de cadastro.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-22 | `frontend/src/pages/BaseInstalada.tsx:118-119` | Cenários 1 a 3 |

---

### UX-022 — [Melhoria UX/UI] Filtros: intervalos de data com rótulo visível e linha que quebra

- **Tipo no Jira:** História
- **Épico:** EP-UX-03 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `formularios`
- **Origem/Evidência:** ACH-24 (UXA-21, UXUI-23, FDA-17, UIA-14); `frontend/src/pages/Projetos.tsx:321`, `:353`; `frontend/src/pages/Contratos.tsx:318`, `:356-371`; `frontend/src/pages/BaseInstalada.tsx:1221-1226`; capturas `evidencias/desktop/projetos.png`, `evidencias/desktop/contratos.png`, `evidencias/mobile/projetos.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como usuário que filtra projetos e contratos por período, quero ver qual data é "de" e qual é "até", sem a linha de filtros estourar, para filtrar sem adivinhar.

#### Descrição
**Situação atual:** o par de datas fica numa única célula da grade (`Contratos.tsx:356-371`, grade de 6 colunas em `:318`; `Projetos.tsx:321`), identificado só por `title` ("Data início (de)", "Data fim (até)", `Contratos.tsx:359`, `:366`; `Projetos.tsx:353`). O mesmo ocorre nos filtros avançados da Base Instalada (`BaseInstalada.tsx:1221-1226`). Nas capturas, as datas passam da borda da tabela. Confirmado no código e na tela.
**Impacto:** não se sabe qual data é qual sem passar o mouse; desalinhamento visível.
**Solução proposta:** rótulos visíveis usando os textos já existentes ("Data início (de)" e "Data fim (até)"), associados aos campos; o par ocupa duas colunas da grade ou quebra de linha; abaixo de 640 px, campos empilhados.

#### Regras de UX/UI e restrições
- WCAG 3.3.2 (A) rótulos ou instruções; 1.3.1 (A).
- Preserva os filtros enviados à API.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário vê dois campos de data sem rótulo. 2. Passa o mouse para descobrir qual é qual.
**Depois:** 1. O usuário vê "Data início (de)" e "Data fim (até)" acima dos campos.

#### Critérios de aceite
**Cenário 1 — Sem estouro**
Dado `/projetos` e `/contratos` em 1440×900
Então a borda direita da linha de filtros não passa da borda direita da tabela

**Cenário 2 — Rótulos visíveis**
Dado as mesmas telas
Então "Data início (de)" e "Data fim (até)" aparecem sem hover
E `getByLabelText("Data início (de)")` encontra o campo correspondente

**Cenário 3 — Celular**
Dado uma janela de 390 px
Então os campos de data aparecem empilhados e não há rolagem horizontal da página

**Cenário 4 — Base Instalada**
Dado "Filtros avançados" aberto em `/base-instalada/geral`
Então os dois campos de data têm rótulos visíveis

#### Não escopo
- Padrão de aplicação dos filtros (UX-031).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Projetos.tsx`, `Contratos.tsx`, `BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `IntegracoesEscopo.tsx`.
- **Histórias relacionadas:** UX-007, UX-031.
- **Riscos de regressão:** `frontend/src/tests/Projetos.test.tsx`, `frontend/src/tests/Contratos.test.tsx`.

#### Testes sugeridos
- Revisão visual em 1366, 1440 e 390 px; `getByLabelText` nos testes.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-24 | `frontend/src/pages/Contratos.tsx:356-371` | Cenários 1 a 4 |

---

### UX-023 — [Melhoria UX/UI] Toaster: notificações anunciadas, erros persistentes e acima dos drawers

- **Tipo no Jira:** História
- **Épico:** EP-UX-04 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `feedback`, `acessibilidade`
- **Origem/Evidência:** ACH-25 (UIA-09, FDA-12, UXUI-17, UXA-05); `frontend/src/components/ui/Toast.tsx:15`, `:54-61`; `frontend/src/pages/Settings.tsx:897`; `frontend/src/components/AppDrawer.tsx:55`; `frontend/src/components/UserAccessDrawer.tsx:325`; `frontend/src/pages/CadastrosAuxiliares.tsx:804`; captura `evidencias/estados/09-contratos-novo.png`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como qualquer pessoa usuária, inclusive de leitor de tela, quero saber se minha ação deu certo ou falhou e ter tempo de ler o erro, para agir com segurança.

#### Descrição
**Situação atual:** todos os toasts somem em 4 s, inclusive os de erro (`Toast.tsx:15`), e não têm `role` nem `aria-live` (`:54-61`). Cada página monta o próprio contêiner em `z-50` (`Settings.tsx:897`) ou no canto inferior (`CadastrosAuxiliares.tsx:804`), abaixo do drawer em `z-[1000]` (`AppDrawer.tsx:55`). O Gerenciar Conta envia validações para o toast (`UserAccessDrawer.tsx:325`). Confirmado no código; toast atrás do drawer é inferência fundamentada.
**Impacto:** o erro some antes de ser lido ou nem aparece com o drawer aberto; o leitor de tela não anuncia nada.
**Solução proposta:** um provedor único de toasts na raiz da aplicação, acima dos drawers e modais, numa posição única; sucesso e informação com `role="status"`, somem em 5 s e pausam no hover e no foco; erro com `role="alert"`, fica até o usuário fechar. Migrar os contêineres das páginas e o mini toast do favorito. Erros de formulário nunca só em toast (UX-015, UX-016).

#### Regras de UX/UI e restrições
- WCAG 4.1.3 (AA) mensagens de status; 2.2.1 (A) tempo ajustável.
- A posição única (ex.: canto superior direito no desktop, topo no celular) é definida com o DS.
- Preserva os textos atuais das mensagens.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O admin aciona um salvamento no Gerenciar Conta. 2. O erro aparece atrás do drawer e some em 4 s.
**Depois:** 1. O admin aciona o salvamento. 2. O erro aparece acima do drawer, é anunciado e fica até ele fechar.

#### Critérios de aceite
**Cenário 1 — Acima do drawer**
Dado o Gerenciar Conta aberto e a API respondendo erro ao salvar
Então o toast de erro fica visível sobre o drawer (o elemento no centro do toast é o próprio toast)

**Cenário 2 — Erro persistente**
Dado um toast de erro exibido
Quando espero 10 s
Então ele continua visível
E só fecha ao acionar "Fechar notificação"

**Cenário 3 — Sucesso temporário**
Dado um toast de sucesso exibido
Então ele some em cerca de 5 s
E não some enquanto o ponteiro ou o foco estiverem sobre ele

**Cenário 4 — Anúncio**
Dado o NVDA ativo
Quando crio um ativo com sucesso
Então "Ativo criado com sucesso." é anunciado sem mover o foco

**Cenário 5 — Contêiner único**
Dado qualquer tela
Então existe um único contêiner de toasts no documento

#### Não escopo
- Mudar o texto das mensagens de erro da API.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/components/ui/Toast.tsx`, novo provedor em `frontend/src/components/`, `frontend/src/App.tsx`, páginas com contêiner próprio, `frontend/src/components/FavoritePageButton.tsx`.
- **Histórias relacionadas:** UX-005, UX-015, UX-016, UX-026.
- **Riscos de regressão:** muitos testes procuram o texto do toast logo após a ação; `frontend/src/tests/FavoritePageButton.test.tsx`.

#### Testes sugeridos
- Testes do provedor (tempos, papéis ARIA); NVDA; erro simulado com drawer aberto.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-25 | `frontend/src/components/ui/Toast.tsx:15`, `:54-61`; `frontend/src/components/AppDrawer.tsx:55` | Cenários 1 a 5 |

---

### UX-024 — [Melhoria UX/UI] Configurações e rotas: aba ou rota inexistente com "Página não encontrada"

- **Tipo no Jira:** História
- **Épico:** EP-UX-04 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `feedback`, `navegacao`
- **Origem/Evidência:** ACH-26 (UXUI-02, UXA-20, UXUI-13, FDA-32, UIA-16); `frontend/src/pages/Settings.tsx:28`, `:903-910`, `:2128`; `frontend/src/App.tsx:84`, `:73`; `backend/src/services/HomeService.ts:55`, `:234` (dependência); capturas `evidencias/desktop/settings-ldap.png`, `evidencias/mobile/settings-ldap.png`, `evidencias/desktop/home.png`
- **Prioridade:** P0 · **Severidade:** 3 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como aprovador que entra pela Início, quero nunca cair numa tela em branco, para chegar à aprovação ou entender que o endereço mudou.

#### Descrição
**Situação atual:** `Settings` lê a aba da URL (`Settings.tsx:28`) e só renderiza `users`, `roles`, `bus`, `smtp`, `audit`, `security` e `auth` (a última em `:2128`), sem caso padrão; outra aba gera um cartão vazio (`:903-910`). O backend manda o atalho "Aprovar Usuários" e a pendência de aprovação para `/settings/approvals` (`HomeService.ts:55`, `:234`), mas a tela real é `/aprovacoes/usuarios` (`App.tsx:73`). Rotas inválidas vão para a Início sem aviso (`App.tsx:84`). Confirmado no código e na tela; o destino do atalho é inferência fundamentada.
**Impacto:** o caminho principal do aprovador termina numa tela vazia; links antigos e favoritos também.
**Solução proposta:** aba desconhecida mostra "Página não encontrada", com "Esta seção de Configurações não existe ou mudou de endereço." e um botão para a primeira aba que o usuário pode ver (textos sugeridos, validar com o PO). Rota inválida mostra página 404 com "Voltar ao início" (texto sugerido), sem redirecionar em silêncio. A correção do destino do atalho é do backend (OBS-02, dependência); um redirecionamento de compatibilidade `/settings/approvals` → `/aprovacoes/usuarios` no frontend pode ser avaliado com o time técnico.

#### Regras de UX/UI e restrições
- A página de "não encontrado" tem h1 e `document.title` próprios (com a UX-003).
- Preserva as abas válidas, as permissões e as rotas existentes.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O aprovador clica em "Aprovar Usuários" na Início. 2. Vê um cartão vazio.
**Depois (antes da correção do backend):** 1. O aprovador clica no atalho. 2. Vê "Página não encontrada" com um caminho de saída.
**Depois (com o backend corrigido):** 1. O aprovador clica no atalho. 2. Abre `/aprovacoes/usuarios`.

#### Critérios de aceite
**Cenário 1 — Aba desconhecida**
Dado que abro `/settings/ldap`
Então vejo o heading "Página não encontrada", o texto explicativo e um botão para a primeira aba permitida
E não há cartão vazio

**Cenário 2 — Rota inexistente**
Dado que abro `/rota-que-nao-existe`
Então vejo a página "Página não encontrada" com o link "Voltar ao início" apontando para `/`
E a URL continua sendo a digitada

**Cenário 3 — Atalho da Início**
Dado o backend ainda devolvendo `/settings/approvals`
Quando aciono "Aprovar Usuários" na Início
Então vejo a página de "não encontrado" com saída, e não uma tela vazia
E, depois da correção do backend (OBS-02), o mesmo atalho abre `/aprovacoes/usuarios`

**Cenário 4 — Abas válidas**
Dado as rotas `/settings/users`, `roles`, `bus`, `smtp`, `audit`, `security` e `auth`
Então cada uma continua mostrando o conteúdo de hoje

#### Não escopo
- Alterar o catálogo da Início no backend (OBS-02).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Settings.tsx`, `frontend/src/App.tsx`, nova página de "não encontrado".
- **Dependência externa:** correção da rota em `backend/src/services/HomeService.ts:55` e `:234` (time de backend).
- **Histórias relacionadas:** UX-003, UX-025.
- **Riscos de regressão:** `frontend/src/pages/__tests__/SettingsUsers.test.tsx`, `frontend/src/tests/Home.test.tsx`.

#### Testes sugeridos
- Teste de rota com aba inválida e rota inexistente; teste de contrato entre as rotas da Início e as rotas do `App.tsx` (sugerido para o backend).

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-26 | `frontend/src/pages/Settings.tsx:28`, `:903-910`; `frontend/src/App.tsx:84` | Cenários 1 a 4 |

---

### UX-025 — [Melhoria UX/UI] Listas: erro com "Tentar novamente" e vazio com "Limpar filtros"

- **Tipo no Jira:** História
- **Épico:** EP-UX-04 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `feedback`
- **Origem/Evidência:** ACH-27 (FDA-13, UXUI-31, UXUI-41, UIA-16); `frontend/src/pages/Ativos.tsx:165-166`, `:406-409`; `frontend/src/pages/Clientes.tsx:360`; `frontend/src/pages/Contratos.tsx:379`; `frontend/src/pages/AprovacaoUsuarios.tsx:200`; `frontend/src/pages/BaseInstalada.tsx:1236-1245`, `:1301-1315`; captura `evidencias/estados/10-busca-sem-resultado.png` (estado de erro não capturado)
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador, quero uma saída clara quando a lista falha ou não traz resultado, para tentar de novo ou limpar os filtros sem recarregar a página.

#### Descrição
**Situação atual:** as listas mostram só um texto vermelho em caso de falha ("Erro ao carregar ativos.", `Ativos.tsx:165-166`, `:406-407`; `Clientes.tsx:360`; `Contratos.tsx:379`; `AprovacaoUsuarios.tsx:200`; `BaseInstalada.tsx:1236-1237`). O vazio filtrado não tem "Limpar filtros" (`Ativos.tsx:409`; `BaseInstalada.tsx:1243-1244`), e o painel direito da Base Instalada continua pedindo "Clique em um equipamento…" sem resultados (`:1301-1315`). A Início já tem "Tentar novamente" (`Home.tsx:165-173`). Confirmado no código e na tela (vazio).
**Impacto:** diante de falha, só resta recarregar; sem resultado, a orientação é contraditória.
**Solução proposta:** estado de erro comum com "Não foi possível carregar <entidade>." e "Tentar novamente" (texto sugerido, validar com o PO), refazendo a consulta com os mesmos filtros; vazio filtrado com "Limpar filtros" (texto sugerido); na Base Instalada sem resultados, painel direito neutro, sem pedir clique na lista. Aplicar em Ativos, Clientes, Contratos, Projetos, Localidades, Filiais, Aprovação e Base Instalada.

#### Regras de UX/UI e restrições
- O estado de erro é anunciado (`role="alert"`).
- Preserva os textos atuais de vazio ("Nenhum ativo encontrado para os filtros aplicados.", "Nenhum ativo encontrado").

#### Fluxo funcional / proposta de interação
**Antes:** 1. A lista falha. 2. Aparece "Erro ao carregar ativos.". 3. O usuário recarrega a página e perde os filtros.
**Depois:** 1. A lista falha. 2. Aparece a mensagem com "Tentar novamente". 3. O usuário tenta de novo com os mesmos filtros.

#### Critérios de aceite
**Cenário 1 — Tentar novamente**
Dado `/ativos` com filtro de status e a API respondendo erro
Então aparece a mensagem de erro com o botão "Tentar novamente", anunciada como alerta
E ao acionar o botão uma nova requisição é enviada com os mesmos filtros e a mesma página

**Cenário 2 — Limpar filtros**
Dado `/ativos` com filtros sem resultado
Então aparece "Nenhum ativo encontrado para os filtros aplicados." e o botão "Limpar filtros"
E ao acionar o botão todos os filtros voltam ao padrão e a lista é recarregada

**Cenário 3 — Base Instalada sem resultado**
Dado `/base-instalada/geral` com uma busca sem resultado
Então o painel da lista oferece "Limpar filtros"
E o painel direito não mostra "Clique em um equipamento da lista à esquerda…"

**Cenário 4 — Demais listas**
Dado Clientes, Contratos, Projetos, Localidades, Filiais e Aprovação com erro simulado
Então todas mostram "Tentar novamente"

#### Não escopo
- Conteúdo das mensagens de erro da API.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** novos componentes de estado em `frontend/src/components/`; listas em `frontend/src/pages/`.
- **Histórias relacionadas:** UX-023, UX-024, UX-031.
- **Riscos de regressão:** testes que procuram o texto vermelho atual (`frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/Clientes.test.tsx`, `frontend/src/tests/AprovacaoUsuarios.test.tsx`).

#### Testes sugeridos
- Testes com erro simulado por lista; roteiro manual com a rede desligada.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-27 | `frontend/src/pages/Ativos.tsx:406-409`; `frontend/src/pages/BaseInstalada.tsx:1301-1315` | Cenários 1 a 4 |

---

### UX-026 — [Melhoria UX/UI] Favoritar: mensagem de erro quando a gravação falha

- **Tipo no Jira:** História
- **Épico:** EP-UX-04 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `feedback`
- **Origem/Evidência:** ACH-28 (FDA-20, UXA-17, UXUI-34, UIA-17); `frontend/src/hooks/useFavorites.ts:52-53`; `frontend/src/components/FavoritePageButton.tsx:52-53`; capturas `evidencias/estados/09-contratos-novo.png`, `evidencias/estados/resumo-estados.json` (POST bloqueado)
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como usuário que favorita telas, quero saber quando o favorito não foi salvo, para não confiar num aviso falso.

#### Descrição
**Situação atual:** em caso de falha, o hook devolve `false` (`useFavorites.ts:52-53`), e o botão interpreta como "removido" e mostra "Removido dos favoritos." em verde (`FavoritePageButton.tsx:52-53`). A captura com o POST bloqueado mostra exatamente isso. Confirmado no código e na tela.
**Impacto:** o aviso falso mina a confiança nos demais avisos.
**Solução proposta:** o hook diferencia falha de remoção; na falha, o botão mostra "Não foi possível atualizar os favoritos. Tente novamente." (texto sugerido, validar com o PO) no estilo de erro e o estado do botão não muda. Depois da UX-023, a mensagem usa o toaster.

#### Regras de UX/UI e restrições
- A mensagem é anunciada (WCAG 4.1.3, AA).
- Preserva as mensagens de sucesso existentes.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário clica em "Favoritar". 2. A gravação falha. 3. Aparece "Removido dos favoritos.".
**Depois:** 1. O usuário clica em "Favoritar". 2. A gravação falha. 3. Aparece a mensagem de erro e o botão continua "Favoritar".

#### Critérios de aceite
**Cenário 1 — Falha**
Dado que `POST /api/v1/favorites/toggle` responde erro
Quando aciono "Favoritar"
Então aparece a mensagem de erro
E "Removido dos favoritos." não aparece
E o botão continua com o rótulo "Favoritar"

**Cenário 2 — Sucesso**
Dado a gravação bem-sucedida
Quando aciono "Favoritar"
Então aparece "Adicionado aos favoritos." (texto existente) e o botão passa a "Favoritado"

**Cenário 3 — Anúncio**
Dado o NVDA ativo
Então a mensagem de erro ou de sucesso é anunciada

#### Não escopo
- Mudar a API de favoritos.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/hooks/useFavorites.ts`, `frontend/src/components/FavoritePageButton.tsx`, `frontend/src/pages/Home.tsx` (usa o hook).
- **Histórias relacionadas:** UX-023, UX-041.
- **Riscos de regressão:** `frontend/src/tests/FavoritePageButton.test.tsx`, `frontend/src/tests/Home.test.tsx`.

#### Testes sugeridos
- Teste com `toggle` rejeitado; roteiro manual com a rede bloqueada.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-28 | `frontend/src/hooks/useFavorites.ts:52-53`; `frontend/src/components/FavoritePageButton.tsx:52-53` | Cenários 1 a 3 |

---

### UX-027 — [Melhoria UX/UI] Primeira carga: fontes, divisão por rota e imagem do login otimizadas

- **Tipo no Jira:** História
- **Épico:** EP-UX-04 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `desempenho`
- **Origem/Evidência:** ACH-29 (UXUI-44, UIA-23); `frontend/src/index.css:1-2`; `frontend/src/App.tsx:4-27`, `:32-37`; `frontend/src/assets/Fundopagelogin.png` (875.091 bytes); `evidencias/resumo-captura.json` (login mobile com `loadMs` 4585 na primeira carga)
- **Prioridade:** P3 · **Severidade:** 1 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como usuário que acessa por VPN ou rede móvel, quero que o login e a primeira tela carreguem só o necessário, para começar a trabalhar mais rápido.

#### Descrição
**Situação atual:** as fontes são carregadas por `@import` encadeado no CSS (`index.css:1-2`); as 23 páginas são importadas de forma estática (`App.tsx:4-27`); o fundo do login é um PNG de 875.091 bytes; o carregamento da sessão mostra só o texto "Carregando sessão segura..." (`App.tsx:32-37`). Inferência fundamentada: os tamanhos estão confirmados, mas não houve medição com Lighthouse.
**Impacto:** primeira pintura mais lenta e troca de fonte visível.
**Solução proposta:** fontes com `preconnect` e `<link>` no `index.html` (ou hospedadas no projeto), mantendo `display=swap`; carregamento das páginas por rota com indicador do shell; fundo do login em formato comprimido com aparência aprovada pelo DS; indicador acessível no carregamento da sessão.

#### Regras de UX/UI e restrições
- Preserva Inter e Unbounded e a aparência do login.
- Indicador de carregamento com `role="status"`.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O navegador baixa o CSS, depois as fontes, depois todo o pacote. 2. O login aparece.
**Depois:** 1. O navegador baixa as fontes em paralelo e só o código do login. 2. O login aparece com indicador enquanto carrega.

#### Critérios de aceite
**Cenário 1 — Fontes**
Dado o código do frontend
Então `index.css` não tem `@import` de fontes
E `index.html` tem `preconnect` para os servidores de fonte (ou as fontes são servidas pelo projeto)

**Cenário 2 — Divisão por rota**
Dado o build gerado
Quando abro `/login` com o painel de rede aberto
Então o código da tela de Configurações não é baixado

**Cenário 3 — Imagem do login**
Dado o build gerado
Então a imagem de fundo servida tem menos de 875.091 bytes e a aparência foi aprovada pelo dono do DS

**Cenário 4 — Carregamento da sessão**
Dado a sessão sendo verificada
Então aparece um indicador com `role="status"` e o texto "Carregando sessão segura..." (texto existente)

**Cenário 5 — Medição registrada**
Dado o PR da história
Então ele traz LCP e CLS do login medidos com Lighthouse antes e depois, no mesmo ambiente

#### Não escopo
- Otimizações do backend ou da API.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/index.html`, `frontend/src/index.css`, `frontend/src/App.tsx`, `frontend/src/pages/Login.tsx`, `frontend/src/assets/`.
- **Histórias relacionadas:** UX-001 (indicador do shell).
- **Riscos de regressão:** testes que renderizam rotas de forma síncrona (podem precisar aguardar o carregamento).

#### Testes sugeridos
- Lighthouse antes/depois; inspeção do painel de rede; regressão das suítes de rota.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-29 | `frontend/src/index.css:1-2`; `frontend/src/App.tsx:4-27` | Cenários 1 a 5 |

---

### UX-028 — [Melhoria UX/UI] Design System: escala tipográfica com piso de 12 px sem mudar a raiz de 75%

- **Tipo no Jira:** História
- **Épico:** EP-UX-05 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `design-system`, `acessibilidade`
- **Origem/Evidência:** ACH-30 (FDA-01, UXUI-06, UIA-07, UXA-02); `frontend/src/index.css:10`; `frontend/tailwind.config.js:30-32`; `frontend/src/pages/BaseInstalada.tsx:1278`, `:1399`; `frontend/src/layouts/AuthenticatedLayout.tsx:118`; capturas `evidencias/desktop/settings-users.png`, `evidencias/desktop/ativos.png`, `evidencias/desktop/base-instalada-geral.png`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** — (**exige decisão registrada do dono do Design System e do PO**, P-10)

#### História do usuário
Como operador que confere seriais, NF e valores por horas seguidas, quero textos com tamanho mínimo legível, para ler sem fadiga e sem confundir caracteres.

#### Descrição
**Situação atual:** a raiz é 75% (`index.css:10`) e não há escala `fontSize` própria (`tailwind.config.js:30-32`). Assim, `text-xs` vale 9 px (770 ocorrências) e `text-sm` 10,5 px (400); os tamanhos arbitrários não escalam: `text-[10px]` (360), `text-[11px]` (57), `text-[9px]` (28). Exemplos: badge em 9 px (`BaseInstalada.tsx:1278`), rótulos de KPI do ativo em 9 px (`:1399`), subitens do menu em `text-xs` (`AuthenticatedLayout.tsx:118`). Confirmado no código e na tela.
**Impacto:** fadiga e erro de leitura em códigos; o tamanho pequeno agrava todas as falhas de contraste.
**Solução proposta (opção que preserva a raiz de 75%, a validar com o DS):** redefinir `theme.extend.fontSize` em rem relativos aos 12 px da raiz, com piso de 12 px para metadados e 13–14 px para corpo de tabela e formulário (ex.: `xs` = 12 px, `sm` = 13 px, `base` = 14 px; valores finais definidos pelo DS); substituir `text-[9px]`, `text-[10px]` e `text-[11px]` pelo token de 12 px. Mudar a raiz (para 100% em todas as larguras ou só no celular) é alternativa que também exige a decisão do DS e fica fora desta história se não for escolhida.

#### Regras de UX/UI e restrições
- **A raiz de 75% é decisão registrada do DS:** a história só começa com a decisão do dono do DS e do PO anexada.
- Nenhum texto informativo renderizado abaixo de 12 px.
- Preserva espaçamentos, densidade e identidade (Inter + Unbounded).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador lê a lista da Base Instalada. 2. SN e status aparecem em 9–10 px.
**Depois:** 1. O operador lê a lista. 2. SN e status aparecem com pelo menos 12 px; o corpo da tabela com 13–14 px.

#### Critérios de aceite
**Cenário 1 — Decisão registrada**
Dado o início do desenvolvimento
Então a decisão do dono do DS e do PO sobre a escala está anexada à história

**Cenário 2 — Tamanhos mínimos**
Dado as 21 rotas em 1440×900
Quando verifico o `font-size` computado dos elementos com texto visível
Então nenhum tem menos de 12 px
E as células de tabela em `/ativos` têm pelo menos 13 px

**Cenário 3 — Sem tamanhos arbitrários**
Dado o código de `frontend/src`
Então a busca por `text-[9px]`, `text-[10px]` e `text-[11px]` retorna 0 ocorrências

**Cenário 4 — Raiz preservada**
Dado a opção que preserva a raiz
Então o `font-size` computado de `html` continua 75% (12 px)

**Cenário 5 — Sem regressão de layout**
Dado as 21 rotas em 1366 e 1440 px
Então não surge rolagem horizontal nova
E nenhum rótulo de KPI do Dashboard aparece truncado

#### Não escopo
- Cores (UX-008, UX-030) e componentes (UX-032).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/tailwind.config.js`, `frontend/src/index.css`, arquivos com `text-[9|10|11px]` (concentrados em `Settings.tsx`, `BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`).
- **Histórias relacionadas:** UX-008, UX-030, UX-032, UX-040.
- **Riscos de regressão:** mudança visual em todas as telas; `frontend/src/tests/OverflowSafety.test.tsx`; revisão visual dirigida das 21 telas em 1366, 1440 e 390 px.

#### Testes sugeridos
- Script que percorre as rotas e verifica `font-size` computado; capturas antes/depois; teste de leitura com operadores.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-30 | `frontend/src/index.css:10`; `frontend/tailwind.config.js:30-32` | Cenários 1 a 5 |

---

### UX-029 — [Melhoria UX/UI] Papéis e Permissões: matriz com cabeçalho e corpo no mesmo rolamento

- **Tipo no Jira:** História
- **Épico:** EP-UX-05 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessos`
- **Origem/Evidência:** ACH-31 (UXUI-09, UXA-19, FDA-17, UIA-14) e ACH-42 (acento do cabeçalho); `frontend/src/pages/Settings.tsx:1408-1410`, `:1418`, `:1425`; capturas `evidencias/desktop/settings-roles.png`, `evidencias/mobile/settings-roles.png`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como administrador de acessos, quero ver o nome de todas as colunas da matriz enquanto marco permissões, para não conceder "Excluir" por engano.

#### Descrição
**Situação atual:** o contêiner tem `overflow-hidden` e o cabeçalho `min-w-[680px]` fica fora do rolamento (`Settings.tsx:1408-1409`); só o corpo rola (`:1418`, linhas em `:1425`). Em 1440 px o cabeçalho aparece como "EXCLU". O rótulo é "Modulo / Funcao" (`:1410`). Confirmado no código e na tela.
**Impacto:** o admin marca a coluna "Excluir" sem ver o cabeçalho; ao rolar, cabeçalho e caixas desalinham.
**Solução proposta:** um único contêiner com rolagem horizontal envolvendo cabeçalho e corpo, cabeçalho fixo no topo; coluna de módulo mais estreita para caber em cerca de 650 px; rótulo "Módulo / Função".

#### Regras de UX/UI e restrições
- Preserva a matriz, as regras de herança e o bloqueio do papel "Administrador".
- Os checkboxes ganham nome acessível na UX-007.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O admin abre a matriz em 1440 px. 2. A última coluna aparece cortada.
**Depois:** 1. O admin abre a matriz. 2. As quatro colunas aparecem inteiras.

#### Critérios de aceite
**Cenário 1 — Desktop**
Dado `/settings/roles` em 1440×900
Então o cabeçalho "Excluir" aparece inteiro, dentro da área do contêiner

**Cenário 2 — Rolagem sincronizada**
Dado uma janela de 390 px
Quando rolo a matriz na horizontal
Então o cabeçalho "Excluir" e o checkbox da mesma coluna na primeira linha ficam alinhados (diferença ≤ 2 px)

**Cenário 3 — Rótulo**
Dado a matriz
Então o cabeçalho da primeira coluna é "Módulo / Função"

**Cenário 4 — Comportamento preservado**
Dado um papel editável
Quando marco e salvo permissões
Então o resultado gravado é o mesmo de antes da mudança

#### Não escopo
- Busca ou agrupamento novo na matriz.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Settings.tsx`.
- **Histórias relacionadas:** UX-007, UX-014, UX-038.
- **Riscos de regressão:** testes de Papéis que procuram "Modulo / Funcao".

#### Testes sugeridos
- Revisão visual em 1366, 1440 e 390 px; teste de componente da matriz.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-31 | `frontend/src/pages/Settings.tsx:1408-1418` | Cenários 1, 2, 4 |
| ACH-42 | `frontend/src/pages/Settings.tsx:1410` | Cenário 3 |

---

### UX-030 — [Melhoria UX/UI] Design System: verde de ação acessível e fim dos verdes paralelos

- **Tipo no Jira:** História
- **Épico:** EP-UX-05 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `design-system`, `acessibilidade`
- **Origem/Evidência:** ACH-32 (UXUI-21, UIA-03, UXA-02); `frontend/tailwind.config.js:15`; `frontend/src/pages/Settings.tsx:936`, `:942`; `frontend/src/components/ApprovalUserDrawer.tsx:243`; `frontend/src/layouts/AuthenticatedLayout.tsx:463`; capturas `evidencias/desktop/settings-users.png`, `evidencias/desktop/login.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** — (**exige decisão do dono do Design System**, P-11)

#### História do usuário
Como qualquer pessoa usuária, quero que os botões verdes tenham contraste suficiente e a mesma cor em todas as telas, para reconhecer a ação principal sem esforço.

#### Descrição
**Situação atual (razões calculadas):** o primário `#168a42` (`tailwind.config.js:15`) com texto branco dá ≈4,42:1, abaixo de 4,5:1 nos botões de 9–10,5 px. Há verdes fora do token: "Novo Usuário" em `bg-green-600` (≈3,30:1, `Settings.tsx:942`) ao lado de "Filtrar" em `bg-primary` (`:936`); "Aprovar" em `bg-green-600` (`ApprovalUserDrawer.tsx:243`); `bg-green-600` aparece 5 vezes no projeto. O selo de papel no cabeçalho usa `text-primary` sobre `primary/10` (≈3,89:1, `AuthenticatedLayout.tsx:463`). Confirmado no código e na tela.
**Impacto:** texto pequeno em botões abaixo de AA; dois verdes diferentes lado a lado quebram a identidade.
**Solução proposta:** token de verde de ação na mesma matiz da marca para fundo de botão primário e texto verde sobre branco (opções levantadas pelas auditorias: `#137a3a` ≈5,42:1 ou `#15803d` ≈5,02:1; escolha do DS); `#168a42` continua na marca, em superfícies grandes e no foco sobre fundo claro. Trocar os 5 `bg-green-600` pelo token; selo de papel com texto ≥ 4,5:1.

#### Regras de UX/UI e restrições
- **Decisão do dono do DS anexada antes do desenvolvimento.**
- A identidade Techub é preservada: o novo tom é um passo tonal do mesmo verde.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O admin vê "Filtrar" e "Novo Usuário" em verdes diferentes.
**Depois:** 1. O admin vê um único verde de ação, com contraste AA.

#### Critérios de aceite
**Cenário 1 — Decisão registrada**
Dado o início do desenvolvimento
Então o tom aprovado pelo dono do DS está anexado

**Cenário 2 — Contraste dos botões**
Dado "Entrar", "Novo", "Salvar" e "Novo Usuário"
Então o texto branco sobre o fundo do botão tem razão ≥ 4,5:1

**Cenário 3 — Sem verdes paralelos**
Dado o código de `frontend/src`
Então a busca por `bg-green-600` retorna 0 ocorrências

**Cenário 4 — Selo do cabeçalho**
Dado o selo do papel ativo no cabeçalho
Então o texto tem razão ≥ 4,5:1 contra o fundo do selo

#### Não escopo
- Mudar o verde do logo ou da sidebar.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/tailwind.config.js`, `frontend/src/pages/Settings.tsx`, `frontend/src/components/ApprovalUserDrawer.tsx`, `frontend/src/components/FavoritePageButton.tsx`, `frontend/src/layouts/AuthenticatedLayout.tsx`.
- **Histórias relacionadas:** UX-008, UX-032.
- **Riscos de regressão:** testes que verificam classes `bg-primary`/`bg-green-600`; revisão visual de todos os botões primários.

#### Testes sugeridos
- Medidor de contraste; axe `color-contrast`; capturas antes/depois.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-32 | `frontend/tailwind.config.js:15`; `frontend/src/pages/Settings.tsx:936-942` | Cenários 1 a 4 |

---

### UX-031 — [Melhoria UX/UI] Busca e filtros: padrão único com debounce e sem diferenciar acentos

- **Tipo no Jira:** História
- **Épico:** EP-UX-05 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `design-system`
- **Origem/Evidência:** ACH-34 (FDA-14, UXUI-29) e ACH-23 (FDA-15); `frontend/src/pages/Ativos.tsx:351-357`, `:147-174`, `:404-405`; `frontend/src/pages/BaseInstalada.tsx:1107-1124`; `frontend/src/pages/Settings.tsx:936`; `frontend/src/pages/Filiais.tsx:237`; `frontend/src/components/SearchableSelect.tsx:40-42`; capturas `evidencias/desktop/ativos.png`, `evidencias/desktop/settings-users.png`, `evidencias/desktop/cadastros-filiais.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como usuário que busca registros em várias telas, quero que a busca funcione igual em todas e encontre nomes com ou sem acento, para não reaprender cada tela nem achar que o registro não existe.

#### Descrição
**Situação atual:** Ativos consulta a API a cada tecla, sem debounce, e troca a tabela por skeleton (`Ativos.tsx:351-357`, `:147-174`, `:404-405`); a Base Instalada exige Enter ou lupa (`BaseInstalada.tsx:1107-1124`); Usuários tem "Filtrar" (`Settings.tsx:936`); Filiais tem "Buscar" (`Filiais.tsx:237`); o Dashboard tem "Aplicar" (`Dashboard.tsx:377-381`). O `SearchableSelect` compara com `toLowerCase().includes()` sem normalizar acentos (`SearchableSelect.tsx:40-42`). Confirmado no código e na tela; o efeito do acento é inferência fundamentada.
**Impacto:** o usuário não sabe se precisa clicar; em Ativos a tabela pisca e pode mostrar resposta fora de ordem; "sao paulo" não encontra "São Paulo".
**Solução proposta:** nas listas (Ativos, Base Instalada, Usuários, Filiais, Integrações), busca textual aplicada com debounce de cerca de 300 ms e filtros de seleção aplicados na mudança; "Limpar filtros" visível quando houver filtro ativo; durante o recarregamento, a tabela anterior continua visível com indicador discreto e `aria-busy`; só a resposta da última consulta é exibida. O Dashboard pode manter "Aplicar" como exceção documentada (validar com o PO). O `SearchableSelect` normaliza acentos nos dois lados da comparação. Busca sem acento no servidor é dependência a confirmar com o backend.

#### Regras de UX/UI e restrições
- O resultado da busca é anunciado de forma discreta (ex.: total de registros com `role="status"`).
- Preserva os parâmetros enviados à API.

#### Fluxo funcional / proposta de interação
**Antes:** 1. Em Ativos, cada letra dispara uma consulta e a tabela pisca. 2. Em Usuários, nada acontece até clicar em "Filtrar".
**Depois:** 1. Nas duas telas, o resultado aparece logo depois que o usuário para de digitar, sem piscar.

#### Critérios de aceite
**Cenário 1 — Debounce**
Dado `/ativos`
Quando digito 5 caracteres em menos de 300 ms
Então é enviada uma única consulta, cerca de 300 ms depois da última tecla

**Cenário 2 — Sem piscar**
Dado uma consulta em andamento
Então as linhas anteriores continuam visíveis e o contêiner da tabela tem `aria-busy="true"`

**Cenário 3 — Resposta fora de ordem**
Dado duas consultas seguidas em que a primeira responde por último
Então a tabela mostra o resultado da segunda

**Cenário 4 — Padrão nas outras listas**
Dado `/settings/users` e `/cadastros/filiais`
Quando digito na busca e paro
Então a lista é atualizada sem acionar botão

**Cenário 5 — Acentos**
Dado um seletor de filial com "São Paulo" e "Brasília"
Quando digito "sao paulo" ou "brasilia"
Então a opção correspondente aparece

**Cenário 6 — Limpar filtros**
Dado qualquer filtro ativo
Então aparece "Limpar filtros" (texto sugerido, validar com o PO), que volta tudo ao padrão

#### Não escopo
- Busca no servidor sem acento (dependência de backend).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Ativos.tsx`, `BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `Settings.tsx`, `Filiais.tsx`, `IntegracoesEscopo.tsx`; `frontend/src/components/SearchableSelect.tsx`, `AsyncSelect.tsx`.
- **Histórias relacionadas:** UX-022, UX-025, UX-032.
- **Riscos de regressão:** testes que acionam "Filtrar"/"Buscar" (`frontend/src/pages/__tests__/SettingsUsers.test.tsx`, `frontend/src/tests/Filiais.test.tsx`, `frontend/src/pages/__tests__/Filiais.test.tsx`, `frontend/src/tests/Ativos.test.tsx`).

#### Testes sugeridos
- Testes com temporizadores simulados e respostas atrasadas; teste do `SearchableSelect` com acentos.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-34 | `frontend/src/pages/Ativos.tsx:351-357`; `frontend/src/pages/Settings.tsx:936` | Cenários 1 a 4, 6 |
| ACH-23 | `frontend/src/components/SearchableSelect.tsx:40-42` | Cenário 5 |

---

### UX-032 — [Melhoria UX/UI] Design System: `PageHeader`, `Button` e `Select` padronizados

- **Tipo no Jira:** História
- **Épico:** EP-UX-05 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `design-system`
- **Origem/Evidência:** ACH-33 (FDA-16, UXA-15, UIA-12, FDA-32); `frontend/src/pages/BaseInstalada.tsx:1081`; `frontend/src/pages/Ativos.tsx:330`, `:360-369`; `frontend/src/pages/Settings.tsx:1332`, `:936-945`; `frontend/src/layouts/AuthenticatedLayout.tsx:38`; `frontend/src/index.css:71-76`, `:104-109`; `frontend/index.html:11`; capturas `evidencias/desktop/ativos.png`, `evidencias/desktop/settings-users.png`, `evidencias/desktop/webhooks-eventos.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** alto (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como qualquer pessoa usuária, quero que todas as telas tenham o mesmo cabeçalho, os mesmos botões e os mesmos campos, para reconhecer a ação principal sem reaprender cada tela.

#### Descrição
**Situação atual:** o título da página aparece em `text-sm` (`BaseInstalada.tsx:1081`), `text-xl` (`Ativos.tsx:330`) ou como `h3` dentro de cartão (`Settings.tsx:1332`); Usuários tem dois botões sólidos (`Settings.tsx:936-945`); um `<select>` nativo convive com o `SearchableSelect` no mesmo filtro (`Ativos.tsx:360-369`); a cor da sidebar está fixa no layout (`AuthenticatedLayout.tsx:38`); a classe `.card` é definida duas vezes (`index.css:71-76`, `:104-109`); `theme-color` é `#000000` (`index.html:11`). Confirmado no código e na tela.
**Impacto:** o sistema parece montado de partes; o usuário reaprende cada tela.
**Solução proposta:** componentes comuns: `PageHeader` (h1 único, descrição, uma ação primária à direita, favorito e trilha da UX-003), `Button` (primário, secundário, fantasma, perigo e link, com tamanhos e estado de carregamento) e `Select` nativo com o mesmo visual do `SearchableSelect`. Tokens `sidebar` e de texto no `tailwind.config.js`; `.card` única; `theme-color` `#1a3829`; regra documentada: drawer para criar e editar entidade, modal para confirmação e ação curta. Aplicar nas telas de lista.

#### Regras de UX/UI e restrições
- Uma ação primária sólida por tela.
- Preserva a identidade Techub; as decisões de tipografia e verde seguem UX-028 e UX-030.

#### Fluxo funcional / proposta de interação
**Antes:** 1. Em Usuários, "Filtrar" e "Novo Usuário" disputam atenção com dois verdes.
**Depois:** 1. Em Usuários, "Novo usuário" é o único botão primário; filtrar é automático (UX-031) ou secundário.

#### Critérios de aceite
**Cenário 1 — Uma ação primária**
Dado cada tela de lista (Ativos, Clientes, Projetos, Contratos, Localidades, Filiais, Cadastros, Usuários, Papéis, Business Units, Webhooks, Eventos, Integrações, Aprovação, Base Instalada)
Então o cabeçalho tem no máximo um botão da variante primária

**Cenário 2 — Cabeçalho único**
Dado as mesmas telas
Então o h1 tem o mesmo tamanho e peso computados em todas

**Cenário 3 — Tokens**
Dado o código de `frontend/src`
Então `#1a3829` aparece só na definição de tokens
E `index.html` tem `theme-color` `#1a3829`
E `.card` é definida uma única vez

**Cenário 4 — Selects iguais**
Dado o filtro de status de `/ativos` ao lado de um `SearchableSelect`
Então os dois têm a mesma altura computada (diferença ≤ 1 px), a mesma borda e o mesmo ícone de abrir

#### Não escopo
- Nova biblioteca de componentes; mudança da identidade visual.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** novos componentes em `frontend/src/components/`; `frontend/tailwind.config.js`; `frontend/src/index.css`; `frontend/index.html`; telas de lista em `frontend/src/pages/`.
- **Histórias relacionadas:** UX-002, UX-003, UX-028, UX-030, UX-031.
- **Riscos de regressão:** testes que procuram botões por classe ou texto; revisão visual das 21 telas.

#### Testes sugeridos
- Testes de componente (variantes, carregamento); revisão visual dirigida; contagem automática de botões primários por tela.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-33 | `frontend/src/pages/Settings.tsx:936-945`; `frontend/src/pages/BaseInstalada.tsx:1081`; `frontend/index.html:11` | Cenários 1 a 4 |

---

### UX-033 — [Melhoria UX/UI] Design System: `StatusBadge` e registro único de status

- **Tipo no Jira:** História
- **Épico:** EP-UX-05 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `design-system`
- **Origem/Evidência:** ACH-35 (UXUI-42, UIA-13, UXA-15); `frontend/src/pages/Ativos.tsx:449-455`; `frontend/src/pages/Contratos.tsx:66`, `:414-415`; `frontend/src/pages/BaseInstalada.tsx:1278-1280`; `frontend/src/utils/cicloStatusHelpers.ts:28`; capturas `evidencias/desktop/ativos.png`, `evidencias/desktop/base-instalada-geral.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** UX-035 (os rótulos de exibição vêm do mesmo dicionário)

#### História do usuário
Como qualquer pessoa usuária, quero que o mesmo status apareça sempre com o mesmo texto e a mesma cor, para não achar que "ATIVO" e "Ativo" são coisas diferentes.

#### Descrição
**Situação atual:** Ativos e Contratos exibem o código cru com mapas de cor locais (`Ativos.tsx:449-455`; `Contratos.tsx:414-415`); a Base Instalada usa rótulo pt-BR com ponto (`BaseInstalada.tsx:1278-1280`); ENCERRADO é azul em Contratos (`Contratos.tsx:66`) e cinza no helper do ciclo (`cicloStatusHelpers.ts:28`). Confirmado no código e na tela.
**Impacto:** a mesma informação com visuais diferentes parece estado diferente.
**Solução proposta:** registro único de status por domínio (ciclo, ativo, contrato, projeto, cliente, filial, importação, entrega, auditoria, evento) com rótulo pt-BR, tom e ponto, partindo do `cicloStatusHelpers.ts` existente; componente `StatusBadge` (texto + ponto, contraste ≥ 4,5:1). Tons por significado definidos com o DS e o PO.

#### Regras de UX/UI e restrições
- Status sempre com texto (nunca só cor), o que já é ponto forte do sistema.
- O ponto animado só para "em operação" e respeitando movimento reduzido (UX-013).
- Preserva os valores de status e as regras de transição.

#### Fluxo funcional / proposta de interação
**Antes:** 1. Em Ativos aparece "ATIVO"; na Base Instalada, "Ativo" com outro estilo.
**Depois:** 1. Nas duas telas aparece "Ativo" com o mesmo estilo.

#### Critérios de aceite
**Cenário 1 — Mesmo rótulo e estilo**
Dado `/ativos` e `/base-instalada/geral`
Então o status ativo aparece como "Ativo" nas duas telas, com as mesmas cores computadas

**Cenário 2 — Mesmo tom entre módulos**
Dado um contrato e um ciclo encerrados
Então os dois badges de "Encerrado" têm as mesmas cores computadas

**Cenário 3 — Sem código cru**
Dado as telas de lista
Então nenhum badge exibe texto no formato `^[A-Z_]{3,}$`

**Cenário 4 — Contraste**
Dado qualquer badge
Então o texto tem razão ≥ 4,5:1 contra o fundo do badge

#### Não escopo
- Mudar status ou transições.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/utils/cicloStatusHelpers.ts` (ou novo registro em `frontend/src/utils/`), novo `StatusBadge` em `frontend/src/components/`; telas com mapas locais (Ativos, Contratos, Projetos, Clientes, Filiais, AtivoDossie, ContratoDossie, EventosDominio, IntegracoesEscopo, WebhooksEventos).
- **Histórias relacionadas:** UX-008, UX-035, UX-037.
- **Riscos de regressão:** testes que procuram o texto cru do status (`frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/Contratos.test.tsx`, `frontend/src/tests/AtivoDossie.test.tsx`).

#### Testes sugeridos
- Teste do registro (todo código conhecido tem rótulo e tom); teste das listas com o padrão `^[A-Z_]{3,}$`.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-35 | `frontend/src/pages/Contratos.tsx:66`; `frontend/src/utils/cicloStatusHelpers.ts:28` | Cenários 1 a 4 |

---

### UX-034 — [Melhoria UX/UI] Tabelas: coluna "Ações" alinhada e identificadores legíveis

- **Tipo no Jira:** História
- **Épico:** EP-UX-05 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `design-system`
- **Origem/Evidência:** ACH-36 (FDA-19, UXUI-24) e ACH-37 (FDA-18, UXUI-39, UXA-29); `frontend/src/pages/Ativos.tsx:422`, `:458`; `frontend/src/pages/Contratos.tsx:393`, `:418`; `frontend/src/pages/BaseInstalada.tsx:1269-1276`; `frontend/src/pages/BaseInstaladaHome.tsx:62-64`; capturas `evidencias/desktop/base-instalada-geral.png`, `evidencias/desktop/base-instalada.png` (perfil somente leitura não capturado)
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como visualizador ou operador, quero que as colunas fiquem alinhadas e que identificadores apareçam completos quando preciso, para ler o dado certo e achar o equipamento sem abrir item por item.

#### Descrição
**Situação atual:** o cabeçalho "Ações" usa `canUpdate || canDelete` e a célula usa `canRead || …` (`Ativos.tsx:422` × `:458`; `Contratos.tsx:393` × `:418`): para quem só lê, a célula aparece sem cabeçalho. Na lista da Base Instalada, a descrição trunca e SN/patrimônio/projeto ficam em 10 px cinza-claro (`BaseInstalada.tsx:1269-1276`); o código do projeto trunca sem `title` (`BaseInstaladaHome.tsx:62-64`). Confirmado no código; desalinhamento pendente de captura com perfil somente leitura.
**Impacto:** o visualizador lê a coluna errada; o operador abre item por item para achar o equipamento.
**Solução proposta:** mesma condição no `<th>` e no `<td>` (incluindo leitura), sem mudar permissões; na lista da Base Instalada, descrição em até 2 linhas com texto completo no `title` e no nome acessível, e SN/patrimônio como segunda linha legível (tamanho e contraste das UX-028 e UX-008); `title` no código do projeto.

#### Regras de UX/UI e restrições
- Preserva as ações disponíveis por permissão.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O visualizador abre Ativos. 2. A coluna de ações aparece sem cabeçalho e as demais deslocam.
**Depois:** 1. O visualizador abre Ativos. 2. O cabeçalho "Ações" existe e as colunas ficam alinhadas.

#### Critérios de aceite
**Cenário 1 — Perfil somente leitura**
Dado um usuário só com leitura em Ativos
Quando abro `/ativos`
Então o número de células do cabeçalho é igual ao número de células de cada linha
E a coluna "Ações" mostra apenas "Ver dossiê"

**Cenário 2 — Contratos**
Dado o mesmo perfil em `/contratos`
Então o cabeçalho e as linhas têm o mesmo número de colunas

**Cenário 3 — Lista da Base Instalada**
Dado um ativo com descrição longa em `/base-instalada/geral`
Então a descrição aparece em até 2 linhas e o texto completo está no `title` e no nome acessível do item

**Cenário 4 — Código do projeto**
Dado um cartão de projeto em `/base-instalada` com código longo
Então o código completo aparece ao passar o mouse (`title`)

#### Não escopo
- Mudar permissões ou colunas exibidas.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Ativos.tsx`, `Contratos.tsx`, `BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `BaseInstaladaHome.tsx`.
- **Histórias relacionadas:** UX-008, UX-028.
- **Riscos de regressão:** `frontend/src/tests/VisibilidadePermissoes.test.tsx`, `frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/Contratos.test.tsx`.

#### Testes sugeridos
- Teste com perfil somente leitura (contagem de células); captura com perfil Visualizador (P-05).

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-36 | `frontend/src/pages/Ativos.tsx:422`, `:458` | Cenários 1, 2 |
| ACH-37 | `frontend/src/pages/BaseInstalada.tsx:1269-1276`; `frontend/src/pages/BaseInstaladaHome.tsx:62-64` | Cenários 3, 4 |

---

### UX-035 — [Melhoria UX/UI] Enums: rótulos de exibição em filtros, formulários e mensagens

- **Tipo no Jira:** História
- **Épico:** EP-UX-06 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `conteudo`
- **Origem/Evidência:** ACH-38 (UXUI-10, FDA-10, UIA-13); `frontend/src/pages/Ativos.tsx:366`, `:455`; `frontend/src/pages/BaseInstalada.tsx:60-61`, `:813`, `:1949`, `:1960-1961`, `:1971`, `:1178`; `frontend/src/pages/Contratos.tsx:404`, `:415`; capturas `evidencias/desktop/ativos.aria.txt`, `evidencias/estados/03-base-instalada-novo-ciclo-validacao-vazia.aria.txt`, `evidencias/estados/02-base-instalada-novo-ciclo.png`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** — (rótulos de "UBS" e "REDE" dependem do PO, P-13)

#### História do usuário
Como operador, quero ver opções e mensagens em português claro, sem códigos internos, para escolher e corrigir sem adivinhar.

#### Descrição
**Situação atual:** o filtro de status de Ativos mostra o próprio valor (`Ativos.tsx:366`) e o badge mostra `item.status` (`:455`); Status Operacional e Motivo exibem os códigos (`BaseInstalada.tsx:60-61`, `:1949`, `:1971`); Monitoramento mostra "SIM"/"NÃO" (`:1960-1961`); a mensagem diz "monitoramento = NAO" (`:813`); o filtro de situação mostra "ATIVO"/"ENCERRADO" (`:1178`); Contratos mostra tipo e status crus (`Contratos.tsx:404`, `:415`). Confirmado no código e na tela.
**Impacto:** tela com aparência inacabada; "UBS" e "REDE" sem explicação; mensagem que expõe lógica interna.
**Solução proposta:** dicionário de rótulos de exibição por enum, no mesmo padrão do `cicloStatusLabel` existente; as opções exibem o rótulo e enviam o mesmo valor de hoje. Rótulos sugeridos (validar com o PO): `EM_MANUTENCAO` → "Em manutenção", `BACKUP` → "Backup", `ALOCADO` → "Alocado", `NAO_COMUNICAVEL` → "Não comunicável", `OUTRO` → "Outro", `SIM`/`NAO` → "Sim"/"Não", `ATIVO`/`ENCERRADO` → "Ativo"/"Encerrado"; "UBS" e "REDE" com rótulos definidos pelo PO. Mensagem: "Informe o motivo quando o monitoramento for “Não”." (texto sugerido, validar com o PO).

#### Regras de UX/UI e restrições
- O valor gravado e o enviado à API não mudam.
- Os badges usam o mesmo dicionário (UX-033).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador abre o filtro de status e vê "EM_MANUTENCAO".
**Depois:** 1. O operador vê "Em manutenção"; a consulta continua usando `EM_MANUTENCAO`.

#### Critérios de aceite
**Cenário 1 — Filtro de Ativos**
Dado `/ativos`
Quando abro o filtro de status
Então as opções aparecem com rótulos em pt-BR (ex.: "Em manutenção")
E ao escolher "Em manutenção" a consulta enviada usa `status=EM_MANUTENCAO`

**Cenário 2 — Novo Ciclo**
Dado o drawer de Novo Ciclo
Então Status Operacional, Monitoramento e Motivo exibem rótulos em pt-BR
E ao salvar, o payload contém os mesmos valores de antes (ex.: `NAO`, `EM_MANUTENCAO`)

**Cenário 3 — Mensagem**
Dado Monitoramento "Não" e Motivo vazio
Quando aciono "Salvar"
Então a mensagem não contém "= NAO"

**Cenário 4 — Sem código cru**
Dado as telas de Ativos, Novo Ciclo, filtros avançados da Base Instalada e Contratos
Então nenhuma opção ou célula exibe texto no formato `^[A-Z_]{3,}$`

#### Não escopo
- Mudar valores de enum ou a API.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** novo dicionário em `frontend/src/utils/` (ou extensão de `cicloStatusHelpers.ts`); `frontend/src/pages/Ativos.tsx`, `BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `Contratos.tsx`.
- **Histórias relacionadas:** UX-015, UX-021, UX-033, UX-037.
- **Riscos de regressão:** testes que selecionam opções pelo texto cru (`frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/Ativos-c3.test.tsx`, `frontend/src/tests/BaseInstalada.test.tsx`).

#### Testes sugeridos
- Teste das opções com o padrão `^[A-Z_]{3,}$`; teste de payload no salvamento.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-38 | `frontend/src/pages/Ativos.tsx:366`; `frontend/src/pages/BaseInstalada.tsx:813`, `:1949` | Cenários 1 a 4 |

---

### UX-036 — [Melhoria UX/UI] Formatação: datas em dd/mm/aaaa e CNPJ com máscara

- **Tipo no Jira:** História
- **Épico:** EP-UX-06 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `conteudo`
- **Origem/Evidência:** ACH-39 (FDA-10, UXA-16, UXUI-25, UIA-15, UXUI-40); `frontend/src/pages/Contratos.tsx:411-412`; `frontend/src/pages/Projetos.tsx:398-399`; `frontend/src/pages/BaseInstalada.tsx:1420`; `frontend/src/pages/Settings.tsx:1871`; `frontend/src/pages/Clientes.tsx:385`; `frontend/src/utils/masks.ts:4`; capturas `evidencias/desktop/projetos.png`, `evidencias/desktop/clientes.png`, `evidencias/estados/01-base-instalada-detalhe-ativo.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador brasileiro, quero ver datas em dd/mm/aaaa e CNPJ formatado em todas as telas, para conferir sem conversão mental.

#### Descrição
**Situação atual:** Contratos, Projetos e o detalhe do ciclo cortam a data ISO com `substring(0, 10)` (`Contratos.tsx:411-412`, `Projetos.tsx:398-399`, `BaseInstalada.tsx:1420`); a Auditoria usa `toLocaleString()` sem locale (`Settings.tsx:1871`); Tipos de Ativo já usa pt-BR (`CadastrosAuxiliares.tsx:247`). Clientes mostra o CNPJ cru (`Clientes.tsx:385`), embora `maskCNPJ` exista (`masks.ts:4`). Confirmado no código e na tela.
**Impacto:** "2026-06-15" gera erro de dia/mês; CNPJ cru é difícil de conferir.
**Solução proposta:** utilitário único de formatação pt-BR (`formatDate` dd/mm/aaaa e `formatDateTime` dd/mm/aaaa hh:mm), que trata data sem hora sem deslocamento de fuso; substituir os `substring(0, 10)` de exibição e os `toLocaleString()` sem locale; `maskCNPJ` nas listas e detalhes. Os campos de formulário `type="date"` continuam como estão.

#### Regras de UX/UI e restrições
- Data sem hora vinda da API ("2026-06-15") nunca vira o dia anterior por fuso.
- Preserva os valores enviados à API.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O usuário vê "2026-06-15" em Contratos e "15/06/2026" em Tipos de Ativo.
**Depois:** 1. O usuário vê "15/06/2026" nas duas telas.

#### Critérios de aceite
**Cenário 1 — Listas e detalhe**
Dado um contrato e um projeto com início "2026-06-15"
Então as listas mostram "15/06/2026"
E o detalhe do ciclo mostra "15/06/2026" em "Início do Ciclo"

**Cenário 2 — Sem deslocamento de fuso**
Dado o navegador em UTC−3
Então a data "2026-06-15" continua aparecendo como "15/06/2026"

**Cenário 3 — Data e hora independentes do navegador**
Dado o navegador configurado em inglês
Quando abro a Auditoria
Então as datas aparecem no formato dd/mm/aaaa hh:mm

**Cenário 4 — CNPJ**
Dado um cliente com CNPJ "99888777000166"
Então a lista de Clientes mostra "99.888.777/0001-66"

#### Não escopo
- Mudar campos de formulário de data.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** novo utilitário em `frontend/src/utils/`; `frontend/src/pages/Contratos.tsx`, `Projetos.tsx`, `BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `Settings.tsx`, `Clientes.tsx`, e os helpers locais de data (AprovacaoUsuarios, AtivoDossie, ContratoDossie, EventosDominio, WebhooksEventos, ApprovalUserDrawer).
- **Histórias relacionadas:** UX-035.
- **Riscos de regressão:** `frontend/src/tests/Projetos.test.tsx`, `frontend/src/tests/Contratos.test.tsx`, `frontend/src/tests/Clientes.test.tsx`, `frontend/src/tests/AtivoDossie.test.tsx`.

#### Testes sugeridos
- Testes unitários do utilitário (incluindo fuso); testes das listas com datas fixas.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-39 | `frontend/src/pages/Contratos.tsx:411-412`; `frontend/src/pages/Clientes.tsx:385` | Cenários 1 a 4 |

---

### UX-037 — [Melhoria UX/UI] Glossário: termos únicos e telas técnicas em pt-BR

- **Tipo no Jira:** História
- **Épico:** EP-UX-06 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `conteudo`
- **Origem/Evidência:** ACH-40 (UXA-27, UXUI-26, FDA-29, UIA-13) e ACH-41 (UXUI-28, UXA-29); `frontend/src/pages/WebhooksEventos.tsx:493`, `:517`, `:574`; `frontend/src/pages/IntegracoesEscopo.tsx:206`, `:215`, `:286`; `frontend/src/pages/Settings.tsx:1865`, `:1337`, `:980`; `frontend/src/components/UserAccessDrawer.tsx:423`; `frontend/src/layouts/AuthenticatedLayout.tsx:357`, `:367`, `:485`; capturas `evidencias/desktop/webhooks-eventos.png`, `evidencias/desktop/settings-audit.png`, `evidencias/desktop/settings-roles.png`, `evidencias/desktop/settings-bus.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** — (**exige glossário aprovado pelo PO**, P-16)

#### História do usuário
Como administrador, aprovador ou auditor, quero um termo único por conceito e telas técnicas em português, para entender o que vejo sem conhecer termos internos.

#### Descrição
**Situação atual:** Webhooks usa "Subscriptions… dispatcher", "Health" e "Retries" (`WebhooksEventos.tsx:493`, `:517`, `:574`); Integrações usa "External ID" e "Source system" (`IntegracoesEscopo.tsx:206`, `:215`, `:286`); Auditoria mostra "SUCCESS"/"ERROR" (`Settings.tsx:1865`). O mesmo conceito tem nomes diferentes: "Papéis e Permissões" no menu (`AuthenticatedLayout.tsx:357`) e "Novo Perfil" no botão (`Settings.tsx:1337`); "Business Units" (`AuthenticatedLayout.tsx:367`) e "Unidades de Negócio Autorizadas" (`:485`); "Local" (`Settings.tsx:980`) e "Manual" (`UserAccessDrawer.tsx:423`) para o mesmo tipo de conta. Confirmado no código e na tela.
**Impacto:** dúvida se "perfil" e "papel" são coisas diferentes; telas técnicas inacessíveis a quem não é técnico.
**Solução proposta:** aplicar o glossário aprovado pelo PO em menu, títulos, botões, badges e placeholders. Proposta inicial (texto sugerido, validar com o PO): "Subscriptions" → "Assinaturas"; "Health" → "Saúde"; "Retries" → "Tentativas"; "External ID" → "ID externo"; "Source system" → "Sistema de origem"; "SUCCESS"/"ERROR" → "Sucesso"/"Falha"; "RECORDED" → "Registrado"; "PENDING" → "Pendente"; um termo único para papel/perfil, para BU/unidade e para o tipo de conta local. O código técnico continua visível no detalhe, como dado.

#### Regras de UX/UI e restrições
- Não muda nomes de campo da API, valores de enum nem conteúdo de payloads.
- Siglas de domínio (BU, NF, AD) seguem o glossário.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O auditor vê "SUCCESS" e "Retries".
**Depois:** 1. O auditor vê "Sucesso" e "Tentativas"; o código original aparece no detalhe.

#### Critérios de aceite
**Cenário 1 — Glossário anexado**
Dado o início do desenvolvimento
Então o glossário aprovado pelo PO está anexado à história

**Cenário 2 — Webhooks**
Dado `/webhooks/eventos`
Então a aba, a coluna e o subtítulo usam os termos aprovados (ex.: "Saúde", "Tentativas") e não contêm "Subscriptions" nem "dispatcher"

**Cenário 3 — Auditoria**
Dado `/settings/audit`
Então o resultado aparece com o termo aprovado (ex.: "Sucesso"/"Falha") na lista
E o detalhe do registro mostra também o código técnico

**Cenário 4 — Termo único**
Dado o menu, o título e os botões de Papéis e de Business Units
Então cada conceito usa um único termo, igual em todos esses lugares

**Cenário 5 — Tipo de conta**
Dado a lista de Usuários e o Gerenciar Conta de um usuário local
Então os dois mostram o mesmo termo para o tipo de conta

#### Não escopo
- Mudar nomes técnicos na API ou no banco.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/WebhooksEventos.tsx`, `IntegracoesEscopo.tsx`, `EventosDominio.tsx`, `Settings.tsx`; `frontend/src/components/UserAccessDrawer.tsx`, `ApprovalUserDrawer.tsx`; `frontend/src/layouts/AuthenticatedLayout.tsx`.
- **Histórias relacionadas:** UX-018, UX-033, UX-035, UX-038, UX-043.
- **Riscos de regressão:** testes que procuram os textos atuais (`frontend/src/tests/IntegracoesEscopo.test.tsx`, `frontend/src/tests/EventosDominio.test.tsx`, `frontend/src/tests/MenuVisibilidade.test.tsx`).

#### Testes sugeridos
- Revisão de textos por tela com o PO; testes atualizados com os novos termos.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-40 | `frontend/src/pages/WebhooksEventos.tsx:493`, `:517`, `:574`; `frontend/src/pages/Settings.tsx:1865` | Cenários 1 a 3 |
| ACH-41 | `frontend/src/pages/Settings.tsx:1337`; `frontend/src/components/UserAccessDrawer.tsx:423` | Cenários 1, 4, 5 |

---

### UX-038 — [Melhoria UX/UI] Microcopy: acentuação, botão "Novo" com objeto e caixa alta moderada

- **Tipo no Jira:** História
- **Épico:** EP-UX-06 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `conteudo`
- **Origem/Evidência:** ACH-42 (UXUI-27, UIA-26, UXA-27, UXA-19, FDA-10); `frontend/src/pages/Settings.tsx:1410`, `:1826`; `frontend/src/pages/Ativos.tsx:342`; `frontend/src/pages/BaseInstalada.tsx:1098`; capturas `evidencias/desktop/settings-roles.png`, `evidencias/desktop/settings-audit.png`, `evidencias/desktop/localidades.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como qualquer pessoa usuária, quero textos corretos e botões que digam o que criam, para confiar na ferramenta e agir sem dúvida.

#### Descrição
**Situação atual:** "Modulo / Funcao" (`Settings.tsx:1410`) e o placeholder com "aprovacao" (`:1826`); grupos de permissão "Administracao", "Configuracoes", "Governanca" vindos do cadastro no backend (`evidencias/desktop/settings-roles.png`); botões "Novo" sem objeto (`Ativos.tsx:342`, `BaseInstalada.tsx:1098`) ao lado de "Nova Unidade" e "Novo Usuário"; caixa alta com espaçamento em muitos rótulos de bloco. Confirmado no código e na tela.
**Impacto:** aparência de descuido justamente na tela de segurança; botão que não diz o que cria.
**Solução proposta:** corrigir a acentuação dos textos do frontend; botão de criação com verbo + objeto ("Novo ativo", "Novo ciclo", texto sugerido, validar com o PO); rótulos de bloco em sentence case (caixa alta só nos cabeçalhos de tabela, se o DS quiser manter); acentos dos grupos de permissão corrigidos no cadastro do backend (dependência).

#### Regras de UX/UI e restrições
- Não muda nomes de módulos usados como chave (`module_name`).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O admin lê "Modulo / Funcao" e "Configuracoes".
**Depois:** 1. O admin lê "Módulo / Função" e "Configurações".

#### Critérios de aceite
**Cenário 1 — Acentos do frontend**
Dado o código de `frontend/src`
Então os textos visíveis não contêm "Modulo", "Funcao" nem "aprovacao" sem acento

**Cenário 2 — Botões de criação**
Dado `/ativos` e `/base-instalada/geral`
Então os botões de criação dizem "Novo ativo" e "Novo ciclo" (ou o texto aprovado pelo PO)

**Cenário 3 — Grupos de permissão**
Dado a correção no cadastro do backend
Então a matriz mostra "Administração", "Configurações" e "Governança"

**Cenário 4 — Caixa alta**
Dado as telas de lista
Então os títulos de bloco aparecem em sentence case, conforme a decisão do DS

#### Não escopo
- Glossário de termos (UX-037).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Settings.tsx`, `Ativos.tsx`, `BaseInstalada.tsx`, `BaseInstaladaProjeto.tsx`, `Localidades.tsx`.
- **Dependência externa:** acentos dos grupos de permissão no cadastro do backend (P-23).
- **Histórias relacionadas:** UX-029, UX-037.
- **Riscos de regressão:** testes que procuram o botão "Novo" (`frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/BaseInstalada.test.tsx`).

#### Testes sugeridos
- Busca automatizada de palavras sem acento conhecidas; revisão de textos com o PO.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-42 | `frontend/src/pages/Settings.tsx:1410`, `:1826`; `frontend/src/pages/Ativos.tsx:342` | Cenários 1 a 4 |

---

### UX-039 — [Melhoria UX/UI] Dashboard: definição de cada indicador e da dimensão situação × status

- **Tipo no Jira:** História
- **Épico:** EP-UX-07 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `jornadas`
- **Origem/Evidência:** ACH-43 (UXA-06); `frontend/src/pages/Dashboard.tsx:416`, `:434`, `:97-112`; `backend/src/services/DashboardService.ts:110`; `backend/src/services/BaseInstaladaService.ts:488`; capturas `evidencias/desktop/dashboard.png`, `evidencias/desktop/home.png`
- **Prioridade:** P1 · **Severidade:** 3 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** — (**exige confirmação da regra e dos rótulos pelo PO**, P-15 / OBS-03)

#### História do usuário
Como gestor que acompanha a base instalada, quero saber exatamente o que cada indicador conta, para não comparar números de dimensões diferentes.

#### Descrição
**Situação atual:** o KPI "Ciclos Ativos" (`Dashboard.tsx:416`) conta `situacao = 'ATIVO'` (`DashboardService.ts:110`), enquanto "Ciclos por Status" (`Dashboard.tsx:434`) e a Base Instalada contam por `status` (`BaseInstaladaService.ts:488`). A captura mostra "Ciclos Ativos 5" e "ATIVO 1" na mesma tela, com os filtros "Situação" e "Status do ciclo" sem explicação. Confirmado no código e na tela; a regra é pendente de validação com o PO.
**Impacto:** risco de decisão e relatório com base em números mal interpretados.
**Solução proposta:** sem mudar consultas: o `KpiCard` passa a ter uma definição acessível por mouse e teclado (ex.: botão "Sobre este indicador" com texto ligado por `aria-describedby`, texto sugerido, validar com o PO); rótulos que explicitam a dimensão (ex.: "Ciclos em situação ativa", texto sugerido, validar com o PO); linha de ajuda junto aos filtros explicando situação × status (texto do PO).

#### Regras de UX/UI e restrições
- Os números exibidos não mudam.
- Definições não dependem só de hover (WCAG 1.4.13, AA).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O gestor lê "Ciclos Ativos 5". 2. Vê "ATIVO 1" abaixo. 3. Não sabe qual vale.
**Depois:** 1. O gestor lê "Ciclos em situação ativa 5". 2. Abre a definição e entende que inclui ciclos pendentes e em implantação.

#### Critérios de aceite
**Cenário 1 — Definição acessível**
Dado `/dashboard`
Quando chego a cada um dos 10 indicadores com Tab
Então consigo abrir a definição aprovada pelo PO e o NVDA a anuncia

**Cenário 2 — Rótulo com a dimensão**
Dado `/dashboard`
Então o indicador hoje chamado "Ciclos Ativos" mostra o rótulo aprovado pelo PO

**Cenário 3 — Ajuda dos filtros**
Dado o bloco de filtros
Então há um texto visível explicando a diferença entre "Situação" e "Status do ciclo"

**Cenário 4 — Números preservados**
Dado a mesma resposta da API antes e depois da mudança
Então os valores exibidos nos indicadores são idênticos

#### Não escopo
- Mudar as consultas do Dashboard ou a regra de contagem (OBS-03).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Dashboard.tsx`.
- **Histórias relacionadas:** UX-040.
- **Riscos de regressão:** `frontend/src/tests/Dashboard.test.tsx` (procura rótulos dos KPIs).

#### Testes sugeridos
- Teste de compreensão com 3 a 5 gestores (pergunta: "quantos ciclos estão em operação?"), antes e depois; NVDA.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-43 | `frontend/src/pages/Dashboard.tsx:416`, `:434`; `backend/src/services/DashboardService.ts:110` | Cenários 1 a 4 |

---

### UX-040 — [Melhoria UX/UI] Dashboard: hierarquia dos indicadores e alertas vazios neutros

- **Tipo no Jira:** História
- **Épico:** EP-UX-07 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `jornadas`
- **Origem/Evidência:** ACH-48 (UXA-24, FDA-28, UXUI-30, UXUI-38, UIA-24, UXUI-39, UIA-26); `frontend/src/pages/Dashboard.tsx:97-99`, `:104`, `:131`, `:151`, `:164-176`, `:415-424`, `:455-461`; capturas `evidencias/desktop/dashboard.png`, `evidencias/mobile/dashboard.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** UX-039 (rótulos e definições aprovados)

#### História do usuário
Como gestor, quero ver primeiro os indicadores mais importantes e cor só quando há algo errado, para identificar problemas sem falso alarme.

#### Descrição
**Situação atual:** 10 indicadores de mesmo peso com 9 matizes (`Dashboard.tsx:415-424`); a borda de destaque e a elevação no hover aparecem em cartões estáticos (`:97-99`); rótulos truncam ("AMORTIZAÇÃO TOT…", `:104`); "{n} itens" sem singular (`:131`); barras com `primary/40` de baixo contraste (`:151`); alertas vazios em âmbar, laranja e vermelho com "Nenhum item." (`:164-176`) e, abaixo, a mensagem "sem alertas" repetida (`:455-461`). Confirmado no código e na tela.
**Impacto:** "Tempo médio" com borda amarela sugere alerta inexistente; cor de alerta sem alerta gera falso alarme.
**Solução proposta:** 3 a 4 indicadores principais em destaque (escolhidos pelo PO) e os demais agrupados; cor só para estado; ícones distintos; rótulos em até 2 linhas, sem truncar; cartões estáticos sem elevação no hover; "1 item"/"N itens"; com zero alertas, só a mensagem "✓ Nenhum alerta operacional no momento." (texto existente), sem cartões coloridos; barras com contraste ≥ 3:1.

#### Regras de UX/UI e restrições
- WCAG 1.4.11 (AA) para as barras; status nunca só por cor.
- Preserva números, filtros e distribuições.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O gestor vê 10 cartões coloridos e três blocos de alerta vermelhos e laranja vazios.
**Depois:** 1. O gestor vê os indicadores principais em destaque e uma única linha "Nenhum alerta operacional no momento.".

#### Critérios de aceite
**Cenário 1 — Rótulos inteiros**
Dado `/dashboard` em 1440×900
Então nenhum rótulo de indicador aparece truncado (ex.: "Amortização Total" inteiro)

**Cenário 2 — Cor só para estado**
Dado indicadores sem desvio
Então os cartões não têm borda de alerta (âmbar ou vermelha) nem fundo de alerta

**Cenário 3 — Plural**
Dado uma distribuição com 1 linha
Então o contador mostra "1 item"

**Cenário 4 — Alertas vazios**
Dado zero alertas nas três listas
Então aparece só "✓ Nenhum alerta operacional no momento."
E não há cartões âmbar, laranja ou vermelhos

**Cenário 5 — Barras e cartões estáticos**
Dado as distribuições
Então a barra tem razão ≥ 3:1 contra o trilho
E passar o mouse sobre um cartão estático não o desloca

#### Não escopo
- Mudar consultas ou incluir novos indicadores.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Dashboard.tsx`, `frontend/src/index.css` (classes de destaque dos KPIs).
- **Histórias relacionadas:** UX-008, UX-028, UX-039.
- **Riscos de regressão:** `frontend/src/tests/Dashboard.test.tsx`.

#### Testes sugeridos
- Revisão visual em 1440 e 390 px; testes do Dashboard com zero alertas e com 1 linha de distribuição.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-48 | `frontend/src/pages/Dashboard.tsx:164-176`, `:415-424` | Cenários 1 a 5 |

---

### UX-041 — [Melhoria UX/UI] Base Instalada: acesso direto à visão geral e favorito próprio

- **Tipo no Jira:** História
- **Épico:** EP-UX-07 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `jornadas`
- **Origem/Evidência:** ACH-45 (UXA-14, UXUI-15); `frontend/src/layouts/AuthenticatedLayout.tsx:218`; `frontend/src/pages/BaseInstaladaProjeto.tsx:831-833`; `frontend/src/pages/BaseInstalada.tsx:1082-1088`; `frontend/src/App.tsx:71`; capturas `evidencias/desktop/base-instalada.png`, `evidencias/desktop/base-instalada-geral.png`
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador que busca um equipamento pelo serial em toda a base, quero chegar à visão geral em um clique e favoritá-la, para não depender de entrar num projeto.

#### Descrição
**Situação atual:** o menu leva à grade de projetos (`AuthenticatedLayout.tsx:218`); a visão geral (`/base-instalada/geral`, `App.tsx:71`) só aparece como link cinza dentro de um projeto (`BaseInstaladaProjeto.tsx:831-833`); o favorito da visão geral grava a chave e a rota da grade (`BaseInstalada.tsx:1082-1088`). Confirmado no código e na tela.
**Impacto:** a busca em toda a base fica a dois cliques; o favorito leva ao lugar errado.
**Solução proposta:** botão "Ver toda a base" (texto sugerido, validar com o PO) no cabeçalho da grade de projetos; o link dentro do projeto ganha destaque de ação; o favorito da visão geral usa chave e rota próprias (`/base-instalada/geral`). Confirmar com o backend que uma nova chave de favorito é aceita sem mudança.

#### Regras de UX/UI e restrições
- Preserva permissões e a visão por projeto.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador abre "Base Instalada". 2. Entra num projeto. 3. Procura o link "Base Instalada Geral".
**Depois:** 1. O operador abre "Base Instalada". 2. Aciona "Ver toda a base".

#### Critérios de aceite
**Cenário 1 — Um clique**
Dado `/base-instalada`
Quando aciono "Ver toda a base"
Então abre `/base-instalada/geral`

**Cenário 2 — Favorito próprio**
Dado `/base-instalada/geral`
Quando aciono "Favoritar"
Então o favorito salvo aponta para `/base-instalada/geral`
E ao abri-lo pela Início chego à visão geral

**Cenário 3 — Visão por projeto preservada**
Dado a grade de projetos
Quando favorito pela visão de projeto
Então o comportamento atual se mantém

#### Não escopo
- Novo item no menu (pode ser avaliado com a UX-043).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/BaseInstaladaHome.tsx`, `BaseInstaladaProjeto.tsx`, `BaseInstalada.tsx`.
- **Histórias relacionadas:** UX-026, UX-043.
- **Riscos de regressão:** `frontend/src/tests/BaseInstaladaProjeto.test.tsx`, `frontend/src/tests/FavoritePageButton.test.tsx`.

#### Testes sugeridos
- Roteiro de cliques da Início até a visão geral; teste do favorito.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-45 | `frontend/src/pages/BaseInstaladaProjeto.tsx:831-833`; `frontend/src/pages/BaseInstalada.tsx:1082-1088` | Cenários 1 a 3 |

---

### UX-042 — [Melhoria UX/UI] Início: Ações Rápidas com intenção e sem duplicar o menu

- **Tipo no Jira:** História
- **Épico:** EP-UX-07 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `jornadas`
- **Origem/Evidência:** ACH-46 (UXUI-14) e ACH-47 (UXA-25, FDA-27, UXUI-43); `backend/src/services/HomeService.ts:44-55`, `:46`, `:245-278`; `frontend/src/pages/Home.tsx:239-260`, `:282`; `frontend/src/pages/Ativos.tsx:177`; capturas `evidencias/desktop/home.png`, `evidencias/desktop/base-instalada.png`, `evidencias/mobile/home.png`
- **Prioridade:** P3 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** — (**depende de mudança no catálogo do backend e de decisão do PO**, P-21)

#### História do usuário
Como operador que começa o dia pela Início, quero que "Novo Ciclo" abra o formulário e que as pendências abram a lista já filtrada, e que as ações de criação se destaquem dos atalhos de navegação, para começar a tarefa sem passos extras.

#### Descrição
**Situação atual:** o catálogo da Início, no backend, manda "Novo Ciclo" e as pendências de ciclo para `/base-instalada` (`HomeService.ts:46`, `:245-278`), a grade de projetos; outras ações já usam `?action=new` (`HomeService.ts:48`), lido em `Ativos.tsx:177`. A Início mostra 12 botões de mesmo peso, metade repetindo o menu (`Home.tsx:239-260`; catálogo em `HomeService.ts:44-55`). Confirmado no código e na tela.
**Impacto:** o rótulo promete algo que não entrega; as ações de criação ficam diluídas.
**Solução proposta:** no frontend, a Base Instalada passa a ler `?action=new` (abre o Novo Ciclo, se houver permissão de criar) e `?status=<STATUS>` (aplica o filtro); a Início separa "Criar" (destaque) de "Ir para" (secundário) ou mostra só criação e pendências, conforme o PO. As novas rotas do catálogo são mudança do backend (dependência).

#### Regras de UX/UI e restrições
- Permissões das ações continuam vindo do backend (`requiredAction`).
- Preserva o catálogo atual até o backend mudar.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador clica em "Novo Ciclo". 2. Cai na grade de projetos. 3. Escolhe o projeto e procura o botão "Novo".
**Depois:** 1. O operador clica em "Novo Ciclo". 2. O formulário de Novo Ciclo abre.

#### Critérios de aceite
**Cenário 1 — Parâmetro de criação**
Dado um usuário com permissão de criar ciclos
Quando abro `/base-instalada/geral?action=new`
Então o drawer de Novo Ciclo abre

**Cenário 2 — Parâmetro de status**
Dado `/base-instalada/geral?status=PENDENTE`
Então o chip "Pendente" aparece selecionado e a lista vem filtrada

**Cenário 3 — Atalhos da Início**
Dado o catálogo do backend atualizado
Quando aciono "Novo Ciclo" na Início
Então o formulário de Novo Ciclo abre
E a pendência de ciclos pendentes abre a lista filtrada por "Pendente"

**Cenário 4 — Criar × Ir para**
Dado a decisão do PO registrada
Então as ações de criação aparecem num grupo próprio, visualmente distinto dos atalhos de navegação (ou os atalhos de navegação deixam de aparecer)

#### Não escopo
- Alterar o catálogo no backend (dependência do time de backend).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Home.tsx`, `frontend/src/pages/BaseInstalada.tsx`, `frontend/src/pages/BaseInstaladaProjeto.tsx`.
- **Dependência externa:** rotas e catálogo em `backend/src/services/HomeService.ts:44-55`, `:245-278`.
- **Histórias relacionadas:** UX-006, UX-024.
- **Riscos de regressão:** `frontend/src/tests/Home.test.tsx`, `frontend/src/tests/BaseInstalada.test.tsx`.

#### Testes sugeridos
- Testes com parâmetros iniciais na URL; roteiro de cliques da Início até o Novo Ciclo, antes e depois.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-46 | `backend/src/services/HomeService.ts:46`, `:245-278` | Cenários 1 a 3 |
| ACH-47 | `frontend/src/pages/Home.tsx:239-260` | Cenário 4 |

---

### UX-043 — [Melhoria UX/UI] Menu: agrupamento por tarefa validado com o PO

- **Tipo no Jira:** História
- **Épico:** EP-UX-07 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `navegacao`
- **Origem/Evidência:** ACH-44 (UXA-23, UXUI-11); `frontend/src/layouts/AuthenticatedLayout.tsx:84-86`, `:233-238`, `:381-400`; capturas `evidencias/desktop/settings-users.png`, `evidencias/desktop/aprovacoes-usuarios.png`
- **Prioridade:** P3 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** UX-004 (mapa rota → grupo) · **exige decisão do PO** (P-17)

#### História do usuário
Como aprovador de acessos, quero encontrar a aprovação num grupo que corresponda à minha tarefa, para não procurá-la dentro de "Configurações".

#### Descrição
**Situação atual:** "Configurações" reúne 10 itens, misturando administração com Aprovação de Usuários, Eventos de Domínio e Webhooks (`AuthenticatedLayout.tsx:84-86`, `:381-400`); "Integrações" fica no topo, separada de Webhooks (`:233-238`). Confirmado no código e na tela; o agrupamento ideal depende do PO.
**Impacto:** o aprovador, persona distinta, procura a tarefa dele entre itens de administração.
**Solução proposta:** aplicar a árvore aprovada pelo PO, idealmente após teste de árvore. Proposta para discussão (texto sugerido, validar com o PO): "Acessos" (Usuários, Papéis e Permissões, Aprovação de Usuários); "Integrações e eventos" (Integrações, Eventos de Domínio, Webhooks de Eventos); "Configurações" (Autenticação AD, Business Units, E-mail/SMTP, Segurança/Sessão, Auditoria).

#### Regras de UX/UI e restrições
- Cada item continua visível sob a mesma permissão de leitura de hoje.
- Rotas não mudam.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O aprovador abre "Configurações". 2. Procura "Aprovação de Usuários" entre 10 itens.
**Depois:** 1. O aprovador abre o grupo aprovado pelo PO (ex.: "Acessos"). 2. Encontra "Aprovação de Usuários".

#### Critérios de aceite
**Cenário 1 — Árvore aprovada**
Dado o início do desenvolvimento
Então a árvore aprovada pelo PO está anexada

**Cenário 2 — Menu reorganizado**
Dado um administrador
Então o menu mostra os grupos e itens da árvore aprovada, com as mesmas rotas de hoje

**Cenário 3 — Permissões preservadas**
Dado perfis com permissões diferentes
Então cada item aparece exatamente para quem tem leitura do módulo, como hoje (suíte de visibilidade verde)

**Cenário 4 — Item ativo**
Dado `/aprovacoes/usuarios`
Então o grupo que contém "Aprovação de Usuários" está aberto e o item tem `aria-current="page"`

#### Não escopo
- Mudar permissões, rotas ou nomes de módulos.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/layouts/AuthenticatedLayout.tsx`.
- **Histórias relacionadas:** UX-004, UX-037, UX-041.
- **Riscos de regressão:** `frontend/src/tests/MenuVisibilidade.test.tsx`, `frontend/src/tests/VisibilidadePermissoes.test.tsx`.

#### Testes sugeridos
- Teste de árvore com aprovadores e operadores antes do desenvolvimento; suítes de visibilidade.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-44 | `frontend/src/layouts/AuthenticatedLayout.tsx:381-400` | Cenários 1 a 4 |

---

### UX-044 — [Melhoria UX/UI] Business Units: busca e situação na lista

- **Tipo no Jira:** História
- **Épico:** EP-UX-07 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `acessos`
- **Origem/Evidência:** ACH-49 (UXA-28); `frontend/src/pages/Settings.tsx:1611-1622`, `:1602-1608`; captura `evidencias/desktop/settings-bus.png`
- **Prioridade:** P3 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como administrador, quero buscar uma BU por nome ou código numa lista, para encontrá-la sem varrer cartões.

#### Descrição
**Situação atual:** as BUs aparecem numa grade de cartões só com nome e código, sem busca, situação nem ações (`Settings.tsx:1611-1622`); há apenas "Nova Unidade" (`:1602-1608`). Confirmado no código e na tela; edição e inativação dependem do PO e possivelmente da API.
**Impacto:** com muitas BUs, achar uma exige varredura visual.
**Solução proposta:** tabela com colunas Nome e Código e busca por nome ou código sobre a lista já carregada, sem diferenciar maiúsculas e acentos; coluna de situação só se o dado já vier da API; edição e inativação ficam fora até decisão do PO e confirmação da API.

#### Regras de UX/UI e restrições
- Busca com rótulo (ex.: "Buscar unidade", texto sugerido, validar com o PO).
- Preserva o fluxo de "Nova Unidade".

#### Fluxo funcional / proposta de interação
**Antes:** 1. O admin procura "TECNOSET" entre cartões.
**Depois:** 1. O admin digita "TEC" e vê só as unidades correspondentes.

#### Critérios de aceite
**Cenário 1 — Busca**
Dado `/settings/bus` com várias BUs
Quando digito "TEC" na busca
Então a tabela mostra só as BUs com "TEC" no nome ou no código, sem diferenciar maiúsculas e acentos

**Cenário 2 — Sem resultado**
Dado uma busca sem resultado
Então aparece "Nenhuma unidade encontrada." com "Limpar busca" (textos sugeridos, validar com o PO)

**Cenário 3 — Nova Unidade preservada**
Dado a tela de BUs
Quando aciono "Nova Unidade"
Então o fluxo de cadastro funciona como hoje

**Cenário 4 — Situação**
Dado que a API já devolve a situação da BU
Então a tabela mostra a coluna de situação; caso contrário, a dependência fica registrada e a coluna não aparece

#### Não escopo
- Editar ou inativar BUs (decisão do PO e API).

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Settings.tsx`.
- **Histórias relacionadas:** UX-031, UX-032.
- **Riscos de regressão:** testes de Configurações que procuram os cartões de BU.

#### Testes sugeridos
- Teste de filtro sobre a lista; revisão visual em 1440 e 390 px.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-49 | `frontend/src/pages/Settings.tsx:1611-1622` | Cenários 1 a 4 |

---

### UX-045 — [Melhoria UX/UI] Ativos e Contratos: linha que abre o dossiê

- **Tipo no Jira:** História
- **Épico:** EP-UX-07 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `jornadas`
- **Origem/Evidência:** ACH-50 (UXUI-32, FDA-11, FDA-23); `frontend/src/pages/Ativos.tsx:429`, `:461-469`; `frontend/src/pages/Contratos.tsx:421-429`; `frontend/src/pages/BaseInstalada.tsx:1254-1257`; captura `evidencias/estados/04-ativos-detalhe.png` (igual à lista: o clique na linha não abriu nada)
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** baixo (estimado)
- **Desenvolver depois de:** —

#### História do usuário
Como operador, quero abrir o dossiê clicando na descrição do ativo ou no número do contrato, para não depender de um ícone pequeno.

#### Descrição
**Situação atual:** a linha da tabela de Ativos não tem ação (`Ativos.tsx:429`); o dossiê só abre pelo ícone de livro de cerca de 20 px (`:461-469`), e o mesmo ocorre em Contratos (`Contratos.tsx:421-429`). Na Base Instalada, o item inteiro abre o detalhe (`BaseInstalada.tsx:1254-1257`). Confirmado no código e na tela.
**Impacto:** o clique na linha não faz nada; o único caminho é um alvo pequeno; não dá para abrir o dossiê em nova aba.
**Solução proposta:** a descrição do ativo e o número do contrato viram links com `href` real para o dossiê, para quem tem leitura; o ícone continua; a linha mostra estilo de passagem do mouse coerente.

#### Regras de UX/UI e restrições
- Os demais botões da linha não abrem o dossiê.
- Preserva permissões (o link só aparece com leitura).

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador clica na descrição do ativo. 2. Nada acontece.
**Depois:** 1. O operador clica na descrição. 2. O dossiê abre.

#### Critérios de aceite
**Cenário 1 — Clique**
Dado `/ativos`
Quando clico na descrição de um ativo
Então abre `/ativos/<id>/dossie`

**Cenário 2 — Nova aba**
Dado a mesma lista
Quando faço Ctrl+clique na descrição
Então o dossiê abre numa nova aba

**Cenário 3 — Teclado**
Dado a lista
Quando chego ao link com Tab
Então seu nome acessível é a descrição do ativo e Enter abre o dossiê

**Cenário 4 — Outras ações**
Dado uma linha
Quando aciono "Editar"
Então o drawer de edição abre e o dossiê não abre

**Cenário 5 — Contratos**
Dado `/contratos`
Quando clico no número de um contrato
Então abre `/contratos/<id>/dossie`

#### Não escopo
- Mudar o conteúdo dos dossiês.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/src/pages/Ativos.tsx`, `frontend/src/pages/Contratos.tsx`.
- **Histórias relacionadas:** UX-004, UX-011.
- **Riscos de regressão:** `frontend/src/tests/Ativos.test.tsx`, `frontend/src/tests/Contratos.test.tsx`, `frontend/src/tests/AtivoDossie.test.tsx`.

#### Testes sugeridos
- Testes de navegação; roteiro com Ctrl+clique e teclado.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-50 | `frontend/src/pages/Ativos.tsx:429`, `:461-469` | Cenários 1 a 5 |

---

### UX-046 — [Melhoria UX/UI] Design System: paleta sóbria, com cor só onde há significado

- **Tipo no Jira:** História
- **Épico:** EP-UX-05 (provisório; não é chave Jira)
- **Rótulos sugeridos:** `gestao-base-instalada`, `ux-ui`, `melhoria-frontend`, `design-system`
- **Origem/Evidência:** ACH-51 (análise da paleta a partir do print do usuário de 25/11/2026), relacionado a ACH-48, ACH-32, ACH-35 e ACH-43; `frontend/src/pages/BaseInstaladaProjeto.tsx:894-906`, `:126-130`, `:1205`, `:1213`, `:1340`, `:853`; captura: print da tela Base Instalada por projeto enviado pelo usuário
- **Prioridade:** P2 · **Severidade:** 2 · **Esforço:** médio (estimado)
- **Desenvolver depois de:** decisão D-08 (direção da paleta); de preferência junto da UX-033 (registro único de status) e da UX-030 (verde de ação)

#### História do usuário
Como operador da base instalada, quero que a cor na tela apareça só quando indica um estado ou uma ação, para identificar de imediato o que precisa da minha atenção.

#### Descrição
**Situação atual:** a tela Base Instalada por projeto usa 7 famílias de cor nos 8 indicadores (`BaseInstaladaProjeto.tsx:894-906`), 9 cores na linha do tempo (`:126-130`), 4 cores na barra de ações do ciclo (`:1205`, `:1213`), azul como segundo destaque (`:1340`) e um degradê verde-menta fora do token (`:853`). O frontend soma 15 famílias de cor e mistura dois cinzas (`slate` e `gray`). Confirmado no código e na tela (print do usuário).
**Impacto:** a cor deixa de sinalizar. O pendente que exige ação não se destaca do contador de clientes, e a tela parece carregada.
**Solução proposta:**
- Tokens de paleta no `tailwind.config.js`: um cinza (`slate`), o verde da marca para ação e item ativo, e cinco tons semânticos (sucesso, atenção, erro, informação, neutro).
- Indicadores (`KpiCard`) com ícone e fundo neutros. A cor semântica entra só quando o número pede ação, por exemplo "Pendentes" acima de zero em atenção (regra a validar com o PO).
- Linha do tempo com marcador neutro e o tipo do evento escrito no rótulo, em vez de uma cor por tipo.
- Barra de ações do ciclo com uma ação primária e as demais em botão neutro. O vermelho fica reservado ao diálogo de confirmação (ver UX-018).
- Remover o azul decorativo e o degradê `emerald` do cabeçalho.
- Substituir `gray-*` e os hex de cinza por `slate-*`.

#### Regras de UX/UI e restrições
- Preserva a identidade Techub (`#168a42`, sidebar `#1a3829`, Inter).
- Cor nunca é o único meio de informação (WCAG 1.4.1, A): todo status mantém o texto.
- Contraste mínimo de 4,5:1 para texto e de 3:1 para ícones e bordas de componentes (WCAG 1.4.3 e 1.4.11, AA).
- Não muda regras de negócio, contagens nem filtros dos indicadores; só a apresentação.

#### Fluxo funcional / proposta de interação
**Antes:** 1. O operador abre o projeto. 2. Vê 8 cartões de cores diferentes e 4 botões coloridos. 3. Precisa ler cartão por cartão para achar o que pede ação.
**Depois:** 1. O operador abre o projeto. 2. Os cartões estão em neutro, exceto o que pede ação. 3. O olho vai direto para o número destacado.

#### Critérios de aceite
**Cenário 1 — Indicadores neutros**
Dado um projeto com 0 pendentes
Quando abro a Base Instalada por projeto
Então os 8 indicadores usam o mesmo fundo e a mesma cor de ícone (tokens neutros)
E nenhum indicador usa as classes `purple`, `teal`, `indigo`, `cyan` ou `violet`

**Cenário 2 — Destaque só com ação pendente**
Dado um projeto com 4 ciclos pendentes
Quando abro a tela
Então só o indicador "Pendentes" usa o tom semântico de atenção

**Cenário 3 — Barra de ações**
Dado um ciclo com situação "Ativo"
Quando vejo a barra de ações
Então só "Novo Ciclo" usa o verde da marca
E "Editar Ciclo", "Encerrar Ciclo" e "Cancelar Ciclo" usam o botão neutro
E o vermelho só aparece no diálogo de confirmação de "Cancelar Ciclo"

**Cenário 4 — Linha do tempo**
Dado o histórico de um ciclo com eventos de tipos diferentes
Então os marcadores usam no máximo dois tons (neutro e o tom do status atual)
E cada evento mostra o tipo por extenso no rótulo

**Cenário 5 — Um cinza só**
Quando busco `gray-` e os hex `#f9fafb`, `#f3f4f6`, `#e5e7eb` e `#111827` nos arquivos `.tsx` de `frontend/src`
Então não há ocorrências

**Cenário 6 — Contraste**
Dado qualquer badge de status ou texto colorido da tela
Então o contraste medido é de pelo menos 4,5:1

#### Não escopo
- Troca da identidade visual, do logo ou do verde da marca.
- Mudança nas contagens, nos filtros ou nas regras de status.

#### Dependências, impactos e riscos
- **Arquivos candidatos:** `frontend/tailwind.config.js`; `frontend/src/index.css`; `frontend/src/pages/BaseInstaladaProjeto.tsx` (`KpiCard` em `:265`, `TIPO_DOT` em `:126`); `frontend/src/pages/Dashboard.tsx`; `frontend/src/pages/Home.tsx`; utilitários de cor de status usados por `situacaoBadgeClass` e `statusBadgeClass`.
- **Histórias relacionadas:** UX-018, UX-030, UX-033, UX-040.
- **Riscos de regressão:** testes que procuram classes de cor; telas que reusam os helpers de status.

#### Testes sugeridos
- Revisão visual das 21 telas em 1440 e 390 px, antes e depois; medidor de contraste nos badges; busca no código pelas classes removidas.

#### Rastreabilidade
| Achado | Evidência principal | Cenários que o cobrem |
|---|---|---|
| ACH-51 | `frontend/src/pages/BaseInstaladaProjeto.tsx:894-906`, `:126-130` | Cenários 1 a 6 |

---

## 5. Matriz de cobertura (achado → história)

Todos os 51 achados estão cobertos por ao menos uma história. As observações fora do escopo de UX (OBS-01 a OBS-04) não geram história.

| Achado | Sev. | História principal | Também em |
|---|---|---|---|
| ACH-01 | 4 | UX-001 | — |
| ACH-02 | 2 | UX-002 | — |
| ACH-03 | 2 | UX-003 | — |
| ACH-04 | 2 | UX-004 | UX-043 |
| ACH-05 | 2 | UX-005 | — |
| ACH-06 | 2 | UX-006 | — |
| ACH-07 | 1 | UX-004 | — |
| ACH-08 | 3 | UX-007 | UX-019 |
| ACH-09 | 3 | UX-008 | — |
| ACH-10 | 3 | UX-009 | — |
| ACH-11 | 3 | UX-010 | UX-004 (grupos do menu) |
| ACH-12 | 3 | UX-011 | — |
| ACH-13 | 2 | UX-012 | UX-019 |
| ACH-14 | 1 | UX-013 | — |
| ACH-15 | 3 | UX-014 | UX-016 |
| ACH-16 | 3 | UX-015 | — |
| ACH-17 | 3 | UX-016 | — |
| ACH-18 | 3 | UX-017 | — |
| ACH-19 | 3 | UX-018 | — |
| ACH-20 | 2 | UX-019 | — |
| ACH-21 | 2 | UX-020 | — |
| ACH-22 | 2 | UX-021 | — |
| ACH-23 | 2 | UX-031 | — |
| ACH-24 | 2 | UX-022 | — |
| ACH-25 | 3 | UX-023 | UX-016 |
| ACH-26 | 3 | UX-024 | — |
| ACH-27 | 2 | UX-025 | — |
| ACH-28 | 2 | UX-026 | — |
| ACH-29 | 1 | UX-027 | — |
| ACH-30 | 3 | UX-028 | — |
| ACH-31 | 3 | UX-029 | — |
| ACH-32 | 2 | UX-030 | — |
| ACH-33 | 2 | UX-032 | — |
| ACH-34 | 2 | UX-031 | — |
| ACH-35 | 2 | UX-033 | — |
| ACH-36 | 2 | UX-034 | — |
| ACH-37 | 2 | UX-034 | — |
| ACH-38 | 3 | UX-035 | — |
| ACH-39 | 2 | UX-036 | — |
| ACH-40 | 2 | UX-037 | — |
| ACH-41 | 2 | UX-037 | — |
| ACH-42 | 2 | UX-038 | UX-029 |
| ACH-43 | 3 | UX-039 | — |
| ACH-44 | 2 | UX-043 | — |
| ACH-45 | 2 | UX-041 | — |
| ACH-46 | 2 | UX-042 | — |
| ACH-47 | 2 | UX-042 | — |
| ACH-48 | 2 | UX-040 | — |
| ACH-49 | 2 | UX-044 | — |
| ACH-50 | 2 | UX-045 | — |
| ACH-51 | 2 | UX-046 | UX-030, UX-033, UX-040 |

**Resumo por prioridade:** P0 = 3 (UX-001, UX-016, UX-024) · P1 = 14 · P2 = 22 · P3 = 7 · total 46 histórias (UX-046 incluída depois, a partir da análise da paleta).

---

## 6. Roadmap em ondas

Cada onda vai à homologação isolada, com capturas comparativas (1440×900 e 390×844), axe e roteiro de teclado das jornadas tocadas. Mudanças de tokens e de componentes comuns entram em PRs pequenos, separados das mudanças de tela, para permitir reverter sem afetar o resto.

### Onda 0 — Preparação (sem história de desenvolvimento)
- Recapturas: Autenticação AD em `/settings/auth`, dossiê de ativo, formulário de novo contrato e telas não capturadas (P-01 a P-04); capturas com perfil Visualizador (P-05).
- Decisões do DS e do PO que destravam histórias: raiz de 75% e escala tipográfica (P-10 → UX-028), verde de ação (P-11 → UX-030), "UBS"/"REDE" e Motivo padrão (P-13 → UX-021, UX-035), reversibilidade de inativar/cancelar (P-14 → UX-018), situação × status (P-15 → UX-039), glossário (P-16 → UX-037, UX-038), árvore do menu (P-17 → UX-043), opção A ou B do Gerenciar Conta (UX-016), catálogo da Início (P-21 → UX-042).
- Linha de base: axe e Lighthouse nas 21 rotas; roteiro de teclado e NVDA nas jornadas de login, Novo Ciclo e aprovação de usuário.
- Encaminhamento ao backend: rota do atalho "Aprovar Usuários" (OBS-02); validação da regra do Dashboard (OBS-03).

### Onda 1 — P0 e ganhos rápidos
- **P0:** UX-024 (aba ou rota inexistente), UX-016 (Gerenciar Conta) e início de UX-001 (shell mobile, esforço alto, em trilha paralela).
- **Ganhos rápidos de esforço baixo:** UX-026 (favorito), UX-018 (ações destrutivas, após P-14), UX-011 (ações de linha), UX-029 (matriz), UX-036 (datas e CNPJ), UX-019 (login), UX-005 (seletor de BU), UX-008 (contraste), UX-022 (filtros de data), UX-045 (linha abre dossiê).

### Onda 2 — Base do Design System e acessibilidade
- Conclusão de UX-001.
- Tokens e componentes: UX-028 (após P-10), UX-030 (após P-11), UX-046 (após D-08), UX-032, UX-035 → UX-033.
- Acessibilidade dos componentes comuns: UX-007, UX-009, UX-010, UX-012, UX-013.
- Shell e mensagens: UX-002, UX-003, UX-004, UX-023.

### Onda 3 — Jornadas e formulários
- Formulários: UX-014 (sobre os diálogos da UX-009), UX-015 (após UX-007), UX-017, UX-020, UX-021 (após P-13).
- Estados e busca: UX-025, UX-031, UX-034.
- Jornadas: UX-039 (após P-15) → UX-040, UX-041, UX-006.

### Onda 4 — Conteúdo e decisões de produto
- UX-037 (após P-16), UX-038, UX-042 (após backend e P-21), UX-043 (após UX-004 e P-17), UX-044, UX-027.

### Dependências entre histórias

| História | Depende de | Tipo |
|---|---|---|
| UX-015 | UX-007 | Técnica (campo com `id` e `aria-describedby`) |
| UX-033 | UX-035 | Técnica (dicionário de rótulos) |
| UX-040 | UX-039 | Conteúdo (rótulos e definições aprovados) |
| UX-043 | UX-004 | Técnica (mapa rota → grupo) |
| UX-028 | P-10 | Decisão do DS e do PO |
| UX-030 | P-11 | Decisão do DS |
| UX-018 | P-14 | Decisão do PO (textos de reversibilidade) |
| UX-021, UX-035 | P-13 | Decisão do PO |
| UX-037, UX-038 | P-16 | Glossário do PO |
| UX-039 | P-15 / OBS-03 | Decisão do PO |
| UX-042 | Backend (`HomeService`) e P-21 | Dependência externa |
| UX-024 (cenário 3) | OBS-02 | Dependência externa (backend) |
