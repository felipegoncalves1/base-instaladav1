# Decisões para destravar as melhorias (Ondas 1 a 4)

## Respostas do usuário (25/11/2026) — valem para toda a implementação

| Decisão | Resposta | Como aplicar |
|---|---|---|
| D-01, D-02 | **Não usar Git em nenhum momento** | Nada de commit, branch, restore, status ou diff. Validar só com build e testes. A planilha excluída não é tocada. |
| D-03 | A | Todas as ondas em sequência. Se algo quebrar, corrigir seguindo o padrão de qualidade, a lógica e as regras de negócio. |
| D-04 | C | Sem capturas no navegador; validar com build e testes. |
| D-05 | A | Feito: `hlg_operador` (Operador) e `hlg_viewer` (Visualizador) vinculados à BU TECNOSET no banco local. |
| D-06 | A | Raiz de 75% mantida; piso de 12 px (redefinir a escala `fontSize` do Tailwind; eliminar `text-[9px]`, `text-[10px]`, `text-[11px]`). |
| D-07 | A | Botões e links em `#137a3a`; `#168a42` continua no logo e na marca. |
| D-08 | A | Paleta sóbria: um único cinza (`slate`), verde só na ação primária e no item ativo, cor só para status. |
| D-09 | A | Encerrar e Cancelar ciclo como botões neutros; vermelho só no diálogo de confirmação. |
| D-10 | A | Unbounded só no logo. |
| D-11 | A | "Gerenciar Conta" com um único "Salvar alterações"; "Fechar" confirma quando há pendência. |
| D-12 | A | Impedir na interface que o admin exclua ou bloqueie a própria conta, com explicação. |
| D-13 | A, A, A | Inativar é reversível (pode reativar); encerrar e cancelar ciclo são definitivos; excluir remove da interface e só o suporte recupera. |
| D-14 | "Não é UBS, é USB, e pode nascer Alocado" | A opção `UBS` do motivo de monitoramento passa a ser `USB` (backend e frontend; nenhum ciclo no banco tem motivo preenchido, então não há dado a migrar). O motivo começa vazio. O formulário de Novo Ciclo abre com **Status operacional = "Alocado"** (`ALOCADO` já existe nesse campo). Interpretação a confirmar com o usuário no relatório final. |
| D-15 | **B** | "Ciclos Ativos" passa a contar só o **status** `ATIVO` (Dashboard, visão do projeto e dossiês). |
| D-16 | A | "Perfil" (não "Papel"); "Unidade de negócio (BU)" na primeira menção e "BU" depois; tipo de login "Local" e "Rede (AD)". |
| D-17 | A | "Aprovação de Usuários" vira item próprio no menu, com contador de pendências; "Eventos" e "Webhooks" vão para "Integrações". |
| D-18 | **B** | Só melhorar a lista de BUs (busca e situação); sem edição/inativação nesta rodada. |
| D-19 | A | Orientação para usuário de rede (AD) no "Esqueceu a senha?". |
| D-20 | A | Ações Rápidas reduzidas a cerca de 6 ações de tarefa com destino direto. |
| D-21 | A | Corrigir a rota do atalho "Aprovar Usuários" no backend. |

Pedido adicional do usuário: além de corrigir, **incluir as melhores bibliotecas e elementos de sistemas web**. Instaladas no frontend em 25/11/2026: Radix UI (dialog, alert-dialog, dropdown-menu, tabs, tooltip, popover, label, slot, visually-hidden, checkbox, switch), sonner, react-hook-form + zod + @hookform/resolvers, cmdk, date-fns, @tanstack/react-table, class-variance-authority, clsx e tailwind-merge 2.

Responda com a letra de cada decisão, por exemplo `D-01 A, D-02 C, D-05 A…`, aqui no arquivo (campo **Resposta**) ou no chat. A opção marcada como **(recomendada)** é a que será aplicada em qualquer decisão deixada sem resposta.

Origem: `problemas.md` (seção 5, pendências P-10 a P-21, e seção 8, paleta) e `melhorias-epicos-historias.md` (roadmap).

---

## Execução

### D-01 — Versionamento antes de mexer no código
Hoje há alterações não commitadas no `master`: atualização do `lucide-react`, script `install:all`, `.gitignore`, skills em `.claude/skills/`, pasta `Avaliacao/` e `uxui-audit.config.json`.
- **A (recomendada):** commitar essas alterações e criar a branch `ux/melhorias`, com um commit por história.
- **B:** trabalhar direto no `master`.

**Resposta:**

