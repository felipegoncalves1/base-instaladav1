# Frontend Layout Guidelines — Gestão Base Instalada

## Regra fundamental
> Todo componente que renderiza **texto dinâmico** deve considerar overflow.

---

## 1. Containers seguros em flex/grid

### ✅ Correto
```tsx
// Flex container — filho sempre precisa de min-w-0
<div className="flex items-center gap-3">
  <Icon className="flex-shrink-0" />
  <div className="min-w-0 flex-1">
    <p className="truncate" title={longText}>{longText}</p>
  </div>
</div>
```

### ❌ Errado (vaza)
```tsx
<div className="flex items-center gap-3">
  <Icon />
  <p>{longText}</p>  {/* sem min-w-0 → vaza para fora */}
</div>
```

### Regra rápida
- Toda `<div>` filha direta de `flex` que contém texto → adicionar `min-w-0`
- Ícones e avatares → `flex-shrink-0`
- Área textual → `min-w-0 flex-1` + `truncate`

---

## 2. Texto truncável

### Componente `<TruncatedText>`
```tsx
import { TruncatedText } from '@/components/TruncatedText';

// Texto truncado com tooltip no hover
<TruncatedText text={item.razao_social} className="text-sm font-medium" />

// Sem tooltip (não recomendado para dados críticos)
<TruncatedText text={item.status} withTitle={false} />
```

### Classes CSS diretas
```tsx
// Truncar com ellipsis + mostrar valor no hover
<span className="truncate block" title={value}>{value}</span>

// Texto em célula de tabela longa
<td className="px-4 py-3 max-w-[200px] truncate" title={item.name}>
  {item.name}
</td>
```

### Quando usar `break-words` vs `truncate`
- `truncate` → lista, tabela, onde espaço é limitado
- `break-words` → modal/drawer, detalhes, onde o texto completo é importante
- `break-all` → código/hash/serial com caracteres sem espaço

---

## 3. Valores monetários

### Componente `<MoneyValue>`
```tsx
import { MoneyValue } from '@/components/MoneyValue';

// Padrão
<MoneyValue value={kpis.valorAmortizacaoTotal} />

// Abreviado para espaços pequenos (R$ 1,2M)
<MoneyValue value={kpis.valorAmortizacaoTotal} abbreviate />

// Font size customizado
<MoneyValue value={amount} sizeClass="text-2xl" />
```

### Formatação manual
```tsx
// Sempre use title para mostrar valor completo
const formatted = value.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
<span className="truncate" title={formatted}>{formatted}</span>
```

### Nunca faça
```tsx
// ❌ Sem overflow control
<p className="text-2xl font-bold">R$ {value.toFixed(2)}</p>

// ✅ Com controle
<p className="text-xl font-bold truncate" title={formatted}>{formatted}</p>
```

---

## 4. Cards de KPI

### Estrutura obrigatória
```tsx
<div className="bg-white p-4 rounded-lg border shadow-sm flex items-center gap-3 overflow-hidden min-w-0">
  {/* Ícone — nunca encolhe */}
  <div className="w-10 h-10 rounded-lg flex-shrink-0 ...">
    <Icon />
  </div>
  {/* Texto — sempre com min-w-0 */}
  <div className="min-w-0 flex-1">
    <p className="text-xs truncate" title={label}>{label}</p>
    <p className="text-lg font-bold truncate" title={String(value)}>{value}</p>
  </div>
</div>
```

### Grid responsivo para KPIs
```tsx
// Nunca use número fixo grande em telas médias
<div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 xl:grid-cols-5 gap-3">
```

### Evite
```tsx
// ❌ Sem overflow-hidden no container
<div className="flex items-center gap-4">

// ❌ Sem min-w-0 na área textual
<div className="">
  <p>{label}</p>
  <p className="text-xl">{value}</p>
</div>
```

---

## 5. Tabelas

### Container
```tsx
// Sempre wrap em overflow-x-auto
<div className="rounded-xl border bg-white overflow-hidden shadow-sm">
  <div className="overflow-x-auto">
    <table className="w-full text-sm">
```

### Células com texto variável
```tsx
// Texto longo — max-w + truncate + title
<td className="px-4 py-3 max-w-[200px] truncate" title={item.descricao}>
  {item.descricao}
</td>

// Código/serial — font-mono + truncate
<td className="px-4 py-3 font-mono text-xs max-w-[150px] truncate" title={item.numero_serie}>
  {item.numero_serie}
</td>

// Valores numéricos — whitespace-nowrap
<td className="px-4 py-3 text-right whitespace-nowrap">
  {formatCurrency(item.valor)}
</td>
```

### Colunas de ação
```tsx
// Fixar largura para não esmagar outras colunas
<th className="w-20 text-right px-4 py-3">Ações</th>
<td className="w-20 px-4 py-3">
  <div className="flex items-center justify-end gap-1">
    {/* botões */}
  </div>
</td>
```

---

## 6. Modais e Drawers

Todos os modais/drawers usam Portal via `AppModal`/`AppDrawer`. Dentro deles:

```tsx
// Campos de formulário — sempre max-w-full
<input className="w-full px-3 py-2.5 ... max-w-full" />

// Grid de formulário — quebra em mobile
<div className="grid grid-cols-1 sm:grid-cols-2 gap-4">

// Texto em detalhes — break-words para leitura completa
<p className="font-medium break-words">{detailItem.observacao}</p>
```

---

## 7. Filtros

```tsx
// Container de filtros — sempre quebra linha
<div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-3">

// Inputs/selects — sempre w-full dentro do container
<input className="w-full px-3 py-2.5 ..." />

// Botão Pesquisar — whitespace-nowrap para não quebrar texto
<button className="flex items-center gap-2 px-4 py-2.5 whitespace-nowrap">
  Pesquisar
</button>
```

---

## 8. Checklist antes de fazer PR

- [ ] Textos dinâmicos em flex/grid têm `min-w-0` no pai
- [ ] Labels longos têm `truncate` + `title`
- [ ] Valores monetários usam `MoneyValue` ou `truncate` + `title`
- [ ] Cards têm `overflow-hidden`
- [ ] Tabelas têm `overflow-x-auto` no container
- [ ] Células de texto têm `max-w-*` + `truncate` + `title`
- [ ] Grids de filtros usam breakpoints progressivos
- [ ] Botões têm `whitespace-nowrap` ou tamanho mínimo garantido
- [ ] Modais/drawers com formulários usam `w-full` nos inputs

---

## Componentes utilitários disponíveis

| Componente | Uso |
|---|---|
| `TruncatedText` | Texto com ellipsis + title hover |
| `MoneyValue` | Valores monetários seguros |
| `AsyncSelect` | Select com busca assíncrona |
| `SearchableSelect` | Select com busca local |
| `AppModal` | Modal via portal |
| `AppDrawer` | Drawer via portal |
| `ConfirmDialog` | Dialog de confirmação |
