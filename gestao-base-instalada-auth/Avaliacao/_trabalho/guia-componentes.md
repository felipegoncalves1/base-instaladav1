# Guia de componentes — Design System Techub (fundação UX/UI)

> Para os agentes de tela. Tudo aqui já está implementado em `frontend/src` e coberto por testes
> (`src/tests/DesignSystem.test.tsx`, `Dialogs.test.tsx`, `CommandPalette.test.tsx`, `FormatUtils.test.ts`,
> `AuthenticatedLayout.test.tsx`, `MenuVisibilidade.test.tsx`).
> Importação recomendada: `import { Button, Field, Input, StatusBadge, notify } from '../components/ui';`
> (barril em `src/components/ui/index.ts`). Caminhos abaixo são relativos a `frontend/src/`.

---

## 1. Regras de adoção (obrigatórias nas telas)

1. **Cabeçalho**: toda tela usa `PageHeader` → um único `h1` e `document.title` = "<Título> · Gestão Base Instalada". O cabeçalho do shell **não tem mais h1** (mostra só a trilha "Configurações › Usuários").
2. **Botão primário**: no máximo **um** `Button variant="primary"` por tela (e um por rodapé de drawer/modal). Demais: `secondary`/`ghost`/`link`. Nada de `bg-green-600`, `bg-primary` montado à mão em `<button>` novo.
3. **Ações destrutivas**: sempre `ConfirmDialog variant="destructive"` com **título e botão com verbo + objeto** ("Inativar ativo", "Cancelar ciclo"), saída "Voltar" (padrão da variante) e `consequence` conforme D-13. Na tela, o botão que abre a confirmação é **neutro** (`secondary`/`ghost`); vermelho só dentro do diálogo (D-09). Proibido `window.confirm`.
4. **Campos**: todo campo usa `Field` (rótulo ligado, erro junto ao campo, `aria-invalid`). Filtros sem rótulo visível usam `Field hideLabel` ou `aria-label`.
5. **Validação**: todos os erros de uma vez, junto de cada campo, foco no primeiro inválido e resumo `role="alert"` (`useZodForm` + `FormErrorSummary`, ou `Field error` + `ErrorSummary`). Erro de validação **nunca** só em notificação.
6. **Formulário em drawer/modal**: passe `isDirty` ao `AppDrawer`/`AppModal` e use `DialogCancelButton` no rodapé → "Descartar alterações?" automático (UX-014).
7. **Status**: sempre via `StatusBadge` (registro único `utils/statusRegistry.ts`). Nada de mapas de cor locais nem código cru ("EM_MANUTENCAO").
8. **Enums**: opções e células exibem rótulo (`utils/enumLabels.ts`), a API continua recebendo o código.
9. **Datas e documentos**: sempre `formatDate` / `formatDateTime` / `formatMoney` / `formatCNPJ` (`utils/format.ts`). Proibido `substring(0, 10)` para exibir data e `toLocaleString()` sem locale.
10. **Busca**: comparar com `matchesSearch`/`normalizeText` (sem acento) e debounce de 300 ms com `useDebouncedValue`.
11. **Notificações**: `notify.success/error/info/warning` (Toaster global). Remova os contêineres `<div className="fixed top-4 right-4 …">` das telas ao migrar.
12. **Cores**: nunca `gray-*`, `purple`, `teal`, `indigo`, `cyan`, `violet`, `emerald`, `#hex` arbitrário em classe. Um único cinza: `slate-*`. **Cor só para status** (tokens `success/warning/danger/info/neutral`). Verde de ação = `primary` (`#137a3a`); `brand` (`#168a42`) só marca/foco.
13. **Texto mínimo `text-xs` (12 px)**. Proibido `text-[9px]`, `text-[10px]`, `text-[11px]` (o CSS força 12 px como rede de segurança, mas remova as classes). Texto informativo nunca em `text-slate-300/400`: mínimo `text-slate-600` (secundário) ou `text-muted-foreground`.
14. **Ícones-botão**: `IconButton` com `label` específico ("Editar ativo SN-123"), área ≥ 24×24 px. Lixeira (`Trash2`) só para exclusão definitiva; inativar usa `CircleOff`/`Ban`, cancelar `Ban`/`XCircle`.
15. **Estados**: toda lista tem carregando (skeleton), vazio (`EmptyState` + "Limpar filtros" quando houver filtro), erro (`ErrorState` com "Tentar novamente").
16. **Drawer × modal**: drawer (`AppDrawer`) para criar/editar entidade; modal (`AppModal`) para ação curta; `ConfirmDialog` para confirmação.
17. **Glossário (D-16)**: "Perfil" (não "Papel"), "Unidade de negócio (BU)" na 1ª menção e "BU" depois, tipo de login "Local" e "Rede (AD)".

---

## 2. Tokens (`frontend/tailwind.config.js`, `src/index.css`)

### 2.1 Escala tipográfica (raiz 75% mantida → 1rem = 12 px, D-06)

| Classe | rem | px efetivo | line-height | Uso |
|---|---|---|---|---|
| `text-xs` | 1rem | **12 px** (piso) | 16 px | metadados, badges, legendas, ajuda de campo |
| `text-sm` | 1.0833rem | 13 px | 18 px | tabelas densas, campos, botões, menu |
| `text-base` | 1.1667rem | 14 px | 20 px | corpo de texto |
| `text-lg` | 1.3333rem | 16 px | 22 px | título de drawer/modal, subtítulos |
| `text-xl` | 1.5rem | 18 px | 24 px | título de seção |
| `text-2xl` | 1.8333rem | 22 px | 28 px | **h1 da página** (PageHeader) |
| `text-3xl` | 2.3333rem | 28 px | 32 px | número de KPI |
| `text-4xl` | 3rem | 36 px | 40 px | destaque |

