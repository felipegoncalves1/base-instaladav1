# Smoke Test — Fluxo Completo de Homologação

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** roteiro manual de antes das histórias. Algumas telas mudaram (Localidades viraram Clientes (loja) e Vínculos de Clientes no B08; Empresa no lugar de BU no B01; contexto da empresa e do Projeto no B04); siga o fluxo pela tela atual. A conferência automática de um ambiente no ar é o [teste de fumaça](smoke-homologacao.md). Equivalências Node → .NET: [backend-dotnet/docs/mapa-node-dotnet.md](../backend-dotnet/docs/mapa-node-dotnet.md).

## Pré-requisitos

- Banco `baseinstalada_dev` migrado (`dotnet ef database update`, ver `backend-dotnet/README.md`)
- Backend .NET e front rodando: `npm run dev:all` na raiz (configuração: [configuracao-env.md](configuracao-env.md))
- Acesso ao email de aprovação (ou desabilitar aprovação em dev)

---

## Fluxo 1 — Configuração inicial

### 1.1 Login admin
- [ ] Acessar `/login`
- [ ] Entrar com `admin` / `admin_password_123`
- [ ] Verificar que sidebar carrega corretamente
- [ ] Verificar que BU "Techub Unidade Matriz" está selecionada

### 1.2 Criar usuário operador e aprovar
- [ ] Configurações → Usuários → Criar usuário com papel Operador
- [ ] Verificar que email de aprovação foi enviado (ou aprovar manualmente)
- [ ] Fazer login com novo usuário

---

## Fluxo 2 — Cadastros auxiliares

### 2.1 Fabricante
- [ ] Cadastros → Fabricantes → Novo: `Nokia`
- [ ] Verificar criação na lista
- [ ] Editar nome → salvar

### 2.2 Tecnologia
- [ ] Cadastros → Tecnologias → Novo: `Fibra Óptica`

### 2.3 Tipo de Ativo
- [ ] Cadastros → Tipos de Ativo → Novo: `ONT/CPE`

### 2.4 Modelo de Ativo
- [ ] Cadastros → Modelos de Ativo → Novo: `Huawei EG8145V5` (fabricante Nokia, tipo ONT/CPE)
- [ ] Verificar que fabricante/tecnologia/tipo aparecem no combo

---

## Fluxo 3 — Entidades operacionais

### 3.1 Ativo
- [ ] Ativos → Novo Ativo
  - Descrição: `ONT Huawei SP-001`
  - Fabricante: `Nokia`
  - Modelo: `Huawei EG8145V5`
  - Número de Série: `SN-001-TEST`
- [ ] Verificar na lista

### 3.2 Projeto
- [ ] Projetos → Novo
  - Código: `PJ-SMOKE-001`
  - Nome: `Projeto Smoke Test`
  - Status: ATIVO

### 3.3 Contrato
- [ ] Contratos → Novo
  - Número: `CTR-SMOKE-001`
  - Projeto: `PJ-SMOKE-001`
  - Tipo: CONTRATO

### 3.4 Cliente
- [ ] Clientes → Novo
  - Razão Social: `Cliente Smoke Ltda`
  - CNPJ: `12345678000199`
  - Endereço: `Rua Teste, 100`
- [ ] Vincular ao projeto `PJ-SMOKE-001`
- [ ] Vincular ao contrato `CTR-SMOKE-001`

---

## Fluxo 4 — Base Instalada / Ciclos

### 4.1 Criar ciclo
- [ ] Base Instalada → Novo Ciclo
  - Ativo: `ONT Huawei SP-001`
  - Cliente: `Cliente Smoke Ltda`
  - Projeto: `PJ-SMOKE-001`
  - Contrato: `CTR-SMOKE-001`
  - Status: `PENDENTE`
  - Monitoramento: `SIM`
- [ ] Verificar código gerado (BI-AAAA-NNNNNN)

### 4.2 Progressão de status
- [ ] Editar ciclo → Status: `EM_IMPLANTACAO` → Salvar
- [ ] Verificar que não dá erro de link (bug corrigido no Lote 0)
- [ ] Editar ciclo → Status: `ATIVO` → Salvar
- [ ] Verificar badge ATIVO na tabela

### 4.3 Visualizar na Base Instalada
- [ ] Expandir ativo → ver ciclo
- [ ] Clicar no ícone Clock → ver timeline
- [ ] Verificar Histórico de Status: PENDENTE → EM_IMPLANTACAO → ATIVO
- [ ] Verificar datas de início/fim de cada status

### 4.4 Visualizar no Dashboard
- [ ] Acessar Dashboard
- [ ] Verificar KPIs: Total Ativos, Ciclos Ativos
- [ ] Verificar distribuição por status

### 4.5 Encerrar ciclo
- [ ] Base Instalada → Expandir ativo → Encerrar ciclo
  - Status Final: `DEVOLVIDO`
  - Motivo: `Smoke test finalizado`
  - NF Devolução: `NF-SMOKE-001`
- [ ] Verificar situação ENCERRADO na tabela

### 4.6 Criar novo ciclo para o mesmo ativo
- [ ] Novo Ciclo para `ONT Huawei SP-001` (ativo recentemente encerrado)
- [ ] Verificar que permite criar pois o anterior está encerrado
- [ ] Verificar histórico completo: 2 ciclos para o ativo

---

## Fluxo 5 — Restrições por papel

### 5.1 Usuário Visualizador
- [ ] Criar usuário com papel Visualizador
- [ ] Fazer login
- [ ] Verificar: botões de criação/edição/exclusão NÃO aparecem
- [ ] Verificar: pode visualizar todos os módulos operacionais
- [ ] Verificar: NÃO consegue criar ciclo, ativo, cliente etc.

### 5.2 PROJECT_RESTRICTED (Operador com escopo de projeto)
- [ ] Criar usuário com papel Operador vinculado apenas ao `PJ-SMOKE-001`
- [ ] Verificar que Base Instalada exibe apenas ciclos daquele projeto
- [ ] Verificar que Dashboard filtra pelo escopo

---

## Fluxo 6 — Lookups e autocomplete

- [ ] Abrir formulário de Novo Ciclo
- [ ] Digitar parte do nome do ativo no campo → verificar que autocomplete filtra
- [ ] Selecionar ativo via autocomplete
- [ ] Verificar que combo de cliente filtra conforme digitação

---

## Critério de aceite

Todos os itens marcados com `[ ]` devem ser completados sem erros.

Registrar qualquer erro encontrado com:
- Endpoint / tela onde ocorreu
- Mensagem de erro
- Passos para reproduzir

---

## Execução automatizada parcial

```bash
# Backend integration tests (cobre fluxos 2-4)
npm --prefix backend test -- --runInBand

# Frontend unit tests
npm --prefix frontend test
```