### D-02 — Planilha excluída
O arquivo `Cópia de Base Instalada Tecnoset 11-06-2026.xlsx` aparece como excluído no Git. Não foi o Claude que excluiu.
- **A:** a exclusão foi intencional; incluir no commit.
- **B:** restaurar o arquivo.
- **C (recomendada):** não mexer; fica fora dos commits do Claude.

**Resposta:**

### D-03 — Ritmo de execução
- **A (recomendada):** fazer todas as ondas em sequência. Build e testes rodam a cada história, e o trabalho só para se algo quebrar ou se uma decisão faltar.
- **B:** parar ao fim de cada onda para você homologar.

**Resposta:**

### D-04 — Validação no navegador
- **A (recomendada):** uma rodada de capturas antes/depois ao final, pelo mesmo método da auditoria (você faz um login, gravações bloqueadas).
- **B:** uma rodada a cada onda.
- **C:** sem capturas, só build e testes.

**Resposta:**

### D-05 — Perfis não administradores para teste
Os usuários de homologação `hlg_operador` e `hlg_viewer` existem, mas as BUs deles foram excluídas, então eles entram sem acesso a nada.
- **A (recomendada):** vincular os dois à BU TECNOSET **no banco local**, para conferir as telas com perfil restrito (coluna "Ações", menu, aprovação).
- **B:** testar só com o administrador.

**Resposta:**

---

## Design System

### D-06 — Tamanho do texto (raiz de 75%) · P-10 · destrava UX-028
Hoje o corpo de texto fica entre 9 e 10,5 px.
- **A (recomendada):** manter a raiz de 75% e impor um piso de 12 px (redefinir `text-xs` e eliminar `text-[9px]`, `text-[10px]` e `text-[11px]`). Menos retrabalho de layout.
- **B:** mudar a raiz para 100%. Tudo cresce cerca de 33%, e todas as telas precisam de revisão.
- **C:** manter como está.

**Resposta:**

### D-07 — Verde dos botões · P-11 · destrava UX-030
Texto branco sobre `#168a42` dá 4,42:1, abaixo do mínimo de 4,5:1.
- **A (recomendada):** botões e links em `#137a3a` (5,42:1). O `#168a42` continua no logo e na marca.
- **B:** manter `#168a42` em tudo.

**Resposta:**

### D-08 — Direção da paleta (nova, a partir do seu print) · destrava UX-046
A tela Base Instalada por projeto usa 7 famílias de cor nos indicadores, 9 na linha do tempo e 4 na barra de ações, e o projeto mistura dois cinzas (detalhes em `problemas.md`, seção 8).
- **A (recomendada) — sóbria:** um único cinza (`slate`); o verde só para a ação primária e o item ativo do menu; cor só para status (sucesso, atenção, erro, informação). Indicadores, ícones e linha do tempo ficam neutros, e só ganha cor o número que pede ação (ex.: "Pendentes" acima de zero em âmbar).
- **B — moderada:** unificar os cinzas e tirar a cor das entidades (Clientes, Contratos), mas manter uma cor por status nos indicadores.
- **C:** manter como está.

**Resposta:**

### D-09 — Botões de ação destrutiva no ciclo (Encerrar e Cancelar)
- **A (recomendada):** botões neutros, visíveis como hoje, com o vermelho só no diálogo de confirmação.
- **B:** agrupar "Encerrar" e "Cancelar" num menu "Mais ações (⋯)".

**Resposta:**

### D-10 — Fonte Unbounded · P-12
- **A (recomendada):** só no logo, como hoje.
- **B:** também nos títulos de página.

**Resposta:**

---

## Produto

### D-11 — "Gerenciar Conta" · destrava UX-016 (P0)
Hoje há três botões de salvar e o "Fechar" descarta sem avisar.
- **A (recomendada):** um único "Salvar alterações" no rodapé, que salva só as seções alteradas; "Fechar" pede confirmação quando há mudança pendente.
- **B:** manter os botões por seção, desabilitados até haver mudança, também com confirmação ao fechar.

**Resposta:**

### D-12 — Admin excluir ou bloquear a própria conta · P-19
Hoje a tela mostra "Excluir usuário" na conta do próprio administrador.
- **A (recomendada):** impedir na interface, com a explicação "Você não pode excluir ou bloquear a própria conta" (texto sugerido).
- **B:** permitir, com confirmação reforçada.
- **C:** manter como está.

**Resposta:**