Texto sem classe herda 13 px (`body`). Unbounded só no logo (`font-brand`, D-10); Inter em todo o resto.

### 2.2 Cores

| Token | Valor | Uso | Contraste |
|---|---|---|---|
| `primary` / `bg-primary` | `#137a3a` | botão primário, link, item selecionado | branco 5,42:1 |
| `primary-hover` | `#0f6b34` | hover do primário | — |
| `brand` (`brand-500`) | `#168a42` | logo, marca, anel de foco em fundo claro | 4,42:1 (≥3:1 p/ foco) |
| `brand-50/100/200/600/700/800` | escala | fundos suaves de marca, texto verde (`text-brand-700`) | `brand-700` no `brand-50`: 5,8:1 |
| `sidebar` | `#1a3829` | menu lateral e drawer móvel | branco 12,8:1 |
| `sidebar-signal` | `#00D83A` | item ativo/foco sobre a mata | 6,6:1 na mata |
| `foreground` | `#1e293b` (slate-800) | texto principal | 14,6:1 |
| `muted-foreground` | `#475569` (slate-600) | texto secundário | 7,6:1 branco · 6,9:1 slate-100 |
| `border` | `#e2e8f0` (slate-200) | divisórias (decorativo) | — |
| `input` (`border-input`) | `#8592a5` | borda de campo | 3,2:1 |
| `success` · `-fg` · `-bg` · `-border` · `-solid` | `#137a3a` · `#0f6b34` · `#e8f3ec` · `#a3d3b4` · `#137a3a` | status positivo | fg/bg 5,8:1 |
| `warning` · … | `#b45309` · `#92400e` · `#fffbeb` · `#fcd34d` · `#b45309` | atenção, pendente | fg/bg 6,9:1 · solid 5,0:1 |
| `danger` · … · `-hover` | `#b91c1c` · `#991b1b` · `#fef2f2` · `#fecaca` · `#b91c1c` · `#991b1b` | erro, ação destrutiva (só em diálogo) | fg/bg 7,7:1 · solid 6,5:1 |
| `info` · … | `#1d4ed8` · `#1e40af` · `#eff6ff` · `#bfdbfe` · `#1d4ed8` | informação, em andamento | fg/bg 7,6:1 |
| `neutral` · … | `#475569` · `#334155` · `#f1f5f9` · `#cbd5e1` · `#475569` | encerrado, inativo | fg/bg 9,5:1 |

- Uso: `bg-warning-bg text-warning-fg border border-warning-border` (badge), `text-danger` (ícone/texto), `bg-danger-solid text-white` (botão de diálogo).
- **`gray-*` agora renderiza como `slate-*`** (alias no config, D-08). Mesmo assim, troque `gray-` por `slate-` ao editar.
- Tokens antigos mantidos por compatibilidade: `secondary`, `muted`, `accent` (decorativo, nunca texto).

### 2.3 Outros tokens

- **z-index**: `z-sticky` 10 · `z-sidebar` 20 · `z-dropdown` 30 · `z-overlay` 40 · `z-modal` 1000 (diálogos) · `z-popover` 1100 · `z-toast` 1200 · `z-tooltip` 1300. O Toaster (sonner) fica acima de tudo.
- **Larguras**: `max-w-content` (1600 px, telas de dados) e `max-w-form` (960 px, formulários/config). O shell já aplica por rota (`layouts/navigation.ts`, campo `width`): SMTP, Segurança e Autenticação AD = `narrow`; demais = `fluid`.
- **Foco visível (UX-012)**: global em `index.css` — contorno sólido de 2 px `var(--ring)` em todo controle (`:focus-visible`), campos de texto com borda + anel de 1 px. Em superfícies escuras use `data-surface="dark"` no contêiner (anel verde-sinal). Não use `focus:outline-none` sem substituto.
- **Movimento reduzido (UX-013)**: `prefers-reduced-motion` zera todas as animações/transições (drawers, modais, cartões, sidebar, skeletons). `animate-spin` continua.
- **Classes CSS legadas** mantidas: `.card` (agora definida uma vez), `.animate-*`, `.skeleton-wave`, `.status-pulse`, `.empty-state`, `.section-divider` (agora 12 px).

---

## 3. Utilitários

### `lib/utils.ts` — `cn(...classes)`
`clsx` + `tailwind-merge` (conhece `z-*` e `max-w-*` do DS). A última classe conflitante vence.
```tsx
<div className={cn('px-3 text-sm', isActive && 'bg-slate-100', className)} />
```

### `utils/format.ts` (UX-036)
| Função | Exemplo |
|---|---|
| `formatDate(v, fallback='—')` | `'2026-06-15'` e `'2026-06-15T00:00:00.000Z'` → `15/06/2026` (sem deslocar o dia) |
| `formatDateTime(v)` | `dd/MM/aaaa HH:mm` (independe do idioma do navegador; aceita `'2026-03-04 14:30:00'`) |
| `formatDateTimeSeconds(v)` | `dd/MM/aaaa HH:mm:ss` (auditoria/logs) |
| `formatRelative(v)` | "há 3 dias" |
| `toDateInputValue(v)` | valor para `<input type="date">` |
| `formatMoney(v)` | `R$ 1.234,56` |
| `formatNumber(v, { decimals })` | `12.345` / `1,50` |
| `pluralize(n, 'item', 'itens')` | "2 itens" |
| `formatCNPJ` / `formatCPF` / `formatDocument` / `formatPhone` | máscara (reaproveita `utils/masks.ts`); valor incompleto volta como veio |

