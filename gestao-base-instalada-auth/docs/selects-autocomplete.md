# Selects Pesquisáveis — Padrão Global (P2-C1)

## Regra geral

Qualquer campo de seleção cujos itens venham de um cadastro operacional (clientes, projetos, contratos, localidades, ativos, fabricantes, tecnologias, tipos, modelos, BUs, papéis) **deve ser pesquisável**. Usar `<select>` nativo apenas para enums pequenos e fixos.

---

## Quando usar cada componente

### `SearchableSelect` — listas pré-carregadas de tamanho pequeno/médio

- Dados já carregados em estado local (máx. ~500 itens).
- Filtragem feita no cliente; sem chamada à API ao digitar.
- Renderiza um `<button>` como trigger; opções aparecem no DOM apenas quando o dropdown está aberto.

```tsx
import { SearchableSelect } from '../components/SearchableSelect';

<SearchableSelect
  options={clientes.map(c => ({ value: String(c.id), label: c.razao_social }))}
  value={form.cliente_id}
  onChange={v => setForm(f => ({ ...f, cliente_id: v }))}
  placeholder="Selecione o cliente"
  emptyLabel="Nenhum cliente encontrado"
  disabled={!!editingId}
/>
```

### `AsyncSelect` — listas grandes com busca assíncrona

- Busca na API com debounce ao digitar (`GET /v1/lookups/{entidade}?search=&pageSize=`).
- Usar quando o total de itens pode ser centenas ou milhares (ex.: base de clientes de toda a plataforma).
- Também renderiza `<button>` como trigger.

```tsx
import { AsyncSelect } from '../components/AsyncSelect';

<AsyncSelect
  fetcher={async (q) => lookupService.search('clientes', q)}
  value={form.cliente_id}
  label={form.clienteLabel}
  onChange={(v, l) => { setForm(f => ({ ...f, cliente_id: v })); setClienteLabel(l); }}
  placeholder="Buscar cliente..."
/>
```

### `<select>` nativo — enums pequenos e fixos

Permitido **somente** para listas que nunca crescem e não vêm de cadastro:

| Campo | Valores |
|---|---|
| Status / Situação | ATIVO, INATIVO, PENDENTE… |
| Monitoramento | SIM, NAO |
| Troca Técnica | SIM, NAO |
| Tipo de Contrato | CONTRATO, ADITIVO, OS |
| Situação de Ciclo | ATIVO, ENCERRADO, CANCELADO |

---

## Regras de escopo (BU / PROJECT_RESTRICTED)

- Todos os lookups e listas são filtrados pela empresa ativa da sessão, conferida no servidor a cada requisição (bloco B04; o backend .NET aplica o filtro global de empresa).
- Entidades `PROJECT_RESTRICTED` (base instalada por projeto, contratos por projeto) retornam apenas dados vinculados ao projeto/contrato acessível à BU.
- **Nunca** carregar listas de entidades de outra BU. O filtro é implícito no backend (filtro global de empresa do EF).

---

## Padrões por página

| Página | Campo | Componente |
|---|---|---|
| Base Instalada (geral) | Ativo (filtro e form) | SearchableSelect |
| Base Instalada (geral) | Cliente, Projeto, Contrato, Localidade (form) | SearchableSelect |
| Base Instalada por Projeto | Cliente, Contrato, Localidade (filtros) | SearchableSelect |
| Base Instalada por Projeto | Ativo, Cliente, Contrato, Localidade (form) | SearchableSelect |
| Ativos | Fabricante, Tecnologia, Tipo, Modelo (filtros e form) | SearchableSelect |
| Clientes | Projeto (filtro) | SearchableSelect |
| Contratos | Projeto (filtro e form) | SearchableSelect |
| Localidades | Cliente (filtro e form) | SearchableSelect |
| Settings | BU, Papel (form Novo Usuário) | SearchableSelect |
| Aprovação | BU, Papel | SearchableSelect |

---

## Propriedades da interface `SearchableSelectOption`

```typescript
interface SearchableSelectOption {
  value: string;  // ID numérico como string
  label: string;  // Texto exibido ao usuário
}
```

---

## Como testar em Vitest / Testing Library

Como o `SearchableSelect` usa `<button>` e não `<select>`, os padrões para testes mudaram:

```typescript
// Abrir o dropdown
fireEvent.click(screen.getByRole('button', { name: /selecione o cliente/i }));

// Selecionar uma opção
await waitFor(() => fireEvent.click(screen.getByRole('button', { name: 'Cliente ABC SA' })));

// Verificar estado desabilitado
const btn = screen.getByText('Localidade').closest('div')?.querySelector('button');
expect(btn).toBeDisabled();
```

**Padrões obsoletos** (não usar com SearchableSelect):
```typescript
// ❌ NÃO USAR
screen.getAllByRole('combobox');                          // encontra <select>, não SearchableSelect
querySelector('select');                                  // idem
fireEvent.change(sel, { target: { value: '10' } });      // idem
screen.getAllByText('Nokia')                              // opções só existem no DOM quando o dropdown está aberto
```

---

## Checklist para novos campos em PR

- [ ] Campo vem de cadastro operacional? → usar `SearchableSelect` ou `AsyncSelect`.
- [ ] É enum pequeno e fixo? → `<select>` nativo é aceitável.
- [ ] `value` passado como `string` (não `number`)?
- [ ] `onChange` atualiza o estado corretamente (inclusive limpando dependentes quando necessário)?
- [ ] `disabled` aplicado quando campo depende de outro campo não preenchido?
- [ ] `placeholder` descritivo quando `disabled` (ex.: `"Selecione um cliente primeiro"`)?
- [ ] Teste atualizado para usar interação via `button` (não `combobox`/`select`)?
- [ ] Build frontend e backend passam sem erros?
- [ ] `npm --prefix frontend test` retorna 0 falhas?
