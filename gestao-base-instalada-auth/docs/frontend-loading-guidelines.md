# Frontend Loading Guidelines — Gestão Base Instalada

## Regra geral: Skeleton vs Spinner

| Situação | Use |
|---|---|
| Carregando tabela, lista ou grid de cards | **Skeleton** |
| Carregando formulário em drawer/modal | **Skeleton** |
| Carregando seção de detalhe (timeline, detalhes do ciclo) | **Skeleton** |
| Carregando KPIs / Dashboard | **Skeleton** |
| Submit de formulário (botão Salvar) | **Spinner no botão** |
| Ação curta (Confirmar, Excluir) | **Spinner no botão** |
| Loading de autocomplete/dropdown | **Spinner no campo** |
| Loading global de contexto (BU switch) | **Overlay com spinner** — já implementado |

**Nunca:** skeleton infinito. Sempre substituir por erro ou dados.

---

## Componentes disponíveis

Todos os componentes estão em `frontend/src/components/ui/`.

### Skeleton (primitivo base)
```tsx
import { Skeleton, SkeletonText } from '../components/ui/Skeleton';

// Formas
<Skeleton variant="text"        width="60%" height="14px" />
<Skeleton variant="circular"    width={40}  height={40} />
<Skeleton variant="rectangular" width="100%" height={200} />
<Skeleton variant="rounded"     width={120} height={36} />

// Animações
<Skeleton animation="pulse" />   // padrão — Tailwind animate-pulse
<Skeleton animation="wave"  />   // shimmer gradient (mais suave)
<Skeleton animation="none"  />   // sem animação

// Múltiplas linhas de texto
<SkeletonText lines={3} widths={['100%', '80%', '60%']} />
```

### SkeletonTable
```tsx
import { SkeletonTable } from '../components/ui/SkeletonTable';

{loading ? (
  <SkeletonTable rows={6} columns={5} />
) : error ? (
  <ErrorState />
) : items.length === 0 ? (
  <EmptyState />
) : (
  <RealTable />
)}
```

**Props:**

| Prop | Tipo | Padrão | Descrição |
|---|---|---|---|
| rows | number | 5 | Linhas de dados |
| columns | number | 4 | Colunas |
| showHeader | boolean | true | Linha de cabeçalho |
| compact | boolean | false | Células reduzidas |
| columnWidths | string[] | — | Largura por coluna |
| className | string | '' | Classes adicionais |

### SkeletonKpiGrid
```tsx
import { SkeletonKpiGrid } from '../components/ui/SkeletonKpiGrid';

// Dashboard durante carregamento inicial
{loading && !data && <SkeletonKpiGrid cards={9} />}
```

Inclui: grid de KPI cards + área de distribuições + área de alertas/recentes.

### SkeletonList
```tsx
import { SkeletonList } from '../components/ui/SkeletonList';

// BaseInstaladaHome — grid de projetos
{loading ? (
  <SkeletonList
    variant="project"
    items={4}
    gridCols="grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4"
  />
) : (
  <ProjectGrid />
)}

// Lista genérica de cards
{loading ? (
  <SkeletonList variant="card" items={5} />
) : (
  <CardList />
)}
```

### SkeletonForm
```tsx
import { SkeletonForm } from '../components/ui/SkeletonForm';

// Modal/Drawer com formulário
{loading ? (
  <SkeletonForm rows={3} columns={2} withFooter />
) : (
  <form>...</form>
)}
```

### SkeletonUserAccessCard
```tsx
import { SkeletonUserAccessCard } from '../components/ui/SkeletonForm';

// UserAccessDrawer durante carregamento
{loading ? <SkeletonUserAccessCard /> : <DrawerContent />}
```

### SkeletonTimelineEntry
```tsx
import { SkeletonTimelineEntry } from '../components/ui/SkeletonKpiGrid';

// Timeline por ciclo — skeleton somente na linha expandida
{timeline.loading && <SkeletonTimelineEntry />}
```

---

## Padrão de loading por seção (não bloquear a tela inteira)

### Tabelas (Clientes, Ativos, Projetos, Contratos, Cadastros)

O filtro fica sempre disponível. Apenas a área da tabela tem skeleton:

```tsx
<section aria-busy={loading}>
  {/* Filtros — sempre visíveis */}
  <Filters />

  {/* Tabela: skeleton → erro → vazio → dados */}
  <div className="table-wrapper">
    {loading ? (
      <SkeletonTable rows={6} columns={5} />
    ) : error ? (
      <div>Erro: {error}</div>
    ) : items.length === 0 ? (
      <EmptyState message="Nenhum item encontrado." />
    ) : (
      <RealTable items={items} />
    )}
  </div>
</section>
```

### Dashboard