### `utils/enumLabels.ts` (UX-035, D-14, D-16)
- Mapas: `MOTIVO_MONITORAMENTO_LABELS` (`USB`→"USB", `REDE`→"Rede", `NAO_COMUNICAVEL`→"Não comunicável", `OUTRO`→"Outro"; `UBS` legado → "USB"), `STATUS_OPERACIONAL_LABELS` (`ALOCADO`→"Alocado", `BACKUP`→"Backup", `EM_MANUTENCAO`→"Em manutenção"), `SIM_NAO_LABELS`, `SITUACAO_LABELS`, `TIPO_CONTRATO_LABELS`, `AUTH_TYPE_LABELS` ("Local"/"Rede (AD)"), `PERMISSION_ACTION_LABELS` (Criar/Ler/Editar/Excluir — para `aria-label="Excluir — Ativos"` na matriz), `ORIGEM_LABELS`.
- Opções prontas: `MOTIVO_MONITORAMENTO_OPTIONS` (sem o legado), `STATUS_OPERACIONAL_OPTIONS`, `SIM_NAO_OPTIONS`, `AUTH_TYPE_OPTIONS`.
- Funções: `enumLabel(map, valor)` (sem mapeamento → texto legível, nunca código cru), `enumOptions(map, valores?)`, `motivoMonitoramentoLabel`, `statusOperacionalLabel`, `simNaoLabel`, `authTypeLabel`, e re-export de `statusLabel`/`statusOptions`.
```tsx
<Select options={MOTIVO_MONITORAMENTO_OPTIONS} placeholder="Selecione o motivo" … />   // D-14: começa vazio
<Select options={statusOptions('ativo')} placeholder="Todos os status" … />           // envia ATIVO, EM_MANUTENCAO…
```
Mensagem sugerida (UX-035): "Informe o motivo quando o monitoramento for “Não”."

### `utils/search.ts` + `hooks/useDebouncedValue.ts` (UX-031)
- `normalizeText(v)` → `"São Paulo"` → `"sao paulo"`; `matchesSearch(texto, busca)`; `filterBySearch(itens, busca, item => [campos])` (todas as palavras).
- `useDebouncedValue(valor, 300)` (também exportado por `utils/search`), `DEFAULT_SEARCH_DEBOUNCE_MS = 300`.
```tsx
const [search, setSearch] = useState('');
const debounced = useDebouncedValue(search);
useEffect(() => { load({ search: debounced }); }, [debounced]);
```
Para "sem piscar": mantenha as linhas e use `DataTable busy` (ou `aria-busy` no contêiner); descarte respostas antigas (contador de requisição).

### `utils/statusRegistry.ts` (UX-033)
- Domínios: `ciclo`, `situacao`, `statusOperacional`, `ativo`, `contrato`, `projeto`, `cadastro` (clientes, localidades, filiais, fabricantes, tecnologias, tipos, modelos), `usuario`, `aprovacao`, `importacao`, `itemImportacao`, `entregaWebhook`, `eventoDominio`, `auditoria`.
- Cada código: `{ label, tone, icon, live? }`. Ex.: contrato/ciclo `ENCERRADO` = "Encerrado", tom `neutral` (o azul de Contratos acabou).
- API: `getStatus(domínio, código)`, `statusLabel`, `statusTone`, `statusBadgeClasses` (quem ainda não usa o componente), `statusOptions(domínio, códigos?)`, `TONE_CLASSES`, `humanizeCode`.
- Código desconhecido → rótulo legível em tom neutro (nunca `^[A-Z_]{3,}$` na tela). Novos códigos: acrescente no registro, não na tela.

### `utils/cicloStatusHelpers.ts` (alinhado ao backend)
- Rótulos e cores agora vêm do registro (`cicloStatusBadgeClass`, `cicloStatusDotColor`, `situacaoBadgeClass` devolvem as classes dos tokens — mesmas do `StatusBadge`).
- Regras iguais a `backend/src/services/CicloStateMachine.ts`: `TERMINAL_STATUSES = [CANCELADO, ENCERRADO]` (INATIVO legado **não** é final: pode ir para ENCERRADO); `ATIVO → [EM_PROCESSO_DEVOLUCAO, DEVOLVIDO, ENCERRADO, CANCELADO]`.
- `TRANSITION_ACTIONS[x].final = true` em ENCERRADO e CANCELADO → na barra de ações use botão neutro e `ConfirmDialog variant="destructive" consequence="final"` (D-09/D-13). O `variant: 'danger'` antigo foi mantido para não quebrar `StatusTransitionModal`.

---

## 4. Componentes base (`components/ui/`)

### `Button` — `components/ui/Button.tsx`
Props: `variant` (`primary` | `secondary` | `ghost` | `danger` | `link`), `size` (`sm` 30 px | `md` 36 px | `lg` 44 px | `icon-sm` | `icon` | `icon-lg`), `fullWidth`, `loading`, `loadingText`, `leftIcon`, `rightIcon`, `asChild` (Slot), + props de `<button>` (`type` padrão `button`).
```tsx
<Button leftIcon={<Plus className="h-4 w-4" />} onClick={abrirNovo}>Novo ativo</Button>
<Button variant="secondary" loading={salvando} loadingText="Salvando...">Salvar rascunho</Button>
<Button asChild variant="link"><Link to="/ativos">Voltar para Ativos</Link></Button>
```
Regras: rótulo com verbo + objeto; `danger` só dentro de diálogo de confirmação.