### D-13 — O que cada ação destrutiva faz · P-14 · destrava UX-018
O texto dos diálogos de confirmação depende disso. Confirme ou corrija:
1. **Inativar** (ativo, cliente, usuário…) pode ser revertido depois? **A:** sim, dá para reativar · **B:** não.
2. **Encerrar ciclo** e **Cancelar ciclo** são definitivos? O sistema já os trata como estados finais. **A:** sim · **B:** não.
3. **Excluir** remove o registro da interface, e só o suporte recupera? **A:** sim · **B:** outra regra (descreva).

**Resposta:**

### D-14 — Campo "Motivo" do monitoramento no Novo Ciclo · P-13 · destrava UX-021 e UX-035
Quando o monitoramento é "Não", o motivo é obrigatório. As opções são UBS, REDE, NAO_COMUNICAVEL e OUTRO, e o formulário já abre com "UBS" marcado.
1. Valor padrão: **A (recomendada):** campo vazio, a pessoa escolhe · **B:** manter "UBS".
2. **Escreva o significado de "UBS" e "REDE"**, para virarem rótulos legíveis (ex.: "UBS — …").

**Resposta:**

### D-15 — Indicador "Ciclos Ativos" no Dashboard · P-15 · destrava UX-039 e UX-040
Hoje "Ciclos Ativos" conta todos os ciclos não encerrados (pendente, em implantação, ativo, em devolução e devolvido), enquanto o filtro "Ativo" conta só o status Ativo. Por isso aparecem "5" e "1" ao mesmo tempo.
- **A (recomendada):** renomear o indicador para "Ciclos em andamento" e mostrar a definição ao passar o mouse.
- **B:** o indicador passa a contar só o status Ativo (o número muda).

**Resposta:**

### D-16 — Glossário · P-16 · destrava UX-037 e UX-038
1. "Papel" ou "Perfil"? Hoje aparecem os dois. **A (recomendada):** "Perfil" · **B:** "Papel".
2. Como chamar a BU? **A (recomendada):** "Unidade de negócio (BU)" na primeira menção e "BU" depois · **B:** "Business Unit" · **C:** só "BU".
3. Tipo de login (hoje aparecem "Local" e "Manual" para a mesma coisa): **A (recomendada):** "Local" e "Rede (AD)" · **B:** outro (descreva).

**Resposta:**

### D-17 — Organização do menu · P-17 · destrava UX-043
"Aprovação de Usuários", "Eventos" e "Webhooks" ficam dentro de "Configurações", junto de outros 7 itens.
- **A (recomendada):** "Aprovação de Usuários" vira item próprio no menu, com contador de pendências; "Eventos" e "Webhooks" vão para "Integrações".
- **B:** manter como está.

**Resposta:**

### D-18 — Editar e inativar Business Units · P-18
Hoje a API só permite listar e criar BUs; uma BU criada com erro não pode ser corrigida pela interface.
- **A:** criar edição e inativação. É funcionalidade nova e exige um endpoint no backend.
- **B (recomendada):** nesta rodada, só melhorar a lista (busca e situação); edição fica para uma demanda separada.

**Resposta:**

### D-19 — "Esqueceu a senha?" para usuário de rede · P-20
- **A (recomendada):** mostrar a orientação "Usuários de rede (AD) alteram a senha pelo procedimento da TI" (texto sugerido; diga se há um link ou canal específico).
- **B:** esconder a opção para usuários de rede.

**Resposta:**

### D-20 — Ações Rápidas da Início · P-21 · destrava UX-042
Hoje são 12 botões de mesmo peso, metade repetindo o menu, e "Novo Ciclo" leva à lista de projetos em vez do formulário.
- **A (recomendada):** reduzir para cerca de 6 ações de tarefa com destino direto (ex.: "Novo Ciclo" abre o formulário; pendências abrem a lista já filtrada). O catálogo fica no backend deste repositório (`HomeService`).
- **B:** manter os 12 botões e corrigir só as rotas.

**Resposta:**

### D-21 — Rota errada do atalho "Aprovar Usuários" · OBS-02
O atalho aponta para `/settings/approvals`, que não existe; a tela real é `/aprovacoes/usuarios`. O erro está em `backend/src/services/HomeService.ts:55`.
- **A (recomendada):** corrigir no backend.
- **B:** não mexer no backend.

**Resposta:**

---

## Sem decisão necessária

- **P-22 (tempo de sessão) e P-23 (acentos dos grupos de permissão):** são verificações de backend que o Claude faz durante a implementação.
- **P-01 a P-09:** são validações de QA (recaptura, teclado, leitor de tela, contraste medido) e entram na rodada de validação da D-04.