```tsx
{/* Skeleton cobre toda a área de dados (KPI + distribuições + alertas) */}
{loading && !data && <SkeletonKpiGrid cards={9} />}

{/* Sem dados após carregamento */}
{!loading && !data && !error && <EmptyDashboard />}

{/* Dados carregados */}
{data && <DashboardContent data={data} />}
```

### Timeline por ciclo (BaseInstalada)

Skeleton aplicado **somente na linha expandida**, não na tabela inteira:

```tsx
const TimelinePanel = ({ state }) => {
  if (state.loading) return <SkeletonTimelineEntry />;
  if (state.error)   return <ErrorMessage error={state.error} />;
  if (!state.data)   return null;
  return <RealTimeline data={state.data} />;
};
```

### Drawer/Modal com dados

```tsx
<AppDrawer open={open} onClose={onClose} title="...">
  {loading ? (
    <SkeletonUserAccessCard />          // ou SkeletonForm rows={3}
  ) : !data ? null : (
    <RealContent data={data} />
  )}
</AppDrawer>
```

---

## Fluxo correto de estados

```
loading=true  →  Skeleton        (placeholder visual)
loading=false →  error           →  Mensagem de erro + botão retry
loading=false →  lista vazia     →  Estado vazio com ícone e mensagem
loading=false →  dados           →  Conteúdo real
```

**Importante:**
- Nunca deixar skeleton ativo quando der erro
- Nunca substituir estado vazio/erro por skeleton
- Nunca usar skeleton em botão de submit (use spinner local)

---

## Acessibilidade

Todos os componentes skeleton implementam:

| Atributo | Valor | Motivo |
|---|---|---|
| `aria-hidden="true"` | true | Invisível para screen readers |
| `role="presentation"` | presentation | Semântica neutra |
| `tabIndex={-1}` | -1 | Não focável via Tab |
| `data-skeleton` | presente | Seletor para testes e CSS |

Para regiões em carregamento, use `aria-busy`:
```tsx
<section aria-busy={loading} aria-label="Lista de clientes">
  {loading ? <SkeletonTable /> : <Table />}
</section>
```

A animação respeita `prefers-reduced-motion` via CSS global:
```css
@media (prefers-reduced-motion: reduce) {
  .skeleton-wave  { animation: none !important; }
  [data-skeleton].animate-pulse { animation: none !important; opacity: 0.7; }
}
```

---

## Visual e consistência

- **Cor base:** `bg-slate-200` (neutro, não interfere com tema verde)
- **Animação padrão:** `pulse` (suave, built-in Tailwind)
- **Animação alternativa:** `wave` (shimmer — usar em contextos premium)
- **Sem layout shift:** skeleton deve ter as mesmas dimensões aproximadas do conteúdo real
- **Sem exagero:** usar skeleton apenas onde o layout é conhecido e estruturado

---

## Telas implementadas (Lote 3D)

| Tela | Skeleton aplicado | Onde |
|---|---|---|
| Dashboard | `SkeletonKpiGrid` | Grid KPI + distribuições + alertas/recentes |
| Base Instalada (Home) | `SkeletonList (project)` | Grid de cards de projeto |
| Base Instalada (Lista) | `SkeletonTable` | Tabela agrupada por ativo |
| Base Instalada (Detail) | `SkeletonTable compact` | Detalhe do ciclo em drawer |
| Base Instalada (Timeline) | `SkeletonTimelineEntry` | Por ciclo expandido — loading local |
| Ativos | `SkeletonTable` | Tabela principal |
| Clientes | `SkeletonTable` | Tabela principal |
| Projetos | `SkeletonTable` | Tabela principal |
| Contratos | `SkeletonTable` | Tabela principal |
| Cadastros Auxiliares | `SkeletonTable` | Todas as abas (Fabricantes, Tecnologias, Tipos, Modelos) |
| Configurações — Usuários | `SkeletonTable` | Tabela de usuários + usuários por papel |
| Gerenciar Conta (Drawer) | `SkeletonUserAccessCard` | Drawer de acesso ao carregar dados |

---

## Checklist para novas telas

- [ ] Loading inicial de lista → `SkeletonTable`
- [ ] Loading inicial de cards/grid → `SkeletonList` ou `SkeletonKpiGrid`
- [ ] Loading de drawer/modal → `SkeletonForm` ou `SkeletonUserAccessCard`
- [ ] Loading de seção específica → skeleton somente naquela seção
- [ ] Erro → substituir skeleton por mensagem de erro
- [ ] Vazio → substituir skeleton por estado vazio descritivo
- [ ] Botão submit → spinner no botão, não skeleton de página
- [ ] Nunca deixar skeleton infinito
- [ ] Adicionar `aria-busy={loading}` na região principal