### `IconButton` — `components/ui/IconButton.tsx`
Props: `label` (**obrigatório** → `aria-label` + dica), `icon`, `size` (`sm` 24 px | `md` 30 px | `lg` 36 px), `variant` (padrão `ghost`), `tooltip` (padrão true), `tooltipContent`, `tooltipSide`.
```tsx
<IconButton label={`Editar ativo ${a.numero_serie}`} icon={<Pencil />} onClick={() => editar(a)} />
```
Mais de 2 ações por linha → `DropdownMenu` "Mais ações".

### `Tooltip` — `components/ui/Tooltip.tsx`
`<Tooltip content="Clientes" side="right"><button …/></Tooltip>` — abre no hover e no foco por teclado. Nunca como única fonte de informação. `TooltipProvider` já está em `App.tsx`.

### `Spinner` — `<Spinner label="Carregando ativos" />` (com `label` vira `role="status"`).

### `Field`, `Input`, `Textarea`, `Select` — `components/ui/Field.tsx` (UX-007)
`Field` props: `label`, `children` (controle ou função `(controlProps) => …`), `id?`, `description?`, `error?`, `required?` (asterisco visual + `aria-required`), `optional?` ("(opcional)"), `hideLabel?`, `disabled?`, `className`, `labelClassName`.
- Gera `id`, liga `<label htmlFor>`, `aria-describedby` (ajuda + erro), `aria-invalid`. O asterisco fica fora do `<label>` → `getByLabelText('Descrição')` funciona.
- Componentes do DS (Input, Textarea, Select, SearchableSelect, AsyncSelect, SearchableMultiSelect) leem o contexto; `<input>/<select>/<textarea>` nativos recebem as props automaticamente; estruturas compostas usam a forma de função.

`Input` (props de `<input>` + `size: 'sm'|'md'`), `Textarea` (`rows` padrão 3), `Select` nativo (`options?`, `placeholder?` = 1ª opção vazia, `size`, `wrapperClassName`; mesmo visual/altura do SearchableSelect).
```tsx
<Field label="Descrição" required error={errors.descricao}>
  <Input value={form.descricao} onChange={e => set('descricao', e.target.value)} />
</Field>
<Field label="Status" hideLabel>
  <Select placeholder="Todos os status" options={statusOptions('ativo')} value={status} onChange={e => setStatus(e.target.value)} />
</Field>
<Field label="Busca">{p => (<div className="relative"><Search …/><input {...p} className="…" /></div>)}</Field>
```
Também em `Field.tsx`: `FormAlert` (banner `role="alert"` para erro da API), `ErrorSummary` (`errors: { fieldId?, message }[]`, "N campos precisam de atenção", foca o campo), `useFieldControlProps`, `useFieldContext`, `fieldControlClasses`.

### Formulários com react-hook-form + zod — `components/ui/form.tsx` (UX-015)
- `useZodForm(schema, { defaultValues })` → `mode: onSubmit`, `reValidateMode: onBlur`, `shouldFocusError`.
- `<Form form={form} onSubmit={…}>` (`noValidate`), `<FormField name label required>{field => <Input {...field} />}</FormField>`, `<FormErrorSummary />` (após a 1ª tentativa, `role="alert"`), `<FormRootError />` (use `form.setError('root', { message })` para erro da API).
```tsx
const schema = z.object({
  descricao: z.string().trim().min(1, 'Descrição é obrigatória.'),
  modelo_id: z.string().min(1, 'Modelo é obrigatório.'),
});
const form = useZodForm(schema, { defaultValues: { descricao: '', modelo_id: '' } });
<Form form={form} onSubmit={salvar} id="form-ativo">
  <FormErrorSummary />
  <FormField name="descricao" label="Descrição" required>{f => <Input {...f} />}</FormField>
  <FormField name="modelo_id" label="Modelo" required>
    {f => <SearchableSelect ref={f.ref} value={f.value} onChange={f.onChange} onBlur={f.onBlur} options={modelos} placeholder="Selecione o modelo" />}
  </FormField>
</Form>
// rodapé do drawer: <Button type="submit" form="form-ativo">Salvar</Button>
```
Mantenha as mensagens existentes ("Descrição é obrigatória.", "Modelo é obrigatório.", "Ativo é obrigatório.").

### `StatusBadge` e `Badge` — `components/ui/StatusBadge.tsx`
`<StatusBadge domain="ativo" status={item.status} />` — props: `domain`, `status`, `showIcon?`, `plain?`, `size` (`sm`|`md`). Ponto + texto; `live` (ciclo ATIVO) pulsa respeitando movimento reduzido.
`<Badge tone="warning">3 pendentes</Badge>` para selos que não são status de domínio.

### `PageHeader` — `components/ui/PageHeader.tsx` (UX-003, UX-032)
Props: `title`, `documentTitle?` (quando `title` não é texto), `description?`, `actions?` (≤ 1 primário), `meta?` (ex.: `FavoritePageButton`, badge), `breadcrumbs?: { label, to? }[]`, `back?: { to, label }`.
```tsx
<PageHeader
  title="Ativos"
  description="Equipamentos cadastrados na BU ativa."
  meta={<FavoritePageButton moduleName="ativos" favoriteKey="ativos" label="Ativos" route="/ativos" />}
  actions={perm.canCreate && <Button leftIcon={<Plus className="h-4 w-4" />} onClick={abrirNovo}>Novo ativo</Button>}
/>
<PageHeader title={`Ativo ${ativo.numero_serie}`} documentTitle="Dossiê do ativo" back={{ to: '/ativos', label: 'Voltar para Ativos' }} />
```
Abas de Configurações: cada aba renderiza seu próprio `PageHeader` (h1 = nome da aba). Aba desconhecida → `NotFoundState` (ver abaixo).

### Estados — `components/ui/States.tsx` (UX-024, UX-025)
- `EmptyState` — `icon?`, `title`, `description?`, `action?`, `compact?`.
- `ErrorState` — `title` (padrão "Não foi possível carregar os dados."; use "Não foi possível carregar <entidade>."), `description?`, `onRetry?` ("Tentar novamente"), `retrying?`, `compact?`. Tem `role="alert"`.
- `NotFoundState` — `title` ("Página não encontrada"), `description`, `action`, `headingLevel` (`h1` página | `h2` dentro de tela).
```tsx
{error ? <ErrorState title="Não foi possível carregar ativos." description={error} onRetry={() => load()} />
 : items.length === 0 ? <EmptyState title="Nenhum ativo encontrado para os filtros aplicados." action={hasFilters && <Button variant="secondary" onClick={limparFiltros}>Limpar filtros</Button>} />
 : <Tabela … />}
// Settings, aba inválida:
<NotFoundState headingLevel="h1" description="Esta seção de Configurações não existe ou mudou de endereço." action={<Button asChild><Link to={primeiraAbaPermitida}>Ir para {rotulo}</Link></Button>} />
```

### `Tabs` — `components/ui/Tabs.tsx` (Radix; setas, Home/End)
`<Tabs value onValueChange>` · `<TabsList aria-label>` · `<TabsTrigger value count? icon?>` · `<TabsContent value>`. Para guardar a aba na URL, ligue `value` a `useSearchParams` (UX-006).

### `DropdownMenu` — `components/ui/DropdownMenu.tsx` (Radix)
`DropdownMenu`, `DropdownMenuTrigger asChild`, `DropdownMenuContent align`, `DropdownMenuItem icon tone="danger" onSelect`, `DropdownMenuRadioGroup/RadioItem`, `DropdownMenuCheckboxItem`, `DropdownMenuLabel`, `DropdownMenuSeparator`. Item `tone="danger"` só abre o `ConfirmDialog`.

### `DateRangeFilter` — `components/ui/DateRangeFilter.tsx` (UX-022)
Props: `value: { from, to }` (aaaa-MM-dd), `onChange`, `legend?`, `hideLegend?`, `fromLabel` ("Data início (de)"), `toLabel` ("Data fim (até)"), `min`, `max`, `disabled`. Rótulos visíveis, lado a lado ≥ 640 px e empilhados no celular, erro "A data final deve ser igual ou posterior à inicial.". Ocupa 2 colunas da grade de filtros (`className="sm:col-span-2"`).

### `DataTable` — `components/ui/DataTable.tsx` (TanStack Table v9)
Props: `data`, `columns: { id, header, accessor?, cell?, sortable?, sortType?, align?, actions?, numeric?, width?, className?, headerClassName? }[]`, `caption` (obrigatório, sr-only), `getRowId`, `loading` (esqueleto na 1ª carga), `busy` (recarga sem piscar, `aria-busy`), `emptyState`, `sorting`/`onSortingChange`/`manualSorting` (ordenação no servidor), `onRowClick` (mantenha um link focável na linha), `rowClassName`.
- `aria-sort` nos cabeçalhos ordenáveis; coluna `actions` à direita e **mesma condição no cabeçalho e na célula** (resolve UX-034: decida a coluna fora, com `canRead || canUpdate || canDelete`).
```tsx
<DataTable caption="Lista de ativos" data={items} loading={loading && !items.length} busy={loading && !!items.length}
  getRowId={a => String(a.id)} emptyState={<EmptyState … />}
  columns={[
    { id: 'serial', header: 'Nº de série', accessor: a => a.numero_serie, sortable: true, numeric: true },
    { id: 'status', header: 'Status', cell: a => <StatusBadge domain="ativo" status={a.status} /> },
    { id: 'acoes', header: 'Ações', actions: true, cell: a => <IconButton label={`Ver dossiê de ${a.numero_serie}`} icon={<FileSearch />} onClick={() => navigate(`/ativos/${a.id}/dossie`)} /> },
  ]} />
```

### `Pagination` — `components/ui/Pagination.tsx` (API mantida)
Novidades: `<nav aria-label="Paginação">`, `aria-current="page"`, botões com nome ("Página 3", "Próxima"), seletor "Itens por página" e campo "Ir para a página" rotulados, `data-testid="pagination-info"`, prop `itemLabel={{ singular: 'filial', plural: 'filiais' }}` (resolve o teste de Filiais quando a tela passar o rótulo), `aria-label`.

---

## 5. Diálogos (UX-009, UX-014, UX-018)

### `AppDrawer` — `components/AppDrawer.tsx` (API antiga mantida; agora Radix Dialog)
Props antigas: `open`, `onClose`, `title`, `description?`, `size` (`md`|`lg`|`xl`), `children`, `footer?`, `closeOnEsc?`.
Novas: `isDirty?`, `confirmOnClose?` (`false` desliga; objeto `{ title, message, confirmLabel, cancelLabel }` personaliza), `closeOnOverlay?` (padrão true), `initialFocusRef?`, `headerActions?`, `bodyClassName?`.
- Foco preso, foco inicial no **primeiro campo** do corpo (sem campo: o diálogo), Esc, devolução do foco ao gatilho, `aria-labelledby/describedby`, ids únicos.
- Com `isDirty`, Esc / fundo / X / `DialogCancelButton` abrem "Descartar alterações?" ("As alterações feitas neste formulário serão perdidas." · "Continuar editando" (foco) · "Descartar"). O navegador avisa ao recarregar a aba.
- Esc dentro do painel de um `SearchableSelect` fecha só o painel.
```tsx
const isDirty = JSON.stringify(form) !== JSON.stringify(initialForm);
<AppDrawer open={open} onClose={closeModal} title="Novo ativo" isDirty={isDirty}
  footer={<><DialogCancelButton /><Button type="submit" form="form-ativo" loading={saving}>Salvar</Button></>}>
  …
</AppDrawer>
```
Salvou com sucesso → feche com `setOpen(false)` (não passa pela confirmação).

### `AppModal` — `components/AppModal.tsx`
Mesmas props antigas (`closeOnOverlay`, `closeOnEsc`, `size` `sm…2xl`) + `isDirty`, `confirmOnClose`, `initialFocusRef`, `hideCloseButton`, `bodyClassName`. Migrar para cá as sobreposições próprias de `Settings.tsx` (Novo Usuário direto, Novo Perfil, Nova BU, detalhe do log) e `WebhooksEventos.tsx`.

### `DialogCancelButton` / `useAppDialog` — `components/ui/DialogParts.tsx`
`<DialogCancelButton />` ("Cancelar", variante `secondary`) fecha passando pela proteção. Dentro do drawer/modal: `const { requestClose } = useAppDialog()`.

### `ConfirmDialog` — `components/ConfirmDialog.tsx` (Radix AlertDialog; API antiga mantida)
Props: `open`, `title?`, `message` (agora `ReactNode`), `description?`, `consequence?` (`'reversible'` | `'final'` | `'supportOnly'`), `confirmLabel` (padrão "Confirmar"), `cancelLabel` (padrão **"Voltar" em `destructive`**, "Cancelar" nas demais), `variant` (`destructive` | `danger` (legado = mesmo visual) | `warning` | `default`), `loading?`, `onConfirm` (se devolver Promise, cliques extras são ignorados e o botão mostra "Aguarde..."), `onCancel`, `children?` (ex.: campo "Motivo").
- Foco inicial na saída segura; Esc cancela; não fecha clicando fora; texto do botão de perigo 6,5:1.
- Frases D-13 (`CONSEQUENCE_TEXT`): `reversible` → "Você poderá reativar o registro depois, se precisar." · `final` → "Esta ação é definitiva e não pode ser desfeita." · `supportOnly` → "O registro deixará de aparecer no sistema e só o suporte conseguirá recuperá-lo."

| Tela | Botão da linha (neutro) | `title` = `confirmLabel` | `consequence` | Aviso de sucesso |
|---|---|---|---|---|
| Ativos, Clientes, Localidades, Filiais, Fabricantes, Tecnologias, Tipos e Modelos | "Excluir <objeto>" (lixeira) | "Excluir ativo", "Excluir cliente"… | `supportOnly` | "Ativo excluído." / "Cliente excluído." |
| Contratos / Projetos | "Cancelar contrato" / "Cancelar projeto" | idem | `final` | "Contrato cancelado." / "Projeto cancelado." |

> **Regra Excluir × Inativar (aplicada na Fase 2):** o rótulo segue o que o backend faz, não a intenção. O DELETE desses cadastros grava `deleted_at` (o registro some e só o suporte recupera), então a ação é **Excluir** com `supportOnly`. O caminho **reversível** é editar o registro e mudar o status para "Inativo", e o diálogo de exclusão orienta isso. Contratos e Projetos gravam CANCELADO + `deleted_at`, por isso `final`. Para existir um "Inativar" reversível no botão da linha, o backend precisa deixar de gravar `deleted_at` (decisão pendente do PO).
| Base Instalada | "Encerrar ciclo" / "Cancelar ciclo" | idem | `final` | "Ciclo encerrado." / "Ciclo cancelado." |
| Usuários | "Excluir usuário" | "Excluir usuário" | `supportOnly` | "Usuário excluído com sucesso." |
| Perfis | "Excluir perfil" | "Excluir perfil" | `supportOnly` | — |
| Webhooks | "Reprocessar entrega" / "Cancelar entrega" | idem (sem "PENDING") | — | — |
```tsx
<ConfirmDialog open={!!alvo} variant="destructive" title="Cancelar ciclo" confirmLabel="Cancelar ciclo"
  message={`O ciclo do ativo ${alvo?.serial} será cancelado.`} consequence="final"
  onConfirm={() => cancelarCiclo(alvo!.id)} onCancel={() => setAlvo(null)} />
```

### `useUnsavedChangesGuard` — `hooks/useUnsavedChangesGuard.tsx`
`const guard = useUnsavedChangesGuard(isDirty, { texts?, beforeUnload? })` → `guard.confirmDiscard(acao)`, `guard.dialog` (renderize uma vez), `guard.isConfirming`. Registra o formulário como "sujo" (o seletor de BU pede confirmação antes de trocar) e liga o aviso `beforeunload`. Também: `hasUnsavedChanges()`, `DISCARD_TEXTS`.
```tsx
// Perfis e Permissões: trocar de perfil com a matriz alterada (UX-014, cenário 5)
<button onClick={() => guard.confirmDiscard(() => selecionarPerfil(id))}>…</button>
{guard.dialog}
```

---

## 6. Notificações (UX-023) — `components/ui/Toast.tsx`

- `<AppToaster />` (sonner) montado **uma vez** em `App.tsx`: canto superior direito (topo no celular), acima de drawers e modais.
- `notify.success(msg, opts?)` (5 s, `role="status"`), `notify.info` (5 s), `notify.warning` (8 s), `notify.error` (**fica até fechar**, `role="alert"`), `notify.dismiss(id?)`. Opções: `id`, `description`, `duration`, `action: { label, onClick }`, `onDismiss`. Botão "Fechar notificação".
- **API antiga mantida**: `<Toast toast={{ id, type, message }} onClose />` + `ToastType` (agora aceita `'warning'`). Com o Toaster montado, encaminha para o contêiner global e chama `onClose` quando some; sem Toaster (testes isolados), renderiza no lugar com o mesmo comportamento. Ao migrar a tela, troque `addToast(...)` por `notify.*` e apague o `<div className="fixed top-4 right-4 …">`.
- Testes de tela que passarem a usar `notify` precisam renderizar o Toaster: `render(<MemoryRouter><AppToaster /><Ativos /></MemoryRouter>)`.

---

## 7. Seleções (UX-007, UX-031)

### `SearchableSelect` — `components/SearchableSelect.tsx` (API mantida, agora `forwardRef` ao botão)
Props antigas: `options: { value, label, description?, disabled? }[]`, `value`, `onChange`, `placeholder`, `emptyLabel`, `loading`, `disabled`, `className`.
Novas: `id`, `label` (nome acessível fora de `Field`), `aria-label`, `aria-labelledby`, `aria-describedby`, `aria-invalid`, `required`, `clearable` (padrão true), `searchPlaceholder`, `noResultsText`, `onBlur`, `name`.
- Padrão ARIA: botão `aria-haspopup="listbox"` cujo nome é **rótulo + valor** ("Modelo Selecione o modelo"); painel com busca `role="combobox"` (`aria-activedescendant`) e `role="listbox"`/`role="option"`.
- Teclado: ↓/↑ abrem, digitar abre já filtrando, ↓/↑/PageUp/PageDown navegam, Enter seleciona, Esc fecha e devolve o foco. Busca **sem acento**.
- "Limpar seleção" é botão irmão (sem aninhamento).
- **Testes**: o gatilho continua `getByRole('button', { name: /selecione o modelo/i })`; as **opções agora são `getByRole('option', { name: 'ModeloX' })`** (antes eram procuradas como `button` — por isso os testes de linha de base de Ativos, BaseInstalada, Clientes e Contratos falham; corrija-os assim).

### `AsyncSelect` — `components/AsyncSelect.tsx`
Mesma API (`value`, `onChange`, `fetcher`, `placeholder`, `disabled`, `debounceMs`, `className`, `initialLabel`) + `id`, `label`, `aria-*`, `required`, `onBlur`, `forwardRef`. Ignora respostas fora de ordem, mostra "Buscando...", "Nenhum resultado" e "Não foi possível buscar. Tente novamente.".

### `SearchableMultiSelect` — `components/SearchableMultiSelect.tsx`
Mesma API (`options`, `values`, `onChange`, `placeholder`, `title`, `searchPlaceholder`, `loading`, `disabled`, `className`) + `id`, `label`, `aria-labelledby`, `aria-describedby`. O diálogo agora é `AppModal` (foco preso, Esc); chips com botão real "Remover X"; caixas de seleção visíveis e focáveis; busca sem acento.

---

## 8. Shell e navegação

### `AuthenticatedLayout` — `layouts/AuthenticatedLayout.tsx` (UX-001…005, 012, 043, D-17)
- ≥ 1024 px: sidebar expandida ou trilho recolhido (preferência em `localStorage.sidebarCollapsed`; dica com o nome no hover/foco). < 1024 px: botão "Abrir menu" no cabeçalho abre drawer à esquerda (foco no 1º item, Esc/fundo fecham, fecha ao navegar).
- Itens são `<a href>` com `aria-current="page"` (exatamente um ativo, inclusive em dossiês e `/eventos-dominio`, `/webhooks/*`, `/aprovacoes/*`); grupos com `aria-expanded`/`aria-controls`, abertos automaticamente pela rota.
- **Menu (D-17)**: "Aprovação de Usuários" é item próprio com contador (mesmo endpoint da tela, `GET /v1/admin/approval/pending`, no máx. 1 consulta/min, só com token válido); grupo **Integrações** = Escopo contratado + Eventos de Domínio + Webhooks de Eventos; **Configurações** = Usuários, Perfis e Permissões, Autenticação de rede (AD), Unidades de negócio (BU), E-mail/SMTP, Auditoria, Segurança/Sessão. Permissões de leitura idênticas às de antes.
- Cabeçalho: trilha ("Configurações › Usuários"), botão "Buscar telas" (Ctrl+K/⌘K), selo "Perfil: <nome>" (≥ 1280 px) e seletor de BU (Radix DropdownMenu: `aria-haspopup`, Esc/clique fora, BU atual marcada, "BU ativa: <nome>" anunciado no sucesso, erro anunciado; pede confirmação se houver formulário com `useUnsavedChangesGuard` sujo).
- "Pular para o conteúdo" é o primeiro foco e leva ao `<main id="conteudo-principal">`.
- Modal obrigatório de BU: `role="dialog"` nomeado, não fecha com Esc nem clique fora.
- Aviso de sessão (UX-017): 2 min antes do limite (metade do tempo em sessões curtas) abre "Sua sessão vai expirar" com contagem, foco em "Continuar conectado" e opção "Sair". O tempo do backend não muda.
- O shell fica **montado entre navegações** (rota de layout com `<Outlet/>` em `App.tsx`); padding do `<main>` continua `p-6 lg:p-8` e o cabeçalho tem 4rem (os `-m-6 lg:-m-8` e `calc(100vh - 4rem)` da Base Instalada continuam válidos).
- Avise o contador após aprovar/rejeitar: `notifyApprovalsChanged()` (`hooks/usePendingApprovalsCount.ts`).

### `layouts/navigation.ts`
Fonte única do menu, paleta, trilha, título padrão da aba e largura: `NAVIGATION`, `filterNavigation(entries, canRead)`, `findActiveItem`, `getRouteMeta(pathname)` → `{ title, trail, width }`, `flattenNavigation`. Nova tela = novo item aqui (com `module` de permissão).

### `CommandPalette` — `components/CommandPalette.tsx`
`<CommandPalette items open onOpenChange />` (cmdk) + `useCommandPaletteShortcut(toggle)` + `commandShortcutLabel()`. Lista só telas permitidas; busca sem acento; Enter navega. Já montada no shell.

### Rotas — `App.tsx` (UX-024, UX-027)
- Telas com `React.lazy` + `Suspense` (`PageSkeleton` no conteúdo; `FullPageLoader` com `role="status"` em "Carregando sessão segura...").
- `*` → `NotFoundPage` (h1 "Página não encontrada", "Voltar ao início"; a URL digitada permanece).
- `/settings/approvals` → redireciona para `/aprovacoes/usuarios` (atalho antigo da Início).

### `useDocumentTitle(title, prioridade)` — `hooks/useDocumentTitle.ts`
O shell define o título padrão da rota (prioridade 0) e o `PageHeader` sobrescreve (prioridade 1). Também `buildDocumentTitle`, `APP_NAME`.

### Outros hooks
- `useMediaQuery(query, fallback)` e `DESKTOP_QUERY` (`hooks/useMediaQuery.ts`).
- `useBodyScrollLock(ativo)` (contador para diálogos aninhados).
- `useSessionTimeout(min, onExpire, enabled, { warningSeconds })` agora **retorna** `{ warning, expiresAt, extend }` (chamadas antigas continuam funcionando).

### Favoritos (UX-026)
- `useFavorites().toggle(...)` retorna `true` (adicionado), `false` (removido) ou **`null` (falhou — a lista não muda)**; `error` e `FAVORITE_ERROR_MESSAGE` ("Não foi possível atualizar os favoritos. Tente novamente.").
- `FavoritePageButton` mostra o resultado no Toaster global (erro persistente) e expõe `aria-pressed`. Na Início, trate `null` ao remover favorito (mostrar `notify.error(FAVORITE_ERROR_MESSAGE)`).

---

## 9. Testes — o que mudou para as telas

- Diálogos agora são Radix: com um drawer/modal/confirmação aberto, o resto da página fica `aria-hidden` → consulte **dentro do diálogo** (`within(screen.getByRole('dialog'))`) ou use `getByText`. `role="dialog"`/`"alertdialog"` e `aria-modal="true"` continuam.
- `ConfirmDialog` mantém "Confirmar"/"Cancelar" como padrão (variante `destructive` usa "Voltar"). Clique fora não cancela mais (só Esc ou o botão).
- Opções de `SearchableSelect`/`AsyncSelect`: `getByRole('option', { name })`. O gatilho continua `button`. `getAllByRole('combobox')` continua achando só `<select>` nativos (a busca interna só existe com o painel aberto).
- `setupTests.ts` ganhou stubs de `ResizeObserver`, `scrollIntoView` e pointer capture (necessários para Radix/cmdk no jsdom).
- Página sem Toaster no teste: o `<Toast>` antigo ainda renderiza o texto no lugar; com `notify`, renderize `<AppToaster />` junto.
- Falhas da linha de base que continuam com as telas (24): Ativos (2, opção como `button`), BaseInstalada (6), BaseInstaladaProjeto (8), CadastrosAuxiliares (2) e -c3 (1), Clientes (1), Contratos (3), Filiais/paginação (1 — passe `itemLabel` ao `Pagination` ou mantenha o seu contador com `data-testid`).

---

## 10. Pendências deixadas para as telas (não editei `pages/`)

- **Login (UX-027/UX-019)**: trocar `import bgImg from '../assets/Fundopagelogin.png'` por `'../assets/Fundopagelogin.jpg'` (versão comprimida já gerada: 143 KB × 875 KB, mesma aparência); remover `focus:outline-none` do "Entrar"; `Field` nos campos.
- **Settings**: `PageHeader` por aba; aba desconhecida com `NotFoundState`; migrar as 4 sobreposições próprias para `AppModal`; trocar `window.confirm` por `ConfirmDialog`; trocar de perfil com `useUnsavedChangesGuard`; renomear "Papéis" → "Perfis" nos textos da tela.
- **StatusTransitionModal / UserAccessDrawer / ApprovalUserDrawer** (fora da minha posse): migrar overlay próprio para `AppModal`/`ConfirmDialog`, usar `TRANSITION_ACTIONS[x].final` para botões neutros (D-09), `Field` nos campos, `notify` no lugar dos toasts.
- **AprovacaoUsuarios**: chamar `notifyApprovalsChanged()` após aprovar/rejeitar.
- **Home**: tratar `toggle` → `null` (erro) nos favoritos.
- Substituir mapas de status locais por `StatusBadge`, `substring(0,10)` por `formatDate`, `text-[9|10|11px]` por `text-xs`, `gray-*` por `slate-*`, `bg-green-600` por `Button`.
