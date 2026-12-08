# Base Instalada — Épicos e histórias consolidados para o desenvolvimento

- **Data da geração:** 30/11/2026.
- **Para quem:** o modelo de IA do desenvolvimento e quem cadastra as histórias no Jira.
- **O que é:** num arquivo só, tudo o que as decisões D-001 a D-011 ([../decisoes.md](../decisoes.md)) mudam na aplicação de Base Instalada, no formato de épico e história. Inclui também o middleware da integração com o Novo OE, que é um componente separado.
- **Como foi gerado:** por `ferramentas/consolidar_historias.py`, a partir dos arquivos por épico desta pasta, que continuam sendo os arquivos de trabalho da análise. Quando um deles mudar, este arquivo é gerado de novo. Não edite este arquivo à mão.
- **Situação:** nenhuma história deste arquivo está no Jira. Os identificadores (EMP-01, AJ-BI-01…) são provisórios e são trocados pelas chaves do Jira depois do cadastro.

---

## Como o modelo de desenvolvimento deve ler este arquivo

1. **Uma história por vez**, na ordem do plano de desenvolvimento (abaixo). Cada história funciona sozinha: traz a História do usuário, a Descrição, as Regras de negócio, o Fluxo funcional e os Critérios de aceite.
2. **A história termina nos Critérios de aceite.** São eles que dizem quando a entrega está pronta.
3. **"Desenvolver depois de"** indica a ordem entre histórias do mesmo épico. A ordem entre épicos está no plano.
4. **"(dado preparado no teste)"** marca o cenário que usa dado de outra história ainda não entregue. O dado é preparado no ambiente de teste, e o cenário é repetido quando a outra história for entregue.
5. **"Referência técnica (não copiar)"** aponta arquivos e linhas do código atual e do Novo OE. Serve para localizar o que mudar. Não é requisito.
6. **"Verificações para o refinamento técnico"** e **"Itens para a especificação técnica"** são notas para o refinamento. Não são requisito.
7. **"Ponto de retorno (não vai ao Jira): PH-nn"** marca o que ainda depende de decisão. Não implemente nada a partir dele: a história vale como está escrita, e a mudança futura, se houver, virá por história nova de ajuste.
8. **[proposta] e [sugestão]** marcam regras traduzidas ou sugeridas pela análise. A regra vale como está escrita. Se o responsável pelo produto mudá-la, a mudança virá por história nova de ajuste.
9. **Histórias "[Ajuste EP-xx]"** mudam o comportamento de outro épico. Ficam no épico que causou a mudança, e o título diz qual épico é alterado.
10. **Autorização no servidor:** toda ação e consulta é conferida pelo servidor, independentemente do que a tela mostra. A negação é registrada na auditoria.
11. **Permissões:** as histórias usam o modelo atual da aplicação (módulo com as ações consultar, incluir, alterar e excluir). Cada história inclui no catálogo as permissões que entrega.

---

## Modelo conceitual

A cadeia operacional da Base Instalada é: **Empresa (Tenant) → Projeto → Contrato / Aditivo → Ciclo da Base Instalada (Ativo) → Cliente (loja)**.

- **Empresa (Tenant):** a raiz. Substitui a Business Unit e tem o mesmo código do Novo OE. Cada sessão trabalha numa empresa por vez, com um Projeto ativo ou "Todos os Projetos". Todo registro pertence a uma empresa, menos o cadastro de usuários, o privilégio de administrador global e a configuração da integração com o Novo OE, que é única para a aplicação e mantida só pelo administrador global **[proposta]**.
- **Projeto:** pertence a uma empresa e tem N Contratos.
- **Contrato e Aditivo:** o Contrato pertence a um único Projeto, que não muda. O Aditivo tem um Contrato de origem, do mesmo Projeto.
- **Ciclo da Base Instalada:** liga um Ativo a um Projeto, a um Contrato (o de origem, com o Aditivo opcional) e a um Cliente (loja). Um Ativo tem N ciclos, e só um vigente.
- **Ativo:** equipamento da empresa, com o Modelo do catálogo. Não guarda Cliente, Projeto nem Contrato. Situação Ativo ou Baixado.
- **Cliente (loja):** cada Cliente é uma loja, identificada pelo Código de Terceiros do Protheus (`CCCCCC/LL`). Pertence à empresa e se liga aos Projetos e Contratos pelo **Vínculo de Cliente**, com vigência. A loja do ciclo precisa de vínculo vigente. A Localidade deixa de existir.
- **Catálogo de equipamentos:** Fabricante, Tecnologia de Equipamento, Tipo de Ativo e Modelo, por empresa, com réplica para outras empresas. O mesmo código pode ser de produtos diferentes em empresas diferentes.
- **Filial:** da empresa, identificada pelo código da filial no ERP, usada nas NFs do ciclo.

---

## O que não está neste arquivo

- **Mudanças no Novo OE:** estão em [../integracao-OE.md](../integracao-OE.md), seção 10. São de outro sistema.
- **Épicos ainda não analisados por inteiro:** Contratos e Aditivos (além dos ajustes AJ-CTR-01, AJ-CTR-02 e ABI-13, e o defeito ACH-CTR-008, ainda sem tarefa de correção), Ativos (além da ABI-12), Base Instalada (além das ABI e dos ajustes AJ-BI), Dashboard, relatórios e o épico de Usuários e Acessos (além da AJ-USR-01 e da AJ-USR-02).
- **Decisões ainda abertas** (as rodadas 4 e 5 foram decididas na D-007 e na D-008; a D-010 decidiu a Q-015, a Q-016, os itens a e b da Q-017 e o item c da Q-010; a D-011, o item c da Q-017): só a Q-005 (campos financeiros do ciclo). As histórias não dependem dela para serem desenvolvidas; os pontos afetados estão marcados com "Ponto de retorno".
- **Redação do documento de especificação:** está em [../redacao/](../redacao/).

---

## Inventário

| Épico | Histórias | Quantidade | Arquivo de trabalho |
|---|---|---|---|
| 1. Gestão de Empresas — empresa, contexto da sessão e filial | AJ-USR-01, EMP-01, EMP-02, EMP-03, EMP-04, EMP-05, AJ-USR-02, CTX-01, CTX-02, CTX-03, CTX-04, CTX-05, CTX-06, AJ-CTR-02, AJ-BI-02, AJ-API-02, AJ-CLI-01, FIL-01, AJ-BI-03 | 19 | [EP-EMP-empresas.md](EP-EMP-empresas.md) |
| 2. Gestão de Projetos | PRJ-01, PRJ-02, PRJ-03, PRJ-04, PRJ-05 | 5 | [EP-PRJ-projetos.md](EP-PRJ-projetos.md) |
| 3. Catálogo de Equipamentos e réplica entre empresas | CAT-01, CAT-02, CAT-05, AJ-ABI-01, CAT-03, CAT-04 | 6 | [EP-CAT-catalogo.md](EP-CAT-catalogo.md) |
| 4. Gestão de Clientes — Cliente (loja) e Vínculo de Cliente | CLI-01, CLI-02, CLI-03, CLI-08, CLI-04, CLI-05, CLI-06, CLI-07, AJ-BI-01, AJ-PRJ-01, AJ-CTR-01, AJ-API-01 | 12 | [EP-CLI-clientes.md](EP-CLI-clientes.md) |
| 5. Adequação da Base Instalada para a integração com o Novo OE | ABI-01, ABI-02, ABI-03, ABI-04, ABI-05, ABI-06, ABI-07, ABI-08, ABI-09, ABI-10, ABI-17, ABI-12, ABI-13, ABI-14, ABI-15, ABI-16 | 16 | [ABI-integracao-OE.md](ABI-integracao-OE.md) |
| 6. Middleware da integração Base Instalada ↔ Novo OE (componente separado) | MID-07, MID-01, MID-02, MID-06, MID-03, MID-04, MID-05 | 7 | [MID-middleware-BI-OE.md](MID-middleware-BI-OE.md) |
| **Total** | | **65** | |

---

## Plano de desenvolvimento

Dois analistas, cada um com o seu modelo de IA, desenvolvem em duas frentes. Cada frente segue a sua fila na ordem. O middleware é um componente separado e pode ser feito por outra equipe, em paralelo ou depois.

### Frente 1 (30 histórias)

| Ordem | Bloco | História | Título | Épico | Desenvolver depois de (no épico) |
|---|---|---|---|---|---|
| 1-01 | 1.1 Empresa e administrador global | **AJ-USR-01** | [Ajuste EP-USR] Privilégio de administrador global | Épico 1 | — |
| 1-02 | 1.1 Empresa e administrador global | **EMP-01** | Cadastro da empresa no modelo do Novo OE | Épico 1 | AJ-USR-01 |
| 1-03 | 1.1 Empresa e administrador global | **EMP-02** | Edição da empresa | Épico 1 | EMP-01 |
| 1-04 | 1.1 Empresa e administrador global | **EMP-03** | Situação da empresa: bloquear, inativar, reativar e encerrar | Épico 1 | EMP-02 |
| 1-05 | 1.1 Empresa e administrador global | **EMP-04** | Consulta de empresas e menu "Empresas" | Épico 1 | EMP-01 |
| 1-06 | 1.1 Empresa e administrador global | **EMP-05** | Conversão das Business Units em empresas | Épico 1 | EMP-01 |
| 1-07 | 1.2 Contexto da sessão | **AJ-USR-02** | [Ajuste EP-USR] Login sem empresa disponível e abrangência explícita de Projetos | Épico 1 | EMP-03 |
| 1-08 | 1.2 Contexto da sessão | **CTX-01** | Escolha da empresa depois do login | Épico 1 | AJ-USR-02 |
| 1-09 | 1.2 Contexto da sessão | **CTX-02** | Contexto guardado no servidor e conferido a cada requisição | Épico 1 | CTX-01 |
| 1-10 | 1.2 Contexto da sessão | **CTX-03** | Projeto ativo e "Todos os Projetos" | Épico 1 | CTX-02 |
| 1-11 | 1.2 Contexto da sessão | **CTX-04** | Trocar empresa ou Projeto | Épico 1 | CTX-03 |
| 1-12 | 1.2 Contexto da sessão | **CTX-05** | Trilha do contexto | Épico 1 | CTX-04 |
| 1-13 | 1.2 Contexto da sessão | **CTX-06** | Isolamento dos dados por empresa | Épico 1 | CTX-02 |
| 1-14 | 1.3 Cliente (loja), conversão das Localidades e importação | **CLI-01** | Cadastro do Cliente (loja) no modelo do Novo OE | Épico 4 | — |
| 1-15 | 1.3 Cliente (loja), conversão das Localidades e importação | **CLI-02** | Edição do Cliente e trava do Código de Terceiros | Épico 4 | CLI-01 |
| 1-16 | 1.3 Cliente (loja), conversão das Localidades e importação | **CLI-03** | Consulta de Clientes, lojas da mesma rede e detalhe | Épico 4 | CLI-01 |
| 1-17 | 1.3 Cliente (loja), conversão das Localidades e importação | **CLI-08** | Origem do Cliente (loja) e trava do Código de Terceiros na origem Integração | Épico 4 | CLI-02 |
| 1-18 | 1.3 Cliente (loja), conversão das Localidades e importação | **CLI-07** | Conversão das Localidades e dos vínculos atuais | Épico 4 | CLI-01 e CLI-04 |
| 1-19 | 1.3 Cliente (loja), conversão das Localidades e importação | **AJ-API-01** | [Ajuste EP-API] Importação do escopo contratado com o Cliente (loja) | Épico 4 | CLI-01 e CLI-04 |
| 1-20 | 1.4 Projeto ativo nas telas de Contratos, importação e Clientes | **AJ-CTR-02** | [Ajuste EP-CTR] Contratos e Aditivos seguem o Projeto ativo | Épico 1 | CTX-03 |
| 1-21 | 1.4 Projeto ativo nas telas de Contratos, importação e Clientes | **AJ-API-02** | [Ajuste EP-API] Importação do escopo contratado segue o Projeto ativo | Épico 1 | CTX-03 |
| 1-22 | 1.4 Projeto ativo nas telas de Contratos, importação e Clientes | **AJ-CLI-01** | [Ajuste EP-CLI] Clientes por empresa e Vínculos de Clientes pelo Projeto ativo | Épico 1 | CTX-03 |
| 1-23 | 1.5 Integração: eventos e Solicitações de Conciliação do OE | **ABI-14** | Evento gravado na transação da operação e versão do ciclo | Épico 5 | — |
| 1-24 | 1.5 Integração: eventos e Solicitações de Conciliação do OE | **AJ-ABI-01** | [Ajuste ABI] Código do Produto do Modelo nas mensagens ao Novo OE | Épico 3 | CAT-02 |
| 1-25 | 1.5 Integração: eventos e Solicitações de Conciliação do OE | **ABI-01** | Recebimento das Solicitações de Conciliação do OE | Épico 5 | ABI-14 (gravação do evento na transação) |
| 1-26 | 1.5 Integração: eventos e Solicitações de Conciliação do OE | **ABI-02** | Fila de Solicitações do OE (tela de gerenciamento das pendências) | Épico 5 | ABI-01 |
| 1-27 | 1.5 Integração: eventos e Solicitações de Conciliação do OE | **ABI-03** | Análise da Solicitação de Conciliação | Épico 5 | ABI-02 |
| 1-28 | 1.5 Integração: eventos e Solicitações de Conciliação do OE | **ABI-04** | Confirmação e recusa da Solicitação de Conciliação, com a resposta ao OE | Épico 5 | ABI-03 e ABI-14 (evento na transação e estado operacional do ciclo) |
| 1-29 | 1.5 Integração: eventos e Solicitações de Conciliação do OE | **ABI-05** | Reanálise e pedido de correção ao OE | Épico 5 | ABI-04 |
| 1-30 | 1.5 Integração: eventos e Solicitações de Conciliação do OE | **ABI-06** | Decisão das movimentações vindas do OE | Épico 5 | ABI-04, ABI-08 e ABI-09 |

### Frente 2 (28 histórias)

| Ordem | Bloco | História | Título | Épico | Desenvolver depois de (no épico) |
|---|---|---|---|---|---|
| 2-01 | 2.1 Filial | **FIL-01** | Cadastro da filial no modelo do Novo OE, com os campos fiscais | Épico 1 | — |
| 2-02 | 2.1 Filial | **AJ-BI-03** | [Ajuste EP-BI] Filial nas NFs do ciclo | Épico 1 | FIL-01 |
| 2-03 | 2.2 Projetos | **PRJ-01** | Cadastro do Projeto no modelo do Novo OE | Épico 2 | — |
| 2-04 | 2.2 Projetos | **PRJ-02** | Edição do Projeto e trava do código | Épico 2 | PRJ-01 |
| 2-05 | 2.2 Projetos | **PRJ-03** | Situação do Projeto: inativar, bloquear, reativar, encerrar e cancelar | Épico 2 | PRJ-02 |
| 2-06 | 2.2 Projetos | **PRJ-04** | Exclusão lógica do Projeto sem relacionamento | Épico 2 | PRJ-03 |
| 2-07 | 2.2 Projetos | **PRJ-05** | Consulta e detalhe do Projeto | Épico 2 | PRJ-01 |
| 2-08 | 2.3 Catálogo de equipamentos e réplica | **CAT-01** | Fabricante, Tecnologia de Equipamento e Tipo de Ativo por empresa | Épico 3 | — |
| 2-09 | 2.3 Catálogo de equipamentos e réplica | **CAT-02** | Modelo com Part Number e Código do Produto únicos na empresa | Épico 3 | CAT-01 |
| 2-10 | 2.3 Catálogo de equipamentos e réplica | **CAT-05** | Conversão do catálogo atual | Épico 3 | CAT-02 |
| 2-11 | 2.3 Catálogo de equipamentos e réplica | **CAT-03** | Réplica de Fabricante, Tecnologia de Equipamento e Tipo de Ativo | Épico 3 | CAT-01 |
| 2-12 | 2.3 Catálogo de equipamentos e réplica | **CAT-04** | Réplica do Modelo com prévia e dependências | Épico 3 | CAT-03 |
| 2-13 | 2.4 Vínculo de Cliente e ajustes em Projeto, Contrato e ciclo | **CLI-04** | Vínculo de Cliente: cadastro, edição e tela "Vínculos de Clientes" | Épico 4 | — |
| 2-14 | 2.4 Vínculo de Cliente e ajustes em Projeto, Contrato e ciclo | **CLI-05** | Encerramento do Vínculo de Cliente | Épico 4 | CLI-04 |
| 2-15 | 2.4 Vínculo de Cliente e ajustes em Projeto, Contrato e ciclo | **CLI-06** | Inativação e reativação do Cliente | Épico 4 | CLI-05 |
| 2-16 | 2.4 Vínculo de Cliente e ajustes em Projeto, Contrato e ciclo | **AJ-PRJ-01** | [Ajuste EP-PRJ] Projeto sem escolha de clientes e vínculos encerrados com o Projeto | Épico 4 | CLI-04 |
| 2-17 | 2.4 Vínculo de Cliente e ajustes em Projeto, Contrato e ciclo | **AJ-CTR-01** | [Ajuste EP-CTR] Vínculos encerrados com o Contrato | Épico 4 | CLI-04 |
| 2-18 | 2.4 Vínculo de Cliente e ajustes em Projeto, Contrato e ciclo | **AJ-BI-01** | [Ajuste EP-BI] Cliente (loja) no ciclo, com Vínculo de Cliente vigente | Épico 4 | CLI-07 |
| 2-19 | 2.5 Projeto ativo na Base Instalada e no Dashboard | **AJ-BI-02** | [Ajuste EP-BI] Base Instalada e Dashboard seguem o Projeto ativo | Épico 1 | CTX-03 |
| 2-20 | 2.6 Integração: máquina de estados, cadastros e conciliação diária | **ABI-07** | Transições iguais às do OE, status Em movimentação e um só caminho para encerrar e cancelar | Épico 5 | — |
| 2-21 | 2.6 Integração: máquina de estados, cadastros e conciliação diária | **ABI-08** | Troca de Endereço por ciclo novo, com desistência e conclusão | Épico 5 | ABI-07 e ABI-14 (evento na transação e estado operacional do ciclo) |
| 2-22 | 2.6 Integração: máquina de estados, cadastros e conciliação diária | **ABI-09** | Mudança de Contrato ou de Projeto por ciclo novo e vínculos travados a partir de Ativo | Épico 5 | ABI-08 (campos de origem e de motivo da movimentação) e ABI-14 (evento na transação e estado operacional do ciclo) |
| 2-23 | 2.6 Integração: máquina de estados, cadastros e conciliação diária | **ABI-17** | Troca técnica numa só operação | Épico 5 | ABI-07 (transições) e ABI-14 (evento na transação e estado operacional do ciclo) |
| 2-24 | 2.6 Integração: máquina de estados, cadastros e conciliação diária | **ABI-10** | Datas, campos obrigatórios por status e conferência para o OE | Épico 5 | ABI-07 |
| 2-25 | 2.6 Integração: máquina de estados, cadastros e conciliação diária | **ABI-12** | Tamanhos e formatos dos códigos, Data de Início do Projeto e status Ativo e Baixado do Ativo | Épico 5 | — |
| 2-26 | 2.6 Integração: máquina de estados, cadastros e conciliação diária | **ABI-13** | Aditivo ligado ao Contrato pai e ciclo no Contrato de origem | Épico 5 | ABI-10 (painel de conferência) |
| 2-27 | 2.6 Integração: máquina de estados, cadastros e conciliação diária | **ABI-15** | Estado diário dos ciclos e carga inicial | Épico 5 | ABI-10 (painel de conferência) e ABI-14 (estado operacional e versão do ciclo) |
| 2-28 | 2.6 Integração: máquina de estados, cadastros e conciliação diária | **ABI-16** | Pendências de integração da aplicação | Épico 5 | ABI-01 (solicitações recusadas no recebimento) e ABI-14 |

### Middleware (componente separado) (7 histórias)

| Ordem | Bloco | História | Título | Épico | Desenvolver depois de (no épico) |
|---|---|---|---|---|---|
| M-01 | M.1 Entrada, configuração e acompanhamento | **MID-07** | Usuários locais e acesso à tela do middleware | Épico 6 | — |
| M-02 | M.1 Entrada, configuração e acompanhamento | **MID-01** | Configuração e segredos | Épico 6 | MID-07 |
| M-03 | M.1 Entrada, configuração e acompanhamento | **MID-02** | Entradas assinadas e fila de mensagens | Épico 6 | MID-01 |
| M-04 | M.1 Entrada, configuração e acompanhamento | **MID-06** | Pendências, reenvio, descarte e alertas | Épico 6 | MID-02 |
| M-05 | M.2 Entregas | **MID-03** | Cadastros no OE antes do ciclo | Épico 6 | MID-01 (com mensagem de teste até a MID-02) |
| M-06 | M.2 Entregas | **MID-04** | Entrega ao OE: eventos de ciclo, respostas, estado diário e carga inicial | Épico 6 | MID-03 |
| M-07 | M.2 Entregas | **MID-05** | Entrega à BI: Solicitações de Conciliação | Épico 6 | MID-02 |

**Onde uma frente espera a outra** (as duas frentes andam juntas; os números são a posição na fila de cada frente):
- **CTX-03 (Frente 1)** lista os Projetos pela situação da **PRJ-03 (Frente 2)**, que fica pronta antes.
- **CAT-03 (Frente 2)** lista as empresas de destino pela situação da empresa (**EMP-03**) e pela abrangência do usuário (**AJ-USR-02**), da Frente 1, que ficam prontas antes.
- **CLI-07 (Frente 1)** converte os vínculos antigos na tabela da **CLI-04 (Frente 2)**. A CLI-04 é a 13ª da Frente 2; a CLI-07 é a 18ª da Frente 1.
- **AJ-CLI-01 (Frente 1)** muda as telas da CLI-03 e da **CLI-04 (Frente 2)**.
- **AJ-API-01 (Frente 1)** cria Vínculos de Cliente na tabela da **CLI-04 (Frente 2)**, que fica pronta antes.
- **PRJ-02 a PRJ-05 (Frente 2)** têm critérios com Vínculo de Cliente, que só a **CLI-04**, mais adiante na mesma frente, cria. Até lá, esses critérios usam dado preparado no teste.
- **AJ-BI-01 (Frente 2)** tira a Localidade do ciclo depois da conversão da **CLI-07 (Frente 1)**. Se a Frente 2 chegar antes, espera a CLI-07.
- **AJ-BI-02 (Frente 2)** usa o Projeto ativo da **CTX-03 (Frente 1)**.
- **As histórias ABI (1.5 e 2.6)** começam depois da CLI-01, da CLI-04, da CLI-07 e da AJ-BI-01, porque usam a loja e o Vínculo de Cliente.
- **ABI-08, ABI-09 e ABI-17 (Frente 2)** gravam o evento com a estrutura da **ABI-14 (Frente 1)**, a primeira do bloco 1.5. Se a Frente 2 chegar antes, espera a ABI-14.
- **ABI-14 (Frente 1)** tem o campo Aditivo, que a **ABI-13 (Frente 2)** liga ao Contrato de origem. Até a ABI-13, o cenário com Aditivo usa dado preparado no teste.
- **ABI-04 (Frente 1)** executa a operação da **ABI-17**. **ABI-06 (Frente 1)**, a última, usa as operações da **ABI-08 e da ABI-09 (Frente 2)**. **ABI-15 e ABI-16 (Frente 2)** usam a **ABI-14** e a **ABI-01 (Frente 1)**.
- **AJ-ABI-01 (Frente 1)** acrescenta o Código do Produto ao estado operacional da ABI-14 e usa o Código do Produto da **CAT-02 (Frente 2)**.
- **ABI-12 (Frente 2)** tem as mesmas regras de código e Data de Início do Projeto da PRJ-01 e os tamanhos do catálogo da CAT-01 e da CAT-02, já entregues antes. A EMP-05 e a CAT-05 têm os próprios relatórios de tamanho. Nesses pontos, a ABI-12 só confere. O restante (situação do Ativo, número do Contrato e o relatório desses itens) é dela.
- **Middleware:** MID-07, MID-01, MID-02 e MID-06 não dependem da aplicação. MID-03 a MID-05 usam destino simulado até a entrega da ABI-01, da ABI-14 e das rotas do Novo OE ([../integracao-OE.md](../integracao-OE.md), seção 10).

---

## Épico 1 — Gestão de Empresas — empresa, contexto da sessão e filial

*Arquivo de trabalho: [EP-EMP-empresas.md](EP-EMP-empresas.md)*

### Notas do épico

- **Data:** 26/11/2026.
- **Sistema:** aplicação de Base Instalada. As histórias são cadastradas no projeto do Jira dessa aplicação.
- **Base:**
  - a redação do épico ([EP-EMP-empresas.md](../redacao/EP-EMP-empresas.md)) e os trechos do documento de Login ([EP-USR-usuarios-acessos.md](../redacao/EP-USR-usuarios-acessos.md));
  - as decisões D-004, D-006, D-007 e D-008 ([decisoes.md](../decisoes.md));
  - o levantamento do Novo OE ([OE-empresa-contexto-projeto-filial-cliente-replica.md](../referencias/OE-empresa-contexto-projeto-filial-cliente-replica.md), seções 1, 2 e 4);
  - o código da aplicação de Base Instalada, na cópia local em `aplicacao/`.
- **Situação:** nenhuma história deste arquivo está no Jira.
- **Inventário:** 19 histórias.
  - EMP-01 a EMP-05, CTX-01 a CTX-06 e FIL-01, deste épico;
  - as histórias de ajuste AJ-USR-01, AJ-USR-02, AJ-CTR-02, AJ-BI-02, AJ-BI-03, AJ-API-02 e AJ-CLI-01.
- **Formato:** só histórias, no template do Jira: História do usuário, Descrição, Regras de negócio, Fluxo funcional e Critérios de aceite. A "Referência técnica (não copiar)" de cada história pode virar comentário.
- **Identificadores:** provisórios. Depois do cadastro, troque-os pelas chaves do Jira. As AJ continuam a numeração das de [EP-CLI-clientes.md](EP-CLI-clientes.md) (AJ-BI-01, AJ-PRJ-01, AJ-CTR-01 e AJ-API-01).
- **Rótulos:**
  - `ep-emp` em todas;
  - o do subépico: `emp-1`, `emp-2` ou `emp-3`;
  - o da frente: `frente-1` ou `frente-2`.
- **Histórias de ajuste em outros épicos:** o que este épico muda em outros épicos entra só por histórias novas, sem alterar história existente. Estão no subépico em que são usadas, com o título "[Ajuste EP-xx]".
- **Decisões de 30/11/2026 (D-010):** a plataforma e o catálogo de permissões continuam os atuais, e os perfis passam a ser por empresa, no épico de usuários e acessos (ponto de retorno PH-03). Nenhuma pergunta aberta bloqueia o desenvolvimento.

### Épico — texto para o Jira

**Nome:** Gestão de Empresas — Empresa (Tenant), contexto da sessão e filial no modelo do Novo OE

**Objetivo**
Fazer da Business Unit a empresa (Tenant) do Novo OE, com o mesmo código e o mesmo cadastro, e dar ao usuário o contexto de trabalho do OE: depois do login, ele escolhe a empresa; durante a sessão, troca a empresa e escolhe um Projeto ou todos.

**Contexto**
- **Hoje:**
  - a Business Unit tem só código e nome, sem situação, edição nem mudança de situação;
  - a tela envia a BU ativa num cabeçalho, e o servidor confia nele;
  - não há Projeto ativo: cada tela tem o próprio filtro de Projeto;
  - o usuário `master` passa por todas as verificações, e o Administrador sem BU passa nas rotas administrativas;
  - o vínculo sem Projetos dá acesso à BU inteira.
- **Decisão (D-006 e D-007):** a Base Instalada segue o Novo OE na empresa, no contexto da sessão e na filial, sem o que é de fechamento.

**Escopo**
- **EMP.1 — Empresa e administrador global:** privilégio de administrador global; cadastro, edição, situação e consulta da empresa; conversão das BUs.
- **EMP.2 — Contexto da sessão:** login sem empresa; abrangência explícita; escolha da empresa; contexto no servidor; Projeto ativo; troca; trilha; isolamento; telas que seguem o Projeto ativo.
- **EMP.3 — Filial:** cadastro no modelo do OE com os campos fiscais; filial nas NFs.

**Fora do escopo**
- Os perfis por empresa (perfis de referência copiados para cada empresa), que vêm no épico de usuários e acessos (D-010, Q-010 c).
- O recebimento da empresa e da filial do ERP.
- O que no OE é só de fechamento, cobrança ou condição comercial.

**Critério de conclusão do épico**
- Toda tela, mensagem e menu diz "Empresa".
- Nenhuma chamada da tela informa a empresa ao servidor: o contexto vem da sessão.
- O usuário escolhe a empresa depois do login e troca a empresa e o Projeto durante a sessão.
- Nenhum registro é lido ou gravado fora da empresa ativa, salvo pela réplica do catálogo.

---

### Como ler

- **"Desenvolver depois de"** indica só a ordem de desenvolvimento entre histórias deste arquivo.
- **Sem pendências no texto do Jira:** cada história traz só o que está decidido e funciona sozinha.
- **"(dado preparado no teste)":** cenário que usa dado de outra história ainda não entregue, preparado no ambiente de teste.
- **Autorização no servidor:** toda ação e consulta é conferida pelo servidor, independentemente do que a tela mostra. A negação é registrada na auditoria.

#### Termos

- **Empresa:** o Tenant do Novo OE, que substitui a Business Unit. Nas telas, sempre "Empresa".
- **Administrador global:** privilégio técnico que dá todas as permissões, em qualquer empresa, sem vínculo, e não dispensa as regras de negócio (AJ-USR-01).
- **Empresa disponível:** para o administrador global, toda empresa Ativa e, só para consulta, a Inativa e a Encerrada; para os demais, a empresa Ativa em que o usuário tem vínculo vigente.
- **Vínculo vigente:** o vínculo ativo do usuário com a empresa, no modelo atual (`user_business_units`).
- **Abrangência:** "Todos os Projetos da empresa" ou "Projetos selecionados", no vínculo do usuário (AJ-USR-02).
- **Projeto ativo:** o Projeto escolhido na sessão. Sem ele, o contexto é "Todos os Projetos", isto é, os da abrangência do usuário.
- **Ciclo não encerrado:** ciclo com status diferente de Encerrado e Cancelado.

#### Menu e telas

- "Empresas", no grupo "Administração Global", só para o administrador global. Substitui "Business Units", do grupo "Configurações".
- "Selecione a empresa", depois do login. Substitui o modal "Escolha a Business Unit de trabalho".
- No cabeçalho, o bloco da empresa e do Projeto ativos, com "Trocar empresa ou Projeto", que também fica no submenu do usuário. Substitui o menu "BU: nome".
- "Filiais", no grupo "Cadastros", como hoje.

#### Permissões

A aplicação usa permissões por módulo, com as ações consultar (`can_read`), incluir (`can_create`), alterar (`can_update`) e excluir (`can_delete`). Cada história inclui no catálogo as permissões que entrega.

| Módulo ou privilégio | Ação | Para quê | Incluída em |
|---|---|---|---|
| Privilégio de administrador global (novo) | — | Todas as permissões; manutenção das empresas; consulta da empresa Inativa ou Encerrada | AJ-USR-01 |
| `business_units` (sai) | — | Sai do catálogo: a tela "Empresas" é só do administrador global | EMP-04 |
| `filiais` (já existe) | incluir | Cadastro da filial | FIL-01 |
| `filiais` (já existe) | consultar | Lista e detalhe | FIL-01 |
| `filiais` (já existe) | alterar | Edição e reativação | FIL-01 |
| `filiais` (já existe) | excluir | Inativação | FIL-01 |
| Escolha e troca do contexto | — | Qualquer usuário autenticado, nas empresas e Projetos disponíveis para ele | CTX-01 a CTX-04 |

Nenhum papel recebe permissão nova automaticamente.

*Ponto de retorno (não vai ao Jira): PH-03 — D-010 — o catálogo de permissões continua o atual: módulo com as ações consultar, incluir, alterar e excluir (Q-017 a). Os papéis atuais valem até a história de perfis por empresa do épico de usuários e acessos (Q-010 c). Ela cria os perfis de referência Consulta, Operação, Cadastros, Solicitações do OE e Administração, copia-os para cada empresa e define as permissões de cada perfil, inclusive as desta seção. A forma técnica da sessão (CTX-02) é escolha do desenvolvimento, na plataforma atual. Sem bloqueio do desenvolvimento.*

---

### O que já existe no código e o que é novo

| Item | Situação no código | História |
|---|---|---|
| Tabela `business_units` com nome (100) e código (20, único), sem situação | Existe (`backend/src/database/migrations/20260525123900_create_initial_schema.ts:50-56`) | EMP-01, EMP-05 mudam |
| Rotas de lista e cadastro de BU, sem edição nem situação | Existe (`backend/src/api/routes/index.ts:82-83`; `backend/src/api/controllers/BuController.ts:23`, `:32`, `:40`) | EMP-01 a EMP-04 |
| Lista pública de todas as BUs, sem autenticação | Existe (`backend/src/api/routes/index.ts:45-52`; usada em `frontend/src/pages/ApproveUser.tsx:47`) | AJ-USR-02 muda |
| Usuário `master` que passa por tudo; Administrador sem BU que passa nas rotas administrativas | Existe (`backend/src/api/middlewares/authMiddleware.ts:81-98`; `operationalAccessMiddleware.ts:110-113`) | AJ-USR-01 tira |
| BU ativa guardada no navegador e enviada no cabeçalho `x-business-unit-id` | Existe (`frontend/src/services/api.ts:117-120`; `frontend/src/context/AuthContext.tsx:64-86`; `authMiddleware.ts:86-110`) | CTX-02 muda |
| Modal "Escolha a Business Unit de trabalho" e menu "BU: nome" | Existe (`frontend/src/layouts/AuthenticatedLayout.tsx:141-178` e `:469-478`) | CTX-01, CTX-04 mudam |
| Acesso a toda a BU quando o usuário não tem linha em `user_project_access` | Existe (`backend/src/services/OperationalScopeService.ts:162-171`) | AJ-USR-02 tira |
| Trilha da troca em duas ações, só com a BU nova | Existe (`backend/src/api/controllers/AuthController.ts:171`, `:223`; `backend/src/services/UserService.ts:233`) | CTX-05 muda |
| Projeto ativo na sessão | Não existe | CTX-03 |
| Filial com código (50), nome (200), Código de Terceiros, CNPJ, IE, cidade, UF e exclusão lógica | Existe (`backend/src/database/migrations/20260608100000_create_filiais.ts:10-39`; `backend/src/services/FiliaisService.ts:110-120`, `:207-226`) | FIL-01 muda |

---

### Subépicos e frentes de trabalho

| Subépico | Histórias | Frente | Rótulos |
|---|---|---|---|
| EMP.1 — Empresa e administrador global | AJ-USR-01, EMP-01 a EMP-05 | Frente 1 | `ep-emp`, `emp-1`, `frente-1` |
| EMP.2 — Contexto da sessão | AJ-USR-02, CTX-01 a CTX-06, AJ-CTR-02, AJ-BI-02, AJ-API-02, AJ-CLI-01 | Frente 1 | `ep-emp`, `emp-2`, `frente-1` |
| EMP.3 — Filial | FIL-01, AJ-BI-03 | Frente 2 | `ep-emp`, `emp-3`, `frente-2` |

**Ordem sugerida:**
- **Frente 1:** AJ-USR-01 → EMP-01 → EMP-02 → EMP-03 → EMP-04 → EMP-05 → AJ-USR-02 → CTX-01 → CTX-02 → CTX-03 → CTX-04 → CTX-05 → CTX-06 → AJ-CTR-02 → AJ-BI-02 → AJ-API-02 → AJ-CLI-01.
- **Frente 2:** FIL-01 → AJ-BI-03, depois as histórias de Projetos ([EP-PRJ-projetos.md](EP-PRJ-projetos.md)) e do Catálogo ([EP-CAT-catalogo.md](EP-CAT-catalogo.md)).

**Onde uma frente espera a outra:** em nenhum ponto deste arquivo. A FIL-01 usa a empresa ativa como a aplicação já faz. As AJ do subépico EMP.2 usam o Projeto ativo da CTX-03, e a lista dos Projetos disponíveis usa a situação do Projeto: até a entrega da PRJ-03 ([EP-PRJ-projetos.md](EP-PRJ-projetos.md)), vale a situação Ativo de hoje.

**Donos dos componentes comuns:**
- **AJ-USR-01:** o privilégio de administrador global e a verificação "é administrador global".
- **EMP-03:** a situação da empresa e a verificação "empresa disponível para o usuário".
- **CTX-02:** o contexto da sessão e a conferência a cada requisição. Toda rota usa esse contexto.
- **CTX-03:** a verificação "Projeto no contexto", usada pelas AJ do subépico EMP.2.
- **CTX-06:** o filtro da empresa ativa e a conferência da empresa na gravação.

---

### Verificações para o refinamento técnico (não copiar para o Jira)

1. **Sessão no servidor (CTX-02).** Hoje a sessão é um JWT com refresh token, e a BU vem do cabeçalho. O contexto precisa ficar num registro de sessão no servidor (por exemplo, a sessão do refresh token) ou num token reemitido a cada troca. A plataforma continua a atual (D-010), e a escolha entre as duas formas é do desenvolvimento. A regra funcional é a mesma nas duas formas.
2. **Lista pública de BUs (`GET /auth/business-units`).** Devolve todas as empresas sem autenticação e é usada pela aprovação por link. A AJ-USR-02 restringe a resposta ao código e ao nome das empresas Ativas **[proposta]**. Conferir se a aprovação pode usar uma lista restrita às empresas que o aprovador pode delegar, como o OE faz (`AC.USUARIO.APROVAR`).
3. **Filtro central.** A Base Instalada filtra por consulta (`backend/src/services/OperationalQueryScopes.ts:25-51`). A CTX-06 pede testes que reprovem o build quando uma entidade por empresa fica sem filtro, como os do OE (`openspec/specs/backend-tenant-context/spec.md:242-272`).
4. **Eventos e webhooks.** O envelope continua com `businessUnit {id, codigo, nome}` (ABI-14), agora com o código da empresa.
5. **Novo OE para conferência:** `Techub.OE.Domain/Tenants/Tenant.cs`, `Techub.OE.Application/Tenancy/TenantContextService.cs`, `SessionContextGuard.cs`, `features/context/TenantSelectionPage.tsx` e `ContextSwitchModal.tsx`.

---

### Subépico EMP.1 — Empresa e administrador global

#### AJ-USR-01 — [Ajuste EP-USR] Privilégio de administrador global

*Origem: redação EP-USR, trechos 1 e 2; D-007 (Q-017 d e e); D-008 (Q-030) · Desenvolver depois de: —*

**História do usuário**
Como administrador global, quero um privilégio próprio, que me dê todas as permissões sem depender de vínculo com a empresa, para manter as empresas e apoiar qualquer empresa sem os acessos irrestritos de hoje.

**Descrição**
Entrega:
- o privilégio de administrador global na conta do usuário;
- a concessão e a retirada do privilégio, só por administrador global;
- a retirada do usuário `master` e da passagem do Administrador sem BU, com o relatório dos usuários que a usavam.

**Regras de negócio**

**Permissões:** só o administrador global concede ou retira o privilégio.

**O privilégio**
- Dá todas as permissões de todos os módulos, inclusive os criados depois, sem atribuição individual e sem vínculo com a empresa.
- Dá só autorização. As regras de negócio, as travas, as validações e as transições valem para o administrador global como para qualquer usuário.
- Não dispensa a escolha da empresa: o administrador global também trabalha numa empresa por vez (CTX-01).
- **Registro do acesso [proposta]:** o acesso do administrador global aos dados operacionais é registrado pela escolha da empresa, na trilha do contexto (CTX-05), e não por consulta, como no OE ("mediante seleção explícita de Tenant, com o acesso registrado em auditoria").

**Concessão e retirada**
- Na tela de edição do usuário, o campo "Administrador global" aparece só para o administrador global.
- O administrador global pode retirar o próprio privilégio quando há outro administrador global ativo.
- O último administrador global ativo não perde o privilégio nem é inativado. A mensagem é "Não é possível retirar o último administrador global ativo." **[proposta]**
- Toda concessão e retirada vai para a auditoria, com quem fez, o usuário e a data.

**Acessos irrestritos de hoje** (D-008, Q-030)
- O usuário `master` deixa de passar pelas verificações por ser `master`. Só a conta `master` recebe o privilégio de administrador global na entrega.
- A passagem do usuário com papel Administrador em qualquer BU, nas chamadas sem BU, deixa de existir. As rotas administrativas passam a exigir o privilégio ou a permissão do módulo.
- Os usuários com papel Administrador em alguma BU, que usavam a passagem, não recebem o privilégio. Vão a um relatório, com o usuário, as empresas em que têm o papel Administrador e a situação do usuário.
- O relatório é consultado só pelo administrador global, que concede o privilégio a quem precisar, pela concessão desta história.

**Fluxo funcional**
1. O administrador global abre um usuário e marca ou desmarca "Administrador global".
2. A aplicação confere que quem altera é administrador global e que não é o último.
3. A aplicação grava e registra a auditoria.

**Critérios de aceite**

1. **Privilégio**
   - Dado um administrador global sem vínculo com a empresa E, quando ele escolhe E e consulta Clientes, então a consulta é autorizada, e a escolha da empresa fica na trilha do contexto (CTX-05) (dado preparado no teste).
   - Dado um administrador global, quando ele tenta encerrar um Projeto com ciclo não encerrado, então a recusa é a mesma de qualquer usuário.
2. **Concessão**
   - Dado um usuário sem o privilégio, quando ele chama a rota de concessão, então o servidor nega e registra a negação.
   - Dado um único administrador global ativo, quando ele tenta retirar o próprio privilégio, então a aplicação recusa com a mensagem do último administrador.
   - Dados dois administradores globais ativos, quando um retira o próprio privilégio, então a retirada é aceita e vai para a auditoria.
3. **Acessos de hoje**
   - Dado o usuário `master`, depois da entrega, quando ele faz login, então tem o privilégio e precisa escolher a empresa, como os demais (dado preparado no teste até a CTX-01).
   - Dado um usuário com papel Administrador numa BU e sem o privilégio, quando ele chama uma rota administrativa sem empresa ativa, então o servidor nega.
4. **Relatório dos Administradores**
   - Dado um usuário com papel Administrador na BU A, quando a história é entregue, então ele não tem o privilégio e aparece no relatório, com a empresa A.
   - Dado um usuário sem o privilégio, quando ele chama o relatório, então o servidor nega e registra a negação.
   - Dado um usuário listado no relatório, quando o administrador global lhe concede o privilégio, então ele passa a ter o privilégio, e a concessão vai para a auditoria.

**Referência técnica (não copiar)**
- `master`: `backend/src/api/middlewares/authMiddleware.ts:81-84`; `backend/src/api/middlewares/operationalAccessMiddleware.ts:110-113`.
- Administrador sem BU: `authMiddleware.ts:86-98`.
- OE: `openspec/specs/backend-authorization/spec.md:34-72` e `backend-global-administration/spec.md`.

---

#### EMP-01 — Cadastro da empresa no modelo do Novo OE

*Origem: US-EMP-01 (redação); D-006; D-007 (Q-024 a); ACH-BU-001, ACH-BU-003 · Desenvolver depois de: AJ-USR-01*

**História do usuário**
Como administrador global, quero cadastrar uma empresa com os dados do Novo OE, para que ela tenha o mesmo código nos dois sistemas e os dados dela fiquem separados.

**Descrição**
Entrega:
- a tela "Empresas", no grupo "Administração Global", com "Nova empresa";
- os campos do OE e as validações;
- a auditoria da inclusão.

**Regras de negócio**

**Permissões:** só o administrador global (AJ-USR-01).

**Campos**

| Campo | Obrigatório | Regra |
|---|---|---|
| Código da Empresa | Sim | Até 10 caracteres alfanuméricos, gravado em maiúsculas. Único em todo o sistema, em qualquer situação |
| Nome da Empresa | Sim | Até 255 caracteres. Pode repetir |
| Razão Social | Sim | Até 255 caracteres |
| CNPJ | Sim | Válido, com dígito verificador, inclusive no formato alfanumérico da Receita Federal. Formato abaixo. Único em todo o sistema |
| Descrição | Não | Até 1000 caracteres |
| Data de Início de Vigência | Sim | Data válida |
| Data de Fim de Vigência | Não | Maior ou igual à Data de Início. Vazia = indeterminada. Só informativa: não muda a situação **[sugestão]** |
| Administrador da Empresa | Não | Usuário existente. Só informativo **[proposta]** |
| Situação | Sim | Ativa, na inclusão |

**Formato do CNPJ**
- 14 posições: as 12 primeiras com letras ou dígitos, e as 2 últimas com dígitos.
- As letras são gravadas em maiúsculas, e o valor é gravado sem máscara.
- A máscara de exibição é 00.000.000/0000-00 e aceita letras nas 12 primeiras posições.
- A unicidade compara o valor sem máscara.

**Mensagens:**
- "O campo {campo} é obrigatório.";
- "O campo {campo} permite no máximo {n} caracteres.";
- "Já existe empresa cadastrada com o código informado.";
- "O CNPJ informado é inválido.";
- "Já existe empresa cadastrada com o CNPJ informado.";
- "A data de fim de vigência deve ser maior ou igual à data de início.";
- sucesso: "Empresa cadastrada com sucesso.".

**Depois do cadastro:** a lista de empresas da escolha do contexto é recarregada.

**Fluxo funcional**
1. O administrador global abre "Administração Global" › "Empresas" e aciona "Nova empresa".
2. Preenche os campos.
3. A aplicação confere os obrigatórios, os tamanhos, o CNPJ, a vigência e a unicidade do código e do CNPJ.
4. A aplicação grava a empresa como Ativa, registra a auditoria e mostra a mensagem de sucesso.

**Critérios de aceite**

1. **Cadastro**
   - Dados válidos com o código "emp01", quando o administrador global grava, então a empresa fica Ativa com o código "EMP01".
   - Dado o nome de uma empresa já existente, com outro código e outro CNPJ, quando o administrador global grava, então a empresa é aceita.
2. **Unicidade**
   - Dada uma empresa Encerrada com o código "EMP01", quando o administrador global cadastra "emp01", então a aplicação recusa com a mensagem do código.
   - Dado o CNPJ de outra empresa, quando o administrador global grava, então a aplicação recusa com a mensagem do CNPJ.
3. **CNPJ**
   - Dado um CNPJ numérico com dígito verificador errado, quando o administrador global grava, então a aplicação recusa com "O CNPJ informado é inválido.".
   - Dado um CNPJ alfanumérico válido, quando o administrador global grava, então a empresa é aceita.
   - Dado um CNPJ alfanumérico válido digitado em minúsculas e com máscara, quando o administrador global grava, então o CNPJ é gravado em maiúsculas e sem máscara.
   - Dado o CNPJ de outra empresa digitado sem máscara e em minúsculas, quando o administrador global grava, então a aplicação recusa com a mensagem do CNPJ repetido.
4. **Vigência**
   - Dada a Data de Fim anterior à de Início, quando o administrador global grava, então a aplicação recusa com a mensagem da vigência.
5. **Permissão**
   - Dado um usuário sem o privilégio, quando ele chama a rota de inclusão, então o servidor nega e registra a negação, e o menu "Administração Global" não aparece para ele.

**Referência técnica (não copiar)**
- Tabela: `business_units` (`backend/src/database/migrations/20260525123900_create_initial_schema.ts:50-56`). Hoje: `name` 100 e `code` 20.
- Controlador: `backend/src/api/controllers/BuController.ts`. Menu atual: `frontend/src/layouts/AuthenticatedLayout.tsx:77`.
- OE: `Techub.OE.Domain/Tenants/Tenant.cs:12-23` e `TenantValidator.cs:15-40`; tela `features/tenants/TenantsPage.tsx` e `TenantFormDrawer.tsx`.

---

#### EMP-02 — Edição da empresa

*Origem: US-EMP-02 (redação); D-006 (RN-MT-02); D-007 (Q-024 d) · Desenvolver depois de: EMP-01*

**História do usuário**
Como administrador global, quero corrigir os dados de uma empresa sem trocar a chave que os outros sistemas usam, para manter o cadastro certo e rastreável.

**Descrição**
Entrega a edição da empresa, com a trava do código, o CNPJ fixo depois de gravado, a empresa Encerrada somente leitura e o histórico.

**Regras de negócio**

**Permissões:** só o administrador global.

**Campos**
- **Editáveis:** Nome, Razão Social, Descrição, vigência e Administrador da Empresa, com as regras da EMP-01.
- **Código:** editável só enquanto a empresa não tiver nenhum registro vinculado. Com registro, a mensagem é "O código da empresa não pode ser alterado: já existem registros vinculados.".
- **Código listado no relatório da EMP-05 [proposta]:** até a conversão das Business Units rodar, a trava do código não vale para a empresa listada no relatório de tamanhos e formatos do código. O código corrigido segue as regras da EMP-01. Depois da conversão, a trava volta.
- **CNPJ:** editável só enquanto estiver vazio (empresa convertida, EMP-05), com as regras da EMP-01. Depois de gravado, não muda.
- **Não editáveis:** situação, ID e Data de Cadastro. A situação muda só pela EMP-03.
- **Empresa Encerrada:** nada é editável. A mensagem é "Empresa encerrada é somente leitura.".

**Histórico:** cada alteração grava o usuário, a data e os valores anterior e novo de cada campo alterado.

**Concorrência [sugestão]:** a gravação informa a versão lida. Se outro usuário gravou antes, a aplicação recusa com "Este registro foi alterado por outro usuário. Recarregue para continuar." e não grava.

**Fluxo funcional**
1. O administrador global abre a empresa e aciona "Editar".
2. A aplicação mostra o código bloqueado quando há registro vinculado, e o CNPJ bloqueado quando já está gravado.
3. O administrador global altera e grava.
4. A aplicação confere as regras, grava e registra o histórico.

**Critérios de aceite**

1. **Edição**
   - Dada a empresa Ativa, quando o administrador global altera a Razão Social, então a alteração é gravada, e o histórico mostra o valor anterior e o novo.
2. **Código**
   - Dada uma empresa sem nenhum registro, quando o administrador global troca o código, então a troca é aceita, em maiúsculas.
   - Dada uma empresa com um Cliente, quando o administrador global troca o código pela rota, então a aplicação recusa com a mensagem do código.
   - Dada uma empresa com um Cliente e listada no relatório de tamanhos e formatos da EMP-05, antes da conversão, quando o administrador global troca o código, então a troca é aceita (dado preparado no teste).
3. **CNPJ e situação**
   - Dada a empresa sem CNPJ, quando o administrador global informa um CNPJ válido e grava, então o CNPJ é gravado.
   - Dada a empresa com CNPJ, quando a rota de edição recebe outro CNPJ, então o CNPJ não muda.
   - Dada a rota de edição com uma situação nova, quando ela é chamada, então a aplicação não altera a situação.
4. **Encerrada**
   - Dada uma empresa Encerrada, quando o administrador global tenta alterar o nome, então a aplicação recusa com "Empresa encerrada é somente leitura.".

**Referência técnica (não copiar)**
- Hoje não há rota de edição (`backend/src/api/routes/index.ts:82-83`).
- OE: `Tenant.cs:74-84` (troca do código só sem registros vinculados) e `:19` (encerrada somente leitura).

---

#### EMP-03 — Situação da empresa: bloquear, inativar, reativar e encerrar

*Origem: US-EMP-03 (redação); D-004 (Q-007 d); D-007 (Q-024 b, c e d); ACH-BU-003 · Desenvolver depois de: EMP-02*

**História do usuário**
Como administrador global, quero bloquear, inativar, reativar ou encerrar uma empresa, com justificativa, para suspender ou terminar a operação dela sem perder os dados.

**Descrição**
Entrega:
- as quatro ações, com confirmação e justificativa;
- a trava da inativação e do encerramento;
- a verificação "empresa disponível para o usuário", usada pelo contexto da sessão.

**Regras de negócio**

**Permissões:** só o administrador global.

**Situações**

| Situação | Efeito | Contexto da sessão |
|---|---|---|
| Ativa | Operação normal | Disponível para quem tem vínculo vigente e para o administrador global |
| Bloqueada | Suspende o uso. Dados e vínculos preservados | Não disponível para ninguém |
| Inativa | Encerra a operação. Dados preservados | Só o administrador global, só para consulta **[proposta]** |
| Encerrada | Final e somente leitura | Só o administrador global, só para consulta **[proposta]** |

**Ações**

| Ação | De | Para | Trava |
|---|---|---|---|
| Bloquear | Ativa ou Inativa | Bloqueada | Nenhuma |
| Inativar | Ativa ou Bloqueada | Inativa | A da inativação |
| Reativar | Bloqueada ou Inativa | Ativa | Nenhuma |
| Encerrar | Ativa, Bloqueada ou Inativa | Encerrada | A da inativação |

- **Trava da inativação e do encerramento:** recusados se houver na empresa Cliente, Projeto, Contrato ou Ativo com situação Ativo, ou ciclo não encerrado. A mensagem informa as quantidades: "A empresa tem cadastros ativos ou ciclos não encerrados e não pode ser {inativada|encerrada}: {n} Clientes, {n} Projetos, {n} Contratos, {n} Ativos e {n} ciclos." **[proposta]**
- **Justificativa:** obrigatória, até 1000 caracteres. Vazia: "Informe a justificativa.".
- **Ação que não cabe na situação atual:** não aparece. Chamada pela rota, é recusada com "Transição de situação não permitida para a empresa.".
- **Confirmação:** o encerramento avisa que é irreversível e que a empresa fica somente leitura.
- **Formulário:** a situação não aparece na edição.
- **Sessões abertas:** o bloqueio, a inativação e o encerramento tiram a empresa do contexto das sessões dos usuários que não podem mais usá-la, na requisição seguinte (CTX-02). Para o administrador global, a empresa que passa a Inativa ou Encerrada continua no contexto, só de consulta (CTX-02). Até a CTX-02, o efeito vale no próximo login.
- **Auditoria:** a situação anterior e a nova, a justificativa, o usuário e a data, com retenção permanente.
- **Exclusão:** não há exclusão de empresa, nem lógica.

**Fluxo funcional**
1. O administrador global abre a empresa e aciona "Alterar situação".
2. A aplicação mostra só as ações possíveis na situação atual.
3. O administrador global escolhe a ação, informa a justificativa e confirma.
4. A aplicação confere a trava, grava a situação e registra a auditoria.

**Critérios de aceite**

1. **Bloqueio**
   - Dada a empresa Ativa E com Clientes Ativos, quando o administrador global a bloqueia com justificativa, então ela fica Bloqueada, sem trava.
   - Dada a empresa E Bloqueada, quando um usuário com vínculo em E faz login, então E não aparece entre as empresas disponíveis.
2. **Inativação e encerramento**
   - Dada uma empresa com 1 ciclo Pendente, quando o administrador global tenta inativá-la, então a aplicação recusa com a mensagem da trava, com "1 ciclos".
   - Dada uma empresa sem cadastro Ativo nem ciclo não encerrado, quando o administrador global a encerra, então ela fica Encerrada, e nenhuma ação de situação aparece mais.
3. **Reativação**
   - Dada a empresa Inativa, quando o administrador global a reativa com justificativa, então ela volta a Ativa e a ficar disponível para quem tem vínculo vigente.
4. **Justificativa e ação que não cabe**
   - Dada a justificativa vazia, quando o administrador global confirma, então a aplicação recusa com "Informe a justificativa.".
   - Dada a empresa Bloqueada, quando a rota de bloqueio é chamada de novo, então a aplicação recusa com "Transição de situação não permitida para a empresa.".
   - Dada a empresa Ativa, quando o administrador global abre "Alterar situação", então "Reativar" não aparece.
5. **Auditoria**
   - Dada uma mudança de situação, quando ela é gravada, então a auditoria mostra a situação anterior, a nova e a justificativa.

**Referência técnica (não copiar)**
- Hoje `business_units` não tem situação, e a aplicação confere só `deleted_at` (`backend/src/services/OperationalScopeService.ts:38-39`).
- OE: `Tenant.cs:103-130`; `TenantService.cs:183-229`; tela `TenantStatusModal.tsx`.

---

#### EMP-04 — Consulta de empresas e menu "Empresas"

*Origem: US-EMP-04 (redação); D-006; D-007 (Q-017 e) · Desenvolver depois de: EMP-01*

**História do usuário**
Como administrador global, quero consultar as empresas e o histórico de cada uma, para acompanhar o cadastro e as mudanças de situação.

**Descrição**
Entrega a lista, os filtros, o detalhe com histórico e a troca do menu "Business Units" pelo menu "Empresas".

**Regras de negócio**

**Permissões:** só o administrador global. O módulo `business_units` sai do catálogo de permissões.

**Lista:** código, nome, razão social, CNPJ, vigência e situação, com paginação e ordenação.

**Filtros:** código ou nome (busca única, sem diferenciar maiúsculas), CNPJ e situação (uma ou várias).

**Detalhe:** os dados da empresa e o histórico das alterações e das mudanças de situação, com usuário, data, valores anterior e novo e justificativa.

**Menu:** "Empresas", no grupo "Administração Global", visível só para o administrador global. O item "Business Units", de "Configurações", sai.

**Fluxo funcional**
1. O administrador global abre "Empresas".
2. A aplicação lista as empresas, de todas as situações.
3. O administrador global filtra e abre o detalhe.

**Critérios de aceite**

1. **Lista e filtros**
   - Dadas empresas nas quatro situações, quando o administrador global filtra por "Inativa", então só as Inativas aparecem.
   - Dada a busca "emp", quando o administrador global pesquisa, então aparecem as empresas com "emp" no código ou no nome.
2. **Detalhe**
   - Dada uma empresa bloqueada e reativada, quando o administrador global abre o detalhe, então o histórico mostra as duas mudanças com as justificativas.
3. **Menu e permissão**
   - Dado um usuário com o papel Administrador e sem o privilégio, quando ele abre a aplicação, então não vê "Administração Global", e a rota da lista nega o acesso.
   - Dado o catálogo de permissões, quando a história é entregue, então o módulo `business_units` não aparece na atribuição de permissões.

**Referência técnica (não copiar)**
- Menu atual: `frontend/src/layouts/AuthenticatedLayout.tsx:77` e `:366-369`.
- OE: `openspec/specs/frontend-tenant-management/spec.md:8-53`.

---

#### EMP-05 — Conversão das Business Units em empresas

*Origem: redação EP-EMP, seção 3; D-006 · Desenvolver depois de: EMP-01*

**História do usuário**
Como administrador global, quero que as Business Units atuais virem empresas sem perder dado nem receber dado inventado, para começar a operar no modelo novo com o cadastro completo.

**Descrição**
Entrega:
- a conversão das BUs atuais em empresas;
- o relatório de tamanhos e formatos do código, que impede a conversão até a correção;
- o relatório de pendências do cadastro.

**Regras de negócio**

**Permissões:** a conversão roda como migração. O relatório é consultado só pelo administrador global.

**Relatório de tamanhos e formatos do código** (antes de converter, sem cortar nem inventar valor)
- Código com mais de 10 caracteres.
- Código com caractere não alfanumérico.
- Código repetido sem diferenciar maiúsculas.
- Com algum registro no relatório, a conversão não roda e indica o relatório.
- O administrador global corrige o código na edição (EMP-02).
- **Trava do código [proposta]:** até a conversão rodar, a trava do código da EMP-02 não vale para a empresa listada neste relatório. Depois da conversão, a trava volta.

**Conversão**
- Cada BU vira uma empresa, com o mesmo código, o mesmo nome e a situação Ativa.
- O código é gravado em maiúsculas.
- A Data de Início de Vigência é a data de cadastro da BU **[proposta]**.
- Razão Social e CNPJ ficam vazios: a conversão não inventa valor **[proposta]**.
- Nenhum registro ligado à BU muda.

**Relatório de pendências do cadastro:** lista as empresas sem Razão Social ou sem CNPJ. Essas pendências não impedem a conversão.

**Empresa com cadastro pendente**
- Continua Ativa e operando.
- Na edição (EMP-02), Razão Social e CNPJ são exigidos para gravar.
- O CNPJ é informado uma única vez, nessa edição, e depois não muda.

**Fluxo funcional**
1. O responsável roda o relatório de tamanhos e formatos do código.
2. O administrador global corrige na edição os códigos listados.
3. A migração converte as BUs.
4. O administrador global consulta o relatório de pendências do cadastro e completa cada empresa na edição.

**Critérios de aceite**

1. **Conversão**
   - Dada a BU "EMP01", cadastrada em 01/06/2026, quando a conversão roda, então a empresa "EMP01" fica Ativa, com Data de Início de Vigência 01/06/2026, sem Razão Social e sem CNPJ.
   - Dados os Clientes, Projetos e ciclos da BU, quando a conversão roda, então nenhum deles muda.
   - Dada a BU "emp02", quando a conversão roda, então a empresa fica com o código "EMP02".
2. **Tamanhos e formatos do código**
   - Dadas as BUs "EMPRESA-NORTE-01", "EMP-03", "EMP04" e "emp04", quando o relatório roda, então as quatro aparecem: a primeira pelo tamanho, a segunda pelo formato e as duas últimas como código repetido.
   - Dado o relatório com algum registro, quando a conversão é acionada, então ela não roda e indica o relatório.
   - Dada a BU "EMP-03", com Clientes, listada no relatório, quando o administrador global troca o código para "EMP03" na edição, antes da conversão, então a troca é aceita.
   - Dada a empresa "EMP03", com Clientes, depois da conversão, quando o administrador global troca o código, então a aplicação recusa com a mensagem do código.
3. **Relatório de pendências do cadastro**
   - Dada a empresa sem CNPJ, quando o administrador global abre o relatório, então ela aparece com "CNPJ não informado".
4. **Completar o cadastro**
   - Dada a empresa convertida, quando o administrador global grava a edição sem CNPJ, então a aplicação recusa: o campo é obrigatório.
   - Dada a empresa convertida, quando o administrador global informa o CNPJ e grava, então o CNPJ fica bloqueado nas edições seguintes.

**Referência técnica (não copiar)**
- `business_units.created_at` (`backend/src/database/migrations/20260525123900_create_initial_schema.ts:50-56`).
- Mesmo padrão de relatório da ABI-12 ([ABI-integracao-OE.md](ABI-integracao-OE.md)).

---

### Subépico EMP.2 — Contexto da sessão

#### AJ-USR-02 — [Ajuste EP-USR] Login sem empresa disponível e abrangência explícita de Projetos

*Origem: redação EP-USR, trechos 3 e 4; D-004 (Q-010 a, Q-011); D-006 (OE, linha 262); D-007 (Q-025) · Desenvolver depois de: EMP-03*

**História do usuário**
Como administrador, quero que só entre quem tem empresa disponível e que o acesso a todos os Projetos seja sempre uma escolha explícita, para que ninguém veja dados por falta de configuração.

**Descrição**
Entrega:
- a recusa do login da conta sem empresa disponível;
- a lista de empresas da aprovação de usuário por link, só com as Ativas;
- a abrangência explícita do vínculo do usuário com a empresa: "Todos os Projetos da empresa" ou "Projetos selecionados";
- o fim do acesso à empresa inteira quando o vínculo não tem Projetos;
- o relatório dos vínculos atuais sem abrangência.

**Regras de negócio**

**Permissões:** as da manutenção de usuários, como hoje.

**Login**
- Depois de conferir a senha, a aplicação confere se o usuário é administrador global ou tem vínculo vigente com ao menos uma empresa Ativa.
- Empresa Bloqueada, Inativa ou Encerrada não conta.
- Sem nenhuma, o login é recusado com "Não foi possível concluir a autenticação. Entre em contato com o administrador.", a mesma mensagem da conta em situação não permitida (D-004, Q-011). A tentativa vai para a auditoria com o motivo "sem empresa disponível".

**Abrangência**
- No vínculo do usuário com a empresa, a abrangência é obrigatória: "Todos os Projetos da empresa" ou "Projetos selecionados".
- Em "Projetos selecionados", é obrigatório ao menos um Projeto. A mensagem é "Selecione ao menos um Projeto ou escolha Todos os Projetos da empresa.".
- O vínculo sem abrangência não dá acesso a nenhum Projeto. A lista vazia nunca equivale a todos os Projetos.

**Vínculos atuais** **[proposta]**
- O vínculo sem nenhuma linha de acesso a Projeto não recebe "Todos os Projetos" automaticamente.
- Um relatório lista esses vínculos (usuário, empresa e papel), para o administrador definir a abrangência.

**Lista de empresas da aprovação por link [proposta]**
- A lista de empresas usada na aprovação de usuário por link devolve só o código e o nome das empresas Ativas.
- Não devolve CNPJ, Razão Social nem outro dado da empresa.

**Fluxo funcional**
1. O administrador abre o usuário e o vínculo com a empresa.
2. Escolhe a abrangência e, se for o caso, os Projetos.
3. A aplicação grava e registra a auditoria.
4. No login, a aplicação confere a empresa disponível antes de concluir.

**Critérios de aceite**

1. **Login**
   - Dado um usuário Ativo, com senha correta e vínculo só com uma empresa Bloqueada, quando ele entra, então o login é recusado com a mensagem genérica.
   - Dado um administrador global sem vínculo, quando ele entra, então o login é aceito.
2. **Abrangência**
   - Dado o vínculo com "Projetos selecionados" e nenhum Projeto, quando o administrador grava, então a aplicação recusa com a mensagem da abrangência.
   - Dado um vínculo sem linha de acesso a Projeto, quando o usuário consulta Contratos, então não vê nenhum Contrato.
3. **Relatório**
   - Dado um vínculo atual sem linha de acesso a Projeto, quando o administrador abre o relatório, então o vínculo aparece.
4. **Aprovação por link**
   - Dada uma empresa Bloqueada, quando a aprovação por link abre, então ela não aparece entre as opções.
   - Dada uma empresa Ativa com CNPJ e Razão Social, quando a lista da aprovação por link é chamada, então a resposta traz só o código e o nome.

**Referência técnica (não copiar)**
- Lista da aprovação por link: `backend/src/api/routes/index.ts:45-48` (`GET /auth/business-units`, que hoje devolve todas as colunas das BUs não excluídas); tela `frontend/src/pages/ApproveUser.tsx:47`.
- Regra de compatibilidade a retirar: `backend/src/services/OperationalScopeService.ts:162-171` ("Compatibility rule for the current system while project scoping is not yet enforced everywhere.").
- `user_project_access` com `GLOBAL_BU` e `PROJECT_RESTRICTED`: `backend/src/database/migrations/20260528170000_create_operational_foundation.ts:362-399`.
- OE: `Techub.OE.Application/Authorization/LoginEligibility.cs:18-25`; `openspec/specs/backend-user-access/spec.md:23-32`.

*Ponto de retorno (não vai ao Jira): PH-03 — D-010 e D-011 — o vínculo tem um perfil por empresa, e o usuário pode ter perfis diferentes em empresas diferentes (D-011). Quando entrar a história de perfis por empresa do épico de usuários e acessos, o perfil do vínculo passa a ser um dos perfis da própria empresa, copiados dos perfis de referência. Sem bloqueio do desenvolvimento.*

---

#### CTX-01 — Escolha da empresa depois do login

*Origem: US-EMP-05-RF1 (redação); D-006; D-007 (Q-024 b e c) · Desenvolver depois de: AJ-USR-02*

**História do usuário**
Como usuário, quero escolher a empresa em que vou trabalhar logo depois do login, numa tela própria, para não ver dado nenhum antes de definir o contexto.

**Descrição**
Entrega a tela "Selecione a empresa", a escolha automática quando há uma só empresa e a lista das empresas disponíveis. Substitui o modal "Escolha a Business Unit de trabalho".

**Regras de negócio**

**Permissões:** qualquer usuário autenticado.

**Empresas disponíveis**
- Administrador global: todas as Ativas e, só para consulta, as Inativas e as Encerradas, com a marca "(somente consulta)" **[proposta]**.
- Demais usuários: as Ativas em que têm vínculo vigente.
- A Bloqueada não aparece para ninguém.

**Tela "Selecione a empresa"**
- No layout da tela de login: formulário à esquerda e ilustração à direita.
- Campo de seleção pesquisável por nome ou código, no formato "CÓDIGO - Nome".
- Botão "Continuar", que confirma a escolha, e botão "Sair", que encerra a sessão e volta ao login.
- Nenhum dado, menu de dados ou contagem aparece antes da escolha.

**Regras da escolha**
- Mais de uma empresa disponível: a tela aparece.
- Uma só: ela é assumida, com "Todos os Projetos", sem a tela.
- Nenhuma: o administrador global entra sem contexto e vê só a "Administração Global".
- O usuário que perde a última empresa disponível durante a sessão vê "Não há empresa disponível para você. Entre em contato com o administrador.", e a sessão é encerrada.
- A escolha é confirmada pelo servidor, que recusa a empresa que não está disponível para o usuário.
- Ao recarregar a página com a sessão válida, o contexto anterior volta.

**Fluxo funcional**
1. O usuário conclui o login.
2. A aplicação consulta as empresas disponíveis.
3. Com mais de uma, mostra a tela; o usuário escolhe e aciona "Continuar".
4. O servidor confere e grava o contexto na sessão (CTX-02), e a aplicação abre a tela inicial.

**Critérios de aceite**

1. **Escolha**
   - Dado um usuário com vínculo vigente nas empresas A e B, Ativas, quando ele entra, então vê a tela com A e B e nenhum dado.
   - Dado um usuário com vínculo só em A, quando ele entra, então A é assumida, com "Todos os Projetos".
   - Dada a busca "B" na tela, quando o usuário digita, então a lista mostra as empresas com "B" no código ou no nome.
2. **Empresas que não aparecem**
   - Dado um vínculo com a empresa C, Bloqueada, quando o usuário entra, então C não aparece.
   - Dado o administrador global e a empresa D, Inativa, quando ele entra, então D aparece com "(somente consulta)".
3. **Recusa no servidor**
   - Dado um usuário sem vínculo com a empresa E, quando a tela envia E, então o servidor recusa e registra a tentativa.
4. **Sair**
   - Dada a tela de escolha, quando o usuário aciona "Sair", então a sessão é encerrada, e o login aparece.
5. **Última empresa perdida na sessão**
   - Dado um usuário com vínculo só na empresa A, quando A é bloqueada e ele faz a requisição seguinte, então vê "Não há empresa disponível para você. Entre em contato com o administrador.", e a sessão é encerrada.

**Referência técnica (não copiar)**
- Modal atual: `frontend/src/layouts/AuthenticatedLayout.tsx:141-178`; escolha automática: `frontend/src/context/AuthContext.tsx:78-82`.
- OE: `features/context/TenantSelectionPage.tsx:19-24`, `:42`, `:68`, `:74`; `App.tsx:313-323`; `openspec/specs/frontend-tenant-context/spec.md:15-36`.

---

#### CTX-02 — Contexto guardado no servidor e conferido a cada requisição

*Origem: US-EMP-05-RF4 (redação); D-006 (OE, RN-MT-05); D-007 (Q-024 b e c) · Desenvolver depois de: CTX-01*

**História do usuário**
Como administrador, quero que a empresa e o Projeto ativos fiquem na sessão do servidor e sejam conferidos a cada requisição, para que nenhuma chamada use uma empresa que o usuário não pode usar.

**Descrição**
Entrega:
- o contexto (empresa e Projeto ativos) gravado na sessão autenticada, no servidor;
- a conferência do contexto a cada requisição;
- a retirada do contexto que deixou de valer, com aviso, sem encerrar a sessão, salvo quando o usuário perde a última empresa disponível;
- a recusa de gravação na empresa em consulta;
- as rotas da Administração Global fora da exigência de empresa ativa.

**Regras de negócio**

**Permissões:** qualquer usuário autenticado.

**Origem do contexto**
- O contexto vem só da sessão autenticada. O cabeçalho `x-business-unit-id` enviado pela tela deixa de ser aceito: a rota que o recebe ignora o valor e usa a sessão.
- A chamada por credencial técnica de integração (ABI-01) não tem sessão: a empresa vem do Código do Tenant informado na chamada, conferido contra o código da empresa.

**Conferência a cada requisição**
- A empresa continua disponível para o usuário (EMP-03).
- O vínculo do usuário com a empresa continua vigente.
- O Projeto ativo, se houver, continua Ativo e na abrangência do usuário.

**Contexto que deixou de valer**
- Empresa: sai do contexto. A resposta é 409 `context_invalidated`, com "A empresa selecionada deixou de estar disponível para você. Selecione a empresa para continuar.". A tela volta à escolha da empresa (CTX-01).
- Projeto: o contexto passa a "Todos os Projetos". A resposta é 409 `context_invalidated`, com "O Projeto selecionado deixou de estar disponível para você. O contexto passou para todos os Projetos.".
- A sessão continua válida nos dois casos, salvo quando o usuário não tem mais nenhuma empresa disponível: a sessão é encerrada, com a mensagem da CTX-01.

**Empresa em consulta** **[proposta]**
- Na empresa Inativa ou Encerrada escolhida pelo administrador global, toda gravação é recusada com 403 e "Empresa {Inativa|Encerrada}: somente consulta.", salvo nas rotas da Administração Global.
- O cabeçalho mostra "Somente consulta".
- Se a empresa do contexto do administrador global passa a Inativa ou Encerrada, o contexto continua, só de consulta, a partir da requisição seguinte. A tela mostra "A empresa passou a {Inativa|Encerrada}: somente consulta.", e a passagem vai para a trilha (CTX-05).

**Sem empresa ativa:** nenhuma gravação de registro que pertence a uma empresa é feita. A resposta é 403 genérico, e a tentativa vai para a auditoria.

**Administração Global**
- As rotas da Administração Global (empresas e privilégio de administrador global) não dependem da empresa ativa.
- Essas rotas não seguem a regra de somente consulta.

**Manutenção de usuários** **[proposta]**
- O cadastro de usuários não pertence a empresa. O administrador global mantém usuários e os vínculos deles com qualquer empresa, com ou sem empresa ativa.
- Os demais usuários com a permissão de manutenção de usuários precisam de empresa ativa e só mantêm o vínculo dos usuários com a empresa ativa. O vínculo com outra empresa é recusado com 403 genérico, e a tentativa vai para a auditoria.

**Fluxo funcional**
1. A cada requisição, o servidor lê o contexto da sessão.
2. Confere a empresa, o vínculo e o Projeto.
3. Se tudo vale, segue. Se não, ajusta o contexto e responde com o aviso.

**Critérios de aceite**

1. **Origem do contexto**
   - Dado um usuário com contexto na empresa A, quando a tela envia o cabeçalho com a empresa B, então os dados devolvidos são de A.
2. **Empresa que deixou de valer**
   - Dado um usuário com vínculo nas empresas A e B, trabalhando em A, quando o administrador global bloqueia A e o usuário faz a requisição seguinte, então recebe a mensagem da empresa e volta à escolha, com a sessão ativa.
   - Dado um usuário com vínculo nas empresas A e B, trabalhando em A, quando o vínculo dele com A é inativado, então a requisição seguinte tira A do contexto.
   - Dado um usuário com vínculo só na empresa A, quando A é inativada e ele faz a requisição seguinte, então a sessão é encerrada, com a mensagem da CTX-01.
3. **Projeto que deixou de valer**
   - Dado o Projeto ativo P, quando P é inativado e o usuário faz a requisição seguinte, então o contexto passa a "Todos os Projetos", com a mensagem do Projeto.
4. **Consulta**
   - Dado o administrador global na empresa Encerrada, quando ele tenta cadastrar um Cliente, então a aplicação recusa com "Empresa Encerrada: somente consulta.", e nada é gravado.
   - Dado o administrador global trabalhando na empresa Ativa A, quando A é inativada e ele faz a requisição seguinte, então o contexto continua em A, só de consulta, com "A empresa passou a Inativa: somente consulta.".
5. **Sem empresa ativa**
   - Dada uma sessão sem empresa ativa, quando uma rota de gravação de registro da empresa é chamada, então a resposta é 403 genérico, e a tentativa vai para a auditoria.
6. **Administração Global**
   - Dado o administrador global sem nenhuma empresa Ativa, quando ele cadastra uma empresa ou reativa uma empresa Bloqueada, então a gravação é aceita.
   - Dado o administrador global no contexto da empresa Inativa I, quando ele reativa I, então a reativação é aceita.
7. **Manutenção de usuários**
   - Dado o administrador global sem empresa ativa, quando ele vincula um usuário à empresa A, então o vínculo é gravado.
   - Dado um usuário com a permissão de manutenção de usuários e contexto na empresa A, quando ele vincula um usuário à empresa B, então o servidor recusa com 403 genérico e registra a tentativa.

**Referência técnica (não copiar)**
- Cabeçalho atual: `frontend/src/services/api.ts:117-120`; leitura no servidor: `backend/src/api/middlewares/authMiddleware.ts:86-110` e `operationalAccessMiddleware.ts:55-62`; conferência do vínculo: `authMiddleware.ts:112-153` e `backend/src/services/OperationalScopeService.ts:31-45`.
- Forma técnica da sessão: ver "Verificações para o refinamento técnico", item 1.
- OE: `Techub.OE.Application/Tenancy/HttpCurrentTenant.cs:7-18`; `SessionContextGuard.cs:31-37`; `openspec/specs/backend-tenant-context/spec.md:157-174`.

*Nota (não vai ao Jira): D-010 — a plataforma continua a atual. A forma técnica da sessão (registro no servidor, ligado ao refresh token, ou token reemitido a cada troca) é escolha do desenvolvimento. A regra funcional não muda.*

---

#### CTX-03 — Projeto ativo e "Todos os Projetos"

*Origem: US-EMP-05-RF2 (redação); D-006 · Desenvolver depois de: CTX-02*

**História do usuário**
Como usuário, quero escolher um Projeto da empresa ou trabalhar com todos os meus Projetos, para que as telas de operação mostrem só o que me interessa.

**Descrição**
Entrega:
- o Projeto ativo opcional na sessão, escolhido junto com a empresa;
- a lista dos Projetos disponíveis;
- a verificação "Projeto no contexto", usada pelas telas que seguem o Projeto ativo (AJ-CTR-02, AJ-BI-02, AJ-API-02 e AJ-CLI-01).

**Regras de negócio**

**Permissões:** qualquer usuário autenticado.

**Projetos disponíveis**
- Os Projetos com situação Ativo da empresa ativa.
- Para quem não é administrador global, só os da abrangência do vínculo (AJ-USR-02).
- O Projeto Inativo ou Bloqueado não é escolhido como Projeto ativo. Os dados dele são acessados com "Todos os Projetos", pelos filtros de cada tela.

**Escolha**
- Sem Projeto escolhido, o contexto é "Todos os Projetos", que quer dizer os Projetos da abrangência do usuário, e não a empresa inteira.
- A empresa e o Projeto são escolhidos juntos, numa só operação. Se um dos dois não estiver disponível, nada muda, e a aplicação informa o motivo.

**Verificação "Projeto no contexto"**
- Com Projeto ativo, só ele está no contexto.
- Com "Todos os Projetos", estão os da abrangência.
- Leitura ou gravação de registro de Projeto fora do contexto: a resposta é 403 `projeto-fora-do-contexto`.

**Exceção: telas da integração com o OE [proposta]**
- As telas da integração com o OE seguem a abrangência, e não o Projeto ativo: a fila e a análise das Solicitações do OE (ABI-02 a ABI-06), o painel de conferência para o OE (ABI-10) e as pendências de integração (ABI-16).
- O filtro de Projeto dessas telas começa no Projeto ativo, quando houver.
- A Mudança de Contrato ou de Projeto (ABI-09) confere os dois Projetos contra a abrangência.
- Nessas telas, o registro de Projeto fora da abrangência continua recusado com 403 `projeto-fora-do-contexto`.

**Fluxo funcional**
1. O usuário abre a escolha (CTX-04) ou passa pela tela da CTX-01.
2. A aplicação lista os Projetos disponíveis, com "Todos os Projetos" no início.
3. O usuário escolhe, e o servidor confere e grava na sessão.

**Critérios de aceite**

1. **Lista**
   - Dado um usuário com "Projetos selecionados" P1 e P2, e a empresa com P1, P2 e P3, Ativos, quando ele abre a escolha, então vê "Todos os Projetos", P1 e P2.
   - Dado o Projeto P2 Bloqueado, quando o usuário abre a escolha, então P2 não aparece.
   - Dado o administrador global, quando abre a escolha, então vê todos os Projetos Ativos da empresa.
2. **Escolha**
   - Dado o Projeto P1, quando o usuário o escolhe, então o cabeçalho mostra P1, e o servidor guarda P1 na sessão.
   - Dado o envio de um Projeto fora da abrangência, quando o servidor recebe, então recusa, e o contexto não muda.
3. **Projeto fora do contexto**
   - Dado o Projeto ativo P1, quando uma rota é chamada com um registro de P2, então a resposta é 403 `projeto-fora-do-contexto`.
4. **Exceção das telas da integração com o OE**
   - Dados o Projeto ativo P1 e um usuário com P1 e P2 na abrangência, quando uma rota que segue a abrangência é chamada com um registro do P2, então a verificação aceita.
   - Dados o mesmo usuário e o Projeto ativo P1, quando a mesma rota é chamada com um registro do P3, fora da abrangência, então a resposta é 403 `projeto-fora-do-contexto`.

**Referência técnica (não copiar)**
- Hoje cada tela tem o próprio filtro de Projeto (`frontend/src/pages/Clientes.tsx:350`, `Contratos.tsx:352`, `BaseInstalada.tsx:1192`).
- OE: `Techub.OE.Application/Tenancy/TenantContextService.cs:54` e `:105-114`; `openspec/specs/backend-tenant-context/spec.md:97-144`.

---

#### CTX-04 — Trocar empresa ou Projeto

*Origem: US-EMP-05-RF3 (redação); D-006 · Desenvolver depois de: CTX-03*

**História do usuário**
Como usuário, quero trocar a empresa ou o Projeto durante a sessão sem levar filtros e dados do contexto anterior, para não misturar informações.

**Descrição**
Entrega a opção "Trocar empresa ou Projeto", o bloco do contexto no cabeçalho, o aviso de alterações não salvas e o descarte do contexto anterior. Substitui o menu "BU: nome".

**Regras de negócio**

**Permissões:** qualquer usuário autenticado.

**Onde fica**
- No submenu do usuário e pelo clique no bloco da empresa e do Projeto, no cabeçalho.
- O cabeçalho mostra o tempo todo a empresa ("CÓDIGO - Nome") e o Projeto ativo ou "Todos os Projetos".

**Troca**
- A janela tem as caixas "Empresa" e "Projeto", com as listas da CTX-01 e da CTX-03.
- Ao mudar a empresa, o Projeto volta a "Todos os Projetos".
- Com um formulário alterado e não salvo, a aplicação mostra "Alterações não salvas", com "Descartar e trocar" e "Voltar".
- A troca recarrega a tela no novo contexto e descarta os filtros, as seleções, os parâmetros do endereço e os filtros guardados no navegador do contexto anterior.
- Escolher o mesmo contexto não faz nada.

**Fluxo funcional**
1. O usuário aciona "Trocar empresa ou Projeto".
2. Escolhe a empresa e o Projeto.
3. Se houver alteração não salva, confirma o descarte.
4. O servidor grava o contexto (CTX-02), e a tela recarrega.

**Critérios de aceite**

1. **Troca**
   - Dado o usuário na empresa A com o Projeto P1, quando ele troca para a empresa B, então o Projeto fica "Todos os Projetos", e o cabeçalho mostra B.
   - Dado o filtro de status aplicado em Contratos, quando o usuário troca de Projeto, então a tela de Contratos abre sem o filtro.
2. **Alterações não salvas**
   - Dado um Contrato em edição com alterações, quando o usuário aciona a troca, então aparece "Alterações não salvas"; com "Voltar", nada muda; com "Descartar e trocar", o contexto muda.
3. **Mesmo contexto**
   - Dado o contexto A com "Todos os Projetos", quando o usuário confirma A com "Todos os Projetos", então nada é recarregado nem registrado.

**Referência técnica (não copiar)**
- Menu atual: `frontend/src/layouts/AuthenticatedLayout.tsx:469-478`; troca atual: `frontend/src/context/AuthContext.tsx:164-172`.
- OE: `features/context/ContextSwitchModal.tsx`; `shared/ui/unsavedChanges.ts:4`; `openspec/specs/frontend-tenant-context/spec.md:38-107`.

---

#### CTX-05 — Trilha do contexto

*Origem: RN-EMP-13 (redação); D-006 · Desenvolver depois de: CTX-04*

**História do usuário**
Como auditor, quero saber quem trabalhou em qual empresa e Projeto, e quando, para rastrear o acesso aos dados.

**Descrição**
Entrega o registro da escolha e da troca do contexto, do contexto que deixou de valer e do acesso do administrador global. Substitui as ações atuais de troca de BU.

**Regras de negócio**

**Permissões:** a consulta da auditoria, como hoje.

**O que é registrado**

| Evento | Dados | Retenção |
|---|---|---|
| Escolha ou troca do contexto | Usuário, empresa e Projeto anteriores e novos, pelo código e nome ("Todos os Projetos" quando for o caso), data e hora | Mínimo de 12 meses |
| Contexto que deixou de valer | Usuário, contexto retirado e motivo | Mínimo de 12 meses |
| Escolha de empresa pelo administrador global | Usuário, empresa e se é "somente consulta" | Mínimo de 12 meses |
| Passagem do contexto do administrador global para somente consulta (CTX-02) | Usuário, empresa e situação nova (Inativa ou Encerrada) | Mínimo de 12 meses |
| Violação de isolamento (CTX-02 e CTX-06) | Usuário, empresa da sessão, recurso pedido e resultado | Permanente |

- O Projeto é registrado pelo código e nome, nunca só pelo identificador.
- Escolher o mesmo contexto não gera registro.
- Uma troca gera um único registro. As ações `business_unit_selecionada_manualmente`, `business_unit_ativa_selecionada` e `business_unit_ativa_definida_automaticamente` dão lugar a este registro.

**Fluxo funcional**
1. A cada escolha, troca ou retirada do contexto, a aplicação grava o registro.
2. O auditor consulta na auditoria.

**Critérios de aceite**

1. **Troca**
   - Dada a troca de A/P1 para B/"Todos os Projetos", quando ela é concluída, então há um registro com os dois contextos pelo código e nome.
   - Dado o mesmo contexto confirmado, quando o usuário confirma, então não há registro.
2. **Contexto retirado**
   - Dada a empresa bloqueada durante a sessão, quando o contexto é retirado, então há um registro com o motivo.
3. **Administrador global**
   - Dado o administrador global, quando escolhe a empresa Encerrada, então o registro indica "somente consulta".
   - Dado o administrador global trabalhando na empresa Ativa A, quando A é encerrada e ele faz a requisição seguinte, então há um registro da passagem para somente consulta, com a situação Encerrada.

**Referência técnica (não copiar)**
- Ações atuais: `backend/src/api/controllers/AuthController.ts:171` e `:223`; `backend/src/services/UserService.ts:233`.
- OE: `openspec/specs/backend-tenant-context/spec.md:30-39`, `:146-155` e `:176-181`.

---

#### CTX-06 — Isolamento dos dados por empresa

*Origem: US-EMP-06 (redação); D-006 (OE, linhas 1203-1205 e 1225-1227) · Desenvolver depois de: CTX-02*

**História do usuário**
Como administrador, quero que nenhuma consulta ou gravação passe de uma empresa para outra, nem por erro de tela, para garantir a segregação dos dados.

**Descrição**
Entrega o filtro automático da empresa em toda consulta, a conferência da empresa em toda gravação, o tratamento do registro de outra empresa como inexistente e os testes de isolamento.

**Regras de negócio**

**Permissões:** não se aplica. É regra de todas as rotas.

**Consulta:** toda consulta de entidade por empresa aplica o filtro da empresa ativa, sem que a rota possa retirá-lo, salvo a exceção da réplica do catálogo (abaixo).

**Registro de outra empresa:** a leitura, a alteração ou a exclusão pelo identificador responde 404 "registro não encontrado". A tentativa vai para a auditoria como violação de isolamento (CTX-05).

**Gravação**
- Todo registro novo recebe a empresa ativa, nunca a informada pela tela.
- Toda alteração confere que a empresa do registro é a empresa ativa.

**Exceção: réplica do catálogo (CAT-03 e CAT-04, [EP-CAT-catalogo.md](EP-CAT-catalogo.md))**
- É a única exceção ao filtro e à conferência da empresa.
- Leitura: o catálogo das empresas de destino, para a lista de destinos e a prévia.
- Gravação: só nas empresas de destino conferidas na própria operação.
- A seção "Empresas com este cadastro" lê só o nome normalizado nas empresas disponíveis para o usuário.
- Os testes de isolamento reconhecem essas leituras.

**Lotes, relatórios e exportações:** executam no contexto ativo no momento do acionamento, mesmo que o usuário troque o contexto depois.

**Testes de isolamento:** testes automatizados reprovam o build quando uma entidade por empresa fica sem o filtro ou quando uma rota por identificador não está na verificação de acesso entre empresas.

**Fluxo funcional**
1. O servidor recebe a requisição com o contexto da sessão (CTX-02).
2. Aplica o filtro da empresa na consulta e confere a empresa na gravação.
3. Responde 404 para registro de outra empresa e registra a tentativa.

**Critérios de aceite**

1. **Consulta**
   - Dado o Cliente X da empresa B, quando um usuário com contexto em A chama X pelo identificador, então a resposta é 404, e a tentativa vai para a auditoria.
2. **Gravação**
   - Dada a inclusão de um Projeto com o identificador da empresa B no corpo, quando o usuário em A grava, então o Projeto é gravado em A.
   - Dada a alteração do Contrato Y, da empresa B, quando o usuário em A chama a rota, então a resposta é 404, e nada é gravado.
3. **Lote**
   - Dada uma importação iniciada na empresa A, quando o usuário troca para B durante o processamento, então os registros são gravados em A.
4. **Testes**
   - Dada uma entidade nova sem o filtro da empresa, quando os testes rodam, então o build é reprovado.
   - Dada a leitura do catálogo de outra empresa feita fora das rotas da réplica, quando os testes rodam, então o build é reprovado.
   - Dada a leitura do catálogo das empresas de destino pelas rotas da réplica, quando os testes rodam, então o build não é reprovado (dado preparado no teste).

**Referência técnica (não copiar)**
- Filtros atuais por consulta: `backend/src/services/OperationalQueryScopes.ts:25-51`.
- OE: `Techub.OE.Data/Triggers/TenantTrigger.cs:10-64`; `openspec/specs/backend-tenant-context/spec.md:56-73` e `:242-272`.

---

#### AJ-CTR-02 — [Ajuste EP-CTR] Contratos e Aditivos seguem o Projeto ativo

*Origem: US-EMP-05-RF2 (redação); D-006 · Desenvolver depois de: CTX-03*

**História do usuário**
Como operador, quero que Contratos e Aditivos mostrem só os do Projeto ativo, para trabalhar sem misturar Projetos.

**Descrição**
Entrega o filtro do Projeto ativo na tela "Contratos", no item "Aditivos" e nas opções de Contrato das outras telas.

**Regras de negócio**

**Permissões:** as de `contratos`, como hoje.

- A lista, as opções, a leitura e a gravação de Contratos seguem o Projeto ativo. O Aditivo segue o Projeto do Contrato de origem.
- Com "Todos os Projetos", ficam os Contratos dos Projetos da abrangência do usuário.
- O cadastro de Contrato novo assume o Projeto ativo. Com "Todos os Projetos", o usuário escolhe entre os Projetos da abrangência.
- O filtro "Projeto" da tela mostra só os Projetos do contexto.
- Contrato de Projeto fora do contexto: 403 `projeto-fora-do-contexto` (CTX-03).

**Fluxo funcional**
1. O usuário abre "Contratos".
2. A aplicação lista os Contratos do contexto.

**Critérios de aceite**

1. **Lista**
   - Dado o Projeto ativo P1, quando o usuário abre "Contratos", então só aparecem os Contratos de P1.
   - Dado "Todos os Projetos" e a abrangência P1 e P2, quando o usuário abre "Contratos", então aparecem os de P1 e P2, e não os de P3.
2. **Cadastro**
   - Dado o Projeto ativo P1, quando o usuário cadastra um Contrato, então o Projeto vem preenchido com P1 e não muda.
3. **Fora do contexto**
   - Dado o Projeto ativo P1, quando a rota de um Contrato de P2 é chamada, então a resposta é 403 `projeto-fora-do-contexto`.

**Referência técnica (não copiar)**
- Filtro atual: `frontend/src/pages/Contratos.tsx:352`.
- OE: `openspec/specs/backend-tenant-context/spec.md:208-221`.

---

#### AJ-BI-02 — [Ajuste EP-BI] Base Instalada e Dashboard seguem o Projeto ativo

*Origem: US-EMP-05-RF2 (redação); D-006 · Desenvolver depois de: CTX-03*

**História do usuário**
Como operador, quero que a Base Instalada e o Dashboard abram no Projeto ativo, para não precisar escolher o Projeto a cada tela.

**Descrição**
Entrega o filtro do Projeto ativo nos ciclos, nas consultas da Base Instalada e no Dashboard.

**Regras de negócio**

**Permissões:** as de Base Instalada e Dashboard, como hoje.

- A lista e a consulta de ciclos, a visão por Projeto e o Dashboard seguem o Projeto ativo.
- Com Projeto ativo, a tela da Base Instalada abre direto nele, sem a mensagem "Selecione um projeto para visualizar os equipamentos instalados e seus ciclos.".
- Com "Todos os Projetos", a tela pede o Projeto entre os da abrangência, como hoje.
- A inclusão de ciclo assume o Projeto ativo.
- O Ativo e o catálogo continuam por empresa, sem o filtro do Projeto.
- Ciclo de Projeto fora do contexto: 403 `projeto-fora-do-contexto` (CTX-03).

**Fluxo funcional**
1. O usuário abre a Base Instalada ou o Dashboard.
2. A aplicação mostra os dados do contexto.

**Critérios de aceite**

1. **Base Instalada**
   - Dado o Projeto ativo P1, quando o usuário abre a Base Instalada, então vê os ciclos de P1, sem a mensagem de escolha do Projeto.
   - Dado "Todos os Projetos", quando o usuário abre a Base Instalada, então escolhe o Projeto entre os da abrangência.
2. **Dashboard**
   - Dado o Projeto ativo P1, quando o usuário abre o Dashboard, então os números são só de P1.
3. **Ativos**
   - Dado o Projeto ativo P1, quando o usuário abre "Ativos", então vê os Ativos da empresa toda.
4. **Fora do contexto**
   - Dado o Projeto ativo P1, quando a rota de um ciclo de P2 é chamada, então a resposta é 403 `projeto-fora-do-contexto`.

**Referência técnica (não copiar)**
- `frontend/src/pages/BaseInstaladaHome.tsx:154`; `frontend/src/pages/BaseInstalada.tsx:1192`.
- OE: `openspec/specs/backend-installed-base-query:198-199`; `backend-installed-base-cycle:837`; `frontend-installed-base-dashboard:113-114`.

---

#### AJ-API-02 — [Ajuste EP-API] Importação do escopo contratado segue o Projeto ativo

*Origem: US-EMP-05-RF2 (redação); D-006 · Desenvolver depois de: CTX-03*

**História do usuário**
Como operador, quero que a importação do escopo contratado grave só no Projeto do contexto, para não criar vínculos em Projeto que não estou operando.

**Descrição**
Entrega a conferência do Projeto da importação contra o contexto e o filtro da lista de importações.

**Regras de negócio**

**Permissões:** as de `integracoes`, como hoje, mais as da AJ-API-01.

- O Projeto da importação precisa estar no contexto (CTX-03). Fora dele, a importação é recusada com 403 `projeto-fora-do-contexto`, sem gravar nada.
- A lista de importações e os itens do escopo seguem o Projeto ativo.
- A importação roda na empresa e no Projeto do momento do acionamento (CTX-06).

**Fluxo funcional**
1. O usuário envia a importação.
2. A aplicação confere o Projeto contra o contexto e processa.

**Critérios de aceite**

1. **Projeto**
   - Dado o Projeto ativo P1, quando o usuário importa um escopo de P2, então a importação é recusada, e nada é gravado.
   - Dado o Projeto ativo P1, quando o usuário importa um escopo de P1, então a importação segue as regras da AJ-API-01.
2. **Lista**
   - Dado o Projeto ativo P1, quando o usuário abre a lista de importações, então só aparecem as de P1.

**Referência técnica (não copiar)**
- Rotas: `backend/src/api/routes/index.ts:271-276`; serviço `backend/src/services/IntegracaoEscopoService.ts`.

---

#### AJ-CLI-01 — [Ajuste EP-CLI] Clientes por empresa e Vínculos de Clientes pelo Projeto ativo

*Origem: US-EMP-05-RF2 (redação); D-006 (OE, `backend-client-management:86-95` e `:162-167`; `backend-client-link-management:122`) · Desenvolver depois de: CTX-03*

**História do usuário**
Como operador, quero ver todos os Clientes da empresa, mas só os vínculos do Projeto em que estou, para cadastrar lojas uma vez e operar os vínculos por Projeto.

**Descrição**
Entrega o comportamento do contexto nas telas "Clientes" e "Vínculos de Clientes" (CLI-03 e CLI-04).

**Regras de negócio**

**Permissões:** as de `clientes` e `vinculos_clientes`, como na CLI-03 e na CLI-04.

**Clientes**
- A lista (sem os filtros de Projeto e Contrato), o detalhe, o histórico, o cadastro e a edição valem para toda a empresa, com ou sem Projeto ativo, porque o Cliente é da empresa.
- Os filtros "Projeto" e "Contrato" da lista oferecem só os do contexto e devolvem os Clientes com Vínculo de Cliente Ativo neles.
- O filtro com Projeto fora do contexto devolve a lista vazia, sem erro.

**Vínculos de Clientes**
- A lista, as opções de Projeto e a gravação dos vínculos seguem o Projeto ativo.
- Vínculo com Projeto fora do contexto: 403 `projeto-fora-do-contexto`.
- No detalhe do Cliente, as seções de vínculos e de ciclos mostram só os do contexto.

**Fluxo funcional**
1. O usuário abre "Clientes" ou "Vínculos de Clientes".
2. A aplicação aplica o contexto conforme a tela.

**Critérios de aceite**

1. **Clientes**
   - Dado o Projeto ativo P1 e uma loja sem vínculo com P1, quando o usuário abre "Clientes", então a loja aparece.
   - Dado o filtro "Projeto" com P1, quando o usuário filtra, então aparecem só as lojas com vínculo Ativo em P1.
2. **Vínculos**
   - Dado o Projeto ativo P1, quando o usuário abre "Vínculos de Clientes", então vê só os vínculos de P1.
   - Dado o Projeto ativo P1, quando a rota de inclusão recebe um vínculo com P2, então a resposta é 403 `projeto-fora-do-contexto`.
3. **Detalhe do Cliente**
   - Dado o Projeto ativo P1 e uma loja com vínculos e ciclos no P1 e no P2, quando o usuário abre o detalhe, então vê só o vínculo e o ciclo do P1.

**Referência técnica (não copiar)**
- Filtro atual: `frontend/src/pages/Clientes.tsx:350`.
- Histórias de origem: CLI-03 e CLI-04 ([EP-CLI-clientes.md](EP-CLI-clientes.md)).

---

### Subépico EMP.3 — Filial

#### FIL-01 — Cadastro da filial no modelo do Novo OE, com os campos fiscais

*Origem: US-EMP-07 (redação); D-004 (Q-012); D-007 (Q-024 d, Q-027) · Desenvolver depois de: —*

**História do usuário**
Como operador, quero cadastrar as filiais da empresa pelo código da filial no ERP, com os dados fiscais, e inativá-las sem apagar, para usar a filial certa nas NFs e manter o histórico.

**Descrição**
Entrega:
- os campos da filial no modelo do OE, com os campos fiscais da Base Instalada;
- o código único na empresa sem diferenciar maiúsculas, inclusive entre inativas;
- a inativação e a reativação com justificativa, no lugar da exclusão;
- o histórico;
- a conversão das filiais atuais.

**Regras de negócio**

**Permissões:** `filiais` (já existe): incluir para o cadastro, consultar para a lista e o detalhe, alterar para a edição e a reativação, excluir para a inativação.

**Campos**

| Campo | Obrigatório | Regra |
|---|---|---|
| Código da Filial no ERP | Sim | Até 30 caracteres, sem os espaços das pontas. Único na empresa, sem diferenciar maiúsculas, inclusive entre inativas |
| Descrição | Sim | Até 120 caracteres |
| Código de Terceiros | Não | Até 100 caracteres. Código no sistema legado, como hoje |
| CNPJ | Não | Válido, quando informado, com dígito verificador, inclusive no formato alfanumérico. Formato abaixo |
| Inscrição Estadual | Não | Até 50 caracteres |
| Cidade | Não | Até 100 caracteres |
| UF | Não | Unidade federativa válida |
| Situação | Sim | Ativa, na inclusão. Muda só pela inativação e pela reativação |

**Formato do CNPJ**
- 14 posições: as 12 primeiras com letras ou dígitos, e as 2 últimas com dígitos.
- As letras são gravadas em maiúsculas, e o valor é gravado sem máscara.
- A máscara de exibição é 00.000.000/0000-00 e aceita letras nas 12 primeiras posições.

**Mensagens:**
- código repetido: "Já existe filial cadastrada com este código nesta empresa.";
- obrigatório vazio: "O campo {campo} é obrigatório.";
- tamanho: "O campo {campo} permite no máximo {n} caracteres.";
- CNPJ inválido: "O CNPJ informado é inválido.".

**Inativação e reativação**
- São ações próprias, com confirmação e justificativa obrigatória de até 1000 caracteres, nas duas ações ("Informe a justificativa.") **[proposta]**. O formulário de edição não tem o campo Situação.
- A ação que não cabe na situação atual não aparece. Chamada pela rota, é recusada com "Transição de situação não permitida para a filial.".
- A inativação é recusada quando a filial é a filial de saída da NF de Envio (`nf_saida`) ou a filial de entrada da NF de devolução de algum ciclo não encerrado. A mensagem é "A filial é usada em ciclos não encerrados e não pode ser inativada.", com a lista dos ciclos **[sugestão]**.
- Não há exclusão. A rota de exclusão sai.

**Histórico:** inclusão, alteração (valores anterior e novo), inativação e reativação (situação anterior e nova e justificativa), com usuário e data.

**Conversão das filiais atuais** **[proposta]**
- O "Código" atual passa a ser o "Código da Filial no ERP", e o "Nome" passa a "Descrição".
- A filial excluída logicamente vira Inativa, com o histórico, salvo a do item seguinte.
- A filial excluída logicamente que repete o código de outra, e que não tem uso (ciclo ou NF), continua excluída. Fica fora da conversão e fora da unicidade. A que tem uso vai ao relatório como impedimento.
- Antes de converter, um relatório lista, sem cortar nem inventar valor:
  - o código com mais de 30 caracteres;
  - o código repetido na empresa sem diferenciar maiúsculas, inclusive com filial excluída que tem uso;
  - a descrição com mais de 120 caracteres.
- A conversão só roda sem pendência no relatório.

**Fluxo funcional**
1. O operador abre "Filiais" e aciona "Nova".
2. Preenche os campos.
3. A aplicação confere os obrigatórios, os tamanhos, o CNPJ e a unicidade do código.
4. A aplicação grava a filial como Ativa, na empresa ativa, e registra o histórico.

**Critérios de aceite**

1. **Cadastro**
   - Dados válidos, quando o operador grava, então a filial fica Ativa na empresa ativa.
   - Dada a filial Inativa "SP01", quando o operador cadastra " sp01 ", então a aplicação recusa com a mensagem do código.
   - Dada a filial "SP01" em outra empresa, quando o operador cadastra "SP01", então a filial é aceita.
   - Dado um CNPJ alfanumérico válido digitado em minúsculas, quando o operador grava, então a filial é aceita, com o CNPJ em maiúsculas e sem máscara.
2. **Inativação**
   - Dada a filial sem uso em ciclo não encerrado, quando o operador a inativa com justificativa, então ela fica Inativa.
   - Dada a filial de saída da NF de Envio de um ciclo Ativo, quando o operador tenta inativá-la, então a aplicação recusa e lista o ciclo.
   - Dada a filial de entrada da NF de devolução de um ciclo Em processo de devolução, quando o operador tenta inativá-la, então a aplicação recusa.
3. **Reativação e exclusão**
   - Dada a filial Inativa, quando o operador a reativa com justificativa, então ela volta a Ativa.
   - Dada a filial Inativa, quando o operador confirma a reativação sem justificativa, então a aplicação recusa com "Informe a justificativa.".
   - Dada a filial Ativa, quando a rota de reativação é chamada, então a aplicação recusa com "Transição de situação não permitida para a filial.".
   - Dada a rota de exclusão, quando ela é chamada, então não existe mais.
4. **Conversão**
   - Dadas as filiais "SP01", Ativa, e "sp01", excluída e usada como filial de saída da NF de Envio de um ciclo, quando o relatório roda, então as duas aparecem como código repetido.
   - Dadas as filiais "SP01", Ativa, e "sp01", excluída e sem uso, quando a conversão roda, então "sp01" continua excluída, não aparece no relatório, e a conversão roda.
5. **Permissão**
   - Dado um usuário sem a ação excluir em `filiais`, quando ele chama a inativação, então o servidor nega e registra a negação.

**Referência técnica (não copiar)**
- Tabela: `backend/src/database/migrations/20260608100000_create_filiais.ts:10-39` (`codigo` 50, `nome` 200, `codigo_terceiros` 100, índice `ux_filiais_bu_codigo` só entre não excluídas).
- Serviço: `backend/src/services/FiliaisService.ts:110-120` (mensagens) e `:207-226` (exclusão lógica, conferida só para a filial de saída de ciclo `ATIVO`).
- Tela: `frontend/src/pages/Filiais.tsx:328-349` ("Código *", "Cód. Terceiros", "Nome *").
- OE: `openspec/specs/backend-fiscal-registries/spec.md:15-76`.

---

#### AJ-BI-03 — [Ajuste EP-BI] Filial nas NFs do ciclo

*Origem: US-EMP-07 (redação); D-007 (Q-027) · Desenvolver depois de: FIL-01*

**História do usuário**
Como operador, quero escolher só filiais ativas da empresa nas NFs do ciclo e ver a filial já gravada mesmo depois de inativada, para não usar filial errada e não perder o histórico.

**Descrição**
Entrega as opções de filial na NF de Envio (`nf_saida`) e na NF de devolução, com a conferência da filial de entrada, que hoje não existe.

**Regras de negócio**

**Permissões:** as do ciclo, como hoje.

- As opções da filial de saída da NF de Envio e da filial de entrada da NF de devolução mostram só as filiais Ativas da empresa, no formato "Código - Descrição".
- A filial já gravada no ciclo aparece mesmo Inativa, com a marca "(inativa)".
- A gravação confere as duas filiais: precisam ser da empresa ativa e estar Ativas, salvo quando o valor não muda.
- Mensagens: "Filial não encontrada ou não pertence à empresa ativa." e "Filial de {saída|entrada} não está ativa.".

**Fluxo funcional**
1. O operador abre a NF de Envio ou a de devolução do ciclo.
2. A aplicação mostra as filiais Ativas.
3. Na gravação, a aplicação confere a filial.

**Critérios de aceite**

1. **Opções**
   - Dadas as filiais SP01, Ativa, e RJ01, Inativa, quando o operador abre a NF de Envio, então só SP01 aparece.
   - Dado um ciclo com RJ01 gravada como filial de saída, depois inativada, quando o operador abre o ciclo, então vê "RJ01 - … (inativa)".
2. **Gravação**
   - Dada a filial de entrada Inativa, quando o operador grava a NF de devolução com ela, então a aplicação recusa com a mensagem de filial de entrada.
   - Dado o ciclo com RJ01 já gravada, quando o operador altera outro campo, então a gravação é aceita.

**Referência técnica (não copiar)**
- `backend/src/services/FiliaisService.ts:48-57`; `backend/src/services/BaseInstaladaService.ts:872-875` e `:1104-1109`.
- Campos: `filial_saida_id` (`backend/src/database/migrations/20260608100001_add_fiscal_fields_to_ciclos.ts:23-32`) e `nf_devolucao_filial_entrada_id` (`20260609280000_add_nf_devolucao_to_ciclos.ts:16`).

---

## Épico 2 — Gestão de Projetos

*Arquivo de trabalho: [EP-PRJ-projetos.md](EP-PRJ-projetos.md)*

### Notas do épico

- **Data:** 26/11/2026.
- **Sistema:** aplicação de Base Instalada. As histórias são cadastradas no projeto do Jira dessa aplicação.
- **Base:**
  - a redação do épico ([EP-PRJ-projetos.md](../redacao/EP-PRJ-projetos.md));
  - as decisões D-001, D-003, D-004, D-005, D-006, D-007 e D-008 ([decisoes.md](../decisoes.md));
  - o levantamento do Novo OE ([OE-empresa-contexto-projeto-filial-cliente-replica.md](../referencias/OE-empresa-contexto-projeto-filial-cliente-replica.md), seção 3);
  - o código da aplicação de Base Instalada, na cópia local em `aplicacao/`.
- **Situação:** nenhuma história deste arquivo está no Jira.
- **Inventário:** 5 histórias, PRJ-01 a PRJ-05.
- **Formato:** só histórias, no template do Jira: História do usuário, Descrição, Regras de negócio, Fluxo funcional e Critérios de aceite. A "Referência técnica (não copiar)" pode virar comentário.
- **Identificadores:** provisórios. Depois do cadastro, troque-os pelas chaves do Jira.
- **Rótulos:** `ep-prj` e `frente-2` em todas.
- **Relação com outras histórias:**
  - **AJ-PRJ-01** ([EP-CLI-clientes.md](EP-CLI-clientes.md)): tira os clientes do formulário do Projeto e encerra os Vínculos de Cliente no encerramento e no cancelamento. A PRJ-03 chama esse encerramento.
  - **ABI-12** ([ABI-integracao-OE.md](ABI-integracao-OE.md)): código com até 10 caracteres em maiúsculas e Data de Início obrigatória. A PRJ-01 tem as mesmas regras; quem for entregue primeiro as implementa, e a outra só confere.
  - **CTX-03** ([EP-EMP-empresas.md](EP-EMP-empresas.md)): o Projeto Ativo é o que pode ser o Projeto ativo da sessão.
- **Decisões de 30/11/2026 (D-010):** a plataforma e o catálogo de permissões continuam os atuais, e os perfis passam a ser por empresa, no épico de usuários e acessos (ponto de retorno PH-03). Nenhuma pergunta aberta bloqueia o desenvolvimento.

### Épico — texto para o Jira

**Nome:** Gestão de Projetos — Projeto no modelo do Novo OE

**Objetivo**
Fazer o Projeto da Base Instalada ter os campos, as situações, as transições e as travas do Novo OE, sem o que é de fechamento, para que os dois sistemas tratem o Projeto do mesmo jeito.

**Contexto**
- **Hoje:**
  - o banco aceita `ATIVO`, `INATIVO`, `PAUSADO` e `ENCERRADO`, e o serviço grava `CONCLUIDO` e `CANCELADO`, que o banco não aceita;
  - a "inativação" grava `CANCELADO` e exclui o Projeto ao mesmo tempo;
  - a trava confere só ciclo com situação `ATIVO`;
  - não há origem, Segmento é texto livre, e o nome não é único.
- **Decisão (D-004, D-006 e D-007):** as situações e as transições do OE, com mudança só por ação e justificativa; encerramento e cancelamento travados por ciclo não encerrado; inativação e bloqueio sem trava de ciclo; Segmento opcional; origem como no OE.

**Escopo:** cadastro, edição, situação, exclusão lógica e consulta do Projeto.

**Fora do escopo**
- A escolha de clientes e o encerramento dos Vínculos de Cliente (AJ-PRJ-01).
- As travas do OE por fechamento, faturamento e restrição financeira do ERP.

**Critério de conclusão do épico**
- O banco e o serviço usam as mesmas cinco situações.
- Nenhuma situação muda pelo formulário de edição.
- O encerramento e o cancelamento nunca deixam ciclo não encerrado nem Contrato Ativo no Projeto.
- Nenhum Projeto com relacionamento é excluído.

---

### Como ler

- **"Desenvolver depois de"** indica só a ordem entre histórias deste arquivo.
- **Sem pendências no texto do Jira:** cada história traz só o que está decidido e funciona sozinha.
- **"(dado preparado no teste)":** cenário que usa dado de outra história ainda não entregue, preparado no ambiente de teste.
- **Autorização no servidor:** toda ação e consulta é conferida pelo servidor. A negação é registrada na auditoria.
- **Empresa e contexto:** o Projeto é da empresa ativa. A lista e o detalhe de Projetos não seguem o Projeto ativo (CTX-03) e seguem a abrangência do usuário (AJ-USR-02) **[proposta]**.

#### Termos

- **Ciclo não encerrado:** ciclo com status diferente de Encerrado e Cancelado, inclusive Pendente.
- **Relacionamento do Projeto:** Contrato em qualquer situação, Vínculo de Cliente, ciclo ou importação do escopo contratado.
- **Origem:** Interno, para o que entra pela tela ou pela importação feita por usuário; Integração, para o que entra por credencial técnica de integração ou pela confirmação de uma Solicitação do OE, com os dados recebidos do OE (ABI-04; D-010) **[proposta]**.

#### Permissões

| Módulo (`module_name`) | Ação | Para quê | Incluída em |
|---|---|---|---|
| `projetos` (já existe) | incluir | Cadastro | PRJ-01 |
| `projetos` (já existe) | alterar | Edição e reativação | PRJ-02, PRJ-03 |
| `projetos` (já existe) | excluir | Inativar, bloquear, encerrar, cancelar e excluir | PRJ-03, PRJ-04 |
| `projetos` (já existe) | consultar | Lista e detalhe | PRJ-05 |

Nenhum papel recebe permissão nova.

*Ponto de retorno (não vai ao Jira): PH-03 — D-010 — o catálogo de permissões continua o atual: módulo com as ações consultar, incluir, alterar e excluir (Q-017 a). Os papéis atuais valem até a história de perfis por empresa do épico de usuários e acessos (Q-010 c). Ela cria os perfis de referência Consulta, Operação, Cadastros, Solicitações do OE e Administração, copia-os para cada empresa e define as permissões de cada perfil, inclusive as desta seção. Sem bloqueio do desenvolvimento.*

---

### O que já existe no código e o que é novo

| Item | Situação no código | História |
|---|---|---|
| Tabela `projetos` com `codigo_projeto` (80), `nome_projeto` (200), `segmento` livre, `data_inicio` opcional e situação `ATIVO`, `INATIVO`, `PAUSADO`, `ENCERRADO` | Existe (`backend/src/database/migrations/20260528170000_create_operational_foundation.ts:97-113`) | PRJ-01, PRJ-03 mudam |
| Serviço com as situações `ATIVO`, `INATIVO`, `CONCLUIDO`, `CANCELADO`; só o código único | Existe (`backend/src/services/ProjetosService.ts:40`, `:128-130`) | PRJ-01, PRJ-03 mudam |
| "Inativação" que grava `CANCELADO` e `deleted_at` | Existe (`ProjetosService.ts:283`) | PRJ-03, PRJ-04 separam |
| Trava que confere só ciclo `ATIVO` | Existe (`ProjetosService.ts:444-455`) | PRJ-03 muda |
| Clientes escolhidos no formulário do Projeto | Existe (`ProjetosService.ts:311-386`) | AJ-PRJ-01 tira |
| Origem do Projeto | Não existe | PRJ-01 |

---

### Ordem e frente

Épico inteiro, sem subépicos: as cinco histórias usam a mesma tabela e as mesmas situações. Fica na **Frente 2**, depois da FIL-01 e da AJ-BI-03 ([EP-EMP-empresas.md](EP-EMP-empresas.md)).

**Ordem sugerida:** PRJ-01 → PRJ-02 → PRJ-03 → PRJ-04 → PRJ-05.

**Onde espera outra frente:** em nenhum ponto.
- O Vínculo de Cliente e o módulo `vinculos_clientes` vêm da CLI-04 (Frente 2 do EP-CLI), entregue depois destas histórias. Até lá, os cenários com Vínculo de Cliente usam dado preparado no teste, e a trava do código (PRJ-02) e a exclusão (PRJ-04) conferem a ligação atual entre cliente e Projeto (`cliente_projetos`).
- A AJ-PRJ-01 (Frente 2 do EP-CLI) encerra os vínculos e tira a escolha de clientes do formulário do Projeto. Até a entrega dela, o cenário do encerramento dos vínculos na PRJ-03 usa dado preparado no teste.
- A abrangência do usuário (AJ-USR-02, Frente 1) é usada pela PRJ-05. Até a entrega dela, o cenário usa vínculos preparados no teste.

**Dono dos componentes comuns:** a PRJ-03 é dona das situações do Projeto e da verificação "Projeto aceita inclusão" (só Ativo, com a exceção da D-005), usada por Contratos, Vínculos de Cliente e ciclos.

---

### Verificações para o refinamento técnico (não copiar para o Jira)

1. **ENUM do banco (PRJ-03).** O ENUM atual não tem `CONCLUIDO` nem `CANCELADO`, que o serviço grava (ACH-PRJ-004). A migração troca o ENUM pelas cinco situações depois da conversão dos valores.
2. **Unicidade entre não excluídos.** Seguir o padrão de coluna gerada já usado em `filiais` (`active_unique_key`), com comparação sem diferenciar maiúsculas. O índice único do nome é criado pela conversão da PRJ-03, depois do relatório sem nome repetido.
3. **Verificação "Projeto aceita inclusão".** Hoje cada serviço confere a situação do Projeto do seu jeito. Centralizar na PRJ-03 e usar em `ContratosService`, no Vínculo de Cliente (CLI-04) e no ciclo (`BaseInstaladaService`), com a exceção da D-005 (Q-021 a) no ciclo.
4. **Novo OE para conferência:** `Techub.OE.Domain/Projects/Project.cs:11-22`, `:61`, `:89-107`, `:113-128`; `ProjectStatus.cs`; `ProjectOrigin.cs`.

---

#### PRJ-01 — Cadastro do Projeto no modelo do Novo OE

*Origem: US-PRJ-01 (redação); D-001; D-003 (Q-013); D-004 (Q-001); D-007 (Q-026 b e c); ACH-PRJ-001, ACH-PRJ-002, ACH-PRJ-006 · Desenvolver depois de: —*

**História do usuário**
Como operador, quero cadastrar um Projeto com os campos do Novo OE, para que o Projeto tenha a mesma chave e as mesmas regras nos dois sistemas.

**Descrição**
Entrega:
- os campos do OE, com o Segmento opcional da Base Instalada;
- código e nome únicos na empresa;
- a origem, definida pela aplicação;
- a retirada da escolha de Contratos do formulário, se ainda existir.

**Regras de negócio**

**Permissões:** `projetos`, ação incluir (já existe).

**Campos**

| Campo | Obrigatório | Regra |
|---|---|---|
| Empresa | Sim | A do contexto ativo, gravada pela aplicação. Não aparece para escolha |
| Código do Projeto | Sim | Até 10 caracteres, gravado em maiúsculas. Único na empresa, sem diferenciar maiúsculas, entre os não excluídos |
| Nome do Projeto | Sim | Até 255 caracteres. Único na empresa, sem diferenciar maiúsculas, entre os não excluídos |
| Descrição | Não | Até 1000 caracteres |
| Segmento | Não | Corporativo ou Governo, em lista. Não vai ao Novo OE. O valor atual fora da lista segue a regra abaixo |
| Data de Início | Sim | Data válida |
| Data de Fim | Não | Maior ou igual à Data de Início |
| Situação | Sim | Ativo, na inclusão |
| Origem | Sim | Definida pela aplicação, não aparece no formulário |

**Origem**
- Interno: o Projeto incluído pela tela ou pela importação feita por usuário.
- Integração: o Projeto incluído por credencial técnica de integração ou pela confirmação de uma Solicitação do OE (ABI-04) **[proposta]**.
- Os Projetos que já existem ficam com origem Interno **[proposta]**.

**Mensagens:**
- "O campo {campo} é obrigatório.";
- "Já existe projeto cadastrado com o código informado.";
- "Já existe projeto cadastrado com o nome informado.";
- "O campo {campo} permite no máximo {n} caracteres.";
- "A data de fim deve ser maior ou igual à data de início.".

**Segmento dos Projetos atuais [proposta]**
- Antes de mudar o campo para lista, um relatório lista os Projetos com Segmento diferente de "Corporativo" e de "Governo", sem diferenciar maiúsculas e acentos.
- O valor igual a um da lista, sem diferenciar maiúsculas e acentos, é gravado na forma da lista.
- Os demais valores são corrigidos na tela antes da conversão, sem valor inventado.
- A conversão do campo só roda sem pendência no relatório.

**Formulário:** sem Contratos. O Contrato escolhe o Projeto (épico de Contratos). A retirada da escolha de clientes é da AJ-PRJ-01.

**Fluxo funcional**
1. O usuário abre "Projetos" e aciona "Novo".
2. Preenche os campos.
3. A aplicação confere os obrigatórios, os tamanhos, as datas e a unicidade.
4. A aplicação grava o Projeto como Ativo, na empresa ativa, com a origem, e registra a auditoria.

**Critérios de aceite**

1. **Cadastro**
   - Dados válidos com o código "prj01", quando o usuário grava, então o Projeto fica Ativo, com o código "PRJ01" e a origem Interno.
   - Dado o Segmento vazio, quando o usuário grava, então o Projeto é aceito.
2. **Segmento atual**
   - Dados os Projetos com Segmento "corporativo", "GOVERNO" e "Governo Estadual", quando o relatório roda, então só o de "Governo Estadual" aparece.
   - Dado o relatório sem pendência, quando a conversão roda, então "corporativo" fica "Corporativo" e "GOVERNO" fica "Governo".
   - Dado o relatório com o Projeto de "Governo Estadual", quando a conversão é acionada, então ela não roda e indica o relatório.
3. **Unicidade**
   - Dado o Projeto "Projeto Norte", quando o usuário cadastra "PROJETO NORTE" na mesma empresa, então a aplicação recusa com a mensagem do nome.
   - Dado o Projeto "PRJ01" excluído, quando o usuário cadastra "PRJ01", então o Projeto é aceito.
   - Dado o Projeto "PRJ01" em outra empresa, quando o usuário cadastra "PRJ01", então o Projeto é aceito.
4. **Datas e tamanhos**
   - Dada a Data de Início vazia, quando o usuário grava, então a aplicação recusa: o campo é obrigatório.
   - Dado o código com 11 caracteres, quando o usuário grava, então a aplicação recusa com a mensagem de tamanho.
5. **Formulário**
   - Dado o formulário de inclusão, quando o usuário o abre, então não há Contratos, Empresa, Situação nem Origem para escolher.
6. **Permissão**
   - Dado um usuário sem a ação incluir em `projetos`, quando ele chama a rota de inclusão, então o servidor nega e registra a negação.

**Referência técnica (não copiar)**
- `backend/src/services/ProjetosService.ts:128-130`; tabela em `20260528170000_create_operational_foundation.ts:97-113`.
- Mesmas regras de código e Data de Início da ABI-12.

---

#### PRJ-02 — Edição do Projeto e trava do código

*Origem: US-PRJ-02 (redação); D-006 (OE, RN-PRJ-08); D-007 (Q-024 d, Q-026 c) · Desenvolver depois de: PRJ-01*

**História do usuário**
Como operador, quero corrigir os dados de um Projeto sem trocar o código de um Projeto já usado, para que o Novo OE e o ERP continuem encontrando o mesmo Projeto.

**Descrição**
Entrega a edição com a trava do código, o Projeto Encerrado e Cancelado somente leitura, a retirada da situação do formulário e o histórico.

**Regras de negócio**

**Permissões:** `projetos`, ação alterar (já existe).

**Campos**
- **Editáveis:** Nome, Descrição, Segmento, Data de Início e Data de Fim, com as regras da PRJ-01.
- **Nome repetido antes da conversão (PRJ-03) [proposta]:** a unicidade do nome é conferida no nome alterado. O nome repetido já gravado e não alterado é aceito até a conversão.
- **Código:**
  - no Projeto de origem Integração, nunca. A mensagem é "O código do projeto de origem Integração não pode ser alterado.";
  - no de origem Interno, só sem nenhum relacionamento (Contrato em qualquer situação, Vínculo de Cliente, ciclo ou importação). A mensagem é "O projeto possui registros vinculados e o código não pode ser alterado.";
  - até a entrega da CLI-04, o Vínculo de Cliente é conferido pela ligação atual entre cliente e Projeto (`cliente_projetos`);
  - **[proposta]** até a conversão da PRJ-03 rodar, a trava do código não vale para o Projeto listado no relatório de conversão da PRJ-03 com código acima de 10 caracteres ou repetido. O código corrigido segue as regras da PRJ-01. Depois da conversão, a trava volta.
- **Não editáveis:** Empresa, Situação, Origem, ID e Data de Cadastro. A situação muda só pela PRJ-03.

**Situação do Projeto:** o Inativo e o Bloqueado continuam editáveis. O Encerrado e o Cancelado são somente leitura: a mensagem é "Projeto {Encerrado|Cancelado} é somente leitura.".

**Histórico:** cada alteração grava o usuário, a data e os valores anterior e novo de cada campo.

**Concorrência [sugestão]:** a gravação informa a versão lida. Se outro usuário gravou antes, a aplicação recusa com "Este registro foi alterado por outro usuário. Recarregue para continuar.".

**Fluxo funcional**
1. O usuário abre o Projeto e aciona "Editar".
2. A aplicação mostra o código bloqueado, com o motivo, quando a troca não é permitida.
3. O usuário altera e grava.
4. A aplicação confere, grava e registra o histórico.

**Critérios de aceite**

1. **Edição**
   - Dado o Projeto Bloqueado, quando o usuário altera a descrição, então a alteração é gravada.
   - Dados os Projetos atuais "Projeto Norte" e "PROJETO NORTE", antes da conversão, quando o usuário altera a descrição de um deles, então a alteração é gravada.
2. **Código**
   - Dado o Projeto de origem Interno sem relacionamento, quando o usuário troca o código, então a troca é aceita.
   - Dado o Projeto com um Contrato Cancelado, quando o usuário troca o código pela rota, então a aplicação recusa com a mensagem dos registros vinculados.
   - Dado o Projeto de origem Interno com um cliente ligado pela ligação atual (`cliente_projetos`), antes da CLI-04, quando o usuário troca o código, então a aplicação recusa com a mensagem dos registros vinculados.
   - Dado o Projeto de origem Integração (dado preparado no teste), quando o usuário troca o código, então a aplicação recusa com a mensagem da origem.
   - Dado o Projeto com um Contrato e com o código de 12 caracteres listado no relatório de conversão da PRJ-03, antes da conversão, quando o usuário troca o código para "PRJ12", então a troca é aceita (dado preparado no teste).
   - Dado o mesmo Projeto depois da conversão da PRJ-03, quando o usuário troca o código, então a aplicação recusa com a mensagem dos registros vinculados (dado preparado no teste).
3. **Somente leitura**
   - Dado o Projeto Encerrado, quando o usuário tenta alterar o nome, então a aplicação recusa.
4. **Situação fora do formulário**
   - Dada a rota de edição com uma situação nova, quando ela é chamada, então a situação não muda.

**Referência técnica (não copiar)**
- Rotas: `backend/src/api/routes/index.ts:152-153`.
- OE: `openspec/specs/backend-project-management/spec.md:60-73` e `:252-269`.

---

#### PRJ-03 — Situação do Projeto: inativar, bloquear, reativar, encerrar e cancelar

*Origem: US-PRJ-03 (redação); D-004 (Q-007, Q-008); D-005 (Q-021 a); D-007 (Q-024 d, Q-026 a); D-008 (Q-032); ACH-PRJ-003, ACH-PRJ-004, ACH-PRJ-005 · Desenvolver depois de: PRJ-02*

**História do usuário**
Como operador, quero mudar a situação do Projeto por ações próprias, com justificativa, para controlar o que o Projeto ainda aceita sem perder o histórico e sem deixar ciclo aberto num Projeto encerrado.

**Descrição**
Entrega:
- as cinco situações, no banco e no serviço;
- as ações Inativar, Bloquear, Reativar, Encerrar e Cancelar, com confirmação e justificativa;
- as travas e os efeitos de cada situação;
- a verificação "Projeto aceita inclusão";
- a conversão das situações atuais.

**Regras de negócio**

**Permissões:** `projetos`, ação excluir para inativar, bloquear, encerrar e cancelar; ação alterar para reativar.

**Transições**

| Ação | De | Para | Trava |
|---|---|---|---|
| Inativar | Ativo | Inativo | Nenhuma |
| Bloquear | Ativo | Bloqueado | Nenhuma |
| Reativar | Inativo ou Bloqueado | Ativo | Nenhuma |
| Encerrar | Ativo, Inativo ou Bloqueado | Encerrado | Ciclo não encerrado e Contrato Ativo |
| Cancelar | Ativo, Inativo ou Bloqueado | Cancelado | Ciclo não encerrado e Contrato Ativo |

- Encerrado e Cancelado são finais.
- A ação que não cabe na situação atual não aparece. Chamada pela rota, é recusada com "Transição de situação não permitida para o projeto.".
- Justificativa obrigatória nas cinco ações, inclusive na reativação, até 1000 caracteres: "Informe a justificativa.".
- O encerramento e o cancelamento avisam, na confirmação, que são irreversíveis e deixam o Projeto somente leitura.

**Trava do encerramento e do cancelamento**
- Ciclo não encerrado: recusados com "O projeto tem Ciclos da Base Instalada não encerrados e não pode ser encerrado nem cancelado." e a lista dos ciclos (ID do ciclo, ativo e status).
- Contrato Ativo: recusados com "O projeto tem Contratos Ativos e não pode ser encerrado nem cancelado." e a lista dos Contratos, pelo número. O usuário encerra ou cancela os Contratos antes, com as regras deles.
- Com as duas travas, a recusa traz as duas mensagens e as duas listas.

**Efeitos**
- **Inativo e Bloqueado:** o Projeto não aceita Contrato, Vínculo de Cliente nem ciclo novos. Os ciclos existentes seguem as transições normais. A Troca Técnica e a Troca de Endereço de equipamentos já instalados continuam permitidas (D-005, Q-021 a).
- **Encerrado e Cancelado:** os Vínculos de Cliente do Projeto são encerrados na mesma operação, pela regra da AJ-PRJ-01.
- **Projeto ativo das sessões:** o Projeto que sai de Ativo deixa de ser o Projeto ativo, na requisição seguinte (CTX-02).
- **Inativar e bloquear não encerram os vínculos.**

**Verificação "Projeto aceita inclusão":** só o Projeto Ativo aceita Contrato, Vínculo de Cliente e ciclo novos. A recusa é "O Projeto {código} está {situação} e não aceita {Contrato|Vínculo de Cliente|ciclo} novo.", com o tipo do registro recusado. A mesma mensagem vale em todas as telas e rotas que usam a verificação, inclusive na integração com o OE (ABI-03 e ABI-09). O ciclo da Troca Técnica e da Troca de Endereço usa a exceção da D-005.

**Formulário:** a situação não aparece na edição.

**Auditoria:** situação anterior e nova, justificativa, usuário e data.

**Conversão das situações atuais** **[proposta]**
- `CONCLUIDO` vira Encerrado.
- `PAUSADO` vira Bloqueado.
- O Projeto com `status: 'CANCELADO'` e `deleted_at`, gravado pela "inativação" atual, vira Inativo, sem `deleted_at`.
- O Projeto excluído que repete o código ou o nome de um Projeto não excluído da empresa, sem diferenciar maiúsculas, continua excluído e vai ao relatório.
- Antes de converter, um relatório lista os Projetos de cada caso e, entre os Projetos não excluídos:
  - o nome repetido na empresa, sem diferenciar maiúsculas;
  - o código com mais de 10 caracteres;
  - o código repetido na empresa, sem diferenciar maiúsculas;
  - o Projeto sem Data de Início.
- O nome, o código e a Data de Início listados são corrigidos na tela antes da conversão. O código listado é corrigido pela exceção da trava da PRJ-02. A conversão não roda com esses itens no relatório.
- A conversão grava os códigos em maiúsculas e aplica no banco o tamanho do código, a unicidade do código e a obrigatoriedade da Data de Início da PRJ-01.
- Depois, o banco aceita só Ativo, Inativo, Bloqueado, Encerrado e Cancelado.

**Fluxo funcional**
1. O usuário abre o Projeto e aciona "Alterar situação".
2. A aplicação mostra só as ações possíveis na situação atual.
3. O usuário escolhe, informa a justificativa e confirma.
4. A aplicação confere a trava, grava a situação, aplica os efeitos e registra a auditoria.

**Critérios de aceite**

1. **Inativação e bloqueio**
   - Dado o Projeto Ativo com um ciclo Ativo, quando o usuário o inativa com justificativa, então ele fica Inativo, e o ciclo não muda.
   - Dado o Projeto P1 Bloqueado, quando o usuário cadastra um Contrato nele, então a aplicação recusa com "O Projeto P1 está Bloqueado e não aceita Contrato novo.".
   - Dado o Projeto P1 Inativo, quando o usuário inclui um Vínculo de Cliente nele, então a aplicação recusa com "O Projeto P1 está Inativo e não aceita Vínculo de Cliente novo." (dado preparado no teste até a CLI-04).
   - Dado o Projeto Inativo com um ciclo Ativo, quando o usuário faz a Troca Técnica desse equipamento, então a troca é aceita (dado preparado no teste, se o ciclo da troca ainda não existir).
2. **Encerramento e cancelamento**
   - Dado o Projeto com um ciclo Pendente, quando o usuário tenta encerrá-lo, então a aplicação recusa com a mensagem e lista o ciclo.
   - Dado o Projeto sem ciclo não encerrado, sem Contrato Ativo e com dois Vínculos de Cliente Ativos, quando o usuário o cancela, então ele fica Cancelado e os dois vínculos são encerrados na mesma operação (dado preparado no teste).
   - Dado o Projeto sem ciclo não encerrado e com o Contrato A Ativo, quando o usuário tenta encerrá-lo, então a aplicação recusa com "O projeto tem Contratos Ativos e não pode ser encerrado nem cancelado." e lista o Contrato A.
   - Dado o Projeto sem ciclo não encerrado e com o Contrato A Ativo, quando o usuário tenta cancelá-lo, então a aplicação recusa com a mensagem dos Contratos Ativos.
   - Dado o Projeto sem ciclo não encerrado e com o Contrato A Encerrado, quando o usuário encerra o Projeto, então ele fica Encerrado.
3. **Reativação e finais**
   - Dado o Projeto Inativo, quando o usuário o reativa com justificativa, então ele volta a Ativo e a aceitar inclusões.
   - Dado o Projeto Encerrado, quando a rota de reativação é chamada, então a aplicação recusa com a mensagem de transição.
4. **Justificativa**
   - Dada a justificativa vazia, quando o usuário confirma, então a aplicação recusa com "Informe a justificativa.".
   - Dado o Projeto Bloqueado, quando o usuário confirma a reativação sem justificativa, então a aplicação recusa com "Informe a justificativa.".
   - Dado o Projeto Ativo, quando o usuário abre "Alterar situação", então "Reativar" não aparece.
5. **Conversão**
   - Dado um Projeto `PAUSADO`, quando a conversão roda, então ele fica Bloqueado e aparece no relatório.
   - Dado um Projeto com `CANCELADO` e `deleted_at`, quando a conversão roda, então ele fica Inativo e volta às consultas.
   - Dado o Projeto "PRJ01" com `CANCELADO` e `deleted_at` e o Projeto "prj01" não excluído, quando a conversão roda, então o excluído continua excluído e aparece no relatório.
   - Dados os Projetos não excluídos "Projeto Norte" e "PROJETO NORTE", quando o relatório roda, então os dois aparecem como nome repetido, e a conversão não roda.
   - Dado o Projeto não excluído com o código "PRJNORTE001", de 11 caracteres, quando o relatório roda, então ele aparece como código acima de 10 caracteres, e a conversão não roda.
   - Dados os Projetos não excluídos "prj01" e "PRJ01" na mesma empresa, quando o relatório roda, então os dois aparecem como código repetido, e a conversão não roda.
   - Dado o Projeto não excluído sem Data de Início, quando o relatório roda, então ele aparece, e a conversão não roda.
   - Dado o relatório sem pendência e o Projeto com o código "prj02", quando a conversão roda, então o código fica "PRJ02".

**Referência técnica (não copiar)**
- `backend/src/services/ProjetosService.ts:40`, `:283`, `:444-455`; ENUM em `20260528170000_create_operational_foundation.ts:97-113`.
- OE: `openspec/specs/backend-project-management/spec.md:75-88`, `:193-217` e `:271-291`.

---

#### PRJ-04 — Exclusão lógica do Projeto sem relacionamento

*Origem: US-PRJ-03-RF2 (redação); D-006 (OE, RN-PRJ-05) · Desenvolver depois de: PRJ-03*

**História do usuário**
Como operador, quero excluir um Projeto cadastrado por engano, desde que ele não tenha nada ligado, e cancelar sem excluir, para não perder histórico de um Projeto usado.

**Descrição**
Entrega a exclusão lógica só para o Projeto sem relacionamento, separada do cancelamento.

**Regras de negócio**

**Permissões:** `projetos`, ação excluir (já existe).

- A exclusão é lógica e só é aceita quando o Projeto não tem nenhum relacionamento: Contrato em qualquer situação, Vínculo de Cliente, ciclo ou importação do escopo.
- Até a entrega da CLI-04, o Vínculo de Cliente é conferido pela ligação atual entre cliente e Projeto (`cliente_projetos`).
- Com relacionamento, a opção "Excluir" fica desabilitada, com o motivo, e a rota recusa com "O projeto possui registros vinculados e não pode ser excluído. Use a inativação ou o encerramento." **[proposta]**.
- O Projeto excluído sai das consultas e libera o código e o nome para outro Projeto.
- O Projeto Cancelado não é excluído: continua nas consultas.
- A exclusão é registrada na auditoria.

**Fluxo funcional**
1. O usuário abre o Projeto e aciona "Excluir".
2. A aplicação confere os relacionamentos e pede confirmação.
3. A aplicação exclui logicamente e registra a auditoria.

**Critérios de aceite**

1. **Exclusão**
   - Dado o Projeto sem relacionamento, quando o usuário o exclui, então ele sai da lista, e o código pode ser usado de novo.
2. **Recusa**
   - Dado o Projeto com um Contrato Cancelado, quando a rota de exclusão é chamada, então a aplicação recusa com a mensagem da exclusão, e o Projeto continua.
   - Dado o Projeto com um Vínculo de Cliente encerrado, quando o usuário abre o Projeto, então "Excluir" aparece desabilitado (dado preparado no teste).
   - Dado o Projeto com um cliente ligado pela ligação atual (`cliente_projetos`), antes da CLI-04, quando a rota de exclusão é chamada, então a aplicação recusa com a mensagem da exclusão.
3. **Cancelamento não exclui**
   - Dado o Projeto Cancelado, quando o usuário filtra a lista por "Cancelado", então ele aparece.

**Referência técnica (não copiar)**
- Rota: `backend/src/api/routes/index.ts:154`; hoje a exclusão e a inativação são a mesma operação (`ProjetosService.ts:283`).
- OE: `openspec/specs/backend-project-management/spec.md:149-158` e `:186-191`.

---

#### PRJ-05 — Consulta e detalhe do Projeto

*Origem: US-PRJ-04 (redação); D-006 · Desenvolver depois de: PRJ-01*

**História do usuário**
Como operador ou gestor, quero buscar os Projetos da empresa e ver o detalhe com o histórico, os Contratos e as lojas, para localizar e acompanhar o Projeto.

**Descrição**
Entrega a lista com busca e filtros e o detalhe completo.

**Regras de negócio**

**Permissões:** `projetos`, ação consultar (já existe). As lojas aparecem com `vinculos_clientes` consultar.

**Lista**
- Colunas: código, nome, Segmento, Data de Início, Data de Fim, situação e origem, com paginação e ordenação.
- Busca única por código ou nome, sem diferenciar acento e maiúsculas.
- Filtros: situação (uma ou várias), Segmento e período de vigência, que traz os Projetos cuja vigência cruza o período.
- A lista não segue o Projeto ativo (CTX-03).

**Abrangência [proposta]**
- A lista e o detalhe seguem a abrangência do usuário (AJ-USR-02).
- Com "Projetos selecionados", o usuário vê só os seus Projetos.
- Com "Todos os Projetos da empresa", e para o administrador global, todos os Projetos da empresa.
- O detalhe de Projeto fora da abrangência é negado pelo servidor com 403 `projeto-fora-do-contexto`, o mesmo código da CTX-03, porque "Todos os Projetos" é a abrangência do usuário. A negação é registrada.
- A lista simplesmente não mostra o Projeto fora da abrangência.
- O atalho "Ver os contratos do projeto" abre a tela de Contratos, que segue o Projeto ativo (AJ-CTR-02). Com outro Projeto ativo, o atalho aparece desabilitado, com o motivo "Os contratos deste projeto estão fora do Projeto ativo.".

**Detalhe**
- Dados, situação e origem.
- Histórico das alterações e das mudanças de situação, com usuário, data, valores e justificativa.
- Contratos do Projeto, com o atalho "Ver os contratos do projeto".
- Lojas do Projeto, pelos Vínculos de Cliente (AJ-PRJ-01).
- A indicação de que o Projeto pode ser excluído, quando não tem relacionamento.

**Fluxo funcional**
1. O usuário abre "Projetos".
2. Busca, filtra e abre o detalhe.

**Critérios de aceite**

1. **Busca**
   - Dado o Projeto "Expansão Sul", quando o usuário busca "expansao", então o Projeto aparece.
2. **Filtros**
   - Dados Projetos Ativos e Bloqueados, quando o usuário filtra por "Ativo" e "Bloqueado", então aparecem os dois grupos, e não os Encerrados.
   - Dado o período de 01/01/2027 a 31/01/2027, quando o usuário filtra, então aparece o Projeto com vigência de 15/12/2026 a 15/01/2027.
3. **Detalhe**
   - Dado o Projeto bloqueado e reativado, quando o usuário abre o detalhe, então vê as duas mudanças com as justificativas.
   - Dado o Projeto com dois Contratos, quando o usuário aciona "Ver os contratos do projeto", então a tela de Contratos abre filtrada pelo Projeto.
4. **Contexto e abrangência**
   - Dado um usuário com "Todos os Projetos da empresa" e o Projeto ativo P1, quando ele abre "Projetos", então vê todos os Projetos da empresa.
   - Dado um usuário com "Projetos selecionados" P1, quando ele abre "Projetos", então vê só P1 (dado preparado no teste).
   - Dado um usuário com "Projetos selecionados" P1, quando ele chama o detalhe do P3 pelo identificador, então o servidor responde 403 `projeto-fora-do-contexto` e registra a negação (dado preparado no teste).
   - Dado o mesmo usuário e a empresa com P1 e P3, quando ele abre "Projetos", então o P3 não aparece na lista (dado preparado no teste).
   - Dado o Projeto ativo P1, quando o usuário abre o detalhe do P2, da abrangência dele, então vê os Contratos e as lojas do P2, e o atalho "Ver os contratos do projeto" aparece desabilitado, com o motivo (dado preparado no teste).
5. **Permissão**
   - Dado um usuário sem a ação consultar em `projetos`, quando ele chama a lista, então o servidor nega.

**Referência técnica (não copiar)**
- Rotas: `backend/src/api/routes/index.ts:148-150`.
- OE: `openspec/specs/backend-project-management/spec.md:167-184`; `frontend-project-management/spec.md:8-17` e `:66-71`.

---

## Épico 3 — Catálogo de Equipamentos e réplica entre empresas

*Arquivo de trabalho: [EP-CAT-catalogo.md](EP-CAT-catalogo.md)*

### Notas do épico

- **Data:** 26/11/2026.
- **Sistema:** aplicação de Base Instalada. As histórias são cadastradas no projeto do Jira dessa aplicação.
- **Base:**
  - a redação do épico ([EP-CAT-catalogo.md](../redacao/EP-CAT-catalogo.md));
  - as decisões D-004, D-006, D-007 e D-008 ([decisoes.md](../decisoes.md));
  - o levantamento do Novo OE ([OE-empresa-contexto-projeto-filial-cliente-replica.md](../referencias/OE-empresa-contexto-projeto-filial-cliente-replica.md), seção 6);
  - o código da aplicação de Base Instalada, na cópia local em `aplicacao/`.
- **Situação:** nenhuma história deste arquivo está no Jira.
- **Inventário:** 6 histórias: CAT-01 a CAT-05 e a história de ajuste AJ-ABI-01.
- **Formato:** só histórias, no template do Jira. A "Referência técnica (não copiar)" pode virar comentário.
- **Identificadores:** provisórios. Depois do cadastro, troque-os pelas chaves do Jira.
- **Rótulos:** `ep-cat` em todas; `cat-1` ou `cat-2`; `frente-2`.
- **Relação com outras histórias:**
  - **ABI-12** ([ABI-integracao-OE.md](ABI-integracao-OE.md)): nomes com até 120 caracteres e Part Number com até 60. A CAT-01 e a CAT-02 usam esses tamanhos, e o relatório da CAT-05 lista os registros acima deles. A ABI-12 só confere.
  - **CTX-06** ([EP-EMP-empresas.md](EP-EMP-empresas.md)): o isolamento por empresa. A CAT-03 é dona da única exceção: a leitura do catálogo das empresas de destino, para a lista de destinos e a prévia, e a gravação nas empresas de destino da réplica.
- **Decisões de 30/11/2026 (D-010):** a plataforma e o catálogo de permissões continuam os atuais, e os perfis passam a ser por empresa, no épico de usuários e acessos (ponto de retorno PH-03). Nenhuma pergunta aberta bloqueia o desenvolvimento.

### Épico — texto para o Jira

**Nome:** Catálogo de Equipamentos — cadastro por empresa e réplica entre empresas

**Objetivo**
Manter, em cada empresa, o catálogo de equipamentos do Novo OE (Fabricante, Tecnologia de Equipamento e Modelo), mais o Tipo de Ativo da Base Instalada, e permitir replicar esses cadastros para outras empresas, cada uma com o seu registro.

**Contexto**
- **Hoje:**
  - o catálogo já é por empresa, com nome único comparado de forma exata;
  - o Modelo tem Part Number e Código de Terceiros opcionais, sem unicidade, e o Part Number pode ser alterado;
  - os quatro cadastros têm exclusão;
  - não há réplica.
- **Decisão (D-006 e D-007, Q-029):** as regras e a réplica do Novo OE; o Tipo de Ativo continua obrigatório no Modelo e também é replicado; o Código de Terceiros do Modelo é o Código do Produto, obrigatório e único na empresa.

**Escopo**
- **CAT.1 — Cadastro por empresa:** Fabricante, Tecnologia, Tipo de Ativo e Modelo; conversão do catálogo atual; Código do Produto na integração.
- **CAT.2 — Réplica:** réplica de Fabricante, Tecnologia e Tipo de Ativo; réplica do Modelo com as dependências.

**Fora do escopo:** Projeto, Cliente, Ativo e Filial não são replicados. Os cadastros de cobrança do Novo OE não existem na Base Instalada.

**Critério de conclusão do épico**
- Nenhum cadastro do catálogo é excluído.
- Nenhum Modelo fica sem Part Number e sem Código do Produto, ou com eles repetidos na empresa.
- A réplica nunca altera cadastro que já existe no destino.

---

### Como ler

- **"Desenvolver depois de"** indica só a ordem entre histórias deste arquivo.
- **Sem pendências no texto do Jira:** cada história traz só o que está decidido.
- **"(dado preparado no teste)":** cenário que usa dado de outra história ainda não entregue.
- **Autorização no servidor:** toda ação é conferida pelo servidor. A negação é registrada na auditoria.

#### Termos

- **Forma normalizada do nome:** sem os espaços das pontas, com os espaços internos reduzidos a um e sem diferenciar maiúsculas **[proposta]**.
- **Modelo em uso:** o Modelo que tem Ativo, em qualquer situação **[proposta]**.
- **Empresa de destino:** a empresa para a qual a réplica copia o cadastro. Para o administrador global, toda empresa Ativa; para os demais, as Ativas em que têm vínculo vigente e a permissão de incluir o cadastro. Nunca a empresa ativa.

#### Menu e telas

No grupo "Cadastros", a seção "Catálogo de Equipamentos" reúne "Fabricantes", "Tecnologias de Equipamento", "Tipos de Ativo" e "Modelos".

#### Permissões

| Módulo (`module_name`) | Ação | Para quê | Incluída em |
|---|---|---|---|
| `fabricantes`, `tecnologias`, `tipos_ativo`, `modelos_ativo` (já existem) | incluir | Cadastro; réplica, conferida em cada empresa de destino | CAT-01, CAT-02, CAT-03, CAT-04 |
| os mesmos | consultar | Lista e detalhe | CAT-01, CAT-02 |
| os mesmos | alterar | Edição e reativação | CAT-01, CAT-02 |
| os mesmos | excluir | Inativação | CAT-01, CAT-02 |

Nenhum papel recebe permissão nova.

*Ponto de retorno (não vai ao Jira): PH-03 — D-010 — o catálogo de permissões continua o atual: módulo com as ações consultar, incluir, alterar e excluir (Q-017 a). Os papéis atuais valem até a história de perfis por empresa do épico de usuários e acessos (Q-010 c). Ela cria os perfis de referência Consulta, Operação, Cadastros, Solicitações do OE e Administração, copia-os para cada empresa e define as permissões de cada perfil, inclusive as desta seção. Na réplica, a permissão em cada empresa de destino vem do perfil do usuário nela. Sem bloqueio do desenvolvimento.*

---

### O que já existe no código e o que é novo

| Item | Situação no código | História |
|---|---|---|
| `fabricantes`, `tecnologias`, `tipos_ativo` e `modelos_ativo` por empresa, nome com 160, único entre não excluídos, situação Ativo e Inativo | Existe (`backend/src/database/migrations/20260528170000_create_operational_foundation.ts:200-270`) | CAT-01, CAT-02 mudam |
| Comparação exata do nome: "Já existe um registro com este nome nesta Business Unit." | Existe (`backend/src/services/CadastrosAuxService.ts:131-143`) | CAT-01 muda |
| Código de Terceiros opcional (120) nos quatro cadastros; Part Number opcional (120), sem unicidade e editável | Existe (`backend/src/database/migrations/20260609200000_add_product_identifiers.ts:17-52`; `CadastrosAuxService.ts:490`, `:593-594`) | CAT-02 muda |
| Rotas `DELETE` dos quatro cadastros | Existe (`backend/src/api/routes/index.ts:112`, `:120`, `:128`, `:136`) | CAT-01, CAT-02 tiram |
| Réplica entre empresas | Não existe | CAT-03, CAT-04 |

---

### Subépicos e frentes de trabalho

| Subépico | Histórias | Frente | Rótulos |
|---|---|---|---|
| CAT.1 — Cadastro por empresa | CAT-01, CAT-02, CAT-05 e AJ-ABI-01 (esta na Frente 1, depois da ABI-14) | Frente 2 | `ep-cat`, `cat-1`, `frente-2` |
| CAT.2 — Réplica | CAT-03, CAT-04 | Frente 2 | `ep-cat`, `cat-2`, `frente-2` |

**Ordem sugerida:** CAT-01 → CAT-02 → CAT-05 → CAT-03 → CAT-04, depois das histórias de Projetos ([EP-PRJ-projetos.md](EP-PRJ-projetos.md)). A AJ-ABI-01 entra depois da ABI-14 ([ABI-integracao-OE.md](ABI-integracao-OE.md)), porque muda o estado operacional que a ABI-14 cria; no plano consolidado, ela fica na Frente 1, logo depois da ABI-14.

**Onde espera a outra frente:** a lista das empresas de destino (CAT-03) usa a situação da empresa (EMP-03) e o vínculo do usuário (AJ-USR-02), da Frente 1. Até a entrega delas, o cenário usa empresas e vínculos preparados no teste.

**Donos dos componentes comuns:**
- **CAT-01:** a forma normalizada do nome e a inativação do catálogo.
- **CAT-02:** a unicidade do Part Number e do Código do Produto, usada pela réplica.
- **CAT-03:** a liberação da leitura do catálogo e da gravação nas empresas de destino e o resultado por empresa, usados pela CAT-04.

---

### Verificações para o refinamento técnico (não copiar para o Jira)

1. **Gravação em outra empresa (CAT-03).** A Base Instalada confere a empresa por consulta (`backend/src/services/OperationalQueryScopes.ts:25-51`). A réplica precisa liberar, só durante a operação, as empresas de destino conferidas, e cada destino precisa de uma transação própria. Conferir com o OE: `Techub.OE.Application/Abstractions/ICrossTenantWrite.cs:5-25` e `Tenancy/TenantReplication.cs:69-118`.
2. **Unicidade normalizada.** Coluna gerada com o nome normalizado e índice único por empresa, sem o `active_unique_key`, porque a unicidade passa a valer também entre inativos. O índice e os tamanhos novos são criados pela migração da CAT-05, depois do relatório sem pendência; até lá, a CAT-01 e a CAT-02 conferem as regras na aplicação. O cadastro que continua excluído pela CAT-05 fica fora do índice.
3. **Novo OE para conferência:** `Techub.OE.Application/Catalog/CatalogEntryServices.cs:149-166`; `EquipmentModelReplication.cs:25-28` e `:143-162`; tela `features/catalog/CatalogEntryPage.tsx:298-318`.

---

### Subépico CAT.1 — Cadastro por empresa

#### CAT-01 — Fabricante, Tecnologia de Equipamento e Tipo de Ativo por empresa

*Origem: US-CAT-01 (redação); D-004 (Q-012); D-006; D-007 (Q-024 d, Q-029 a); ACH-TR-004 · Desenvolver depois de: —*

**História do usuário**
Como operador, quero cadastrar Fabricantes, Tecnologias de Equipamento e Tipos de Ativo sem duplicidade e inativá-los sem apagar, para manter o catálogo limpo e o histórico dos equipamentos.

**Descrição**
Entrega:
- o nome único na empresa pela forma normalizada, inclusive entre inativos;
- a inativação e a reativação, com justificativa, no lugar da exclusão;
- as opções de cadastro só com os Ativos;
- o histórico.

**Regras de negócio**

**Permissões:** `fabricantes`, `tecnologias` e `tipos_ativo` (já existem): incluir, consultar, alterar (edição e reativação) e excluir (inativação).

**Campos (os três cadastros)**

| Campo | Obrigatório | Regra |
|---|---|---|
| Nome | Sim | Até 120 caracteres. Único na empresa pela forma normalizada, ativo ou inativo |
| Código de Terceiros | Não | Até 120 caracteres |
| Situação | Sim | Ativo, na inclusão. Muda só pela inativação e pela reativação |

**Mensagens:**
- "Já existe fabricante cadastrado com este nome.";
- "Já existe tecnologia cadastrada com este nome.";
- "Já existe tipo de ativo cadastrado com este nome.".

**Edição:** o nome pode mudar mesmo em uso. A mudança fica no histórico.

**Dados atuais até a conversão (CAT-05)**
- A unicidade pela forma normalizada e os 120 caracteres são conferidos no nome incluído ou alterado.
- O nome já gravado e não alterado é aceito, mesmo repetido ou acima do tamanho, até a conversão da CAT-05 **[proposta]**.
- O índice único e o tamanho novo no banco são aplicados pela conversão da CAT-05, e não na entrega desta história.

**Inativação e reativação**
- Ações próprias, com confirmação e justificativa obrigatória de até 1000 caracteres, nas duas ações ("Informe a justificativa.") **[proposta]**.
- A ação que não cabe na situação atual não aparece. Chamada pela rota, é recusada com "Transição de situação não permitida para o fabricante.", "Transição de situação não permitida para a tecnologia." ou "Transição de situação não permitida para o tipo de ativo.".
- O cadastro Inativo sai das opções do Modelo e do Ativo. O já gravado continua aparecendo, com "(inativo)".
- Não há exclusão. As rotas de exclusão saem.

**Histórico:** inclusão, alteração (valores anterior e novo), inativação e reativação (com a justificativa), com usuário e data.

**Fluxo funcional**
1. O operador abre o cadastro e aciona "Novo".
2. Informa o nome e, se quiser, o Código de Terceiros.
3. A aplicação confere o nome normalizado e grava o cadastro como Ativo.

**Critérios de aceite**

1. **Unicidade**
   - Dado o Fabricante Inativo "Marca X", quando o operador cadastra "  marca   x ", então a aplicação recusa com a mensagem do fabricante.
   - Dada a Tecnologia "Laser" em outra empresa, quando o operador cadastra "Laser", então a Tecnologia é aceita.
   - Dados os Fabricantes atuais "Marca X" e "MARCA X", antes da conversão (CAT-05), quando o operador altera o Código de Terceiros de um deles, então a alteração é gravada.
   - Dados os Fabricantes atuais "Marca X" e "MARCA X", antes da conversão (CAT-05), quando o operador renomeia um deles para "Marca Y", então a alteração é gravada.
2. **Inativação**
   - Dado o Tipo de Ativo usado por um Modelo, quando o operador o inativa com justificativa, então ele fica Inativo, e o Modelo não muda.
   - Dado o Fabricante Inativo, quando o operador abre o cadastro de Modelo, então o Fabricante não aparece nas opções.
   - Dado um Modelo com o Fabricante Inativo, quando o operador abre o Modelo, então vê o Fabricante com "(inativo)".
   - Dado o Fabricante Inativo, quando o operador confirma a reativação sem justificativa, então a aplicação recusa com "Informe a justificativa.".
   - Dada a Tecnologia Ativa, quando a rota de reativação é chamada, então a aplicação recusa com "Transição de situação não permitida para a tecnologia.".
3. **Sem exclusão**
   - Dada a rota de exclusão de Fabricante, quando ela é chamada, então não existe mais.
4. **Permissão**
   - Dado um usuário sem a ação excluir em `tecnologias`, quando ele chama a inativação, então o servidor nega e registra a negação.

**Referência técnica (não copiar)**
- `backend/src/services/CadastrosAuxService.ts:125-163`; rotas em `backend/src/api/routes/index.ts:107-128`.
- OE: `openspec/specs/backend-equipment-catalog/spec.md:8-51`.

---

#### CAT-02 — Modelo com Part Number e Código do Produto únicos na empresa

*Origem: US-CAT-02 (redação); D-006; D-007 (Q-029 b e c); D-008 (Q-031) · Desenvolver depois de: CAT-01*

**História do usuário**
Como operador, quero que cada Modelo tenha Part Number e Código do Produto únicos na empresa, para que o Ativo, o Novo OE e o ERP identifiquem o mesmo produto, mesmo que outra empresa use o mesmo código para outro produto.

**Descrição**
Entrega:
- o Part Number obrigatório, único na empresa e imutável depois de gravado;
- o Código do Produto, que era o Código de Terceiros do Modelo, obrigatório e único na empresa;
- o Tipo de Ativo obrigatório, como hoje;
- o nome do Modelo sem unicidade;
- a trava da troca de Fabricante, Tecnologia, Tipo de Ativo e Código do Produto no Modelo em uso;
- a inativação e a reativação, no lugar da exclusão.

**Regras de negócio**

**Permissões:** `modelos_ativo` (já existe): incluir, consultar, alterar (edição e reativação) e excluir (inativação).

**Campos**

| Campo | Obrigatório | Regra |
|---|---|---|
| Fabricante | Sim | Ativo, da empresa, na inclusão e na troca. O valor já gravado e não alterado é aceito mesmo Inativo |
| Tecnologia de Equipamento | Sim | Ativa, da empresa, na inclusão e na troca. O valor já gravado e não alterado é aceito mesmo Inativo |
| Tipo de Ativo | Sim | Ativo, da empresa, na inclusão e na troca. O valor já gravado e não alterado é aceito mesmo Inativo |
| Nome | Sim | Até 120 caracteres. Pode repetir, com Part Numbers diferentes |
| Part Number | Sim | Até 60 caracteres. Único na empresa, sem diferenciar maiúsculas e sem os espaços das pontas, com a pontuação interna, ativo ou inativo. Não muda depois de gravado (regras abaixo) |
| Código do Produto | Sim | Até 40 caracteres **[proposta]**. Único na empresa, sem diferenciar maiúsculas e sem os espaços das pontas, ativo ou inativo. Muda só enquanto o Modelo não está em uso |
| Descrição | Não | Até 500 caracteres |
| Situação | Sim | Ativo, na inclusão |

**Mensagens:**
- "O campo Part Number é obrigatório.";
- "O campo Código do Produto é obrigatório.";
- "Já existe modelo com este Part Number na empresa.";
- "Já existe modelo com este Código do Produto na empresa.";
- Part Number na edição: "O Part Number não pode ser alterado.";
- Modelo em uso: "O modelo está em uso e não pode trocar Fabricante, Tecnologia nem Tipo de Ativo.";
- Código do Produto do Modelo em uso: "O modelo está em uso e não pode trocar o Código do Produto.".

**Modelo em uso:** o que tem Ativo, em qualquer situação **[proposta]**.

**Part Number depois do cadastro**
- O Part Number não muda depois de gravado.
- O Modelo sem Part Number recebe-o uma única vez, na edição, com as regras de unicidade.
- Até a conversão da CAT-05, o Part Number listado no relatório de verificação pode ser corrigido na edição. A correção vai para o histórico.

**Código do Produto depois do cadastro**
- Muda só enquanto o Modelo não está em uso (sem Ativo), como a troca de Fabricante, Tecnologia e Tipo de Ativo. Depois, não muda (D-008, Q-031). A troca vai para o histórico.
- **[proposta]** Até a conversão da CAT-05, o primeiro preenchimento e a correção do Código do Produto listado no relatório de verificação são permitidos mesmo no Modelo em uso, como no Part Number. A correção vai para o histórico. Depois da conversão, vale a trava acima.

**Dados atuais até a conversão (CAT-05)**
- A unicidade e os tamanhos desta história são conferidos no valor incluído ou alterado.
- O valor já gravado e não alterado é aceito, mesmo repetido ou acima do tamanho, até a conversão da CAT-05 **[proposta]**.
- O índice único e os tamanhos novos no banco são aplicados pela conversão da CAT-05, e não na entrega desta história.

**Inativação e reativação:** as regras da CAT-01, com justificativa obrigatória nas duas ações. A ação que não cabe na situação atual não aparece; chamada pela rota, é recusada com "Transição de situação não permitida para o modelo.". O Modelo Inativo sai das opções do Ativo.

**Fluxo funcional**
1. O operador abre "Modelos" e aciona "Novo".
2. Escolhe Fabricante, Tecnologia e Tipo de Ativo e informa nome, Part Number e Código do Produto.
3. A aplicação confere os obrigatórios e a unicidade e grava o Modelo como Ativo.

**Critérios de aceite**

1. **Unicidade**
   - Dado o Modelo Inativo com Part Number "PN-001", quando o operador cadastra " pn-001", então a aplicação recusa com a mensagem do Part Number.
   - Dado o Part Number "PN-001" em outra empresa, para outro produto, quando o operador cadastra "PN-001", então o Modelo é aceito.
   - Dado o Código do Produto "PRD-10" na empresa, quando o operador cadastra outro Modelo com "PRD-10", então a aplicação recusa.
   - Dados dois Modelos com o mesmo nome e Part Numbers diferentes, quando o operador grava o segundo, então ele é aceito.
2. **Obrigatórios**
   - Dado o Código do Produto vazio, quando o operador grava, então a aplicação recusa com a mensagem do Código do Produto.
3. **Imutável e em uso**
   - Dado um Modelo gravado com Part Number, fora do relatório da CAT-05, quando a rota de edição recebe outro Part Number, então a aplicação recusa com a mensagem do Part Number.
   - Dado um Modelo sem Part Number, quando o operador informa "PN-002" na edição, então o Part Number é gravado e não muda nas edições seguintes.
   - Dado um Modelo listado no relatório da CAT-05 com Part Number repetido, antes da conversão, quando o operador corrige o Part Number, então a correção é gravada, e o histórico mostra o valor anterior e o novo (dado preparado no teste).
   - Dado um Modelo com um Ativo Baixado, quando o operador troca o Tipo de Ativo, então a aplicação recusa com a mensagem do Modelo em uso.
   - Dado um Modelo sem Ativo, quando o operador troca o Fabricante, então a troca é aceita.
   - Dado um Modelo sem Ativo, quando o operador troca o Código do Produto, então a troca é aceita e vai para o histórico.
   - Dado um Modelo com um Ativo, fora do relatório da CAT-05, quando a rota de edição recebe outro Código do Produto, então a aplicação recusa com "O modelo está em uso e não pode trocar o Código do Produto.".
   - Dado um Modelo com um Ativo e sem Código do Produto, listado no relatório da CAT-05, antes da conversão, quando o operador informa "PRD-11", então o Código do Produto é gravado e vai para o histórico (dado preparado no teste).
   - Dado um Modelo com um Ativo e o Código do Produto "PRD-10" repetido, listado no relatório da CAT-05, antes da conversão, quando o operador o corrige para "PRD-12", então a correção é gravada, e o histórico mostra o valor anterior e o novo (dado preparado no teste).
   - Dado o mesmo Modelo depois da conversão, quando a rota de edição recebe outro Código do Produto, então a aplicação recusa com "O modelo está em uso e não pode trocar o Código do Produto." (dado preparado no teste).
   - Dado um Modelo em uso com o Tipo de Ativo Inativo, quando o operador altera a Descrição, então a alteração é gravada.
   - Dado um Modelo sem Ativo, quando o operador troca o Fabricante por um Fabricante Inativo, então a aplicação recusa.
   - Dados dois Modelos atuais com o mesmo Part Number, antes da conversão (CAT-05), quando o operador altera a Descrição de um deles, então a alteração é gravada.
4. **Situação**
   - Dado o Modelo Inativo, quando a rota de inativação é chamada, então a aplicação recusa com "Transição de situação não permitida para o modelo.".
   - Dado o Modelo Inativo, quando o operador confirma a reativação sem justificativa, então a aplicação recusa com "Informe a justificativa.".

**Referência técnica (não copiar)**
- `backend/src/database/migrations/20260609200000_add_product_identifiers.ts:39-52`; `backend/src/services/CadastrosAuxService.ts:490` e `:593-594`; rotas em `backend/src/api/routes/index.ts:131-136`.
- O índice único do nome do Modelo (`ux_modelos_ativo_bu_nome_active`) sai.
- OE: `openspec/specs/backend-equipment-catalog/spec.md:53-85` e `:109-122`.

---

#### CAT-05 — Conversão do catálogo atual

*Origem: redação EP-CAT, seção 3; D-007 (Q-029 c) · Desenvolver depois de: CAT-02*

**História do usuário**
Como responsável pelos cadastros, quero converter o catálogo atual para as regras novas sem gerar código nem perder dado, para que todo Modelo tenha Part Number e Código do Produto válidos.

**Descrição**
Entrega o relatório de verificação, com os tamanhos e a unicidade da CAT-01 e da CAT-02, a conversão, o índice único e os tamanhos novos no banco e o tratamento dos cadastros excluídos.

**Regras de negócio**

**Permissões:** a conversão roda como migração. O relatório é consultado por quem tem `modelos_ativo` consultar.

**Relatório de verificação** (antes de converter, sem gerar código nem cortar valor)
- Modelo sem Part Number ou sem Código de Terceiros.
- Part Number ou Código de Terceiros repetido na empresa, sem diferenciar maiúsculas e sem os espaços das pontas, inclusive com cadastro excluído que tem uso.
- Código de Terceiros do Modelo com mais de 40 caracteres.
- Part Number com mais de 60 caracteres.
- Fabricante, Tecnologia ou Modelo com nome acima de 120 caracteres.
- Tipo de Ativo com nome acima de 120 caracteres.
- Fabricante, Tecnologia ou Tipo de Ativo com nome repetido pela forma normalizada, inclusive com cadastro excluído que tem uso.

**Cadastro excluído que repete outro** **[proposta]**
- O cadastro excluído logicamente que repete o código ou o nome de outro, e que não tem uso (ciclo, Modelo, Ativo ou NF), continua excluído. Fica fora da conversão e fora da unicidade.
- O que tem uso vai ao relatório como impedimento.

**Conversão**
- Só roda sem pendência no relatório. As pendências são corrigidas na tela antes.
- **[proposta]** O Código do Produto listado no relatório é preenchido ou corrigido na edição da CAT-02 mesmo no Modelo em uso. Depois da conversão, vale a trava do Modelo em uso (D-008, Q-031).
- O Código de Terceiros do Modelo passa a ser o Código do Produto, sem mudar o valor.
- O cadastro excluído logicamente vira Inativo, com o histórico, salvo o que continua excluído pela regra acima.
- Aplica no banco o índice único e os tamanhos novos da CAT-01 e da CAT-02.

**Fluxo funcional**
1. O responsável roda o relatório em homologação, com a base real.
2. Corrige as pendências na tela.
3. Roda a conversão.

**Critérios de aceite**

1. **Relatório**
   - Dado um Modelo sem Part Number, quando o relatório roda, então o Modelo aparece com "Part Number não informado".
   - Dados os Fabricantes "Marca X", Ativo, e "MARCA X", excluído e usado por um Modelo, quando o relatório roda, então os dois aparecem como nome repetido.
   - Dado um Tipo de Ativo com nome de 130 caracteres, quando o relatório roda, então ele aparece como nome acima de 120 caracteres.
   - Dado um Modelo com Part Number de 70 caracteres, quando o relatório roda, então ele aparece como Part Number acima de 60 caracteres.
2. **Conversão**
   - Dado o relatório com pendência, quando a conversão é acionada, então ela não roda e informa as pendências.
   - Dado o Modelo com Código de Terceiros "PRD-10", quando a conversão roda, então o Código do Produto do Modelo é "PRD-10".
   - Dado um Modelo com Ativo, listado no relatório sem Código de Terceiros, quando o operador informa o código na edição e o relatório roda de novo, então o Modelo sai do relatório.
   - Dado um Fabricante excluído, sem nome repetido, quando a conversão roda, então ele fica Inativo e volta às consultas.
   - Dados os Fabricantes "Marca X", Ativo, e "MARCA X", excluído e sem uso, quando a conversão roda, então "MARCA X" continua excluído, não aparece no relatório, e a conversão roda.
   - Dado o relatório sem pendência, quando a conversão roda, então o banco passa a recusar o nome repetido pela forma normalizada e o nome acima de 120 caracteres.

**Referência técnica (não copiar)**
- Mesmo padrão de relatório da ABI-12 ([ABI-integracao-OE.md](ABI-integracao-OE.md)).
- O OE gerou códigos `HOMOLOG-0001` na homologação dele (`openspec/specs/backend-equipment-catalog/spec.md:191-200`). Aqui, a decisão é não gerar.

---

#### AJ-ABI-01 — [Ajuste ABI] Código do Produto do Modelo nas mensagens ao Novo OE

*Origem: D-007 (Q-029 c); `analise/integracao-OE.md`, seções 3 e 7.4 · Desenvolver depois de: CAT-02*

**História do usuário**
Como responsável pela integração, quero que o Modelo vá ao Novo OE com o Código do Produto, para que o OE consiga criar o Modelo que ainda não tem.

**Descrição**
Entrega o Código do Produto no bloco `cadastros.modelo` do estado operacional do ciclo (ABI-14) e nas mensagens que levam o Modelo.

**Regras de negócio**

**Permissões:** não se aplica. É conteúdo de mensagem.

- O bloco `cadastros.modelo` passa a ter `codigoProduto`, com o Código do Produto do Modelo, ao lado de `partNumber`, `nome`, `fabricante` e `tecnologia`.
- O Tipo de Ativo não vai ao OE: o Modelo do OE não o tem.
- O OE continua encontrando o Modelo pelo Part Number. O Código do Produto é usado quando o OE precisa criar o Modelo.

**Fluxo funcional**
1. A aplicação monta o estado operacional do ciclo.
2. Inclui o Código do Produto no bloco do Modelo.

**Critérios de aceite**

1. **Mensagem**
   - Dado um ciclo com o Modelo de Part Number "PN-001" e Código do Produto "PRD-10", quando o estado operacional é gerado, então `cadastros.modelo.codigoProduto` é "PRD-10".
   - Dado o mesmo ciclo, quando o estado operacional é gerado, então o bloco do Modelo não tem o Tipo de Ativo.

**Referência técnica (não copiar)**
- Mapeamento: `analise/integracao-OE.md`, linha 95 (Modelo) e linha 167 (`cadastros.modelo`), com os exemplos das linhas 322 e 364.
- História de origem: ABI-14 ([ABI-integracao-OE.md](ABI-integracao-OE.md)).

---

### Subépico CAT.2 — Réplica

#### CAT-03 — Réplica de Fabricante, Tecnologia de Equipamento e Tipo de Ativo

*Origem: US-CAT-03-RF1 e RF3 (redação); D-006; D-007 (Q-029 a) · Desenvolver depois de: CAT-01*

**História do usuário**
Como operador que atua em várias empresas, quero copiar um Fabricante, uma Tecnologia ou um Tipo de Ativo para outras empresas, para não cadastrar o mesmo dado várias vezes, sem misturar o registro de uma empresa com o de outra.

**Descrição**
Entrega:
- "Replicar também para", no cadastro, e "Replicar", na lista;
- a lista das empresas de destino, com as desabilitadas e o motivo;
- a leitura do catálogo das empresas de destino, para a lista de destinos e a seção "Empresas com este cadastro";
- a gravação em cada destino numa operação própria, liberada só para os destinos da operação;
- o resultado por empresa e a trilha;
- a seção "Empresas com este cadastro" no detalhe **[sugestão]**.

**Regras de negócio**

**Permissões:** a ação incluir do cadastro, conferida em cada empresa de destino.

**Acionamento:** "Replicar também para", no cadastro, e "Replicar", na lista. O cadastro de origem precisa estar Ativo.

**Empresas de destino**
- Administrador global: todas as empresas Ativas, menos a ativa.
- Demais usuários: as Ativas em que têm vínculo vigente e a ação incluir do cadastro, menos a ativa.
- A empresa que já tem o cadastro com o mesmo nome normalizado, ativo ou inativo, aparece desabilitada, com "(já possui fabricante com este nome)", "(já possui tecnologia com este nome)" ou "(já possui tipo de ativo com este nome)".

**Cópia**
- Cria no destino um registro novo, Ativo, com os mesmos atributos e com ID e auditoria próprios.
- Não copia histórico. Alterações futuras na origem não mudam as cópias.
- Nunca altera nem reativa cadastro do destino.

**Gravação**
- Cada empresa de destino é gravada numa operação própria. A falha numa não desfaz as outras nem a origem.
- A gravação em outra empresa só é aceita para as empresas de destino conferidas nesta operação (exceção da CTX-06).
- A leitura do catálogo de outra empresa só é feita para a lista de destinos, para a prévia (CAT-04) e para a seção "Empresas com este cadastro", que lê só o nome normalizado nas empresas disponíveis para o usuário (exceção da CTX-06).

**Resultado por empresa**

| Resultado | Quando | Motivo |
|---|---|---|
| criado | A cópia foi gravada | — |
| impedido | O destino já tem o cadastro | O da lista de destinos, por exemplo "(já possui fabricante com este nome)" |
| não permitido | O usuário não tem a ação incluir no destino | "Empresa fora da sua administração." |
| negado | O servidor recusou o destino na conferência da operação (por exemplo, empresa que deixou de estar Ativa) | "A empresa não está disponível para a réplica." **[proposta]** |
| falha | Erro na gravação | "Não foi possível gravar nesta empresa." |

- A empresa desmarcada aparece como "Não executado: desmarcado".

**Trilha:** a cópia criada em cada destino e a tentativa negada, com usuário, empresa de origem, empresa de destino e cadastro.

**Empresas com este cadastro [sugestão]:** no detalhe, a seção só leitura lista, no formato "CÓDIGO - Nome", as outras empresas disponíveis para o usuário que têm o mesmo nome normalizado. Sem nenhuma: "Nenhuma outra empresa tem este cadastro.".

**Fluxo funcional**
1. O operador aciona "Replicar" ou marca "Replicar também para" ao cadastrar.
2. A aplicação mostra as empresas de destino, com as desabilitadas e o motivo.
3. O operador marca as empresas e confirma.
4. A aplicação grava cada destino e mostra o resultado por empresa.

**Critérios de aceite**

1. **Destinos**
   - Dado um usuário com vínculo em A e B e a ação incluir em `fabricantes` só em B, quando ele replica um Fabricante de A, então só B aparece habilitada.
   - Dado que B já tem o Fabricante "Marca X" Inativo, quando o usuário replica "Marca X" de A, então B aparece desabilitada com o motivo, e "Marca X" continua Inativo em B.
2. **Cópia**
   - Dada a réplica de A para B, quando ela termina, então B tem um Fabricante novo e Ativo, e a alteração seguinte do nome em A não muda B.
3. **Falha isolada**
   - Dada a réplica para B e C, com falha em C (dado preparado no teste), quando ela termina, então a cópia em B existe, e o resultado mostra C com "falha" e o motivo.
4. **Isolamento**
   - Dada uma gravação em B fora de uma operação de réplica, quando a rota é chamada a partir de A, então a resposta é 404, como na CTX-06.
5. **Resultado e origem**
   - Dado um usuário com vínculo em A e B, sem a ação incluir em `fabricantes` em B, quando a rota da réplica recebe B, então o resultado mostra B com "não permitido" e "Empresa fora da sua administração.", e nada é gravado em B.
   - Dada a empresa C Bloqueada enviada à rota da réplica, quando a operação é conferida, então o resultado mostra C com "negado" e "A empresa não está disponível para a réplica.", e nada é gravado em C.
   - Dado o Fabricante Inativo em A, quando o operador tenta replicá-lo, então a réplica não é aceita, e nada é gravado nos destinos.
6. **Trilha**
   - Dada a réplica negada em D, quando ela termina, então a trilha registra a tentativa negada.

**Referência técnica (não copiar)**
- Ver "Verificações para o refinamento técnico", item 1.
- OE: `openspec/specs/backend-equipment-catalog/spec.md:169-189`; `frontend-equipment-catalog/spec.md:56-83`.

---

#### CAT-04 — Réplica do Modelo com prévia e dependências

*Origem: US-CAT-03-RF2 (redação); D-006; D-007 (Q-029 a, b e c) · Desenvolver depois de: CAT-03*

**História do usuário**
Como operador que atua em várias empresas, quero copiar um Modelo para outras empresas, vendo antes o que vai acontecer em cada uma e criando junto o Fabricante, a Tecnologia e o Tipo de Ativo que faltarem, para cadastrar o produto uma vez só.

**Descrição**
Entrega a prévia por empresa, a criação confirmada das dependências e a réplica do Modelo, com as regras da CAT-03.

**Regras de negócio**

**Permissões:** `modelos_ativo` incluir em cada empresa de destino; para criar uma dependência, a ação incluir do cadastro dela no destino.

**Prévia por empresa de destino**
- **Impedida:**
  - o destino já tem o Part Number: "Part Number já existe" ou "Part Number já existe, porém inativo";
  - o destino já tem o Código do Produto: "Código do Produto já existe";
  - a dependência existe no destino, mas Inativa: "{Cadastro} inativo no destino";
  - a dependência existe no destino com Código de Terceiros preenchido e diferente do da origem, também preenchido: "{Cadastro} com Código de Terceiros diferente no destino". Código vazio de um dos lados não impede;
  - falta a permissão do Modelo ou da dependência que precisaria ser criada.
- **Disponível:** nos demais casos, com "(cria Fabricante X)", "(cria Tecnologia Y)" e "(cria Tipo de Ativo Z)" para as dependências que faltam.

**Dependências**
- A que falta no destino é criada junto, depois da confirmação do operador.
- A que existe no destino, Ativa, com o mesmo nome normalizado e código compatível, é reaproveitada.
- Nunca sobrescreve cadastro do destino, nunca reativa cadastro inativo e nunca copia Ativo.

**Gravação, resultado e trilha:** as da CAT-03. As dependências criadas entram na mesma operação do destino.

**Fluxo funcional**
1. O operador aciona "Replicar" no Modelo.
2. A aplicação mostra a prévia de cada empresa.
3. O operador marca as empresas disponíveis e confirma a criação das dependências.
4. A aplicação grava cada destino e mostra o resultado.

**Critérios de aceite**

1. **Prévia**
   - Dado o Modelo "PN-001" e a empresa B com "PN-001" Inativo, quando o operador abre a réplica, então B aparece impedida com "Part Number já existe, porém inativo".
   - Dado que B não tem o Fabricante do Modelo, quando o operador abre a réplica, então B aparece disponível com "(cria Fabricante X)".
   - Dado que B tem a Tecnologia do Modelo Inativa, quando o operador abre a réplica, então B aparece impedida.
2. **Dependências**
   - Dada a réplica para B com "(cria Fabricante X)", quando o operador confirma, então B passa a ter o Fabricante X e o Modelo, ambos Ativos.
   - Dado que B tem o Tipo de Ativo com o mesmo nome, Ativo e sem Código de Terceiros, quando o operador replica, então o Modelo em B usa esse Tipo, sem criar outro.
   - Dado um usuário sem a ação incluir em `fabricantes` em B, quando o Modelo precisa criar o Fabricante em B, então B aparece impedida por permissão.
3. **Sem Ativo**
   - Dado o Modelo com Ativos em A, quando a réplica para B termina, então B não tem nenhum Ativo novo.

**Referência técnica (não copiar)**
- OE: `openspec/specs/backend-equipment-catalog/spec.md:139-152`; `frontend-equipment-catalog/spec.md:63-76`; `Techub.OE.Application/Catalog/EquipmentModelReplication.cs:25-28` e `:143-162`.

---

## Épico 4 — Gestão de Clientes — Cliente (loja) e Vínculo de Cliente

*Arquivo de trabalho: [EP-CLI-clientes.md](EP-CLI-clientes.md)*

### Notas do épico

- **Data:** 25/11/2026. Atualizada em 26/11/2026 pela revisão e pela D-005 ([registro das correções](../revisao/2026-11-26-correcoes.md), lote 1 e "D-005 — lote A") e, no mesmo dia, pela D-007: CNPJ também alfanumérico (CLI-01), situação só pela ação, com justificativa (CLI-02 e CLI-06), e a CLI-08 nova (origem). O Projeto ativo nas telas de Clientes e de Vínculos está na AJ-CLI-01, em [EP-EMP-empresas.md](EP-EMP-empresas.md).
- **Sistema:** aplicação de Base Instalada. As histórias são cadastradas no projeto do Jira dessa aplicação.
- **Base:**
  - a redação do épico ([EP-CLI-clientes.md](../redacao/EP-CLI-clientes.md));
  - as decisões D-001, D-003, D-004 e D-005 ([decisoes.md](../decisoes.md));
  - o Épico 04 – Gestão de Clientes do Novo OE (`ws-novo-oe/analise/texto/Especificacao Techub Connect Closing Engine Consolidada 06112026.md`, linhas 2219-2670) e a implementação dele (`ws-novo-oe/aplicacao/techub-oe-development/openspec/specs/backend-client-management` e `backend-client-link-management`);
  - o código da aplicação de Base Instalada, na cópia local em `aplicacao/`.
- **Situação:** nenhuma história deste arquivo está no Jira.
- **Inventário:** 12 histórias.
  - CLI-01 a CLI-08, deste épico;
  - as histórias de ajuste AJ-BI-01, AJ-PRJ-01, AJ-CTR-01 e AJ-API-01.
- **Formato:** só histórias, no template do Jira: História do usuário, Descrição, Regras de negócio, Fluxo funcional e Critérios de aceite. A "Referência técnica (não copiar)" de cada história pode virar comentário.
- **Identificadores:** CLI-01 a CLI-07 e as AJ são **provisórios**. Depois do cadastro, troque-os pelas chaves do Jira.
- **Rótulos:**
  - `ep-cli` em todas;
  - o do subépico: `cli-1`, `cli-2` ou `cli-3`;
  - o da frente: `frente-1` ou `frente-2`.
- **Histórias de ajuste em outros épicos:** o que este épico muda em outros épicos entra só por histórias novas, sem alterar história existente. Estão no fim deste arquivo, com o título "[Ajuste EP-xx]".
- **Relação com as histórias ABI** ([ABI-integracao-OE.md](ABI-integracao-OE.md), a versão que vale; a do workspace do Novo OE não é usada). Nenhuma delas está no Jira.
  - A **ABI-11** ("Código de Terceiros da localidade no formato do OE") está substituída pela CLI-01, pela CLI-02 e pela CLI-07: o código passa a ser do Cliente (loja). Ela não vai ao Jira.
  - A **ABI-10** já fala em loja:
    - em Ativo, ela exige o Cliente (loja) com Código de Terceiros;
    - na conferência para o OE, ela verifica "Loja ausente", "Loja inativa" e "Vínculo de Cliente ausente".
- **Rodada 3 de perguntas (Q-018 a Q-023):** decidida na D-005 (26/11/2026). As regras decididas estão nas histórias, e as traduções da decisão estão nos itens 10 e 11. Na seção Permissões, o catálogo continua o atual, e os perfis por empresa vêm no épico de usuários e acessos (D-010; PH-03).

### Épico — texto para o Jira

**Nome:** Gestão de Clientes — Cliente (loja) e Vínculo de Cliente no modelo do Novo OE

**Objetivo**
Fazer cada loja ser um Cliente, identificado pelo Código de Terceiros do Protheus, e ligar a loja aos Projetos e Contratos por um Vínculo de Cliente com vigência. É o mesmo conceito, com as mesmas telas, do Novo OE.

**Contexto**
- **Hoje:**
  - o Cliente é a empresa, com o endereço numa linha só;
  - a loja é a Localidade, um cadastro abaixo do Cliente;
  - a empresa se liga aos Projetos e aos Contratos por duas listas sem vigência;
  - o ciclo guarda o cliente e a localidade.
- **Decisão (D-001, D-003 e D-004):**
  - a loja é o próprio Cliente, como no Novo OE e no Protheus;
  - a Localidade deixa de existir;
  - o vínculo com Projeto e Contrato passa a ser da loja, com vigência;
  - os dados e o histórico atuais são preservados.

**Escopo**
- **CLI.1 — Cadastro e consulta do Cliente (loja):**
  - campos do Novo OE, com endereço em campos e Código de Terceiros `CCCCCC/LL`;
  - unicidade por CNPJ e endereço;
  - trava do código;
  - consulta com busca, filtros e lojas da mesma rede.
- **CLI.2 — Vínculo de Cliente:**
  - cadastro, edição, encerramento e tela "Vínculos de Clientes";
  - inativação e reativação do Cliente.
- **CLI.3 — Conversão e ajustes:**
  - conversão das Localidades e dos vínculos atuais;
  - a loja no ciclo;
  - os vínculos no Projeto e no Contrato;
  - a importação do escopo contratado.

**Fora do escopo**
- A integração com o Novo OE (histórias ABI).
- As demais regras de Projeto, Contrato, Aditivo, Ativo e ciclo (status, transições e campos por status), que vêm nas histórias desses épicos.
- A exportação das listas.

**Critério de conclusão do épico**
- Nenhuma tela, rota ou consulta usa a Localidade.
- Toda loja é um Cliente com o endereço em campos.
- Todo ciclo com loja aponta para um Cliente (loja) com Vínculo de Cliente vigente na data das operações que conferem o vínculo (AJ-BI-01).
- Nenhum dado das Localidades e dos vínculos antigos se perdeu na conversão.

---

### Como ler

- **"Desenvolver depois de"** indica só a ordem de desenvolvimento entre histórias deste arquivo.
- **Sem pendências no texto do Jira:** cada história traz só o que está decidido e funciona sozinha.
- **"(dado preparado no teste)":** cenário que usa dado de outra história ainda não entregue, preparado no ambiente de teste. Quando a história de origem for entregue, o cenário é repetido com o dado real.
- **Nomes de tela e de campo:** os da especificação. O nome da coluna atual vem entre crases quando ajuda o desenvolvimento.
- **Autorização no servidor:** toda ação e consulta é conferida pelo servidor, independentemente do que a tela mostra. A negação é registrada na auditoria, como já é feito hoje.
- **Unidade de negócio:** todas as consultas e operações respeitam a unidade de negócio ativa e os Projetos permitidos ao usuário, como as telas atuais.

#### Termos

- **Cliente (loja):** cada registro de Cliente é uma loja, a unidade física onde os ativos estão instalados. Não há cadastro de Loja, Localidade ou Empresa separado.
- **Código de Terceiros:** código da loja no Protheus, no formato `CCCCCC/LL` (código do cliente e código da loja). É a chave da loja entre a aplicação, o Novo OE e o Protheus.
- **Rede:** as lojas com o mesmo código do cliente (os 6 dígitos antes da barra no Código de Terceiros) ou com a mesma raiz de CNPJ (os 8 primeiros dígitos).
- **Vínculo de Cliente:** a ligação da loja com um Projeto e, opcionalmente, com um Contrato desse Projeto, com Vigência Inicial e Final. O vínculo sem Contrato vale para qualquer Contrato do Projeto.
- **Vínculo vigente numa data:** vínculo cuja vigência cobre a data: a Vigência Inicial é igual ou anterior à data, e a Vigência Final é vazia ou igual ou posterior à data. Conta o vínculo Ativo e também o encerrado depois da data. Não conta o vínculo "Encerrado antes do início" **[proposta]** (CLI-06), em nenhuma data.
- **Ciclo vigente:** ciclo em Pendente, Em implantação ou Ativo, como na ABI.
- **Ciclo não encerrado:** ciclo com status diferente de Encerrado e Cancelado, inclusive Pendente. O status legado Inativo deixa de existir: a migração da ABI-07 o converte em Encerrado. As travas do vínculo e da inativação (D-003 c) usam este termo, e não "ciclo vigente".

#### Menu e telas

No grupo "Cadastros", a seção "Gestão de Clientes" reúne as telas "Clientes" e "Vínculos de Clientes". O título de cada tela é o mesmo nome do menu, como no Novo OE. A tela "Localidades" sai (CLI-07).

O grupo "Cadastros" tem também "Projetos", "Contratos" e "Aditivos". O item "Aditivos" abre a tela "Contratos" já filtrada pelo tipo Aditivo, com acesso ao Contrato de origem (D-005, Q-023 d). Essa entrega vem com as histórias de Contratos.

#### Permissões

A aplicação usa permissões por módulo, com as ações consultar (`can_read`), incluir (`can_create`), alterar (`can_update`) e excluir (`can_delete`). Cada história inclui no catálogo as permissões que entrega.

| Módulo (`module_name`) | Ação | Para quê | Incluída em |
|---|---|---|---|
| `clientes` (já existe) | incluir | Cadastro do Cliente (loja); criação da loja na importação do escopo (AJ-API-01) | CLI-01 |
| `clientes` (já existe) | alterar | Edição e reativação | CLI-02, CLI-06 |
| `clientes` (já existe) | excluir | Inativação | CLI-06 |
| `clientes` (já existe) | consultar | Lista e detalhe | CLI-03 |
| `vinculos_clientes` (novo) | consultar | Tela "Vínculos de Clientes" e vínculos no detalhe do Cliente e do Projeto | CLI-04 |
| `vinculos_clientes` (novo) | incluir | Novo vínculo; criação do vínculo na importação do escopo (AJ-API-01) | CLI-04 |
| `vinculos_clientes` (novo) | alterar | Edição e encerramento do vínculo | CLI-04, CLI-05 |
| `localidades` (sai) | — | Sai do catálogo com a tela | CLI-07 |

O papel Administrador recebe as permissões novas com todas as ações, num seed próprio, como o `20260616000001_webhook_permissions_seed.ts`. O módulo `vinculos_clientes` não entra nas listas do `00_system_seed.ts`, que dão ações ao Operador e ao Visualizador em todo módulo operacional. Os demais papéis não recebem nada automaticamente: o administrador atribui. Na conversão (CLI-07), ninguém recebe permissão automaticamente: quem tinha a permissão `localidades` não ganha ação em `clientes` nem em `vinculos_clientes`, e o administrador atribui essas permissões.

*Ponto de retorno (não vai ao Jira): PH-03 — D-010 — o catálogo de permissões continua o atual: módulo com as ações consultar, incluir, alterar e excluir (Q-017 a). Os papéis atuais valem até a história de perfis por empresa do épico de usuários e acessos (Q-010 c). Ela cria os perfis de referência Consulta, Operação, Cadastros, Solicitações do OE e Administração, copia-os para cada empresa e define as permissões de cada perfil, inclusive as desta seção. Sem bloqueio do desenvolvimento.*

---

### O que já existe no código e o que é novo

| Item | Situação no código | História |
|---|---|---|
| Cadastro de Cliente com Razão Social, Nome Fantasia, CNPJ, um `endereco` e `codigo_terceiros` opcional | Existe (`backend/src/services/ClientesService.ts:149-205`; `backend/src/database/migrations/20260528170000_create_operational_foundation.ts:73-91`) | CLI-01 muda |
| CNPJ conferido só por 14 dígitos | Existe (`ClientesService.ts:52-53`) | CLI-01 muda |
| Projetos e Contratos escolhidos no formulário do Cliente | Existe (`frontend/src/pages/Clientes.tsx:45-57`; rotas `POST/DELETE /v1/clientes/:id/projetos/:projetoId` e `/contratos/:contratoId`) | CLI-01 tira; CLI-07 converte |
| Clientes escolhidos no formulário do Projeto | Existe (`backend/src/services/ProjetosService.ts:311-386`) | AJ-PRJ-01 tira |
| Cadastro de Localidade, filho do Cliente, com tipo, endereço em campos, responsável e `codigo_terceiros` | Existe (`backend/src/database/migrations/20260604000000_create_localidades.ts`; `frontend/src/pages/Localidades.tsx`) | CLI-07 converte e tira |
| Vínculos `cliente_projetos` e `cliente_contratos`, com indicador `ativo` e sem vigência | Existem (`20260528170000_create_operational_foundation.ts:143-199`) | CLI-04 cria o novo; CLI-07 converte |
| Inativação do Cliente com `deleted_at`, que esconde o registro | Existe (`ClientesService.ts:312-355`) | CLI-06 muda |
| Ciclo com `cliente_id` e `localidade_id`, conferindo os vínculos da empresa | Existe (`backend/src/services/BaseInstaladaService.ts:1707-1731`; `frontend/src/pages/BaseInstalada.tsx:660-695`) | AJ-BI-01 muda |
| Importação do escopo contratado, que cria Cliente, Localidade e vínculo com o Projeto | Existe (`backend/src/services/IntegracaoEscopoService.ts:401`, `:515-575`, `:629-633`, `:678`) | AJ-API-01 muda |
| Tela "Vínculos de Clientes", vínculo com vigência, encerramento e filtro de rede | Não existe | CLI-03, CLI-04, CLI-05 |

---

### Subépicos e frentes de trabalho

| Subépico | Histórias | Frente | Rótulos |
|---|---|---|---|
| CLI.1 — Cadastro e consulta do Cliente (loja) | CLI-01 a CLI-03 e CLI-08 | Frente 1 | `ep-cli`, `cli-1`, `frente-1` |
| CLI.2 — Vínculo de Cliente | CLI-04 a CLI-06 | Frente 2 | `ep-cli`, `cli-2`, `frente-2` |
| CLI.3 — Conversão e ajustes | CLI-07 e AJ-API-01 | Frente 1 | `ep-cli`, `cli-3`, `frente-1` |
| CLI.3 — Conversão e ajustes | AJ-PRJ-01, AJ-CTR-01 e AJ-BI-01 | Frente 2 | `ep-cli`, `cli-3`, `frente-2` |

**Ordem sugerida:**
- **Frente 1:** CLI-01 → CLI-02 → CLI-03 → CLI-08 → CLI-07 → AJ-API-01.
- **Frente 2:** CLI-04 → CLI-05 → CLI-06 → AJ-PRJ-01 → AJ-CTR-01 → AJ-BI-01.

**Onde uma frente espera a outra:**
- A CLI-07 (Frente 1) converte os vínculos antigos na tabela da CLI-04 (Frente 2). A CLI-04 é a primeira da Frente 2 e fica pronta antes.
- A AJ-BI-01 (Frente 2) tira a Localidade do ciclo, depois da conversão da CLI-07 (Frente 1). Por isso, ela é a última da Frente 2.
- As rotas `GET /v1/clientes/:id/projetos`, `GET /v1/clientes/:id/contratos` e `/v1/lookups/localidades` saem na AJ-BI-01 (Frente 2), e não na CLI-07 (Frente 1). O formulário e o filtro do ciclo as usam até a AJ-BI-01. Entre a entrega da CLI-07 e a da AJ-BI-01, elas continuam.
- A AJ-API-01 (Frente 1) cria Vínculos de Cliente (CLI-04) e usa os campos da CLI-01.
- O filtro por Projeto e Contrato da CLI-03 usa os vínculos da CLI-04: até a entrega dela, o cenário usa dado preparado no teste.

**Donos dos componentes comuns:**
- **CLI-01:** os campos do Cliente (loja), o formato e a unicidade do Código de Terceiros e a unicidade de CNPJ e endereço. As outras histórias usam a mesma validação.
- **CLI-04:** a tabela e as regras do Vínculo de Cliente e a verificação "vínculo vigente numa data". A AJ-BI-01, a CLI-05 e a AJ-API-01 usam essa verificação.
- **CLI-05:** a verificação "ciclo sem vínculo", usada também na edição do vínculo (CLI-04) e na inativação (CLI-06).

---

### Verificações para o refinamento técnico (não copiar para o Jira)

1. **Unicidade de CNPJ e endereço (CLI-01).** Hoje o índice é por BU, CNPJ e `endereco`, e só entre não excluídos (`20260528170000_create_operational_foundation.ts:91`). O novo índice compara logradouro, número, complemento e CEP, sem acento, sem diferenciar maiúsculas e sem espaços extras, inclusive contra inativos. Conferir a collation do MySQL para acento e maiúsculas. Os espaços extras precisam de normalização na gravação ou de coluna gerada.
2. **Unicidade do Código de Terceiros (CLI-01).** Índice único por BU e código. Os clientes convertidos sem código (CLI-07) ficam com o valor nulo, que o MySQL aceita repetido.
3. **Conversão (CLI-07).**
   - Rodar primeiro o relatório de verificação em homologação, com a base real.
   - Nenhum valor é truncado nem apagado.
   - As tabelas antigas ficam preservadas.
4. **Eventos de domínio (AJ-BI-01).**
   - O evento `ciclo.localidade_alterada` sai do catálogo (ABI-14, atualizada em 26/11/2026). A troca de loja sai em `ciclo.alterado`, com o estado operacional e os dados da loja. Até a ABI-14, a troca de loja usa o evento atual, com a loja no lugar da Localidade (AJ-BI-01).
   - O `localidadeId` dos snapshots (`backend/src/services/EntitySnapshotService.ts`, `DomainEventService.ts`) dá lugar à loja (Cliente).
   - O contrato está em `analise/integracao-OE.md`, 7.4.2.
5. **Seeds, scripts, testes e serviços que usam a Localidade ou os vínculos antigos:**
   - seeds de Localidade: `backend/src/database/seeds/20260605100000_sample_localidades.ts`, `00_system_seed.ts` (módulo `localidades`) e `20260611130000_demo_historico.ts`;
   - seeds que gravam `cliente_projetos` ou `cliente_contratos`: `01_homologacao_seed.ts`, `20260529100000_sample_operational_data.ts` e `20260611120000_demo_ciclos.ts`;
   - scripts de carga e de diagnóstico (`backend/scripts/`): `cleanup_and_localidades.js`, `import_base_instalada.js`, `db-diagnostico.ts`, `diagnose-cross-bu.ts`, `cleanup-test-data.ts` e `db-performance-report.ts`. Os dois de carga da planilha (`import_base_instalada.js` e `cleanup_and_localidades.js`) são aposentados depois da conversão e da validação (CLI-07): ficam guardados só para rastreabilidade e recuperação, sem adaptação ao modelo novo;
   - testes do backend: `backend/src/tests/ciclo-state-machine.test.ts`, `domain-event.service.test.ts` e `integracoes.test.ts`;
   - testes do frontend (`frontend/src/tests/`): `Localidades.test.tsx`, `BaseInstalada.test.tsx`, `BaseInstaladaProjeto.test.tsx`, `Clientes.test.tsx` e `Projetos.test.tsx`, entre outros;
   - serviço: `validateClienteProjetoLink` e `validateClienteContratoLink` (`backend/src/services/OperationalValidationService.ts:121-172`);
   - rota da tela "Localidades": `frontend/src/App.tsx:74`.
6. **Lookups.**
   - `/v1/lookups/localidades` sai (AJ-BI-01).
   - `/v1/lookups/projetos?cliente_id=` filtra os Projetos por `cliente_projetos` (`backend/src/api/controllers/LookupController.ts:122-130`). Precisa deixar de usar essa tabela, que fica sem uso pela aplicação depois da CLI-07.
   - `/v1/lookups/ciclos-substituiveis` junta `localidades` (`LookupController.ts:426-496`) e passa a mostrar a loja (AJ-BI-01).
   - Hoje o formulário e o filtro do ciclo não usam o `/v1/lookups/clientes`. Eles carregam os clientes por `GET /v1/clientes?status=ATIVO&pageSize=200` (`frontend/src/pages/BaseInstalada.tsx:445` e `:536`), que o serviço limita a 100 registros (`backend/src/services/ClientesService.ts:44`). A visão por Projeto usa `GET /v1/clientes?projeto_id=` (`frontend/src/pages/BaseInstaladaProjeto.tsx:436`). Com a AJ-BI-01, a loja passa a ser escolhida por busca, filtrada pelo vínculo vigente.
7. **Novo OE para conferência:**
   - o formato do código: `Clients/Client.cs:44` e `:132-146` do OE, com a expressão `^(\d{1,6})/(\d{1,2})$`;
   - o vínculo: `openspec/specs/backend-client-link-management/spec.md` do OE.

---

### Subépico CLI.1 — Cadastro e consulta do Cliente (loja)

#### CLI-01 — Cadastro do Cliente (loja) no modelo do Novo OE

*Origem: US-CLI-01 (redação); D-001, D-003 (Q-014 b) e D-004; ACH-CLI-001, ACH-CLI-002, ACH-CLI-004, ACH-CLI-007, ACH-BU-004 · Desenvolver depois de: —*

**História do usuário**
Como operador, quero cadastrar cada loja como um Cliente, com o endereço completo e o Código de Terceiros do Protheus, para que a loja seja identificada do mesmo jeito na Base Instalada, no Novo OE e no Protheus.

**Descrição**
Entrega:
- o formulário do Cliente (loja) com os campos do Novo OE e o endereço em campos;
- o Código de Terceiros obrigatório, no formato `CCCCCC/LL` e único na empresa;
- os campos opcionais Tipo e Responsável, que só a Base Instalada tem;
- a unicidade de CNPJ e endereço, também contra clientes inativos;
- a retirada de Projetos e Contratos do formulário do Cliente. O vínculo passa a ser feito na tela "Vínculos de Clientes" (CLI-04).

A auditoria da inclusão continua como hoje.

**Regras de negócio**

**Permissões:** `clientes`, ação incluir (já existe).

**Campos do formulário**

| Campo | Obrigatório | Regra |
|---|---|---|
| Empresa | Sim | A do contexto ativo, gravada pela aplicação. Não aparece para escolha |
| Razão Social | Sim | Até 255 caracteres. Pode repetir entre lojas do mesmo CNPJ |
| Nome Fantasia | Não | Até 255 caracteres. Identifica a loja (ex.: Filial Centro) |
| CNPJ | Sim | CNPJ válido, com dígito verificador conferido, inclusive no formato alfanumérico da Receita Federal. Formato abaixo |
| Endereço (logradouro) | Sim | Até 255 caracteres |
| Número | Sim | Até 10 caracteres |
| Complemento | Não | Até 100 caracteres |
| Bairro | Sim | Até 100 caracteres |
| Cidade | Sim | Até 100 caracteres |
| UF | Sim | Unidade federativa válida, em lista |
| CEP | Sim | Formato 00000-000 |
| Código de Terceiros | Sim | Ver a tabela abaixo |
| Tipo | Não | Matriz, Filial, CD, Loja, Escritório, Unidade ou Outro |
| Responsável – Nome | Não | Até 150 caracteres |
| Responsável – E-mail | Não | Até 150 caracteres. E-mail válido, quando informado |
| Responsável – Telefone | Não | Até 20 caracteres |
| Status | Sim | Ativo, na inclusão |

**Formato do CNPJ**
- 14 posições: as 12 primeiras com letras ou dígitos, e as 2 últimas com dígitos.
- As letras são gravadas em maiúsculas, e o valor é gravado sem máscara.
- A máscara de exibição é 00.000.000/0000-00 e aceita letras nas 12 primeiras posições.
- A unicidade de CNPJ e endereço compara o CNPJ sem máscara.

**Código de Terceiros**

| Regra | Detalhe |
|---|---|
| Formato | `CCCCCC/LL`: código do cliente com até 6 dígitos, barra e código da loja com até 2 dígitos. A aplicação completa os zeros à esquerda: "244/4" é gravado como "000244/04". Fora do formato, a mensagem é "Informe o Código de Terceiros no formato 000000/00 (cliente/loja)." |
| Tamanho | 9 caracteres, depois de completado |
| Único | Na empresa, entre todos os clientes, ativos ou inativos. A mensagem é "O Código de Terceiros {código} já pertence ao cliente {Razão Social – Nome Fantasia}." |
| Exibição | Na lista de Clientes, no detalhe, nos seletores de cliente e no detalhe do ciclo |

**Unicidade de CNPJ e endereço**
- Na empresa, não pode haver dois clientes com o mesmo CNPJ e o mesmo endereço, ativos ou inativos.
- O endereço é comparado por logradouro, número, complemento e CEP, sem acento, sem diferenciar maiúsculas e sem espaços extras.
- A mensagem, no campo CNPJ, é "Já existe cliente cadastrado com o CNPJ e endereço informados."
- O mesmo CNPJ com outro endereço é outra loja e é aceito.

**Sem Projeto e Contrato no cadastro:**
- os campos "Projetos" e "Contratos" saem do formulário do Cliente;
- os vínculos que já existem não são alterados por esta história. A CLI-07 os converte.

**Dados do Cliente nos eventos de domínio:** o evento do Cliente leva o endereço em campos (logradouro, número, complemento, bairro, cidade, UF e CEP), e não numa linha só.

**Mensagens:**
- campo obrigatório vazio: "O campo {campo} é obrigatório.";
- CNPJ inválido: "O CNPJ informado é inválido.";
- tamanho excedido: "O campo {campo} permite no máximo {n} caracteres.".

**Tela:**
- o título é "Clientes";
- o item fica no grupo "Cadastros", seção "Gestão de Clientes".

**Fluxo funcional**
1. O usuário abre "Clientes" e aciona "Novo".
2. Preenche os campos.
3. A aplicação completa os zeros do Código de Terceiros e confere:
   - os obrigatórios, os tamanhos e os formatos;
   - o CNPJ;
   - a unicidade do código e a de CNPJ e endereço.
4. A aplicação grava o cliente como Ativo, na empresa do contexto, registra a auditoria e mostra a mensagem de sucesso.

**Critérios de aceite**

1. **Cadastro**
   - Dados todos os campos obrigatórios válidos, quando o usuário grava, então o cliente fica Ativo, na empresa do contexto, e aparece na lista.
   - Dado o formulário de inclusão, quando o usuário o abre, então não há os campos Projetos, Contratos nem Empresa.
   - Dados Tipo e Responsável vazios, quando o usuário grava, então o cliente é aceito.
   - Dado o e-mail do responsável "joao@", quando o usuário grava, então a aplicação recusa no campo.
2. **CNPJ**
   - Dado um CNPJ com dígito verificador errado, quando o usuário grava, então a aplicação recusa com "O CNPJ informado é inválido.".
   - Dado um CNPJ alfanumérico válido digitado em minúsculas, quando o usuário grava, então o cliente é aceito, com o CNPJ em maiúsculas e sem máscara.
3. **Unicidade de CNPJ e endereço**
   - Dado um cliente Inativo com o CNPJ C e o endereço "Rua das Flores, 100", quando o usuário cadastra o CNPJ C com "RUA DAS FLORES , 100", então a aplicação recusa com a mensagem de duplicidade.
   - Dado o mesmo CNPJ C, quando o usuário cadastra o número 200, então o cliente é aceito, como outra loja.
   - Dado o mesmo CNPJ e endereço em outra empresa, quando o usuário grava, então o cliente é aceito.
4. **Código de Terceiros**
   - Dado o código "244/4", quando o usuário grava, então o código fica "000244/04".
   - Dados "24A/04", "1234567/01", "000244/123" ou "000244-04", quando o usuário grava, então a aplicação recusa com a mensagem do formato.
   - Dado o código vazio, quando o usuário grava, então a aplicação recusa: o campo é obrigatório.
   - Dado um cliente com "000244/04", quando o usuário cadastra outro com "244/4", então a aplicação recusa com a mensagem de código repetido.
5. **Permissão**
   - Dado um usuário sem a ação incluir em `clientes`, quando ele chama a rota de inclusão, então o servidor nega e registra a negação.

**Referência técnica (não copiar)**
- Inclusão: `backend/src/services/ClientesService.ts:149-205`. CNPJ: `:52-53`, hoje só `^\d{14}$`.
- A empresa é gravada em `clientes.business_unit_id`.
- Tabela: `clientes` em `backend/src/database/migrations/20260528170000_create_operational_foundation.ts:73-91`. Hoje há um `endereco` de 255 caracteres e o `codigo_terceiros` com 80, opcional. O índice único é `ux_clientes_bu_cnpj_endereco_active`.
- Tela: `frontend/src/pages/Clientes.tsx`, com o formulário e os campos `projetoIds` e `contratoIds` (linhas 45-57).
- Os campos Tipo e Responsável têm hoje os mesmos tamanhos na Localidade (`backend/src/database/migrations/20260604000000_create_localidades.ts:16-31`).
- Snapshot do Cliente nos eventos: `backend/src/services/EntitySnapshotService.ts:115-121`, hoje com o `endereco` numa linha só. É usado no `cliente.alterado` (`ClientesService.ts:292-301`).

---

#### CLI-02 — Edição do Cliente e trava do Código de Terceiros

*Origem: US-CLI-02-RF1 (redação); D-001, D-004, D-005 (Q-019 a); RN-CLI-05; ACH-CLI-001, ACH-BU-004 · Desenvolver depois de: CLI-01*

**História do usuário**
Como operador, quero corrigir os dados de um cliente sem conseguir trocar o Código de Terceiros de uma loja que já tem vínculos ou ciclos, para que a loja continue sendo a mesma para o Novo OE.

**Descrição**
Entrega:
- a edição do Cliente (loja) com os campos e as validações da CLI-01;
- a trava do Código de Terceiros, com o primeiro preenchimento liberado;
- o histórico das alterações, com os valores anterior e novo.

O Status não é editável: a situação muda só pela CLI-06.

**Regras de negócio**

**Permissões:** `clientes`, ação alterar (já existe).

**Campos**
- **Editáveis:** os da CLI-01, menos a Empresa, com as mesmas regras.
- **Não editáveis:** ID, Empresa e Data de Cadastro.
- **CNPJ e endereço:** a alteração muda a chave de unicidade e é conferida de novo.

**Trava do Código de Terceiros**
- **Primeiro preenchimento:** o cliente sem código pode recebê-lo mesmo com Vínculo de Cliente ou ciclo, em qualquer status. A aplicação confere o formato e a unicidade da CLI-01. É o caso dos clientes convertidos com o código pendente (CLI-07).
- **Troca:** o código já gravado só pode ser trocado enquanto o cliente não tem Vínculo de Cliente nem ciclo, em qualquer status. Com algum dos dois, o campo aparece bloqueado, e a rota de alteração recusa a mudança.
- A mensagem da troca recusada é "Não pode ser alterado: o cliente tem vínculos ou ciclos, e o OE identifica a loja por este código.".
- Os demais campos continuam editáveis.
- Toda alteração do código, inclusive o primeiro preenchimento, vai para a auditoria, com o valor anterior e o novo.

**Cliente com o endereço numa linha só:** o cliente cadastrado antes da CLI-01 tem o endereço convertido pela CLI-07. Na edição, os campos obrigatórios da CLI-01 precisam estar preenchidos para gravar.

**Fluxo funcional**
1. O usuário abre o cliente e aciona "Editar".
2. A aplicação mostra os dados, com o Código de Terceiros bloqueado quando o código já está gravado e há vínculo ou ciclo.
3. O usuário altera os campos e grava.
4. A aplicação confere as regras da CLI-01, grava e registra a auditoria com os valores anterior e novo.

**Critérios de aceite**

1. **Edição**
   - Dado um cliente, quando o usuário altera o Nome Fantasia e grava, então a alteração é aceita, e o histórico mostra o valor anterior e o novo.
   - Dado um cliente, quando o usuário apaga a Cidade e grava, então a aplicação recusa: o campo é obrigatório.
   - Dado o cliente A, quando o usuário muda o endereço para o mesmo CNPJ e endereço do cliente B, então a aplicação recusa com a mensagem de duplicidade.
   - Dado um cliente, quando a rota de alteração recebe outra empresa, então a empresa não muda.
2. **Trava do Código de Terceiros**
   - Dado um cliente com um ciclo Encerrado, quando o usuário abre a edição, então o Código de Terceiros aparece bloqueado. A rota de alteração recusa a mudança, e o valor anterior é mantido.
   - Dado um cliente com Vínculo de Cliente Encerrado e sem ciclo, quando o usuário tenta mudar o código, então a aplicação recusa (dado preparado no teste até a CLI-04).
   - Dado um cliente com ciclo, quando o usuário altera só a Razão Social, então a alteração é aceita.
   - Dado um cliente sem vínculo e sem ciclo, quando o usuário corrige o código para "245/1", então a aplicação grava "000245/01", e a auditoria registra o valor anterior e o novo.
   - Dado um cliente convertido com o código pendente e com um ciclo Ativo, quando o usuário informa "246/1", então a aplicação grava "000246/01", e a auditoria registra o valor anterior vazio e o novo.
   - Dado um cliente com o código pendente e com vínculo, quando o usuário informa um código que já pertence a outro cliente da empresa, então a aplicação recusa com a mensagem de código repetido.
3. **Permissão**
   - Dado um usuário sem a ação alterar em `clientes`, quando ele chama a rota de alteração, então o servidor nega e registra a negação.

**Referência técnica (não copiar)**
- Alteração: `backend/src/services/ClientesService.ts:206-311`. As rotas `PUT` e `PATCH /v1/clientes/:id` estão em `backend/src/api/routes/index.ts:173-174`.
- Ciclos do cliente: `base_instalada_ciclos.cliente_id`. Vínculos: a tabela da CLI-04.
- A empresa do cliente fica em `clientes.business_unit_id`.

---

#### CLI-03 — Consulta de Clientes, lojas da mesma rede e detalhe

*Origem: US-CLI-03 (redação); D-003 (Q-013 e Q-014 a); ACH-CLI-006 · Desenvolver depois de: CLI-01*

**História do usuário**
Como operador ou gestor, quero buscar as lojas por qualquer dado que eu tenha à mão e ver todas as lojas de uma rede, para encontrar rápido o cliente, os vínculos e os ciclos dele.

**Descrição**
Entrega:
- a busca única;
- os filtros por UF, Status, rede, Projeto e Contrato;
- a lista com clientes ativos e inativos;
- o detalhe do cliente, com os vínculos, os ciclos e o histórico.

**Regras de negócio**

**Permissões:** `clientes`, ação consultar (já existe). Os vínculos no detalhe aparecem com `vinculos_clientes`, ação consultar (CLI-04).

**Lista**
- Mostra os clientes da unidade de negócio, ativos e inativos, com Razão Social, Nome Fantasia, CNPJ, Código de Terceiros, Cidade, UF e Status.
- É paginada, com a Razão Social como ordem inicial.
- Vale para toda a unidade de negócio, porque o cliente é da unidade de negócio, e não do Projeto.

**Busca e filtros**

| Busca ou filtro | Regra |
|---|---|
| Buscar | Um texto procurado na Razão Social, no Nome Fantasia, no CNPJ (com ou sem máscara), no Código de Terceiros e na Cidade, sem acento e sem diferenciar maiúsculas. Várias palavras: o cliente precisa ter todas |
| Rede | O código do cliente (os 6 dígitos antes da barra no Código de Terceiros, completados com zeros) ou a raiz do CNPJ (os 8 primeiros dígitos, com ou sem máscara). Mostra todas as lojas da rede |
| UF | Lista de UFs |
| Status | Ativo ou Inativo |
| Projeto e Contrato | Os clientes com Vínculo de Cliente Ativo no Projeto ou no Contrato. O Projeto fora dos permitidos ao usuário devolve a lista vazia |

**Detalhe do cliente**
- Os dados cadastrais e o Status.
- Os Vínculos de Cliente: Projeto, Contrato, Vigência Inicial, Vigência Final e status, em ordem cronológica. Há o atalho "Ver em Vínculos de Clientes", que abre a tela já filtrada pelo cliente.
- Os ciclos da loja: ID do Ciclo, ativo (número de série) e status, com acesso ao ciclo.
- O histórico das alterações.
- Os vínculos e os ciclos mostram só os dos Projetos permitidos ao usuário. Os dados cadastrais aparecem para toda a unidade de negócio.

**Fluxo funcional**
1. O usuário abre "Clientes".
2. Busca ou filtra.
3. Abre o detalhe de um cliente.

**Critérios de aceite**

1. **Busca**
   - Dado o cliente com Nome Fantasia "Filial Centro" e Cidade "Campinas", quando o usuário busca "centro campinas", então só esse cliente aparece.
   - Dado o CNPJ 12.345.678/0001-90, quando o usuário busca "12345678000190" ou "12.345.678/0001-90", então o cliente desse CNPJ aparece.
   - Dado o código "000244/04", quando o usuário busca "000244/04", então o cliente aparece.
2. **Rede**
   - Dadas as lojas "000244/01", "000244/02" e "000245/01", quando o usuário filtra a rede "244", então aparecem as duas primeiras.
   - Dadas lojas com CNPJ 12.345.678/0001-90 e 12.345.678/0002-71, quando o usuário filtra a rede "12.345.678", então as duas aparecem.
3. **Status**
   - Dado um cliente Inativo, quando o usuário abre a lista sem filtro, então ele aparece com o status Inativo. Com o filtro Ativo, ele não aparece.
4. **Projeto**
   - Dada uma loja com vínculo Ativo no Projeto P1, quando o usuário filtra P1, então a loja aparece (dado preparado no teste até a CLI-04).
   - Dado um usuário restrito ao Projeto P1, quando ele filtra o Projeto P2, então a lista vem vazia.
5. **Detalhe**
   - Dada uma loja com dois vínculos e um ciclo, quando o usuário abre o detalhe, então vê os dois vínculos em ordem cronológica, o ciclo e o histórico.
   - Dado um usuário restrito ao Projeto P1 e uma loja com vínculos e ciclos em P1 e P2, quando ele abre o detalhe, então vê só o vínculo e o ciclo de P1 (dado preparado no teste até a CLI-04).
6. **Permissão**
   - Dado um usuário sem a ação consultar em `clientes`, quando ele chama a rota de consulta, então o servidor nega e registra a negação.

**Referência técnica (não copiar)**
- Lista: `backend/src/services/ClientesService.ts:57-121`. Hoje ela filtra `deleted_at` nulo e usa `cliente_projetos` e `cliente_contratos` (linhas 89-100), que passam a ser a tabela da CLI-04.
- Detalhe: `ClientesService.ts:122-148`.

---

#### CLI-08 — Origem do Cliente (loja) e trava do Código de Terceiros na origem Integração

*Origem: RN-CLI-14 (redação); D-007 (Q-026 c); Novo OE, RN-GCL-13 · Desenvolver depois de: CLI-02*

**História do usuário**
Como operador, quero saber se a loja foi cadastrada na Base Instalada ou recebida por integração, e não conseguir trocar o código da loja recebida por integração, para que o Novo OE e o ERP continuem encontrando a mesma loja.

**Descrição**
Entrega:
- a origem do Cliente (Interno ou Integração), definida pela aplicação na inclusão;
- a origem no detalhe do Cliente, somente leitura;
- a trava do Código de Terceiros no Cliente de origem Integração;
- a origem Interno para os clientes atuais e os convertidos das Localidades.

**Regras de negócio**

**Permissões:** as da CLI-01 e da CLI-02. Não há permissão nova.

**Origem**
- **Interno:** o Cliente incluído pela tela, pela importação do escopo feita por usuário (AJ-API-01) ou pela conversão das Localidades (CLI-07).
- **Integração:** o Cliente incluído por credencial técnica de integração ou pela confirmação de uma Solicitação do OE (ABI-04) **[proposta]**.
- A origem não muda depois da inclusão e não aparece no formulário.
- Os clientes que já existem ficam com a origem Interno, porque a aplicação ainda não tem credencial técnica que crie Cliente.

**Trava do Código de Terceiros**
- No Cliente de origem Integração, o Código de Terceiros não pode ser alterado em nenhuma situação, mesmo sem vínculo nem ciclo. A mensagem é "O Código de Terceiros de Cliente de origem Integração não pode ser alterado.".
- No Cliente de origem Interno, continuam as regras da CLI-02.

**Detalhe:** a origem aparece com os dados cadastrais, somente leitura.

**Fluxo funcional**
1. Na inclusão, a aplicação grava a origem conforme o canal.
2. Na edição, a aplicação bloqueia o Código de Terceiros do Cliente de origem Integração, com o motivo.

**Critérios de aceite**

1. **Origem**
   - Dado um cliente cadastrado pela tela, quando o usuário abre o detalhe, então vê a origem "Interno".
   - Dado um cliente criado pela importação do escopo, feita por usuário, quando o usuário abre o detalhe, então vê a origem "Interno".
   - Dados os clientes que já existiam, quando a história é entregue, então todos têm a origem "Interno".
2. **Trava**
   - Dado um cliente de origem Integração sem vínculo nem ciclo (dado preparado no teste), quando a rota de alteração recebe outro Código de Terceiros, então a aplicação recusa com a mensagem da origem.
   - Dado um cliente de origem Integração, quando o usuário altera o Nome Fantasia, então a alteração é aceita.
3. **Formulário**
   - Dado o formulário de inclusão, quando o usuário o abre, então não há o campo Origem.

**Referência técnica (não copiar)**
- Tabela `clientes` em `backend/src/database/migrations/20260528170000_create_operational_foundation.ts:73-91`, sem origem.
- Novo OE: `Techub.OE.Domain/Clients/Client.cs:13-22` (`ClientOrigin`) e `:85`; `openspec/specs/backend-client-management/spec.md:124-144`.

---

### Subépico CLI.2 — Vínculo de Cliente

#### CLI-04 — Vínculo de Cliente: cadastro, edição e tela "Vínculos de Clientes"

*Origem: US-CLI-04-RF1 e RF3 (redação); D-001, D-003 (Q-014 c), D-004 (Q-008, Q-009); ACH-CLI-005, ACH-CLI-007 · Desenvolver depois de: —*

**História do usuário**
Como operador, quero ligar cada loja aos Projetos e Contratos que a atendem, com a vigência de cada ligação, para saber quais lojas cada Projeto atende e desde quando, e para que só as lojas vinculadas recebam ciclos.

**Descrição**
Entrega:
- o Vínculo de Cliente, com vigência e status;
- a tela "Vínculos de Clientes", com a lista, os filtros, o cadastro, a edição, o detalhe e o histórico;
- a verificação "vínculo vigente numa data", que a AJ-BI-01 e a AJ-API-01 usam.

O encerramento é tratado na CLI-05.

**Regras de negócio**

**Permissões:** inclui no catálogo o módulo `vinculos_clientes`:
- consultar, para a lista, o detalhe e os vínculos no detalhe do Cliente;
- incluir, para o novo vínculo;
- alterar, para a edição (e o encerramento, na CLI-05).

**Campos**

| Campo | Obrigatório | Regra |
|---|---|---|
| Cliente | Sim | Cliente Ativo da unidade de negócio. Busca por Razão Social, Nome Fantasia, CNPJ, Código de Terceiros ou endereço. Não muda depois de gravado |
| Projeto | Sim | Projeto Ativo da unidade de negócio, entre os permitidos ao usuário. Não muda depois de gravado |
| Contrato | Não | Contrato Ativo do Projeto escolhido, do tipo Contrato. Os Aditivos não aparecem. Vazio = vínculo no nível do Projeto, que vale para qualquer Contrato do Projeto |
| Vigência Inicial | Sim | Data válida |
| Vigência Final | Não | Igual ou posterior à Vigência Inicial. Vazio = indeterminada |
| Status | Sim | Ativo, na inclusão. Encerrado, pela CLI-05 |
| Justificativa | Não | Até 500 caracteres. Obrigatória no encerramento (CLI-05) |

**Regras do vínculo**
- **Contrato de outro Projeto:** recusado no campo Contrato.
- **Cliente, Projeto ou Contrato que não está Ativo:** recusado no campo correspondente, com a restrição na mensagem. Isso vale para o Projeto Inativo, Bloqueado, Encerrado ou Cancelado e para o Contrato Encerrado ou Cancelado.
  - Os status e as travas do Projeto vêm da PRJ-03 ([EP-PRJ-projetos.md](EP-PRJ-projetos.md)), entregue antes desta história.
  - Os status e as travas do Contrato (D-004, Q-008) vêm das histórias do épico Contratos. Até a entrega delas, os cenários com esses status usam dado preparado no teste.
- **Aditivo:** não recebe vínculo. A gravação com um Contrato do tipo Aditivo é recusada com "Aditivo não recebe vínculo: informe o Contrato de origem {número}.".
- **Duplicidade:** não pode haver dois vínculos do mesmo cliente com o mesmo Projeto e o mesmo Contrato com vigências que se cruzam, inclusive com vínculo Encerrado.
  - A ausência de Contrato conta como valor próprio.
  - A Vigência Final vazia é indeterminada.
  - A mensagem é "Já existe vínculo deste Cliente com o mesmo Projeto e Contrato na vigência informada.".
- **Projetos diferentes:** os vínculos do mesmo cliente com Projetos ou Contratos diferentes coexistem.
- **Edição:**
  - altera só o Contrato, a Vigência Inicial e a Vigência Final de vínculo Ativo, com as mesmas regras do cadastro;
  - é recusada se deixar ciclo não encerrado da loja sem vínculo vigente (a verificação da CLI-05);
  - o vínculo Encerrado é somente leitura: "Vínculo encerrado é somente leitura.".
- **Sem exclusão:** não há exclusão de vínculo. A correção do Cliente ou do Projeto é feita encerrando o vínculo e criando outro.
- **Eventos de domínio [proposta]:** a inclusão, a alteração e o encerramento do vínculo geram os eventos `vinculo_cliente.criado`, `vinculo_cliente.alterado` e `vinculo_cliente.encerrado`. Eles ficam só no catálogo da Base Instalada e não são enviados ao OE.

**Vínculo vigente numa data (componente comum):**
- a loja tem vínculo vigente para um Projeto e um Contrato numa data quando há vínculo da loja no Projeto cuja vigência cobre a data, sem Contrato ou com o mesmo Contrato;
- conta o vínculo Ativo e também o encerrado depois da data;
- não conta o vínculo com a marca "Encerrado antes do início" **[proposta]** (CLI-06, AJ-PRJ-01 e AJ-CTR-01), em nenhuma data;
- sem Contrato informado, só conta o vínculo sem Contrato.

**Tela "Vínculos de Clientes"**
- **Lista:** Cliente (Razão Social, Nome Fantasia e endereço), Projeto, Contrato, Vigência Inicial, Vigência Final, Status e a indicação "vigente hoje".
  - É paginada, com a Vigência Inicial crescente como ordem inicial.
- **Filtros:**
  - Cliente, por texto ou pela escolha do cliente;
  - Projeto e Contrato;
  - Status;
  - vigência que cruza um período.
- **A partir do cliente:** o atalho do detalhe do Cliente (CLI-03) abre a tela filtrada pelo cliente, com a etiqueta removível "Cliente: {Razão Social (Nome Fantasia)} — {endereço}".
- **Detalhe:** os campos e o histórico do vínculo.

**Fluxo funcional**
1. O usuário abre "Vínculos de Clientes", ou o detalhe do cliente, e aciona "Novo vínculo".
2. Escolhe o cliente e o Projeto e, quando aplicável, o Contrato.
3. Informa a Vigência Inicial e, se quiser, a Vigência Final.
4. A aplicação confere a duplicidade, os status e a vigência, grava o vínculo como Ativo e registra a auditoria.

**Critérios de aceite**

1. **Cadastro**
   - Dados um cliente Ativo e um Projeto Ativo, quando o usuário informa a Vigência Inicial e grava, então o vínculo fica Ativo, sem Contrato.
   - Dado o Projeto P1 com os Contratos A e B e o Aditivo A1 do Contrato A, quando o usuário abre a lista de Contratos, então aparecem só A e B.
   - Dado o Contrato C do Projeto P2, quando o usuário grava o vínculo no Projeto P1 com o Contrato C, então a aplicação recusa no campo Contrato.
   - Dado um Projeto Bloqueado, quando o usuário grava o vínculo, então a aplicação recusa no campo Projeto.
   - Dada a Vigência Final anterior à Inicial, quando o usuário grava, então a aplicação recusa no campo Vigência Final.
2. **Duplicidade**
   - Dado o vínculo da loja L com P1, sem Contrato, de 01/01/2027 sem fim, quando o usuário cria outro igual a partir de 01/06/2027, então a aplicação recusa com a mensagem de duplicidade.
   - Dado o vínculo de L com P1 até 31/05/2027, quando o usuário cria outro igual a partir de 01/06/2027, então o vínculo é aceito.
   - Dado o vínculo de L com P1, quando o usuário vincula L a P2, então os dois vínculos coexistem.
3. **Edição**
   - Dado um vínculo Ativo, quando o usuário tenta trocar o cliente ou o Projeto, então a aplicação não aceita a troca.
   - Dado um vínculo Encerrado, quando o usuário tenta editá-lo, então a aplicação recusa com "Vínculo encerrado é somente leitura.".
   - Dada a loja L com um ciclo Ativo no Projeto P1 e o Contrato A, coberto só pelo vínculo sem Contrato, quando o usuário edita o vínculo para o Contrato B, então a aplicação recusa e lista o ciclo (dado preparado no teste).
4. **Consulta**
   - Dada a loja L com vínculos em P1 (2026) e P2 (2027), quando o usuário abre a tela pelo atalho do cliente, então vê os dois, em ordem cronológica, com a etiqueta do cliente.
   - Dado um usuário restrito ao Projeto P1, quando ele abre a tela, então vê só os vínculos de P1.
5. **Permissão**
   - Dado um usuário sem a ação incluir em `vinculos_clientes`, quando ele chama a rota de inclusão, então o servidor nega e registra a negação.

**Referência técnica (não copiar)**
- Tabela nova. Os vínculos atuais (`cliente_projetos` e `cliente_contratos`, `backend/src/database/migrations/20260528170000_create_operational_foundation.ts:143-199`) não têm vigência e continuam até a conversão da CLI-07.
- O tipo do Contrato está em `contratos.tipo` (`CONTRATO` ou `ADITIVO`).
- Status: os status do Projeto da D-004 vêm das histórias PRJ-01 a PRJ-05 ([EP-PRJ-projetos.md](EP-PRJ-projetos.md)), entregues antes desta história. As histórias do épico Contratos com os status da D-004 ainda serão escritas.
- Novo OE para conferência: `openspec/specs/backend-client-link-management/spec.md` e `frontend-client-link-management/spec.md`.

---

#### CLI-05 — Encerramento do Vínculo de Cliente

*Origem: US-CLI-04-RF2 (redação); D-003 (Q-014 c); D-005 (Q-023 a); RN-CLI-09 · Desenvolver depois de: CLI-04*

**História do usuário**
Como operador, quero encerrar o vínculo de uma loja com um Projeto ou Contrato, sem deixar nenhum ciclo não encerrado da loja sem vínculo, para que o histórico fique certo e nenhum equipamento instalado fique sem cobertura.

**Descrição**
Entrega:
- a ação "Encerrar" no vínculo, com data e justificativa;
- a verificação "ciclo sem vínculo", que recusa o encerramento e é usada também na edição do vínculo (CLI-04) e na inativação do cliente (CLI-06).

**Regras de negócio**

**Permissões:** `vinculos_clientes`, ação alterar (CLI-04).

**Encerramento**
- Só o vínculo Ativo pode ser encerrado.
- A data de encerramento é obrigatória e fica entre a Vigência Inicial e a Vigência Final atual, quando houver. Fora disso, a recusa é no campo da data.
- A justificativa é obrigatória, com até 500 caracteres.
- O usuário confirma a operação.
- O vínculo fica Encerrado, com a data de encerramento como Vigência Final.
- Não há exclusão: o vínculo continua na consulta e no histórico.

**Ciclo sem vínculo (componente comum)**
- Os ciclos verificados são os ciclos não encerrados da loja no mesmo Projeto ou, no vínculo por Contrato, no mesmo Contrato.
- O encerramento é aceito quando outros vínculos válidos da loja cobrem cada um desses ciclos do dia seguinte ao encerramento em diante, sem lacuna, no mesmo Projeto e, no vínculo por Contrato, no mesmo Contrato. Na prática, é um vínculo sem Vigência Final ou uma sequência de vínculos sem intervalo.
- Sem essa cobertura, o encerramento é recusado.
- A mensagem lista os ciclos: "O vínculo não pode ser encerrado: os ciclos {IDs} ficariam sem vínculo. Encerre os ciclos ou crie outro vínculo antes.".
- **Operações simultâneas [proposta]:** duas operações que dependem da cobertura dos mesmos ciclos não passam as duas. São elas o encerramento e a edição do vínculo (CLI-04), a inativação do cliente (CLI-06) e a inclusão de ciclo (AJ-BI-01). A segunda é recusada com a lista dos ciclos, na mensagem da própria operação.

**Auditoria:** usuário, data e hora, vínculo, data de encerramento e justificativa.

**Fluxo funcional**
1. O usuário abre o vínculo e aciona "Encerrar".
2. Informa a data e a justificativa e confirma.
3. A aplicação verifica os ciclos que dependem do vínculo.
4. A aplicação grava o vínculo como Encerrado e registra a auditoria, ou recusa e lista os ciclos.

**Critérios de aceite**

1. **Encerramento**
   - Dado um vínculo Ativo sem ciclo dependente, quando o usuário encerra em 30/06/2027 com justificativa, então o vínculo fica Encerrado, com a Vigência Final 30/06/2027.
   - Dado um vínculo, quando o usuário encerra sem justificativa, então a aplicação recusa no campo justificativa.
   - Dado um vínculo com Vigência Inicial 01/03/2027, quando o usuário encerra em 28/02/2027, então a aplicação recusa no campo da data.
2. **Ciclo sem vínculo**
   - Dada a loja L com um ciclo Pendente no Projeto P1 e só o vínculo V1 com P1, quando o usuário encerra V1, então a aplicação recusa e lista o ciclo.
   - Dada a loja L com um ciclo Ativo no Contrato A do Projeto P1, o vínculo V1 com P1 sem Contrato e o vínculo V2 com P1 e o Contrato A, de 01/01/2027 sem Vigência Final, quando o usuário encerra V1 em 30/06/2027, então o encerramento é aceito, porque V2 cobre o ciclo de 01/07/2027 em diante, sem lacuna.
   - Dado o mesmo caso, com V2 de 01/08/2027 sem Vigência Final, quando o usuário encerra V1 em 30/06/2027, então a aplicação recusa e lista o ciclo, porque ele fica sem cobertura de 01/07/2027 a 31/07/2027.
   - Dada a loja L com o único ciclo de P1 Encerrado, quando o usuário encerra o vínculo com P1, então o encerramento é aceito.
   - Dados os vínculos V1 e V2 da loja L, que cobrem o mesmo ciclo, quando dois usuários encerram V1 e V2 ao mesmo tempo, então só um encerramento é aceito, e o outro é recusado com a lista do ciclo.
3. **Permissão**
   - Dado um usuário sem a ação alterar em `vinculos_clientes`, quando ele chama a rota de encerramento, então o servidor nega e registra a negação.

**Referência técnica (não copiar)**
- Ciclos da loja: `base_instalada_ciclos` com `cliente_id`, `projeto_id`, `contrato_id` e `status`. Antes da AJ-BI-01, o `cliente_id` do ciclo pode ser a empresa: a verificação usa o `cliente_id` que estiver no ciclo.

---

#### CLI-06 — Inativação e reativação do Cliente

*Origem: US-CLI-02-RF2 (redação); D-004 (Q-007); D-005 (Q-018 c e e); D-007 (Q-024 d); RN-CLI-06, RN-CLI-07; ACH-CLI-003, ACH-TR-002, ACH-TR-003 · Desenvolver depois de: CLI-05*

**História do usuário**
Como operador, quero inativar um cliente que deixou de ser atendido e reativá-lo se ele voltar, sem perder o cadastro nem o histórico, para manter a base limpa e consultável.

**Descrição**
Entrega:
- a inativação por status, sem esconder o registro;
- a trava pelo ciclo não encerrado;
- o encerramento de todos os Vínculos de Cliente Ativos, inclusive os que ainda não começaram;
- a reativação;
- a retirada do Status do formulário de edição: a situação muda só por "Inativar" e "Reativar", com justificativa.

**Regras de negócio**

**Permissões:**
- `clientes`, ação excluir, para inativar. É a mesma ação da rota atual de inativação;
- `clientes`, ação alterar, para reativar.

**Inativação**
- **Sem exclusão:** a inativação muda o Status para Inativo. O cliente continua na lista, com o filtro de Status, e no histórico.
- **Trava:** a inativação é recusada quando o cliente tem ciclo não encerrado. A mensagem lista os ciclos: "O cliente não pode ser inativado: tem os ciclos {IDs} não encerrados.".
- **Vínculos:** os vínculos não impedem a inativação. Quando ela é aceita, todos os Vínculos de Cliente Ativos do cliente são encerrados, na mesma gravação, com a justificativa "Inativação do cliente" e com auditoria:
  - **vínculo vigente:** a Vigência Final é a data da inativação;
  - **vínculo que ainda não começou:** a Vigência Final fica igual à Vigência Inicial, com a marca "Encerrado antes do início" **[proposta]**. Ele não conta como vínculo vigente em nenhuma data;
  - **vínculo Ativo com a Vigência Final anterior à data da inativação:** fica Encerrado, com a Vigência Final mantida;
  - **vínculo já Encerrado:** não muda.
- **Confirmação e justificativa:** o usuário confirma e informa a justificativa, com até 1000 caracteres **[proposta]**. Vazia: "Informe a justificativa.".
- **Sem mudança pela edição:** o formulário de edição não tem o campo Status, e a rota de alteração não muda o Status recebido. Não há caminho que contorne a trava.

**Reativação**
- O cliente Inativo volta a Ativo, com confirmação e justificativa obrigatória, com até 1000 caracteres **[proposta]**. Vazia: "Informe a justificativa.".
- Os vínculos encerrados na inativação continuam encerrados. Novos vínculos são criados na CLI-04.
- Antes de reativar, a aplicação confere de novo a unicidade de CNPJ e endereço e a do Código de Terceiros.

**Ação que não cabe na situação atual:** não aparece. Chamada pela rota, é recusada com "Transição de situação não permitida para o cliente.".

**Cliente Inativo:** não aparece para escolha em vínculo novo (CLI-04) nem em ciclo novo.

**Clientes inativados antes desta história:** os inativados com exclusão lógica (`deleted_at`) voltam a aparecer, como Inativos, com o histórico.

**Auditoria:** usuário, data e hora, cliente, ação, justificativa e vínculos encerrados.

**Fluxo funcional**
1. O usuário abre o cliente e aciona "Inativar" ou "Reativar".
2. A aplicação confere as regras e pede confirmação.
3. A aplicação muda o Status e, na inativação, encerra os Vínculos de Cliente Ativos, na mesma gravação.
4. A aplicação registra a auditoria e mostra a mensagem de sucesso.

**Critérios de aceite**

1. **Inativação**
   - Dado um cliente sem ciclo não encerrado e com dois vínculos vigentes, quando o usuário inativa em 10/07/2027, então o cliente fica Inativo e continua na lista, e os dois vínculos ficam Encerrados com Vigência Final 10/07/2027.
   - Dado um cliente sem ciclo não encerrado e com um vínculo Ativo de Vigência Inicial 01/09/2027, quando o usuário inativa em 10/07/2027, então o vínculo fica Encerrado, com a Vigência Final 01/09/2027 e a marca "Encerrado antes do início", e não conta como vínculo vigente em 01/09/2027.
   - Dado um cliente com um vínculo Encerrado em 31/03/2027, quando o usuário inativa em 10/07/2027, então esse vínculo não muda.
   - Dado um cliente com ciclo Pendente, quando o usuário tenta inativar, então a aplicação recusa e lista o ciclo.
   - Dado um cliente cujo único ciclo está Encerrado, quando o usuário inativa, então a inativação é aceita.
2. **Sem mudança pela edição e justificativa**
   - Dado o formulário de edição, quando o usuário o abre, então não há o campo Status.
   - Dado um cliente Ativo, quando a rota de alteração recebe o Status Inativo, então o Status continua Ativo.
   - Dado um cliente sem ciclo não encerrado, quando o usuário confirma a inativação sem justificativa, então a aplicação recusa com "Informe a justificativa.".
3. **Reativação**
   - Dado um cliente Inativo, quando o usuário reativa, então ele volta a Ativo, e os vínculos encerrados continuam encerrados.
   - Dado um cliente Inativo, quando o usuário abre o formulário de novo vínculo, então esse cliente não aparece para escolha.
   - Dado um cliente Inativo, quando o usuário confirma a reativação sem justificativa, então a aplicação recusa com "Informe a justificativa.".
   - Dado um cliente Ativo, quando a rota de reativação é chamada, então a aplicação recusa com "Transição de situação não permitida para o cliente.", e "Reativar" não aparece na tela.
4. **Inativados antes**
   - Dado um cliente com `deleted_at` preenchido antes desta história, quando o usuário abre a lista sem filtro, então ele aparece como Inativo.

**Referência técnica (não copiar)**
- Inativação atual: `backend/src/services/ClientesService.ts:312-355`.
  - Ela confere o ciclo por `situacao = 'ATIVO'` (linhas 325-334), e passa a conferir o status.
  - Ela grava INATIVO e `deleted_at` (linha 338), e passa a gravar só o status.
- Rota: `DELETE /v1/clientes/:id` (`backend/src/api/routes/index.ts:177`).

---

### Subépico CLI.3 — Conversão e ajustes

#### CLI-07 — Conversão das Localidades e dos vínculos atuais

*Origem: D-001, D-003, D-004 ("Na adequação, preservar os dados e históricos existentes, com mapeamento dos registros de Localidade para seus respectivos Clientes, sem exclusão ou perda de informação."); D-005 (Q-019); redação, seção 3 · Desenvolver depois de: CLI-01 e CLI-04*

**História do usuário**
Como responsável pelos cadastros, quero que cada Localidade de hoje vire um Cliente (loja), e que os vínculos atuais virem Vínculos de Cliente, sem perder nenhum dado, para que a base continue completa no modelo novo.

**Descrição**
Entrega:
- o relatório de verificação, antes da conversão, com os códigos pendentes e as lojas sem data confiável para o vínculo;
- a conversão dos clientes, das Localidades, dos ciclos e dos vínculos;
- a retirada da tela, das rotas e da permissão de Localidades;
- a aposentadoria dos scripts de carga da planilha.

**Regras de negócio**

**Regras de conversão**
1. **Cada Localidade vira um Cliente (loja):**

   | Campo do Cliente (loja) | Origem |
   |---|---|
   | Razão Social | A do cliente pai |
   | Nome Fantasia | O nome da Localidade |
   | CNPJ | O CNPJ da unidade da Localidade ou, se vazio, o do cliente pai |
   | Endereço, número, complemento, bairro, cidade, UF e CEP | Os da Localidade. O CEP gravado só com dígitos recebe a máscara 00000-000 |
   | Código de Terceiros | O `codigo_terceiros` da Localidade, completado com zeros. Sem ele, o código fica pendente (regra 7). A conversão não gera nem monta o código |
   | Código da loja na planilha **[proposta]** | Campo novo, somente leitura, com o `codigo_localidade` da Localidade, para rastreabilidade |
   | Tipo e Responsável | Os da Localidade |
   | Status | O da Localidade |

   - **Localidade excluída** (`deleted_at` preenchido): vira Cliente Inativo, com o histórico, e entra na unicidade de CNPJ e endereço e na do Código de Terceiros.
   - **Localidade Inativa com ciclo não encerrado:** é impedimento, no relatório de verificação, até a regularização. A conversão não encerra ciclos.

2. **O cliente pai sem Localidade** continua como Cliente (loja). O endereço numa linha só vai para o logradouro, e o cliente fica com o aviso "Endereço a completar" até a edição.
3. **O cliente pai com Localidades** continua cadastrado. Fica Ativo se tiver ciclo próprio, sem Localidade. Se não tiver, fica Inativo, com a observação "Convertido em lojas", e não recebe Vínculo de Cliente.
4. **Ciclos:** o ciclo com Localidade passa a apontar para o Cliente criado a partir dela. O ciclo sem Localidade continua no cliente pai. O histórico do ciclo registra a conversão.
5. **Vínculos:** cada vínculo atual da empresa com um Projeto ou um Contrato passa às lojas dela como Vínculo de Cliente.
   - **Só lojas com ciclo:** o vínculo passa só às lojas com ciclo no Projeto ou no Contrato. Não é duplicado para todas as lojas da rede. Cada vínculo novo guarda o identificador do vínculo original.
   - **Cliente pai:** segue a mesma regra. Recebe o vínculo só se tiver ciclo próprio no Projeto ou no Contrato. O cliente pai Inativo (regra 3) não recebe vínculo.
   - **Vigência Inicial:** é a menor Data de Envio ou Data de Implantação dos ciclos da loja no Projeto.
     - Não se usa a Data de Início do Projeto, nem as datas gravadas pela carga da planilha com o valor fixo de 11/06/2026.
     - Sem data confiável, o vínculo não é criado. A loja vai às pendências do relatório de verificação e recebe o vínculo pela tela (CLI-04), com a data validada.
   - **Vínculos antigos desativados:** ficam como Vínculos de Cliente Encerrados, com a Vigência Final na data da desativação.
   - **Vínculo antigo ativo de cliente inativado:** vira Vínculo de Cliente Encerrado, com a Vigência Final na data efetiva da inativação.
   - **Vínculo antigo com Aditivo:** passa ao Contrato de origem, depois da ABI-13. Antes dela, é impedimento.
   - **Vínculos sobrepostos:** são juntados só quando são exatamente do mesmo Cliente, Projeto e Contrato e com a mesma cobertura. O vínculo resultante guarda os identificadores de todas as origens. As demais sobreposições são impedimento.
   - **Vigência invertida:** é impedimento.
6. **Preservação:**
   - cada registro novo guarda o identificador do registro de origem;
   - as tabelas antigas (`localidades`, `cliente_projetos` e `cliente_contratos`) ficam preservadas, sem uso pela aplicação;
   - nenhum valor é truncado nem apagado.
7. **Código de Terceiros pendente:**
   - a loja sem `codigo_terceiros` é convertida com o código pendente e fica com o aviso "Código de Terceiros obrigatório". O `codigo_localidade` fica no campo "Código da loja na planilha" **[proposta]** (regra 1). A consulta (CLI-03) ganha o filtro "Sem Código de Terceiros";
   - o relatório de verificação lista os códigos pendentes;
   - o primeiro preenchimento do código é feito na edição, mesmo com ciclo ou vínculo, conferida a unicidade (CLI-02);
   - enquanto o código está pendente, a loja não é considerada conciliada e não é usada em operação de integração que dependa do código. O middleware não a procura nem a cria no OE;
   - o ciclo dessa loja não passa a Ativo até o código ser informado (AJ-BI-01).

**Relatório de verificação, antes da conversão**
- **Listado no relatório como pendência, sem impedir a conversão:**
  - o Código de Terceiros pendente, com o `codigo_localidade` da Localidade;
  - a loja sem data confiável para a Vigência Inicial do vínculo (regra 5);
  - o CNPJ inválido;
  - o endereço incompleto.
- **Listado no relatório, impedindo a conversão:**
  - o Código de Terceiros fora do formato `CCCCCC/LL`;
  - o Código de Terceiros que fica repetido na unidade de negócio depois de completado, inclusive com as Localidades excluídas;
  - os clientes que ficariam com o mesmo CNPJ e endereço;
  - o Número da Localidade com mais de 10 caracteres;
  - o nome da Localidade maior que o tamanho do Nome Fantasia;
  - a Localidade Inativa com ciclo não encerrado;
  - o vínculo antigo com Aditivo, antes da ABI-13;
  - os vínculos sobrepostos que não são exatamente do mesmo Cliente, Projeto e Contrato e com a mesma cobertura;
  - a vigência invertida.

  Com algum desses casos, a conversão não roda. O responsável corrige a origem e roda de novo.

**Retirada da Localidade**
- A tela "Localidades" e o item do menu saem.
- A rota `/v1/localidades` sai. O lookup `/v1/lookups/localidades` sai na AJ-BI-01, porque o formulário do ciclo o usa até lá.
- O módulo de permissão `localidades` sai do catálogo. Ninguém recebe permissão automaticamente: o administrador atribui `clientes` e `vinculos_clientes`.
- As rotas de inclusão e de exclusão dos vínculos antigos (`POST` e `DELETE` em `/v1/clientes/:id/projetos/:projetoId` e em `/v1/clientes/:id/contratos/:contratoId`) saem. As consultas `GET /v1/clientes/:id/projetos` e `GET /v1/clientes/:id/contratos` saem na AJ-BI-01, porque o formulário e o filtro do ciclo as usam até lá.
- Os eventos `localidade.criada` e `localidade.alterada` deixam de ser emitidos e saem do catálogo. As assinaturas de webhook que os usam mostram o aviso "Tipo de evento retirado do catálogo", o mesmo da ABI-14.
- Os scripts de carga da planilha (`import_base_instalada.js` e `cleanup_and_localidades.js`) são aposentados depois da conversão e da validação. Ficam guardados só para rastreabilidade e recuperação, sem uso em carga nova. A carga passa a ser a importação do escopo (AJ-API-01) ou a integração.

**Fluxo funcional**
1. O responsável roda o relatório de verificação.
2. Com impedimento, corrige a origem e roda de novo.
3. Sem impedimento, a conversão roda numa só transação e mostra o resumo: clientes criados, ciclos repontados e vínculos criados.

**Critérios de aceite**

1. **Verificação**
   - Dadas as Localidades L1 com "45/2" e L2 com "000045/02" na mesma unidade de negócio, quando o relatório roda, então mostra a duplicidade, e a conversão não roda.
   - Dada uma Localidade sem `codigo_terceiros` e com o `codigo_localidade` "0012", quando o relatório roda, então ela aparece na lista dos códigos pendentes, e a conversão pode rodar.
   - Dada uma Localidade Inativa com um ciclo Ativo, quando o relatório roda, então ela aparece como impedimento, e a conversão não roda.
2. **Conversão**
   - Dado o cliente pai "Rede X" com as Localidades "Loja Centro" e "Loja Sul" e um ciclo em cada, quando a conversão roda, então:
     - há dois Clientes (lojas), com o Nome Fantasia "Loja Centro" e "Loja Sul" e a Razão Social da Rede X;
     - cada ciclo aponta para o Cliente da sua loja;
     - a Rede X fica Inativa, com a observação "Convertido em lojas".
   - Dado o vínculo antigo da Rede X com o Projeto P1, com ciclos das duas lojas em P1 e sem ciclo próprio da Rede X, quando a conversão roda, então cada loja tem um Vínculo de Cliente Ativo com P1, com o identificador do vínculo original, e a Rede X fica Inativa, sem Vínculo de Cliente.
   - Dada a "Loja Centro" com um ciclo em P1 com a Data de Envio 10/03/2026 e outro com a Data de Implantação 20/03/2026, quando a conversão roda, então o vínculo dela com P1 tem a Vigência Inicial 10/03/2026.
   - Dada a "Loja Sul" com ciclos em P1 sem Data de Envio e sem Data de Implantação, só com a data de 11/06/2026 gravada pela carga da planilha, quando a conversão roda, então o vínculo dela com P1 não é criado, e a loja aparece nas pendências do relatório.
   - Dada a Localidade "Loja Norte" sem `codigo_terceiros` e com o `codigo_localidade` "0012", quando a conversão roda, então o Cliente (loja) fica com o Código de Terceiros pendente, com o aviso "Código de Terceiros obrigatório" e com "0012" no campo "Código da loja na planilha".
   - Dado um vínculo antigo desativado, quando a conversão roda, então ele vira Vínculo de Cliente Encerrado.
3. **Preservação**
   - Dada a conversão concluída, quando o responsável consulta um Cliente convertido, então vê a Localidade de origem no histórico. As tabelas antigas continuam com os registros.
4. **Retirada**
   - Dada a conversão concluída, quando o usuário abre o menu "Cadastros", então "Localidades" não aparece. A chamada a `/v1/localidades` não existe mais.

**Referência técnica (não copiar)**
- Localidades: `backend/src/database/migrations/20260604000000_create_localidades.ts` e `20260616000000_add_codigo_terceiros_to_localidades.ts`; `backend/src/services/LocalidadesService.ts`; `frontend/src/pages/Localidades.tsx`. O `codigo_localidade` tem até 50 caracteres (`20260604000000_create_localidades.ts:13`), e a exclusão lógica usa `deleted_at` (`:36`).
- Ciclo: `localidade_id` em `base_instalada_ciclos` (`20260604000001_add_localidade_to_ciclos.ts`).
- Datas do ciclo usadas na Vigência Inicial: Data de Envio = `data_nf_saida` (`20260608100001_add_fiscal_fields_to_ciclos.ts:32`); Data de Implantação = `data_ativacao` (`20260609240000_c4_ciclo_state_machine.ts:18`). A carga da planilha grava só `data_inicio`, com o valor fixo `'2026-06-11'` (`backend/scripts/import_base_instalada.js:27` e `:393`).
- Vínculos antigos: `cliente_projetos` e `cliente_contratos` têm só o indicador `ativo`, sem vigência (`20260528170000_create_operational_foundation.ts:143-199`). A inativação atual do cliente grava `deleted_at` (`ClientesService.ts:338`).
- Menu: `frontend/src/layouts/AuthenticatedLayout.tsx:273-275`. Rotas de vínculo antigo que saem aqui: `backend/src/api/routes/index.ts:171-172` e `:175-176`. As consultas `:167-168` e o lookup `:263` saem na AJ-BI-01. Localidades: `:242-247`.
- Eventos: `localidade.criada` e `localidade.alterada` (`backend/src/services/DomainEventCatalog.ts:782` e `:791`), emitidos em `LocalidadesService.ts:211` e `:285`. O catálogo diz "Never remove an entry from this catalog while the event type is in use." (`DomainEventCatalog.ts:18`).
- Seeds: `20260605100000_sample_localidades.ts` e `00_system_seed.ts`.

---

#### AJ-BI-01 — [Ajuste EP-BI] Cliente (loja) no ciclo, com Vínculo de Cliente vigente

*Origem: D-001 (item 5); D-005 (Q-018 a e b); RN-CLI-08; RN-BI-07 do Novo OE; ACH-BI-019 · Desenvolver depois de: CLI-07*

**História do usuário**
Como operador, quero escolher no ciclo a loja entre as que têm vínculo com o Projeto e o Contrato, para que nenhum equipamento seja registrado numa loja que o Projeto não atende.

**Descrição**
Entrega:
- a loja (Cliente) no lugar do par Cliente + Localidade no ciclo;
- a conferência do Vínculo de Cliente vigente na inclusão com loja, na passagem a Em implantação com loja e a Ativo e na troca da loja, do Projeto ou do Contrato, sem recusar as saídas;
- a loja nas telas que hoje mostram a Localidade, inclusive na visão da Base Instalada por Projeto;
- a retirada das consultas dos vínculos antigos e do lookup de Localidades, que o ciclo usa até esta história.

O que não muda: as demais regras do ciclo (status, transições e campos por status), que vêm nas histórias do épico Base Instalada.

**Regras de negócio**

**Permissões:** as do ciclo, que já existem (`base_instalada`).

**Formulário do ciclo**
- **Ordem:** o usuário escolhe o Projeto, depois o Contrato e depois o Cliente (loja).
- **Lista de lojas:** só os Clientes Ativos com vínculo vigente na data efetiva da operação no Projeto escolhido. O vínculo vale quando não tem Contrato ou tem o Contrato escolhido. Cada loja aparece com o Código de Terceiros, o Nome Fantasia e a cidade.
- **Escolha da loja:** por busca, pelo Código de Terceiros, pelo Nome Fantasia ou pela cidade, entre as lojas filtradas pelo vínculo vigente. A lista não é carregada inteira.
- **Localidade:** o campo sai.
- **Localização:** o campo de texto, que guarda a posição física do equipamento na loja, continua.

**Conferência do vínculo**
- **Quando:** a loja precisa ter vínculo vigente na data efetiva da operação, para o Projeto e o Contrato do ciclo, nestas operações:
  - na inclusão do ciclo, quando a loja é informada;
  - na passagem a Em implantação, se a loja estiver informada;
  - na passagem a Ativo, em que a loja é obrigatória;
  - na troca de loja, de Projeto ou de Contrato.
- **Recusa:** sem vínculo vigente, a recusa é no campo Cliente: "A loja não tem Vínculo de Cliente vigente com o Projeto {código} {e o Contrato {número}} em {data}.".
- **Data conferida:** é a data efetiva da operação: a Data de Implantação na passagem a Ativo, e a data informada nas demais. Conta o vínculo vigente nessa data, mesmo que encerrado depois (Termos, "Vínculo vigente numa data").
- **Saídas:** as passagens a Em movimentação, Em processo de devolução, Devolvido, Encerrado e Cancelado não são recusadas por falta ou vencimento do vínculo. O ciclo aparece em "Vínculo de Cliente ausente", na conferência da ABI-10, para regularização.
- **Sem antecipação:** a loja e o Contrato não são exigidos antes do status que os exige.
- **Fechamento:** a Base Instalada não tem fechamento. A retroação recebida é tratada no OE (RN-BI-11 do OE).
- **Alteração do ciclo:** o vínculo só é conferido quando a loja, o Projeto ou o Contrato mudam. A alteração de outro campo não é recusada pelo vínculo, mesmo com o vínculo encerrado.
- **Ativo:**
  - a loja é obrigatória;
  - a loja sem Código de Terceiros não pode ser usada na passagem a Ativo nem na inclusão em Ativo. A mensagem é "A loja {Nome Fantasia} não tem Código de Terceiros.";
  - a Localidade deixa de ser exigida na passagem a Ativo.

**Evento da troca da loja:** a troca da loja gera o evento que hoje registra a troca da Localidade, com a loja no lugar da Localidade. A ABI-14 troca esse evento pelo de alteração do ciclo.

**Telas que mostram a loja** no lugar da Localidade:
- a lista e o detalhe do ciclo;
- o filtro da Base Instalada, em que "Localidade" sai e "Cliente" passa a buscar a loja;
- a localização atual na lista de Ativos;
- o Dossiê do Ativo e o do Contrato;
- a visão da Base Instalada por Projeto: o formulário, o detalhe e o seletor do ciclo substituído.

**Rotas que saem nesta história:** `GET /v1/clientes/:id/projetos`, `GET /v1/clientes/:id/contratos` e `/v1/lookups/localidades`. O formulário e o filtro do ciclo as usam até aqui, por isso não saem na CLI-07.

**Fluxo funcional**
1. O usuário escolhe o Projeto e o Contrato.
2. A aplicação lista as lojas vinculadas.
3. O usuário escolhe a loja e grava.
4. Na passagem a Em implantação, com loja, e na passagem a Ativo, a aplicação confere o vínculo na data efetiva da operação. Nas passagens de saída, não confere.

**Critérios de aceite**

1. **Lista de lojas**
   - Dada a loja L1 com vínculo vigente com P1 sem Contrato e a loja L2 com vínculo só com P1 e o Contrato B, quando o usuário escolhe P1 e o Contrato A, então só L1 aparece.
   - Dada a loja L3 Inativa com vínculo vigente, quando o usuário abre a lista, então L3 não aparece.
2. **Conferência**
   - Dado um ciclo Pendente com a loja L1 informada, em P1, cujo vínculo terminou em 30/06/2027, quando o usuário passa o ciclo a Em implantação em 05/07/2027, então a aplicação recusa no campo Cliente.
   - Dado o mesmo ciclo, quando o usuário altera só a Localização, então a alteração é aceita.
   - Dado um ciclo Ativo da loja L1 em P1, cujo vínculo terminou em 30/06/2027, quando o usuário solicita a devolução em 05/07/2027, então a passagem a Em processo de devolução é aceita.
   - Dado um ciclo Em implantação da loja L1 em P1, cujo vínculo foi encerrado em 31/07/2027, quando o usuário passa o ciclo a Ativo em 05/08/2027 com a Data de Implantação 20/07/2027, então a passagem é aceita, porque o vínculo estava vigente em 20/07/2027.
   - Dada uma loja sem Código de Terceiros, quando o usuário passa o ciclo dela a Ativo, então a aplicação recusa com a mensagem do código.
   - Dado um ciclo Em implantação com loja com Código de Terceiros e vínculo vigente, sem Localidade, quando o usuário passa o ciclo a Ativo, então a passagem é aceita.
3. **Telas**
   - Dado um ciclo convertido pela CLI-07, quando o usuário abre o detalhe, então vê a loja, sem o campo Localidade.
   - Dado um Ativo com ciclo vigente, quando o usuário abre a lista de Ativos, então a localização atual mostra a loja.
   - Dada a visão da Base Instalada por Projeto, quando o usuário abre o formulário, o detalhe ou o seletor do ciclo substituído, então vê a loja, sem o campo Localidade.
   - Dada esta história entregue, quando o formulário e o filtro do ciclo são usados, então nenhuma chamada vai a `/v1/lookups/localidades`, `GET /v1/clientes/:id/projetos` nem `GET /v1/clientes/:id/contratos`, e essas rotas não existem mais.

**Referência técnica (não copiar)**
- Validação: `backend/src/services/BaseInstaladaService.ts:1707-1731` (`validateEntitiesForCiclo`, `:1653`), com `cliente_projetos`, `cliente_contratos` e `LocalidadesService.validateForCiclo`. Inclusão em `:858-862` e `:921`. Alteração em `:1168-1196`.
- Passagem de status: hoje `transicionarStatusCiclo` (`BaseInstaladaService.ts:1339`, rota `POST /v1/base-instalada/:id/transicionar-status`) e `encerrarCiclo` (`:1464`) não conferem cliente, Projeto nem vínculo. A única validação é `CicloStateMachine.validateTransition` (`:1390-1393`). A conferência do vínculo é nova nesse caminho.
- Requisitos de transição: tirar `localidade_id` de `TRANSITION_REQUIREMENTS[ATIVO]` (`backend/src/services/CicloStateMachine.ts:39-42`) e de `requiresFields` da ação ATIVO (`frontend/src/utils/cicloStatusHelpers.ts:81`). A loja (`cliente_id`) já está na lista do backend.
- Formulário: `frontend/src/pages/BaseInstalada.tsx:660-695`, com os lookups de localidades em `:598` e `:676`.
- Escolha da loja: hoje o formulário e o filtro carregam os clientes por `GET /v1/clientes?status=ATIVO&pageSize=200` (`BaseInstalada.tsx:445` e `:536`), que o serviço limita a 100 registros (`backend/src/services/ClientesService.ts:44`). A visão por Projeto usa `GET /v1/clientes?projeto_id=` (`frontend/src/pages/BaseInstaladaProjeto.tsx:436`), filtrado por `cliente_projetos`.
- Visão por Projeto: `frontend/src/pages/BaseInstaladaProjeto.tsx`. Formulário em `:81`, `:93`, `:600`, `:631`, `:731-737` e `:1771-1785`. Detalhe em `:1115-1118`, `:1227` e `:1962`. Ciclo substituído em `:1828` e `:1850`.
- Seletor do ciclo substituído: `LookupController.ciclosSubstituiveis`, que junta `localidades` (`backend/src/api/controllers/LookupController.ts:426-496`). Também aparece em `BaseInstalada.tsx:2157` e `:2180`.
- Rotas que saem: `backend/src/api/routes/index.ts:167-168` e `:263`. Chamadas: `BaseInstalada.tsx:550`, `:598`, `:671`, `:676` e `:690`; `BaseInstaladaProjeto.tsx:734`; `frontend/src/services/clientesService.ts:73` e `:77`.
- Evento da troca da loja: `ciclo.localidade_alterada` (`BaseInstaladaService.ts:1293-1307`; `DomainEventCatalog.ts:467`). Hoje a troca de `cliente_id` cai no evento genérico `ciclo.alterado` (`BaseInstaladaService.ts:1309-1330`).
- Ativos: `backend/src/services/AtivosService.ts:119` e `:139`. Dossiê: `backend/src/services/DossieService.ts:57-130` e `:172`.
- Contagem de clientes do Projeto e CNPJs na lista de Projetos com ativos, por `cliente_projetos`: `BaseInstaladaService.ts:497` (`getProjectOverview`) e `:554` (`listProjetosComAtivos`).
- Substitui as regras de localidade da ABI-10. A versão que vale está em [ABI-integracao-OE.md](ABI-integracao-OE.md) e já fala em loja.

---

#### AJ-PRJ-01 — [Ajuste EP-PRJ] Projeto sem escolha de clientes e vínculos encerrados com o Projeto

*Origem: D-001; D-004 (Q-001, Q-008); D-005 (Q-018 c e d); RN-CLI-10; US-CLI-04-RF2, regra 4 · Desenvolver depois de: CLI-04*

**História do usuário**
Como operador, quero ver no Projeto as lojas que ele atende, pelos vínculos, e que o encerramento do Projeto encerre esses vínculos, para não manter duas formas de ligar loja e Projeto.

**Descrição**
Entrega:
- a retirada da escolha de clientes do formulário do Projeto;
- as lojas do Projeto pelos Vínculos de Cliente, no detalhe;
- o encerramento dos vínculos quando o Projeto é encerrado ou cancelado.

O que não muda: os status e as travas do Projeto (D-004, Q-008), que vêm da PRJ-03 ([EP-PRJ-projetos.md](EP-PRJ-projetos.md)), entregue antes desta história.

**Regras de negócio**

**Permissões:** as de Projetos, que já existem (`projetos`). As lojas no detalhe aparecem com `vinculos_clientes`, ação consultar.

**Formulário do Projeto:** a escolha de clientes sai. O formulário não cria nem altera vínculos.

**Eventos da escolha de clientes:** os eventos `projeto.cliente_vinculado`, `projeto.cliente_desvinculado` e `projeto.clientes_sincronizados` deixam de ser emitidos e saem do catálogo. As assinaturas de webhook que os usam mostram o aviso "Tipo de evento retirado do catálogo", o mesmo da ABI-14.

**Detalhe do Projeto**
- Mostra as lojas com vínculo, com o Código de Terceiros, o Nome Fantasia, o Contrato, a vigência e o status do vínculo.
- Tem o atalho "Ver em Vínculos de Clientes", que abre a tela filtrada pelo Projeto.

**Encerramento dos vínculos com o Projeto**
- Quando o Projeto passa a Encerrado ou a Cancelado (PRJ-03), os vínculos Ativos dele são encerrados na mesma gravação, com a justificativa "Encerramento do Projeto" ou "Cancelamento do Projeto".
- A Vigência Final é a data do dia. Se já for anterior, é mantida. Se o vínculo ainda não começou, fica igual à Vigência Inicial, com a marca "Encerrado antes do início" **[proposta]**. Esse vínculo não conta como vínculo vigente em nenhuma data.
- Inativar ou bloquear o Projeto não encerra os vínculos.
- Se a operação do Projeto for recusada, nenhum vínculo é encerrado.

**Fluxo funcional**
1. O usuário encerra ou cancela o Projeto.
2. A aplicação muda o status do Projeto e encerra os vínculos Ativos dele na mesma gravação.

**Critérios de aceite**

1. **Formulário e detalhe**
   - Dado o formulário do Projeto, quando o usuário o abre, então não há a escolha de clientes.
   - Dado o Projeto P1 com três lojas vinculadas, quando o usuário abre o detalhe, então vê as três, com a vigência.
2. **Encerramento**
   - Dado o Projeto P1 sem ciclo não encerrado, sem Contrato Ativo e com dois vínculos Ativos, quando o usuário encerra P1, então os dois vínculos ficam Encerrados, com a Vigência Final na data do dia.
   - Dado o Projeto P1 com um vínculo Ativo, quando o usuário bloqueia P1, então o vínculo continua Ativo.
   - Dado um vínculo que começa depois da data do dia, quando o Projeto, sem ciclo não encerrado nem Contrato Ativo, é cancelado, então a Vigência Final fica igual à Vigência Inicial, com a marca "Encerrado antes do início", e o vínculo não conta como vigente nessa data.

**Referência técnica (não copiar)**
- Vínculos no formulário do Projeto: `backend/src/services/ProjetosService.ts:311-386`. Clientes do Projeto: `:94` e `:109`, com a rota `GET /v1/projetos/:id/clientes` (`backend/src/api/routes/index.ts:149`).
- Os status gravados hoje (`CONCLUIDO`, `CANCELADO`) não existem no banco (ACH-PRJ-004). A correção vem na PRJ-03 ([EP-PRJ-projetos.md](EP-PRJ-projetos.md)), entregue antes desta história.
- Eventos: `projeto.cliente_vinculado`, `projeto.cliente_desvinculado` e `projeto.clientes_sincronizados` (`backend/src/services/DomainEventCatalog.ts:724`, `:733` e `:742`), emitidos em `ProjetosService.ts:368`, `:395` e `:407`.

---

#### AJ-CTR-01 — [Ajuste EP-CTR] Vínculos encerrados com o Contrato

*Origem: D-001; D-004 (Q-008); D-005 (Q-018 c e d); RN-CLI-10; US-CLI-04-RF2, regra 4 · Desenvolver depois de: CLI-04*

**História do usuário**
Como operador, quero que o encerramento ou o cancelamento de um Contrato encerre os vínculos das lojas com ele, para que nenhuma loja continue vinculada a um Contrato que acabou.

**Descrição**
Entrega o encerramento dos Vínculos de Cliente com o Contrato quando ele é encerrado ou cancelado.

O que não muda: os status e as travas do Contrato (D-004, Q-008), que vêm nas histórias do épico Contratos. Até a entrega delas, os cenários usam dado preparado no teste.

**Regras de negócio**

**Permissões:** as de Contratos, que já existem (`contratos`).

**Encerramento dos vínculos**
- Quando o Contrato passa a Encerrado ou a Cancelado, os vínculos Ativos com ele são encerrados na mesma gravação, com a justificativa "Encerramento do Contrato" ou "Cancelamento do Contrato".
- A Vigência Final segue a mesma regra da AJ-PRJ-01. O vínculo que ainda não começou fica com a Vigência Final igual à Vigência Inicial e com a marca "Encerrado antes do início" **[proposta]**, e não conta como vínculo vigente em nenhuma data.
- Os vínculos da loja no nível do Projeto, sem Contrato, não são encerrados.
- Se a operação do Contrato for recusada, nenhum vínculo é encerrado.

**Fluxo funcional**
1. O usuário encerra ou cancela o Contrato.
2. A aplicação muda o status do Contrato e encerra os vínculos Ativos com ele na mesma gravação.

**Critérios de aceite**
- Dado o Contrato A com dois vínculos Ativos, quando o usuário encerra A, então os dois ficam Encerrados, com a Vigência Final na data do dia (dado preparado no teste).
- Dada a loja L com um vínculo com o Contrato A e outro com o Projeto sem Contrato, quando A é cancelado, então só o vínculo com A é encerrado (dado preparado no teste).
- Dado um vínculo com o Contrato A que começa depois da data do dia, quando A é encerrado, então a Vigência Final fica igual à Vigência Inicial, com a marca "Encerrado antes do início" (dado preparado no teste).

**Referência técnica (não copiar)**
- Mudança de status e cancelamento do Contrato: `backend/src/services/ContratosService.ts` (cancelamento em `:304`).
- As histórias do épico Contratos com os status e as travas da D-004 (Contrato sem Inativo; recusa do encerramento e do cancelamento com ciclo não encerrado) ainda serão escritas.

---

#### AJ-API-01 — [Ajuste EP-API] Importação do escopo contratado com o Cliente (loja)

*Origem: D-001; D-004 (Q-012: Importação de Escopo Contratado); D-005 (Q-020); RN-CLI-04 · Desenvolver depois de: CLI-01 e CLI-04*

**História do usuário**
Como responsável pela importação do escopo contratado, quero que cada item identifique a loja pelo Código de Terceiros e a vincule ao Projeto, para que a importação crie as lojas e os vínculos no modelo novo, sem duplicar loja.

**Descrição**
Entrega:
- só o formato novo do item, com a loja nos campos da CLI-01;
- a identificação da loja pelo Código de Terceiros em cada item;
- a criação da loja ausente, com as regras da CLI-01;
- a criação do Vínculo de Cliente com o Projeto, no lugar da Localidade e do vínculo antigo;
- as mesmas travas e permissões da tela, com o motivo no item inválido.

**Regras de negócio**

**Permissões:**
- `integracoes`, ação incluir, para importar (já existe);
- `clientes`, ação incluir, para criar a loja ausente;
- `vinculos_clientes`, ação incluir, para criar o Vínculo de Cliente.

Sem a permissão da ação que o item exige, o item fica com erro, com o motivo, e os outros itens seguem. A permissão `integracoes` não dá acesso aos cadastros.

**Formato do item**
- Só o formato novo: o item traz a loja nos campos da CLI-01 (`codigoTerceiros`, `razaoSocial`, `cnpj`, endereço em campos, `tipo` e responsável em nome, e-mail e telefone).
- O formato antigo, com a `localidade` no item, é recusado.
- Os arquivos antigos ficam guardados para auditoria.

**Loja de cada item**
- **Identificação:** o item informa a loja. O Código de Terceiros é obrigatório, completado com zeros e validado como na CLI-01.
- **Loja existente:** é encontrada pelo código, na unidade de negócio, e não é alterada pela importação. Se o CNPJ ou o endereço do item forem diferentes dos da loja, o item gera aviso de divergência, sem alterar o cadastro.
- **Loja ausente:** é criada com os dados do item, com as regras da CLI-01:
  - Razão Social e CNPJ da loja ou, se ausentes, os do cliente do cabeçalho da importação;
  - Nome Fantasia, endereço, Tipo e Responsável.
- **Cliente do cabeçalho:** não é criado nem atualizado pela importação. Só completa os dados da loja.

**Travas da tela**
- A importação aplica as mesmas regras da tela: situação do Cliente e do Projeto, vigências, unicidade e sobreposição dos vínculos.
- O item fica com erro, com o motivo, quando:
  - o código é inválido, falta dado obrigatório ou o CNPJ e o endereço são de outra loja;
  - a loja está Inativa;
  - o Projeto não está Ativo;
  - o vínculo a criar cruzaria outro vínculo da loja com o mesmo Projeto e Contrato, inclusive Encerrado.
- Os outros itens seguem.

**Vínculo**
- Sem vínculo vigente da loja com o Projeto do item, a importação cria o Vínculo de Cliente sem Contrato. A Vigência Inicial é a Data de Início do Projeto, e a Vigência Final, a Data de Fim. Sem Data de Início no Projeto, vale a data da importação.
- O vínculo com o Contrato fica para o usuário (CLI-04).

**Ciclo:** o ciclo criado pela importação aponta para a loja do item.

**Fluxo funcional**
1. A importação lê cada item e identifica a loja pelo Código de Terceiros.
2. Confere o formato, as permissões e as travas da tela. O item inválido fica com erro, com o motivo.
3. Cria a loja ausente e o vínculo que falta.
4. Cria os ciclos do item na loja.

**Critérios de aceite**
1. **Loja**
   - Dado um item com o código "244/4" de uma loja existente, quando a importação roda, então o ciclo aponta para essa loja, e nenhuma loja é criada.
   - Dado um item com o código "000300/01" sem loja, quando a importação roda, então a loja é criada com os dados do item, e o ciclo aponta para ela.
   - Dado um item com o código "12A/01", quando a importação roda, então o item fica com erro, e os outros itens seguem.
   - Dada uma loja existente com CNPJ diferente do item, quando a importação roda, então o item gera aviso de divergência, e o cadastro da loja não muda.
   - Dado um item de uma loja Inativa, quando a importação roda, então o item fica com erro, com o motivo.
   - Dado um cabeçalho com um cliente que não existe, quando a importação roda, então esse cliente não é criado, e a loja ausente do item sem Razão Social usa a do cabeçalho.
2. **Formato**
   - Dado um item no formato antigo, com `localidade`, quando a importação roda, então o item é recusado, com o motivo.
3. **Vínculo**
   - Dada uma loja sem vínculo com o Projeto P1, que vai de 01/01/2027 a 31/12/2028, quando a importação roda, então a loja tem um Vínculo de Cliente com P1, sem Contrato, de 01/01/2027 a 31/12/2028.
   - Dada uma loja com vínculo vigente com P1, quando a importação roda, então nenhum vínculo é criado.
   - Dada uma loja com vínculo Encerrado com P1, sem Contrato, de 01/01/2027 a 30/06/2027, e P1 de 01/01/2027 a 31/12/2028, quando a importação roda, então o item fica com erro, porque o vínculo a criar cruzaria o Encerrado.
4. **Permissão**
   - Dado um usuário com `integracoes` incluir e sem `clientes` incluir, quando a importação traz um item de loja ausente, então o item fica com erro, com o motivo, e a loja não é criada.
   - Dado um usuário com `integracoes` incluir e sem `vinculos_clientes` incluir, quando a importação traz um item de loja sem vínculo com o Projeto, então o item fica com erro, com o motivo, e o vínculo não é criado.

**Referência técnica (não copiar)**
- Formato do item: `LocalidadeInput` em `backend/src/services/IntegracaoEscopoService.ts:40-50`, que passa a ser a loja. Hoje ele não tem número, bairro, complemento, CNPJ nem Razão Social, e o responsável é um texto só.
- Cliente do cabeçalho: `upsertCliente` (`:513-582`) busca por CNPJ, código e Razão Social, completa os campos vazios do cliente encontrado e, sem achar, cria o cliente. Em seguida, grava o vínculo em `cliente_projetos` (`:392-394` e `:628-634`). Esta história tira a criação e a atualização do cliente do cabeçalho.
- Permissão da rota: `POST /v1/integracoes/escopo-contratado` exige hoje só `integracoes`, ação `create` (`backend/src/api/routes/index.ts:271`).
- Localidade: `upsertLocalidade` em `:401` e `:678`. Vínculo antigo: `:629-633`.
- Tela da importação: `frontend/src/pages/IntegracoesEscopo.tsx`.

---

## Épico 5 — Adequação da Base Instalada para a integração com o Novo OE

*Arquivo de trabalho: [ABI-integracao-OE.md](ABI-integracao-OE.md)*

### Notas do épico

- **Data:** 25/11/2026. Atualizada em 26/11/2026 no workspace da Base Instalada, pela revisão e pela D-005 ([registro das correções](../revisao/2026-11-26-correcoes.md), lote 2 e "D-005 — lote B").
- **Origem desta versão:** cópia de `ws-novo-oe/analise/tarefas/JIRA-historias-BI-integracao-OE.md`, de 25/11/2026, atualizada pelas decisões D-001 a D-005 deste workspace ([decisoes.md](../decisoes.md)):
  - a loja passa a ser o Cliente, sem Localidade (D-001 e D-003);
  - o Ativo passa a ter só os status Ativo e Baixado (D-004, Q-006);
  - a troca técnica muda os dois ciclos numa só operação (D-004, Q-004; ABI-17, nova);
  - o ciclo fica no Contrato de origem, com o Aditivo como campo opcional (D-004, Q-009);
  - a D-010 (Q-015): a confirmação cria o cadastro que falta, e a fila se organiza por Projeto e por ciclo (ABI-02 a ABI-04);
  - a rodada 3 (D-005): o vínculo é conferido só nas operações que o exigem; o ciclo Inativo é convertido em Encerrado; a troca técnica e a Troca de Endereço têm exceção em Projeto Bloqueado ou Inativo; a troca técnica tem desistência; a baixa do Ativo tem reversão administrativa; a versão nova de solicitação já decidida gera conflito de versão, com conciliação.
- **Versão que vale:** esta é a versão das histórias da aplicação de Base Instalada. A do workspace do OE não foi alterada. O mapeamento completo da integração, com as APIs do middleware, está em [../integracao-OE.md](../integracao-OE.md).
- **Sistema:** aplicação de Base Instalada (`gestao-base-instalada-auth`), e não o Novo OE. As histórias são cadastradas no projeto do Jira dessa aplicação. No Jira do OE, a integração continua sem história, como foi decidido em 09/11/2026.
- **Base:**
  - os ajustes levantados em `ws-novo-oe/analise/integracao-BI-ajustes-aplicacao.md`, itens 1 a 17;
  - as regras do OE para a integração, na redação do Épico 06 do OE (`ws-novo-oe/analise/redacao/EP-06-base-instalada.md`):
    - seção 9: RN-BI-I00 a RN-BI-I14;
    - I06.1: RN-BI-I07, identificação dos cadastros;
    - RN-BI-02 a RN-BI-05, RN-BI-12, RN-BI-14 a RN-BI-18;
    - US-BI-01-RF4 a RF6;
  - as decisões Q-050, Q-057, Q-060, Q-061, Q-063, Q-066 e Q-087 a Q-091 (`ws-novo-oe/analise/decisoes.md`);
  - as decisões de 25/11/2026 sobre a aplicação de Base Instalada:
    - **D-BI-1:** a aplicação ganha o status Em movimentação, com as mesmas transições do OE;
    - **D-BI-2:** falta de cadastro bloqueia a confirmação da solicitação. Substituída pela D-010 (Q-015) deste workspace, de 30/11/2026: a confirmação cria o cadastro que falta;
  - o código da aplicação de Base Instalada (cópia de 25/11/2026) e o do OE (cópia de 24/11/2026).
- **Situação:** nenhuma história deste arquivo está no Jira.
- **Inventário:** 16 histórias a cadastrar: ABI-01 a ABI-10 e ABI-12 a ABI-17, em quatro subépicos.
  - A ABI-11 foi substituída pela CLI-01, pela CLI-02 e pela CLI-07 ([EP-CLI-clientes.md](EP-CLI-clientes.md)). Ela fica no arquivo só como remissão e não vai ao Jira.
  - A ABI-17 é nova.
  - As histórias do épico de Clientes (EP-CLI) vêm antes das que usam a loja: ABI-03, ABI-04, ABI-06, ABI-08, ABI-09, ABI-10 e ABI-17.
- **Formato:** só histórias, no template do Jira: História do usuário, Descrição, Regras de negócio, Fluxo funcional e Critérios de aceite, com os critérios em cenários Dado/Quando/Então. A "Referência técnica (não copiar)" de cada história pode virar comentário.
- **Identificadores:** ABI-01 a ABI-17 são **provisórios**. Depois do cadastro, troque-os pelas chaves do Jira.
- **Rótulos:**
  - `integracao-oe` em todas;
  - o do subépico: `abi-1`, `abi-2`, `abi-3` ou `abi-4`;
  - o da frente: `frente-1` ou `frente-2`.
- **Rodada 3 de perguntas (Q-018 a Q-023):** decidida na D-005 (26/11/2026). As regras decididas estão nas histórias, e as traduções da decisão estão nos itens 17 a 20.
- **Outras perguntas abertas:** as regras com a linha "Ponto de retorno" dependem da Q-005 (d) (PH-02). A Q-015 foi decidida na D-010 (30/11/2026): a ABI-02, a ABI-03 e a ABI-04 já trazem a decisão. A seção Permissões tem o ponto PH-03: os perfis por empresa vêm no épico de usuários e acessos (D-010). O texto atual vale até lá. Se a resposta mudar uma regra já cadastrada, a mudança vem por história nova. A tabela PH está em [perguntas.md](../perguntas.md).

### Épico — texto para o Jira

**Nome:** Adequação da aplicação de Base Instalada para a integração com o Novo OE

**Objetivo**
Preparar a aplicação de Base Instalada para trocar dados com o Novo OE, por meio do middleware, sem perda nem duplicidade de dado e sem ciclo inconsistente no OE. Ao fim do épico, a aplicação:
- recebe as Solicitações de Conciliação abertas no OE;
- deixa o analista analisar cada solicitação, confirmar ou recusar;
- torna o resultado definitivo nos dois sistemas: aplica a alteração na própria base e devolve ao OE o estado consolidado;
- segue as mesmas transições de status do OE;
- identifica os cadastros pelas mesmas chaves do OE;
- envia eventos confiáveis, versionados e com o estado diário dos ciclos.

**Contexto**
O OE e a aplicação de Base Instalada têm motores próprios de Base Instalada e funcionam sozinhos. Com a integração habilitada:
- a aplicação de Base Instalada é a fonte dos dados operacionais do ciclo;
- o OE é a fonte dos dados financeiros: datas de faturamento, data-base de reajuste, Tipo de Custo, condições comerciais e fechamentos;
- a alteração feita no OE em dado operacional não altera a aplicação diretamente: vira uma Solicitação de Conciliação, que um analista da aplicação confirma ou recusa;
- a aplicação envia ao OE os eventos dos ciclos e, todo dia, o estado deles.

**Escopo**
- ABI.1 — Solicitações de Conciliação do OE: recebimento, fila de pendências, análise, confirmação, recusa, reanálise e pedido de correção, com a resposta ao OE.
- ABI.2 — Máquina de estados e movimentações iguais às do OE: status Em movimentação, Troca de Endereço por ciclo novo, mudança de Contrato ou de Projeto por ciclo novo, encerramento e cancelamento por um só caminho, datas e campos obrigatórios por status.
- ABI.3 — Cadastros e chaves de correspondência: tamanhos e formatos dos códigos, Data de Início do Projeto, status Ativo e Baixado do Ativo, Contrato pai do Aditivo e ciclo no Contrato de origem. O Código de Terceiros da loja está nas histórias de Clientes (CLI-01 e CLI-02).
- ABI.4 — Eventos e conciliação diária: evento gravado na mesma transação da operação, versão do ciclo, estado diário, carga inicial e pendências de integração da própria aplicação.

**Fora do escopo**
- O middleware e as APIs do OE que ele usa, especificados em etapa posterior (RN-BI-I00).
- Dados que só o OE guarda: datas de faturamento, Tipo de Custo, data-base de reajuste, retirada e suspensão da cobrança como dado, origem M/A, indicação de conciliação e inconsistências do OE (RN-BI-I10).
- A guarda do ID do Ciclo do OE no ciclo da aplicação: o OE guarda o identificador da aplicação, e não o contrário (RN-BI-I05).

**Critério de conclusão do épico**
- Uma Solicitação de Conciliação de cada tipo pode ser recebida, analisada, confirmada ou recusada, com a resposta entregue ao OE e o resultado gravado na aplicação.
- Nenhuma passagem de status da aplicação fica fora da tabela do OE.
- Os cadastros da aplicação cabem nas chaves e nos tamanhos do OE.
- Nenhum evento se perde, nem sai de uma operação desfeita.

---

### Como ler

- **"Desenvolver depois de"** indica só a ordem de desenvolvimento entre histórias deste arquivo.
- **Sem pendências no texto do Jira:** cada história traz só o que está decidido e funciona sozinha.
- **"(dado preparado no teste)":** cenário que usa dado de outra história ainda não entregue, preparado no ambiente de teste. Quando a história de origem for entregue, o cenário é repetido com o dado real.
- **Nomes de tela e de campo:** os da aplicação de Base Instalada, com o nome da coluna entre crases quando ajuda o desenvolvimento. Quando o OE usa outro nome, ele aparece uma vez, entre parênteses.
- **Autorização no servidor:** toda ação e consulta é conferida pelo servidor, independentemente do que a tela mostra. A negação é registrada na auditoria, como já é feito hoje (`logDeniedAccess`).
- **Empresa e abrangência:** todas as consultas e operações respeitam a empresa ativa (CTX-02) e os Projetos da abrangência do vínculo do usuário com a empresa (AJ-USR-02): "Todos os Projetos da empresa" ou "Projetos selecionados". O administrador global (AJ-USR-01) vê todos os Projetos da empresa. As telas da integração seguem a abrangência, e não o Projeto ativo, como diz a CTX-03 **[proposta]**.
- **Siglas nas referências técnicas:**
  - `S/` = `backend/src/services/`;
  - `BIS` = `S/BaseInstaladaService.ts`;
  - `CSM` = `S/CicloStateMachine.ts`;
  - `FND` = `backend/src/database/migrations/20260528170000_create_operational_foundation.ts`;
  - `INI` = `backend/src/database/migrations/20260525123900_create_initial_schema.ts`;
  - `C4` = `backend/src/database/migrations/20260609240000_c4_ciclo_state_machine.ts`.

#### Termos

- **Solicitação de Conciliação:** pedido aberto no OE quando um usuário altera um dado operacional do ciclo. A aplicação recebe, e um analista confirma ou recusa. No menu, a tela se chama "Solicitações do OE".
- **Nº da solicitação:** identificador da solicitação no OE. Junto com o código do Tenant e a versão, é a chave de idempotência (ABI-01) **[proposta]**.
- **Versão:** cada correção de uma solicitação ainda não decidida chega como versão nova. Só a versão vigente pode ser decidida, e a anterior fica **Substituída**. A versão nova de uma solicitação já decidida fica com a situação **Conflito de versão** (ABI-01 e ABI-04).
- **Dependência:** uma solicitação depende de outra quando só vale se a outra for confirmada. Exemplo: a correção de um ciclo criado por solicitação ainda não confirmada.
- **Estado operacional do ciclo:** o conjunto de dados que a aplicação envia ao OE para cada ciclo, definido na ABI-14. A mesma estrutura serve para os eventos de ciclo, a resposta à solicitação, o estado diário e a carga inicial.
- **Resposta ao OE:** mensagem que a aplicação envia ao OE quando decide uma solicitação ou muda a situação dela. Leva a decisão e o estado operacional dos ciclos envolvidos.
- **Código de Terceiros:** código da loja (Cliente) no Protheus, no formato `CCCCCC/LL` (cliente e loja). É a chave da loja entre a aplicação e o OE (CLI-01).
- **Loja:** o Cliente da aplicação. Cada Cliente é uma loja, ligada ao Projeto e ao Contrato pelo Vínculo de Cliente (CLI-04). Não há mais Localidade (D-001).
- **Ciclo vigente:** ciclo em Pendente, Em implantação ou Ativo. O Ativo tem no máximo um ciclo vigente (RN-BI-02 do OE).

#### Permissões

A aplicação usa permissões por módulo, com as ações consultar (`can_read`), incluir (`can_create`), alterar (`can_update`) e excluir (`can_delete`). Cada história inclui no catálogo as permissões que entrega.

| Módulo (`module_name`) | Ação | Para quê | Incluída em |
|---|---|---|---|
| `solicitacoes_oe` (novo) | consultar | Fila e análise das Solicitações de Conciliação | ABI-02 |
| `solicitacoes_oe` | alterar | Confirmar, recusar, pedir correção ao OE e registrar a regularização do conflito de versão | ABI-04 |
| `integracoes` (já existe) | alterar | Execução manual do estado diário e da carga inicial | ABI-15 |
| `base_instalada` (já existe) | alterar | Troca de Endereço, desistência e mudança de Contrato ou de Projeto | ABI-08, ABI-09 |
| `base_instalada` (já existe) | incluir e alterar | Troca técnica: incluir, porque cria o ciclo novo; alterar, porque passa o substituído a Em processo de devolução **[proposta]** | ABI-17 |
| `base_instalada` (já existe) | excluir | Cancelamento do ciclo, agora como passagem de status, inclusive o do ciclo novo na desistência da troca técnica | ABI-07, ABI-17 |
| `ativos_reversao_baixa` (novo) | alterar | Reverter a baixa do Ativo, com justificativa **[proposta]** | ABI-12 |
| `webhook_events`, `eventos_dominio` e `integracoes` (já existem) | consultar; alterar, em `webhook_events` e `integracoes` | Pendências de integração da aplicação | ABI-16 |

A configuração da integração com o OE (ABI-01) não usa permissão de módulo: é única para a aplicação e mantida só pelo administrador global (AJ-USR-01) **[proposta]**.

O papel Administrador recebe as permissões novas com todas as ações, como já é feito no seed `20260616000001_webhook_permissions_seed.ts`. Os papéis Operador e Visualizador não recebem nada automaticamente: o administrador atribui.

*Ponto de retorno (não vai ao Jira): PH-03 — D-010 — o catálogo de permissões continua o atual: módulo com as ações consultar, incluir, alterar e excluir (Q-017 a). Os papéis atuais valem até a história de perfis por empresa do épico de usuários e acessos (Q-010 c). Ela cria os perfis de referência Consulta, Operação, Cadastros, Solicitações do OE e Administração, copia-os para cada empresa e define as permissões de cada perfil, inclusive as desta seção. Sem bloqueio do desenvolvimento.*

---

### O que acontece nos dois sistemas em cada decisão

Esta tabela mostra ao analista o efeito de cada decisão. As colunas do OE vêm das regras RN-BI-I03 a RN-BI-I06 e não são entregues por estas histórias.

| Situação na aplicação | O que a aplicação faz | Mensagem ao OE | Situação no OE | Efeito no OE |
|---|---|---|---|---|
| Aguardando análise | Registra a solicitação na fila | Confirma o recebimento | Aguardando análise da BI | O ciclo mostra a indicação "Proposta" |
| Confirmada | Cria os cadastros que faltam e aplica a alteração na própria base, na mesma transação da decisão. A alteração passa a valer na Base Instalada | Confirmação, com o estado operacional dos ciclos envolvidos | Confirmada pela BI | Consolida os dados operacionais, como alteração de origem A, e preserva os financeiros. O ciclo passa a mostrar a origem A, e a alteração manual (M) fica no histórico **[proposta]**. Sem outra solicitação aberta, o ciclo passa a "Integrado BI + OE" |
| Recusada | Não altera os dados. Registra o motivo | Recusa, com o estado que deve prevalecer | Recusada pela BI | Aplica o estado recebido, com a origem A, e mostra o alerta "Alteração recusada" (RN-BI-I06) |
| Em reanálise | Marca a solicitação que dependia de uma recusada | Aviso de reanálise | Aguardando análise da BI, com o indicador de reanálise | Nenhum dado muda |
| Aguardando correção no OE | Registra o que corrigir | Pedido de correção | Aguardando análise da BI, com o indicador de ação necessária no OE | O usuário do OE corrige, e chega uma versão nova |
| Conflito de versão | Grava a versão nova de uma solicitação já decidida, sem nova decisão, e mantém a decisão anterior | Nenhuma direta: o middleware registra o conflito, consulta os dois lados e envia a cada um o resultado da conciliação | Confirmada pela BI por conciliação, quando o estado dos ciclos atende à versão vigente; senão, pendente de regularização | O OE não aplica a resposta da versão anterior (D-005, Q-022) |

**Definitivo nos dois sistemas:** a solicitação está concluída quando a decisão está gravada na aplicação e a resposta está "Entregue ao OE", pela confirmação do middleware (ABI-04). A tela mostra as duas coisas. No conflito de versão, a solicitação está concluída só quando os dois lados reconhecem o resultado consistente (ABI-04).

*Nota (não vai ao Jira): D-010 — a Base Instalada é a dona do dado: a alteração vinda do OE só passa a valer nela depois da confirmação. A passagem de M para A no OE segue a leitura da tabela. A RN-BI-10 do OE diz hoje que a origem "não muda com a confirmação nem com a recusa"; o ajuste é no documento do OE ([integracao-OE.md](../integracao-OE.md), seção 10, item 16).*

---

### Subépicos e frentes de trabalho

| Subépico | Histórias | Frente | Rótulos |
|---|---|---|---|
| ABI.1 — Solicitações de Conciliação do OE | ABI-01 a ABI-06 | Frente 1 | `integracao-oe`, `abi-1`, `frente-1` |
| ABI.2 — Máquina de estados e movimentações | ABI-07 a ABI-10 e ABI-17 | Frente 2 | `integracao-oe`, `abi-2`, `frente-2` |
| ABI.3 — Cadastros e chaves de correspondência | ABI-12 e ABI-13 (a ABI-11 foi substituída pelas CLI-01, CLI-02 e CLI-07) | Frente 2 | `integracao-oe`, `abi-3`, `frente-2` |
| ABI.4 — Eventos e conciliação diária | ABI-14 a ABI-16 | Frente 1 (ABI-14) e Frente 2 (ABI-15, ABI-16) | `integracao-oe`, `abi-4`, `frente-1` ou `frente-2` |

No Jira, cada subépico pode ser um épico próprio, como nos Épicos 11 e 12 do OE.

**Ordem sugerida:**
- **Frente 1:** ABI-14 → ABI-01 → ABI-02 → ABI-03 → ABI-04 → ABI-05 → ABI-06.
- **Frente 2:** ABI-07 → ABI-08 → ABI-09 → ABI-17 → ABI-10 → ABI-12 → ABI-13 → ABI-15 → ABI-16.
- **Antes das duas frentes:** as histórias de Clientes (EP-CLI), pelo menos CLI-01, CLI-04, CLI-07 e AJ-BI-01, porque a loja e o Vínculo de Cliente vêm delas.

**Onde uma frente espera a outra:**
- As ABI-03, ABI-04, ABI-06, ABI-08, ABI-09, ABI-10 e ABI-17 usam a loja (Cliente) e a verificação de vínculo da AJ-BI-01 (EP-CLI). Até a entrega dela, os cenários usam dado preparado no teste.
- A ABI-06, última da Frente 1, usa as operações da ABI-08 e da ABI-09. Por isso, a Frente 2 começa pela ABI-07, a ABI-08 e a ABI-09.
- A ABI-04, da Frente 1, executa na confirmação da Troca técnica a operação da ABI-17, da Frente 2. Até a entrega da ABI-17, o cenário da troca técnica usa dado preparado no teste.
- As ABI-08, ABI-09 e ABI-17, da Frente 2, gravam o evento com o estado operacional dos dois ciclos. A estrutura do estado e a gravação do evento na transação são da ABI-14, a primeira da Frente 1. Se a Frente 2 chegar antes, essas histórias esperam a ABI-14.
- O estado operacional da ABI-14, da Frente 1, leva o número do Aditivo, campo que vem da ABI-13, da Frente 2. Até a entrega da ABI-13, o campo vai vazio, e os cenários com Aditivo usam dado preparado no teste.
- A ABI-15, da Frente 2, usa o estado operacional e a versão do ciclo da ABI-14, da Frente 1. Ela fica no fim da Frente 2.
- A ABI-16, da Frente 2, mostra as solicitações recusadas no recebimento da ABI-01, da Frente 1. Ela é a última da Frente 2.
- As verificações da análise (ABI-03) e a confirmação (ABI-04) usam a máquina de estados e as validações da aplicação como estiverem. Quando a Frente 2 entrega as ABI-07 e ABI-10, as regras novas passam a valer também ali, sem outra mudança na Frente 1.

**Donos dos componentes comuns:**
- **ABI-14:** gravação do evento na transação, versão do ciclo e estrutura do estado operacional do ciclo, com o bloco `cadastros`. As histórias que gravam eventos usam essa base. A ABI-04 e a ABI-15 reaproveitam a estrutura.
- **ABI-17:** operação de troca técnica. A confirmação da Solicitação de Conciliação do tipo Troca técnica (ABI-04) executa essa operação.
- **ABI-07:** tabela de transições. As ABI-08, ABI-09 e ABI-04 passam por ela.
- **ABI-02:** módulo de permissão `solicitacoes_oe`.

---

### Itens para a especificação técnica da integração (não copiar para o Jira)

A especificação técnica, com rotas, mensagens, autenticação e erros do middleware, está em [../integracao-OE.md](../integracao-OE.md). Os itens abaixo continuam valendo e estão incorporados nela.

Estes pontos são do OE e do middleware, e não destas histórias. Ficam aqui para a especificação técnica ficar coerente com o que a aplicação recebe e envia.

1. **Campos que o OE envia na solicitação:** os da tabela da ABI-01, por tipo. O "valor anterior no OE" de cada campo é opcional, e a tela de análise o mostra quando ele vem.
2. **Documentos fiscais:** o XML da NF vai na própria solicitação, como anexo, e não por link.
3. **Respostas da aplicação:** a confirmação, a recusa, o aviso de reanálise e o pedido de correção saem pelo mecanismo de webhooks da aplicação, com assinatura e reenvio (ABI-04 e ABI-05). O middleware assina esses eventos.
4. **Correspondência entre o Tenant e a unidade de negócio:** o código do Tenant é o código da unidade de negócio (`business_units.code`), com até 10 caracteres (ABI-12).
5. **Identificador do ciclo da aplicação:** o OE guarda no ID Ciclo Externo o `id` do ciclo da aplicação (`base_instalada_ciclos.id`), o mesmo dos eventos (`aggregate_id`). O código do ciclo (`ciclo_codigo`) vai junto, para exibição.
6. **Correspondência de status:** com a decisão D-BI-1, Em movimentação passa a ter correspondente na aplicação. A RN-BI-I08 do OE precisa de ajuste de redação: ver a redação do Épico 06, trecho "D-BI-1".

### Verificações para o refinamento técnico (não copiar para o Jira)

1. **Rota de entrada (ABI-01):** é a primeira rota da aplicação autenticada por credencial técnica, e não pelo token do usuário. Conferir com a assinatura já usada na saída dos webhooks (`WebhookSignatureService`) e com a criptografia de segredos (`WebhookSecretCryptoService`).
2. **Operações reaproveitadas na confirmação (ABI-04 e ABI-06):** a confirmação chama os mesmos serviços da operação manual (`BaseInstaladaService`, `CicloStateMachine`). Esses serviços precisam aceitar a transação externa e o contexto da solicitação.
3. **Índice de ciclo único (ABI-07):** a coluna gerada `single_active_cycle_key` (`FND:333-354`) passa a usar o status, e não a `situacao`. Conferir o efeito em `OperationalValidationService.ts:194-212` e em `BaseInstaladaService.ts:886-909`.
4. **Volume do estado diário (ABI-15):** a planilha de origem tem 110.358 linhas. Conferir o tamanho do lote e o tempo da rotina.
5. **Migrações com verificação prévia (ABI-12 e ABI-13):** nenhuma migração trunca dado. Conferir em homologação o relatório de verificação com a base real.

---

### Subépico ABI.1 — Solicitações de Conciliação do OE

#### ABI-01 — Recebimento das Solicitações de Conciliação do OE

*Origem: RN-BI-I00, RN-BI-I03 e RN-BI-I04; Q-057, Q-060 (f), Q-061 (a); ajuste 1 de integracao-BI-ajustes-aplicacao.md; D-005 (Q-022) e D-008 (Q-033) da Base Instalada · Desenvolver depois de: ABI-14 (gravação do evento na transação)*

**História do usuário**
Como aplicação de Base Instalada, quero receber do OE as Solicitações de Conciliação, com as versões e as dependências, para que cada alteração feita no OE chegue para análise sem se perder nem se duplicar.

**Descrição**
Entrega:
- a configuração da integração com o OE;
- a rota de entrada das Solicitações de Conciliação, autenticada por credencial técnica;
- o registro da solicitação, com as versões, as dependências e os documentos.

Não entrega:
- a fila e a tela de análise (ABI-02 e ABI-03);
- a decisão (ABI-04 a ABI-06).

**Regras de negócio**

**Configuração da integração com o OE**

Fica em Configurações, numa aba nova "Integração com o OE".

**Configuração única [proposta]**
- A configuração é única para a aplicação, e não uma por empresa. É exceção à regra "todo registro pertence a uma empresa".
- A mesma chave, o mesmo segredo e o mesmo horário valem para todos os Tenants.
- É mantida só pelo administrador global (AJ-USR-01), e não pela permissão `integracoes` de uma empresa.

| Campo | Obrigatório | Regra |
|---|---|---|
| Integração com o OE habilitada | Sim | Sim ou Não; padrão Não. Com Não, a rota de entrada recusa as solicitações, e a rotina do estado diário não roda (ABI-15) |
| Chave de acesso do OE | Com a integração habilitada | Gerada pela aplicação na habilitação. Aparece uma vez, na geração, e pode ser gerada de novo, o que invalida a anterior |
| Segredo de assinatura | Com a integração habilitada | Gerado pela aplicação e guardado criptografado. Aparece uma vez, na geração |
| Horário do estado diário | Com a integração habilitada | Hora e minuto; padrão 02:00. Usado pela ABI-15 |

Toda alteração da configuração é registrada na auditoria, sem gravar a chave nem o segredo.

**Rota de entrada**
- Aceita só chamadas com a chave de acesso e a assinatura do corpo válidas, e com o carimbo de tempo dentro de 5 minutos. Sem isso, recusa sem gravar nada e registra a tentativa na auditoria.
- Não depende de usuário logado nem da empresa ativa da sessão. A empresa vem do código do Tenant da solicitação, comparado com o código da empresa (CTX-02).
- Com a integração desabilitada, recusa a chamada com a mensagem "Integração com o OE desabilitada na aplicação de Base Instalada".
- **Empresa que não está Ativa** (D-008, Q-033):
  - com a empresa Bloqueada, Inativa ou Encerrada (EMP-03), a rota recusa a solicitação, sem gravar nada, com o motivo "Empresa {situação} na Base Instalada" e a resposta `422 EMPRESA_NAO_ATIVA`;
  - o middleware registra a recusa como pendência, para reenvio depois da reativação (MID-06);
  - o reenvio depois da reativação é tratado como primeiro recebimento.

**Campos do cabeçalho da solicitação**

| Campo | Obrigatório | Regra |
|---|---|---|
| Nº da solicitação | Sim | Identificador da solicitação no OE |
| Versão | Sim | Inteiro, a partir de 1 |
| Tipo da operação | Sim | Um dos tipos da tabela seguinte |
| Código do Tenant | Sim | Igual ao código de uma empresa da aplicação. A empresa precisa estar Ativa (ver "Rota de entrada") |
| Responsável no OE | Sim | Nome e login do usuário do OE |
| Aberta em | Sim | Data e hora da abertura no OE. É a mesma em todas as versões e é a base da contagem de 3 dias |
| Versão registrada em | Sim | Data e hora da versão no OE |
| Justificativa do OE | Conforme o tipo | Motivo ou justificativa informados pelo usuário do OE na operação |
| Depende de | Não | Lista de Nº de solicitações de que esta depende |
| Solicitação relacionada | Na desistência | Nº da solicitação da Troca de Endereço desistida |
| Itens | Sim | Ativos e ciclos envolvidos. Em cada item: ID do Ciclo no OE; identificador do ciclo na aplicação, quando o ciclo já existe nela; número de série; identificador do Ativo na aplicação, quando o OE o tem |
| Dados propostos | Sim | Campos do tipo da operação, na tabela seguinte. Cada campo pode trazer o valor anterior no OE |
| Documentos | Conforme o tipo | XML da NF de envio ou de devolução |
| Dados cadastrais (`cadastros`) | Sim | Projeto, Contrato, loja e Modelo citados, gravados com a versão |

**Tipos da operação e dados propostos**

| Tipo | Dados propostos | Decidido em |
|---|---|---|
| Inclusão de ciclo | Ativo: número de série, Part Number do Modelo; Projeto: código; Contrato: número, obrigatório a partir de Ativo; loja: Código de Terceiros, obrigatória a partir de Ativo; status inicial (Pendente, Em implantação ou Ativo); Data de Envio e NF de Envio, opcionais; Data de Implantação, obrigatória em Ativo | ABI-04 |
| Mudança de status | Status novo; data efetiva; Data de Implantação, na passagem a Ativo; motivo, quando o status exige | ABI-04; ABI-06 quando o status de origem ou de destino é Em movimentação |
| Devolução | Status novo: Em processo de devolução ou Devolvido; Data da Solicitação de Devolução ou Data de Devolução; motivo da devolução; no Devolvido, a NF de devolução (número, série, data de emissão e chave de acesso) e o XML | ABI-04 |
| Encerramento | Data do encerramento; motivo | ABI-04; ABI-06 quando o ciclo está Em movimentação |
| Cancelamento | Data do cancelamento; motivo | ABI-04 |
| Troca técnica | Ciclo da máquina substituída; máquina nova: número de série e Part Number; ciclo novo: status, Data de Implantação, loja, Projeto e Contrato; devolução da substituída: data e motivo; retirada da cobrança da substituída, quando feita na troca: Data da Retirada e justificativa, só para informação | ABI-04 |
| Retirada da cobrança | Data da Retirada; justificativa | ABI-04 |
| Correção de dados | Um ou mais destes campos: número de série; Data de Envio; NF de Envio (número, série, data e chave de acesso); Data de Implantação; Data da Solicitação de Devolução; Data de Devolução; NF de devolução e XML | ABI-04 |
| Mudança de vínculo | Loja, Projeto ou Contrato novos; data efetiva | ABI-04 em Pendente e Em implantação; ABI-06 a partir de Ativo |
| Troca de Endereço | Ciclo de origem; loja de destino: Código de Terceiros; Data de Saída da Localidade de Origem; ciclo de destino: ID do Ciclo no OE, status e Data de Implantação, quando nasce Ativo | ABI-06 |
| Desistência da Troca de Endereço | Solicitação relacionada; justificativa | ABI-06 |

**Validação do recebimento**
- O recebimento confere só a estrutura: cabeçalho completo, tipo conhecido, empresa encontrada e Ativa, campos obrigatórios do tipo e documentos legíveis. A validade operacional é conferida na análise (ABI-03), e não no recebimento.
- A solicitação com estrutura inválida é recusada com a lista dos erros. O OE trata como "Falha de integração" e reenvia corrigida (RN-BI-I03).
- A recusa por estrutura não grava a versão para fins de idempotência. O reenvio corrigido usa a mesma versão e é tratado como primeiro recebimento **[proposta]**.
- A mesma solicitação e versão recebida de novo não é gravada outra vez. A resposta é a mesma do primeiro recebimento. A repetição é identificada pelo código do Tenant, pelo Nº e pela versão **[proposta]**.
- A versão nova de uma solicitação ainda não decidida:
  - passa a ser a vigente;
  - deixa a anterior Substituída;
  - não muda a data de abertura nem reinicia a contagem de 3 dias.
- A versão menor que a vigente, recebida fora de ordem, é gravada já como Substituída.
- A versão nova de uma solicitação já Confirmada ou Recusada (D-005, Q-022):
  - é gravada com a situação "Conflito de versão" e o conflito Em conciliação, sem nova decisão. A decisão já gravada não muda;
  - recebe a resposta `409 SOLICITACAO_JA_DECIDIDA`, com a mensagem "Solicitação já decidida na aplicação de Base Instalada" e a versão decidida;
  - aparece na fila (ABI-02). A conciliação é da ABI-04;
  - nunca vira solicitação independente.
- A solicitação que depende de outra ainda não recebida é gravada. Ela fica com o indicador "Bloqueada por dependência", até a outra chegar e ser decidida.
- A solicitação que depende de outra já Recusada é gravada direto Em reanálise, com o motivo da recusa e o link para a recusada, como na ABI-04. A aplicação envia ao OE o aviso de reanálise (`conciliacao.reanalise`, ABI-04).
- Na desistência da Troca de Endereço, a solicitação relacionada recebe o indicador "Obsoleta — desistência recebida" e não pode mais ser confirmada (Q-060 f).
- A desistência cuja Troca de Endereço ainda não foi recebida é gravada com "Bloqueada por dependência". Quando a Troca de Endereço chega, ela já entra com "Obsoleta — desistência recebida".

**Situação inicial:** a solicitação recebida fica Aguardando análise, salvo a que depende de solicitação já Recusada, que fica Em reanálise.

**Auditoria:** o recebimento registra o Nº, a versão, o tipo, a empresa, a data e a hora do recebimento e o resultado: gravada, repetida, gravada em conflito de versão ou recusada.

**Fluxo funcional**
1. O administrador global habilita a integração e gera a chave e o segredo.
2. O middleware envia a solicitação à rota de entrada.
3. A aplicação confere a credencial, a assinatura e a estrutura.
4. A aplicação grava a solicitação, a versão, os itens, os dados propostos, os dados cadastrais e os documentos, numa só transação.
5. A aplicação responde ao middleware com o resultado.

**Critérios de aceite**

1. **Habilitação**
   - Dado o administrador global, quando ele habilita a integração com o OE, então a aplicação gera a chave e o segredo, mostra os dois uma vez e registra a habilitação na auditoria, sem gravar os valores.
   - Dado um usuário com `integracoes` alterar na empresa ativa, que não é administrador global, quando ele abre a aba "Integração com o OE" ou chama a rota da configuração, então a aplicação nega o acesso e registra a negação.
   - Dadas as empresas T1 e T2 Ativas e a integração habilitada pelo administrador global com T1 no contexto, quando chegam solicitações válidas dos Tenants T1 e T2, com a mesma chave e a mesma assinatura, então as duas são gravadas.
2. **Credencial**
   - Dada uma chamada sem chave, com chave errada, com assinatura inválida ou com carimbo de tempo de mais de 5 minutos, quando ela chega à rota de entrada, então a aplicação recusa, não grava a solicitação e registra a tentativa na auditoria.
   - Dada a integração desabilitada, quando chega uma solicitação válida, então a aplicação recusa com "Integração com o OE desabilitada na aplicação de Base Instalada".
3. **Gravação**
   - Dada uma solicitação de Inclusão de ciclo, válida, com o código do Tenant de uma empresa Ativa, quando ela chega, então fica Aguardando análise, com os itens, os dados propostos e a data de abertura do OE.
   - Dado um código do Tenant sem empresa correspondente, quando a solicitação chega, então é recusada com o erro "Empresa não encontrada para o Tenant {código}".
   - Dada a empresa T1 Bloqueada, quando chega uma solicitação válida do Tenant T1, então ela é recusada com `422 EMPRESA_NAO_ATIVA` e o motivo "Empresa Bloqueada na Base Instalada", e nada é gravado.
   - Dada a empresa T1 Inativa, quando chega uma solicitação válida do Tenant T1, então ela é recusada com o motivo "Empresa Inativa na Base Instalada", e nada é gravado.
   - Dada a empresa T1 Encerrada, quando chega uma solicitação válida do Tenant T1, então ela é recusada com o motivo "Empresa Encerrada na Base Instalada", e nada é gravado.
   - Dada a solicitação nº 100, versão 1, recusada porque a empresa T1 estava Bloqueada, quando a empresa é reativada e a mesma versão 1 chega de novo, então ela é gravada Aguardando análise, como primeiro recebimento.
   - Dado um tipo de Devolução para Devolvido sem o XML da NF de devolução, quando a solicitação chega, então é recusada com o campo que falta.
4. **Idempotência e versões**
   - Dada a solicitação nº 100, versão 1, já gravada, quando ela chega de novo, então não há segundo registro, e a resposta é a mesma.
   - Dada a solicitação nº 100, versão 1, Aguardando análise, quando chega a versão 2, então a versão 2 fica vigente, a 1 fica Substituída, e a data de abertura não muda.
   - Dada a versão 3 vigente, quando chega a versão 2 atrasada, então a 2 é gravada como Substituída, e a 3 continua vigente.
   - Dada a solicitação nº 100 Confirmada na versão 1, quando chega a versão 2, então:
     - a versão 2 é gravada com a situação "Conflito de versão", e a decisão da versão 1 não muda;
     - a resposta é `409 SOLICITACAO_JA_DECIDIDA`, com a versão decidida 1;
     - a solicitação aparece na fila.
5. **Dependências e desistência**
   - Dada a solicitação nº 101, que depende da nº 100 ainda não recebida, quando a nº 101 chega, então é gravada com "Bloqueada por dependência".
   - Dada a Troca de Endereço nº 200, Aguardando análise, quando chega a desistência nº 201, relacionada à nº 200, então a nº 200 recebe "Obsoleta — desistência recebida".
   - Dada a desistência nº 201, relacionada à Troca de Endereço nº 200 ainda não recebida, quando a nº 201 chega, então é gravada com "Bloqueada por dependência"; quando a nº 200 chega depois, então ela já entra com "Obsoleta — desistência recebida".
   - Dada a nº 300 Recusada (dado preparado no teste até a ABI-04), quando chega a nº 302, que depende dela, então a nº 302 é gravada Em reanálise, com o motivo da recusa da nº 300, e o aviso de reanálise é registrado.
6. **Recusa por estrutura**
   - Dada a solicitação nº 100, versão 1, recusada por estrutura inválida, quando a mesma versão 1 chega corrigida, então ela é gravada Aguardando análise, sem a resposta da recusa anterior.
   - Dadas a solicitação nº 100, versão 1, do Tenant T1, já gravada, e a nº 100, versão 1, do Tenant T2, quando a do T2 chega, então ela é gravada, e não tratada como repetida.

**Referência técnica (não copiar)**
- Rotas atuais: `backend/src/api/routes/index.ts`. A única entrada de integração é `POST /v1/integracoes/escopo-contratado` (linha 271), com token de usuário. A rota nova não usa `authenticateToken` nem `requireActiveBusinessUnit`.
- Assinatura e criptografia já existentes: `S/WebhookSignatureService.ts`, `S/WebhookSecretCryptoService.ts`.
- Tabelas novas sugeridas: `oe_solicitacoes` (cabeçalho e situação), `oe_solicitacao_versoes` (versão, dados propostos e dados cadastrais em JSON, documentos), `oe_solicitacao_itens` (Ativo e ciclos) e `oe_solicitacao_dependencias`. As colunas `created_at`, `updated_at` e `deleted_at` seguem o padrão da `addStandardTimestamps` (`FND:18-21`), que cria as três. A `business_unit_id` é declarada em cada tabela, como nas tabelas atuais.
- Chave única: `(business_unit_id, numero_solicitacao, versao)`, isto é, Tenant, Nº e versão **[proposta]**.

---

#### ABI-02 — Fila de Solicitações do OE (tela de gerenciamento das pendências)

*Origem: RN-BI-I03 (contagem de 3 dias), RN-BI-I04; Q-057, Q-063; ajuste 1; D-005 (Q-022) e D-010 (Q-015) da Base Instalada · Desenvolver depois de: ABI-01*

**História do usuário**
Como analista da Base Instalada, quero ver numa fila todas as Solicitações de Conciliação vindas do OE, com a idade, a situação e as dependências, para decidir cada uma dentro do prazo e saber o que está pendente nos dois sistemas.

**Descrição**
Entrega:
- a tela "Solicitações do OE", com a lista, os filtros e os contadores;
- a organização da fila por Projeto, por ciclo ou sem agrupamento (Todas);
- o aviso na tela do ciclo quando há solicitação em análise;
- o cartão na página Início;
- o módulo de permissão `solicitacoes_oe`.

Não entrega a tela de análise (ABI-03) nem a decisão (ABI-04).

**Regras de negócio**

**Permissões**
- O módulo novo `solicitacoes_oe` entra no catálogo de permissões.
- A ação consultar dá acesso à fila e à análise.
- O papel Administrador recebe o módulo com todas as ações.
- A fila mostra só as solicitações da empresa ativa cujos itens são de Projetos da abrangência do usuário (AJ-USR-02). Na solicitação com dois Projetos, como a mudança de Projeto, os dois precisam estar na abrangência.
- **Projeto ativo [proposta]:** a fila e a análise seguem a abrangência do usuário, e não o Projeto ativo (exceção da CTX-03). O filtro de Projeto da fila começa no Projeto ativo, quando houver, e o usuário pode trocá-lo ou limpá-lo.
- O Projeto da solicitação é o dos dados propostos (`dadosPropostos`), resolvido pelo código na aplicação. Se o Projeto não existe na aplicação, a solicitação aparece só para o administrador global (AJ-USR-01) e para quem tem, no vínculo com a empresa, a abrangência "Todos os Projetos da empresa" (AJ-USR-02) **[proposta]**.

**Menu**
- O item "Solicitações do OE" fica no menu lateral, depois de "Base Instalada".
- Aparece só para quem tem `solicitacoes_oe` consultar.
- Mostra o número de solicitações Aguardando análise e Em reanálise da empresa ativa, nos Projetos da abrangência do usuário.

**Situações da solicitação na aplicação**

| Situação | Quando |
|---|---|
| Aguardando análise | Recebida, ou com versão nova depois de um pedido de correção |
| Em reanálise | Dependia de uma solicitação recusada (ABI-04), ou chegou depois da recusa dela (ABI-01) |
| Aguardando correção no OE | O analista pediu correção ao OE (ABI-05) |
| Confirmada | Confirmada pelo analista |
| Recusada | Recusada pelo analista |
| Conflito de versão | Chegou versão nova de uma solicitação já Confirmada ou Recusada (ABI-01). A decisão gravada continua. Quando o conflito fica Conciliado, a solicitação volta à situação da decisão (ABI-04) |

**Indicadores** (podem aparecer juntos):
- **Atrasada:** passaram mais de 3 dias corridos desde "Aberta em", e a solicitação não está Confirmada nem Recusada. A contagem não reinicia com versão nova (RN-BI-I03).
- **Bloqueada por dependência:** depende de solicitação ainda não decidida ou ainda não recebida.
- **Obsoleta — desistência recebida:** Troca de Endereço com desistência recebida.
- **Cadastro ausente:** falta na aplicação um cadastro de que a solicitação precisa. A confirmação o cria com os dados recebidos do OE, ou o analista o completa antes, quando os dados não bastam (ABI-03 e ABI-04).
- **Alterada na Base Instalada depois da abertura:** o ciclo ou o Ativo da solicitação mudou na aplicação depois de "Aberta em".
- **Resposta ao OE:** Aguardando entrega, Aceita pelo middleware, Entregue ao OE ou Falha na entrega (ABI-04).
- **Conflito:** Em conciliação, Conciliado ou Pendente de regularização (ABI-04). O "Conciliado" fica no histórico depois que a solicitação volta à situação da decisão.

**Organização da fila** (D-010)
- A Base Instalada é a dona dos dados: a alteração vinda do OE só passa a valer na Base Instalada depois de confirmada nesta tela (ABI-04).
- A fila tem três modos, escolhidos no topo da tela:
  - **Por Projeto:** um grupo por Projeto da solicitação (o dos dados propostos), com o código, o nome e os contadores do grupo: Aguardando análise, Em reanálise e Atrasadas. O Projeto que não existe na aplicação forma o grupo "{código} — não cadastrado na Base Instalada".
  - **Por ciclo:** um grupo por ciclo, com o código do ciclo na aplicação e o número de série do Ativo. Na Inclusão de ciclo, o grupo é o do ID do Ciclo no OE. Nas operações de dois ciclos (Troca de Endereço, troca técnica e Mudança de Contrato ou de Projeto), a solicitação fica no grupo do ciclo de origem.
  - **Todas:** a lista sem agrupamento.
- O modo inicial é "Por Projeto" **[proposta]**.
- Nos três modos valem os mesmos filtros e os mesmos contadores do topo. Dentro de cada grupo, vale a ordenação padrão. Os grupos com solicitação atrasada vêm primeiro **[proposta]**.
- Os grupos abrem e fecham.
- O filtro de Projeto tem a opção "Todos os Projetos", que mostra as solicitações de todos os Projetos da abrangência do usuário.

**Colunas da lista**

| Coluna | Conteúdo |
|---|---|
| Nº / versão | Nº da solicitação e versão vigente |
| Tipo | Tipo da operação |
| Ativo | Número de série, com link para o Dossiê do Ativo |
| Ciclo | Código do ciclo na aplicação (`ciclo_codigo`) e ID do Ciclo no OE. Na Inclusão de ciclo, só o do OE |
| Projeto / Contrato | Código do Projeto e número do Contrato |
| Loja | Código de Terceiros e Nome Fantasia do Cliente (loja) |
| Aberta em | Data e hora da abertura no OE |
| Idade | Dias corridos desde a abertura, destacada quando Atrasada |
| Responsável no OE | Nome do usuário do OE |
| Situação | Situação e indicadores |
| Decidida por / em | Usuário e data e hora da decisão, quando houver |

**Filtros:** situação (padrão: Aguardando análise, Em reanálise, Aguardando correção no OE e Conflito de versão), tipo, indicador, Projeto (padrão: o Projeto ativo, quando houver; opção "Todos os Projetos"), Contrato, loja, ciclo (código na aplicação ou ID do Ciclo no OE), número de série, Nº da solicitação, período de abertura e "Somente atrasadas".

**Ordenação padrão:** atrasadas primeiro e, dentro delas, da mais antiga para a mais nova.

**Contadores** no topo da tela: Aguardando análise, Em reanálise, Aguardando correção no OE, Conflito de versão, Atrasadas e Falha na entrega da resposta. O contador é um filtro rápido.

**Aviso no ciclo:** na tela do ciclo da Base Instalada, quando há solicitação não decidida para o ciclo ou para o Ativo dele, aparece o aviso "Há Solicitação do OE em análise para este ciclo: nº {Nº} ({tipo})", com link para a análise. O aviso não bloqueia a edição do ciclo na aplicação.

**Cartão na página Início:** "Solicitações do OE", com Aguardando análise e Atrasadas, só para quem tem `solicitacoes_oe` consultar.

**Exportação:** a lista filtrada pode ser exportada em CSV, com as colunas da tabela acima.

**Fluxo funcional**
1. O analista abre "Solicitações do OE".
2. A tela mostra a fila padrão, com os contadores.
3. O analista filtra e abre uma solicitação, que leva à análise (ABI-03).

**Critérios de aceite**

1. **Permissão e escopo**
   - Dado um usuário sem `solicitacoes_oe` consultar, quando ele acessa a rota da fila, então a aplicação nega com 403, registra a negação, e o item de menu não aparece.
   - Dado um usuário com acesso só ao Projeto P1, quando ele abre a fila, então vê só as solicitações dos itens do P1.
   - Dada uma mudança de Projeto de P1 para P2, quando o usuário com acesso só ao P1 abre a fila, então não vê a solicitação.
   - Dados um usuário com P1 e P2 na abrangência e o Projeto ativo P1, quando ele abre a fila, então o filtro de Projeto vem com P1; quando ele limpa o filtro, então vê também as solicitações do P2.
   - Dada uma Inclusão de ciclo com o Projeto "PRJ09", que não existe na aplicação, quando o usuário com acesso só ao P1 abre a fila, então não vê a solicitação, e o usuário com a abrangência "Todos os Projetos da empresa" e o administrador global a veem.
2. **Situações e indicadores**
   - Dada uma solicitação aberta no OE em 20/11/2026 às 10:00, Aguardando análise, quando a fila é consultada em 23/11/2026 às 10:01, então ela aparece Atrasada, com idade de 3 dias.
   - Dada a mesma solicitação com a versão 2 recebida em 22/11/2026, quando a fila é consultada em 23/11/2026 às 10:01, então continua Atrasada: a versão não reinicia a contagem.
   - Dada uma solicitação que depende de outra Aguardando análise, quando a fila é consultada, então ela aparece com "Bloqueada por dependência".
   - Dado um ciclo alterado na aplicação depois da abertura de uma solicitação dele, quando a fila é consultada, então a solicitação mostra "Alterada na Base Instalada depois da abertura".
   - Dada a solicitação nº 100 Confirmada e a versão 2 recebida depois (ABI-01), quando a fila é consultada, então a nº 100 aparece com a situação "Conflito de versão" e o indicador "Em conciliação".
3. **Lista, filtros e contadores**
   - Dadas solicitações em todas as situações, quando o analista abre a tela sem filtro, então vê só as Aguardando análise, Em reanálise, Aguardando correção no OE e Conflito de versão, com as atrasadas primeiro.
   - Dado o contador Atrasadas com 4, quando o analista clica nele, então a lista mostra as 4.
   - Dado o filtro por número de série "ABC 123", quando aplicado, então a lista mostra as solicitações do Ativo de série normalizada "ABC 123".
4. **Aviso no ciclo e cartão**
   - Dado um ciclo com solicitação Aguardando análise, quando o usuário abre o ciclo, então vê o aviso com o Nº e o tipo, e a edição continua disponível.
   - Dado um usuário com `solicitacoes_oe` consultar, quando ele abre a página Início, então vê o cartão com Aguardando análise e Atrasadas.
5. **Exportação**
   - Dada a fila filtrada por Projeto, quando o analista exporta, então o CSV traz só as linhas filtradas, com as colunas da lista.
6. **Organização da fila**
   - Dadas solicitações dos Projetos P1 e P2, quando o analista abre a fila no modo "Por Projeto", então vê um grupo do P1 e outro do P2, cada um com os seus contadores.
   - Dadas duas solicitações do ciclo C1 e uma do C2, quando o analista escolhe "Por ciclo", então vê o grupo do C1 com duas e o do C2 com uma.
   - Dada uma Troca de Endereço do ciclo C1, quando o analista escolhe "Por ciclo", então a solicitação aparece no grupo do C1.
   - Dado o modo "Por Projeto", quando o analista escolhe "Todas", então vê a lista sem agrupamento, com os mesmos filtros.
   - Dados um usuário com P1 e P2 na abrangência e o filtro de Projeto em "Todos os Projetos", quando ele abre a fila, então vê as solicitações do P1 e do P2.
   - Dado o filtro pelo ciclo C1, quando aplicado, então a fila mostra só as solicitações do C1.

**Referência técnica (não copiar)**
- Menu: `frontend/src/layouts/AuthenticatedLayout.tsx` (itens por `canRead(módulo)`, linhas 64-86 e 218-236). Rotas: `frontend/src/App.tsx`.
- Página Início: `S/HomeService.ts`. O cartão novo é uma consulta própria, separada dos contadores atuais (`S/HomeService.ts:162-303`).
- Seed de permissão: seguir `backend/src/database/seeds/20260616000001_webhook_permissions_seed.ts`.
- Escopo por Projeto: `S/OperationalQueryScopes.ts` e `S/OperationalScopeService.ts`.

---

#### ABI-03 — Análise da Solicitação de Conciliação

*Origem: RN-BI-I02, RN-BI-I04, RN-BI-I06; RN-BI-02, RN-BI-04, RN-BI-05, RN-BI-16 do OE; Q-057, Q-060 (f), Q-063; D-005 (Q-018 a e b, Q-021 a) e D-010 (Q-015, que substitui a decisão D-BI-2) da Base Instalada · Desenvolver depois de: ABI-02*

**História do usuário**
Como analista da Base Instalada, quero ver lado a lado o que está na aplicação e o que o OE propõe, com as verificações, as dependências e o histórico, para decidir com segurança se confirmo ou recuso a solicitação.

**Descrição**
Entrega a tela de análise de uma solicitação, com as verificações que a confirmação vai exigir e a prévia dos cadastros que ela vai criar. Os botões de decisão aparecem desabilitados até a ABI-04.

**Regras de negócio**

**Acesso:** `solicitacoes_oe` consultar, com o mesmo escopo da fila (ABI-02). A análise segue a abrangência do usuário, e não o Projeto ativo **[proposta]**.

**Cabeçalho**
- Nº, versão vigente, tipo e situação, com os indicadores.
- "Aberta em" e a idade em dias.
- Responsável no OE e justificativa do OE.
- Projeto, Contrato e loja.
- Ativo, com link para o Dossiê do Ativo.
- Ciclos envolvidos, com link para cada ciclo da aplicação.
- Resposta ao OE: situação da entrega, quando houver decisão.

**Bloco 1 — Comparação**

Uma linha por campo da operação:

| Coluna | Conteúdo |
|---|---|
| Campo | Nome de negócio do campo, como na aplicação |
| Antes, no OE | Valor anterior no OE, quando o OE o envia |
| Atual na Base Instalada | Valor atual na aplicação. Na Inclusão de ciclo, "—" |
| Proposto pelo OE | Valor da versão vigente |
| Situação | "Muda" quando o proposto difere do atual; "Igual" quando não difere; "Divergente" quando o valor "Antes, no OE" difere do atual na aplicação, o que indica que os dois sistemas já estavam diferentes antes da operação |

- As linhas "Muda" e "Divergente" ficam destacadas. Um filtro mostra só elas.
- Na Troca de Endereço e na troca técnica, a comparação mostra os dois ciclos: origem e destino, ou substituída e nova.
- Para mostrar os valores, a tela resolve os códigos recebidos nos cadastros da aplicação: Projeto pelo código, Contrato pelo número dentro do Projeto, loja pelo Código de Terceiros e Modelo pelo Part Number.

**Bloco 2 — Verificações**

São recalculadas ao abrir a tela, no botão "Verificar de novo" e na confirmação. Cada item tem o resultado **Impede** ou **Alerta**.

| Verificação | Resultado | Mensagem |
|---|---|---|
| Versão vigente | Impede | "Esta versão foi substituída pela versão {n}." |
| Dependência não decidida | Impede | "Depende da solicitação nº {Nº}, ainda {situação}." |
| Dependência recusada | Impede | "Depende da solicitação nº {Nº}, recusada. Ver reanálise." |
| Movimentação obsoleta | Impede | "Desistência recebida na solicitação nº {Nº}. A Troca de Endereço não pode ser confirmada." |
| Cadastro a criar (D-010) | Alerta | "{Cadastro} {valor recebido} não existe na Base Instalada e será criado na confirmação, com os dados recebidos do OE." Uma linha por cadastro: Projeto, Contrato, Cliente (loja) ou Modelo, com os dados que serão gravados (ver "Prévia dos cadastros a criar") |
| Cadastro ausente com dados insuficientes (D-010) | Impede | "{Cadastro} {valor recebido} não existe na Base Instalada, e os dados recebidos do OE não bastam para criá-lo: {motivos}. Complete o cadastro antes de confirmar." Os motivos são as mensagens das validações do próprio cadastro. A linha tem o link para a tela do cadastro |
| Transição fora da tabela | Impede | "A passagem de {status atual} para {status proposto} não é permitida." A tabela é a da máquina de estados da aplicação, a mesma da passagem manual |
| Campo obrigatório do status | Impede | "{Campo} é obrigatório para {status}." Os campos são os que a máquina de estados exige na passagem manual |
| Coerência de datas | Impede | As mesmas regras e mensagens da operação manual |
| Ciclo vigente conflitante | Impede | "O Ativo {série} já tem o ciclo vigente {código}." A regra é a do ciclo único da aplicação, a mesma da inclusão manual |
| Número de série em uso | Impede | "O número de série {série} já pertence ao Ativo {id}." |
| Ciclo encerrado | Impede | "O ciclo {código} está {Encerrado ou Cancelado}." Exceção: a correção da NF de devolução e da Data de Devolução, que não muda o status |
| Loja inativa ou sem Vínculo de Cliente vigente | Impede | "A loja {Nome Fantasia} está inativa." ou "A loja {Nome Fantasia} não tem Vínculo de Cliente vigente com o Projeto {código} na data da operação." A confirmação aplica a regra da AJ-BI-01, na data efetiva da operação. Vale só nas operações que conferem o vínculo: Inclusão de ciclo com loja, Mudança de status a Em implantação com loja ou a Ativo e Mudança de vínculo. Nas solicitações de Devolução, de Encerramento e de Cancelamento, a falta ou o vencimento do vínculo não impede (D-005, Q-018 a) |
| Projeto não Ativo | Impede | Verificação "Projeto aceita inclusão" da PRJ-03, com a mensagem dela: "O Projeto {código} está {situação} e não aceita ciclo novo." Na Inclusão de ciclo (D-004, Q-008) |
| Contrato Encerrado ou Cancelado | Impede | "O Contrato {número} está {status} e não aceita ciclo novo." Na Inclusão de ciclo (D-004, Q-008) |
| Contrato vencido | Alerta | "O Contrato {número} está com a data de fim vencida." |
| Ativo com status diferente de ATIVO | Impede | "O Ativo está {status}." Na Inclusão de ciclo e na máquina nova da Troca técnica: o Ativo Baixado não inicia ciclo (RN-AT-06 do OE, adotada pela D-003). Nas demais operações, é Alerta |
| Cancelamento de ciclo com NF de Envio | Alerta | "O ciclo tem NF de Envio. Confirme o cancelamento só depois da regularização fiscal." (US-BI-01-RF4, regra 3, do OE) |
| Alteração na Base Instalada depois da abertura | Alerta | "O ciclo foi alterado na Base Instalada em {data e hora}, por {usuário}. Confira a comparação." |
| Solicitação atrasada | Alerta | "Aberta há {n} dias." |

Nas operações que criam ciclo a partir de outro (Troca técnica, Troca de Endereço e Mudança de Contrato ou de Projeto), o status do Projeto e do Contrato é conferido pela regra da própria operação (ABI-17, ABI-08 e ABI-09), inclusive a exceção da troca técnica e da Troca de Endereço em Projeto Bloqueado ou Inativo (D-005, Q-021 a).

**Prévia dos cadastros a criar** (D-010)
- A Base Instalada é a dona dos cadastros. Ela cria o cadastro que falta, mas a solicitação do OE nunca altera um cadastro que já existe na aplicação. Quando o cadastro existe, valem os dados da aplicação, e a diferença em relação aos dados recebidos aparece na linha do cadastro só como informação **[proposta]**.
- Para cada cadastro citado que falta, a tela mostra o que será gravado na confirmação, pela regra "Cadastros criados na confirmação" da ABI-04:
  - Projeto, Contrato, Cliente (loja) e Modelo, com os dados recebidos do OE (`cadastros`, ABI-01);
  - para a loja nova, o Vínculo de Cliente que será criado com o Projeto, sem Contrato, com a vigência do Projeto.
- Os dados são conferidos pelas validações do próprio cadastro, com as mesmas mensagens da tela do cadastro. Se alguma falha, a linha passa a "Cadastro ausente com dados insuficientes", que impede.
- **Tipo de Ativo do Modelo [proposta]:** o OE não envia o Tipo de Ativo, obrigatório no Modelo (CAT-02). Na linha do Modelo, o analista escolhe o Tipo de Ativo entre os da empresa. Sem a escolha, a linha impede com "Informe o Tipo de Ativo do Modelo {Part Number}.".
- **Fabricante e Tecnologia de Equipamento do Modelo [proposta]:** são procurados pelo nome na empresa. Se algum não existe, os dados são insuficientes, com o motivo "{Fabricante ou Tecnologia de Equipamento} {nome} não existe na Base Instalada.". O analista cadastra e usa "Verificar de novo".
- A verificação "Loja inativa ou sem Vínculo de Cliente vigente" considera o vínculo que será criado. Exemplo: se a data da operação é anterior à Data de Início do Projeto, o vínculo novo não a cobre, e a verificação impede.
- A loja que já existe na aplicação não ganha vínculo automático: sem Vínculo de Cliente vigente, vale a verificação da loja **[proposta]**.
- O link da linha com dados insuficientes abre a tela do cadastro já preenchida com os dados recebidos **[proposta]**. Quando o analista grava o cadastro, ele passa a existir, e vale o que o analista gravou.

**Bloco 3 — Dependências**
- **Depende de:** Nº, tipo, situação e data da decisão de cada solicitação de que esta depende.
- **Dependentes:** solicitações que dependem desta, com a situação.
- **Ordem de decisão:** frase que indica qual deve ser decidida primeiro.

**Bloco 4 — Alterações na Base Instalada desde a abertura**
- Os eventos de domínio dos ciclos e do Ativo da solicitação gravados depois de "Aberta em".
- Em cada um: data e hora, evento, usuário e campos alterados, com o valor anterior e o novo.

**Bloco 5 — Documentos**
- O XML recebido, com visualização do DANFE e download.
- Na correção de NF, o XML atual da aplicação aparece ao lado do proposto.

**Bloco 6 — Versões**
- Lista das versões, com a data, o responsável no OE e os campos que mudaram em relação à versão anterior.
- A versão Substituída pode ser aberta só para leitura.

**Bloco 7 — Histórico**
- Recebimentos, avisos, decisões, pedidos de correção e respostas ao OE.
- Em cada resposta: situação da entrega, tentativas e última falha.

**Ações:**
- Confirmar, Recusar e Pedir correção ao OE (ABI-04 e ABI-05).
- Ir para o ciclo.
- Verificar de novo.

O botão Confirmar fica desabilitado enquanto houver verificação Impede, e a tela lista os motivos.

**Fluxo funcional**
1. O analista abre a solicitação pela fila ou pelo aviso do ciclo.
2. A tela monta a comparação e roda as verificações.
3. O analista confere as diferenças, as dependências e as alterações recentes.
4. Se faltar cadastro, o analista confere a prévia do que será criado. Se os dados não bastam, ele abre o link, completa o cadastro e volta. Depois, usa "Verificar de novo".
5. O analista decide (ABI-04 ou ABI-05).

**Critérios de aceite**

1. **Comparação**
   - Dada uma Correção de dados da Data de Envio de 10/11/2026 para 12/11/2026, com o valor anterior no OE de 10/11/2026 e o atual na aplicação de 10/11/2026, quando o analista abre a análise, então a linha Data de Envio aparece como "Muda": de 10/11/2026 para 12/11/2026.
   - Dado o mesmo caso com o atual na aplicação de 11/11/2026, quando a análise abre, então a linha aparece "Divergente", com os três valores.
   - Dada uma Inclusão de ciclo, quando a análise abre, então a coluna "Atual na Base Instalada" mostra "—", e todas as linhas aparecem como "Muda".
   - Dada uma Troca de Endereço, quando a análise abre, então a comparação mostra o ciclo de origem e o de destino.
2. **Verificações que impedem**
   - Dada uma Inclusão de ciclo com o Projeto de código "PRJ01", que não existe na aplicação, e os dados do Projeto completos na solicitação, quando a análise abre, então aparece o alerta "Projeto PRJ01 não existe na Base Instalada e será criado na confirmação, com os dados recebidos do OE.", com os dados que serão gravados, e o Confirmar continua habilitado.
   - Dada uma Inclusão de ciclo com a loja "000244/04", que não existe na aplicação, e o CNPJ recebido com dígito verificador errado, quando a análise abre, então aparece "Cliente 000244/04 não existe na Base Instalada, e os dados recebidos do OE não bastam para criá-lo: O CNPJ informado é inválido. Complete o cadastro antes de confirmar.", e o Confirmar fica desabilitado.
   - Dado o mesmo caso, quando o analista cadastra a loja 000244/04 pela tela de Clientes e usa "Verificar de novo", então a verificação deixa de impedir, e a análise passa a mostrar a loja cadastrada.
   - Dados uma loja nova na solicitação e o Projeto P1 com Data de Início em 01/01/2026 e sem data de fim, quando a análise abre, então a prévia mostra o Vínculo de Cliente da loja com o P1, sem Contrato, de 01/01/2026, sem fim.
   - Dada uma Inclusão de ciclo com o Part Number "PN-001", que não existe na aplicação, quando a análise abre sem o Tipo de Ativo escolhido, então aparece "Informe o Tipo de Ativo do Modelo PN-001.", e o Confirmar fica desabilitado; quando o analista escolhe o Tipo de Ativo, então a linha passa ao alerta de cadastro a criar.
   - Dados o Projeto PRJ01 cadastrado na aplicação com o nome "Projeto Norte" e a solicitação com o nome "Projeto N.", quando a análise abre, então o Projeto não aparece como cadastro a criar, e a diferença de nome aparece só como informação.
   - Dada uma Mudança de status de um ciclo Encerrado para Ativo, quando a análise abre, então aparece "A passagem de Encerrado para Ativo não é permitida.", e o Confirmar fica desabilitado.
   - Dada a versão 1 aberta na tela e a versão 2 recebida, quando o analista usa "Verificar de novo", então aparece "Esta versão foi substituída pela versão 2.", e a tela oferece abrir a versão 2.
   - Dada uma solicitação que depende de outra Aguardando análise, quando a análise abre, então aparece a dependência, e o Confirmar fica desabilitado.
   - Dada uma Inclusão de ciclo em Ativo para um Ativo que já tem ciclo vigente na aplicação, quando a análise abre, então aparece "O Ativo {série} já tem o ciclo vigente {código}.".
   - Dada uma Inclusão de ciclo no Projeto P1 Bloqueado (dado preparado no teste), quando a análise abre, então aparece "O Projeto P1 está Bloqueado e não aceita ciclo novo.", a mensagem da verificação "Projeto aceita inclusão" da PRJ-03, e o Confirmar fica desabilitado.
   - Dada uma Inclusão de ciclo no Contrato CT1 Encerrado, quando a análise abre, então aparece "O Contrato CT1 está Encerrado e não aceita ciclo novo.", e o Confirmar fica desabilitado.
   - Dada uma Inclusão de ciclo para um Ativo Baixado (dado preparado no teste até a ABI-12), quando a análise abre, então aparece "O Ativo está Baixado.", e o Confirmar fica desabilitado.
   - Dada uma Mudança de status a Ativo com a loja L1, cujo vínculo com o Projeto terminou antes da Data de Implantação proposta, quando a análise abre, então aparece a mensagem do vínculo, e o Confirmar fica desabilitado.
   - Dado um Encerramento de um ciclo Ativo da loja L1, cujo vínculo com o Projeto já terminou, quando a análise abre, então a verificação do vínculo não aparece, e o Confirmar continua habilitado.
3. **Alertas**
   - Dado um Cancelamento de ciclo com NF de Envio, quando a análise abre, então aparece o alerta da regularização fiscal, e o Confirmar continua habilitado.
   - Dada uma Inclusão de ciclo num Contrato Ativo com a data de fim vencida, quando a análise abre, então aparece "O Contrato {número} está com a data de fim vencida.", e o Confirmar continua habilitado.
   - Dado o ciclo alterado na aplicação depois da abertura, quando a análise abre, então o Bloco 4 lista a alteração, e aparece o alerta correspondente.
4. **Documentos e versões**
   - Dada uma Devolução para Devolvido com XML, quando o analista abre o documento, então vê o DANFE e pode baixar o XML.
   - Dada uma solicitação com três versões, quando o analista abre o Bloco 6, então vê as três, com os campos que mudaram de uma para outra, e a 1 e a 2 abrem só para leitura.
5. **Permissão**
   - Dado um usuário sem acesso ao Projeto da solicitação, quando ele acessa a análise pelo endereço, então a aplicação nega com 403.
   - Dados o Projeto ativo P1 e uma solicitação do P2, da abrangência do usuário, quando ele abre a análise pelo endereço, então a análise abre.

**Referência técnica (não copiar)**
- Dossiê do Ativo: `frontend/src/pages/AtivoDossie.tsx`; `S/DossieService.ts`.
- DANFE: `S/DanfeService.ts`; rotas `POST /v1/danfe/preview` e `GET /v1/base-instalada/:id/danfe`.
- Diferença de campos nos eventos: `backend/src/utils/domainEventDiff.ts`; consulta por agregado: `GET /v1/domain-events/entity/:aggregateType/:aggregateId`.
- As verificações reaproveitam `CicloStateMachine` (`CSM:19-67`) e `S/OperationalValidationService.ts`. A mesma função roda na análise e na confirmação.

---

#### ABI-04 — Confirmação e recusa da Solicitação de Conciliação, com a resposta ao OE

*Origem: RN-BI-I03, RN-BI-I04, RN-BI-I06; US-BI-01-RF4 (regra 3) e RF6 (regra 5) do OE; Q-057, Q-060 (f), Q-061 (b), Q-066 (a), (c); ajuste 1; D-005 (Q-021 b, Q-022) e D-010 (Q-015) da Base Instalada · Desenvolver depois de: ABI-03 e ABI-14 (evento na transação e estado operacional do ciclo)*

**História do usuário**
Como analista da Base Instalada, quero confirmar ou recusar cada Solicitação de Conciliação, para que a decisão seja aplicada na aplicação e devolvida ao OE, deixando os dois sistemas com o mesmo estado.

**Descrição**
Entrega:
- a confirmação e a recusa dos tipos Inclusão de ciclo, Mudança de status, Devolução, Encerramento, Cancelamento, Troca técnica, Retirada da cobrança, Correção de dados e Mudança de vínculo em Pendente e Em implantação;
- a criação, na confirmação, dos cadastros que faltam: Projeto, Contrato, Cliente (loja), com o Vínculo de Cliente, e Modelo;
- as respostas ao OE, com o estado operacional dos ciclos, na estrutura da ABI-14;
- a situação da entrega da resposta, até a confirmação da entrega ao OE;
- a passagem automática das dependentes para reanálise;
- o conflito de versão: a consulta da solicitação e o resultado da conciliação, pedidos pelo middleware, e a regularização.

Não entrega:
- as movimentações: Troca de Endereço, desistência, mudança de Contrato ou de Projeto a partir de Ativo e as passagens de e para Em movimentação (ABI-06);
- o pedido de correção (ABI-05).

**Regras de negócio**

**Permissões**
- `solicitacoes_oe` com a ação alterar, incluída no catálogo por esta história.
- Todos os Projetos dos itens da solicitação na abrangência do usuário (AJ-USR-02).
- A decisão segue a abrangência, e não o Projeto ativo, como a análise (ABI-03) **[proposta]**.
- O papel Administrador recebe a ação.

**Regras comuns às decisões**
- A decisão é humana e feita solicitação por solicitação. Não há decisão em lote (RN-BI-I04).
- Só a versão vigente pode ser decidida. A tela envia o Nº e a versão analisados. Se a versão mudou, a decisão é recusada com "Esta versão foi substituída pela versão {n}.".
- O OE não aplica a resposta de uma versão que ele já substituiu. Esse caso e a versão nova de uma solicitação já decidida (ABI-01) seguem o "Conflito de versão", abaixo (D-005, Q-022).
- Só a solicitação Aguardando análise ou Em reanálise pode ser decidida.
- Se dois analistas decidem a mesma solicitação, vale a primeira decisão gravada. O segundo recebe "Solicitação já decidida por {usuário} em {data e hora}.".
- A decisão grava: usuário, data e hora, decisão, versão, motivo ou observação e o estado operacional enviado ao OE.

**Confirmação**
1. A aplicação roda de novo as verificações da ABI-03. Com alguma que impede, a confirmação não acontece, e a tela mostra os motivos.
2. Com alertas, o analista marca "Li os alertas e confirmo".
3. No Cancelamento de ciclo com NF de Envio, o analista marca também "Regularização fiscal concluída" e informa a observação, que é obrigatória.
4. Se a solicitação cita cadastro que não existe na aplicação, a aplicação o cria antes da operação, pela regra "Cadastros criados na confirmação", abaixo.
5. A aplicação aplica a operação pelos mesmos serviços e regras da operação manual: máquina de estados, campos obrigatórios, coerência de datas, histórico de status (`ciclo_status_history`) e auditoria. O usuário registrado é o analista que confirmou.
6. Tudo acontece numa só transação: os cadastros criados, a operação, a decisão, os eventos de domínio da operação e o evento da resposta ao OE. Se algum passo falhar, nada é gravado, e a tela mostra o motivo.
7. Os eventos de domínio gerados pela operação e pela criação dos cadastros levam, nos metadados, o Nº e a versão da solicitação. Assim, o OE reconhece que eles são consequência da confirmação.

**Efeito da confirmação, por tipo**

| Tipo | Efeito na aplicação |
|---|---|
| Inclusão de ciclo | Cria o Ativo, se não houver Ativo com o número de série na empresa, com o Modelo do Part Number. Depois, cria o ciclo no status proposto, com o Projeto, o Contrato e a loja (o Cliente do Código de Terceiros), já existentes ou criados na mesma confirmação, a Data de Envio, a NF de Envio e a Data de Implantação |
| Mudança de status | Faz a passagem com a data efetiva, o motivo e, para Ativo, a Data de Implantação |
| Devolução | Faz a passagem para Em processo de devolução ou Devolvido. No Devolvido, grava a NF de devolução e o XML |
| Encerramento | Faz a passagem para Encerrado, com a data e o motivo |
| Cancelamento | Faz a passagem para Cancelado, com a data e o motivo. Só de Pendente ou Em implantação. No ciclo novo de uma troca técnica, aplica a desistência da ABI-17: o substituído volta a Ativo na mesma transação, ou a confirmação é impedida pelas condições dela |
| Troca técnica | Executa a operação da ABI-17: cria o ciclo da máquina nova, com a marcação de troca técnica e a referência ao ciclo substituído (`troca_tecnica` e `ciclo_substituto_id`), e passa o ciclo substituído para Em processo de devolução, com a data recebida e o motivo "Troca técnica". O motivo enviado pelo OE fica na justificativa da passagem. A retirada da cobrança da substituída não grava dado na aplicação |
| Retirada da cobrança | Não altera dados do ciclo, porque a aplicação não guarda cobrança. Registra a decisão. Depois da confirmação, a tela oferece "Iniciar devolução deste ciclo", que abre a passagem para Em processo de devolução pela operação normal (RN-BI-18 do OE) |
| Correção de dados | Grava os campos corrigidos. O número de série é normalizado e conferido contra os outros Ativos. Em ciclo Encerrado ou Cancelado, só a NF de devolução e a Data de Devolução, sem mudar o status |
| Mudança de vínculo em Pendente ou Em implantação | Troca a loja, o Projeto ou o Contrato no próprio ciclo. Antes, confere que a loja está ativa, que tem Vínculo de Cliente vigente com o Projeto e o Contrato na data efetiva (AJ-BI-01) e que o Contrato é do Projeto |

**Cadastros criados na confirmação** (D-010)
- A Base Instalada é a dona dos cadastros. A confirmação cria o que falta, mas nunca altera um cadastro que já existe na aplicação **[proposta]**.
- A criação acontece na mesma transação da operação. Se algum passo falha, nada é gravado.
- Ordem: Projeto; Contrato e Aditivo; Cliente (loja), com o Vínculo de Cliente; Modelo; Ativo; ciclo.
- Cada cadastro é criado pelas mesmas regras e validações da inclusão pela tela. O usuário registrado é o analista que confirmou.
- O evento de criação de cada cadastro é registrado como na inclusão pela tela, com o Nº e a versão da solicitação nos metadados.

| Cadastro | Procurado por | Criado com | Regras |
|---|---|---|---|
| Projeto | Código, na empresa | Código, nome, Data de Início e data de fim recebidos | Situação inicial da inclusão pela tela e origem Integração (PRJ-01) **[proposta]** |
| Contrato | Número, dentro do Projeto | Número e tipo recebidos, no Projeto da solicitação | O Aditivo exige o Contrato de origem cadastrado ou criado na mesma confirmação (ABI-13) |
| Cliente (loja) | Código de Terceiros, na empresa | Código de Terceiros, Razão Social, Nome Fantasia, CNPJ e endereço recebidos | Origem Integração (CLI-08) **[proposta]**. Junto, o Vínculo de Cliente com o Projeto da solicitação, sem Contrato, com a Vigência Inicial na Data de Início do Projeto e a Vigência Final na data de fim do Projeto, quando houver (CLI-04) |
| Modelo | Part Number, na empresa | Part Number, Código do Produto e nome recebidos; Fabricante e Tecnologia de Equipamento procurados pelo nome; Tipo de Ativo escolhido pelo analista na análise (ABI-03) | As regras da CAT-02 **[proposta]** |

**Recusa**
1. O motivo é obrigatório.
2. A tela mostra o estado que vai ao OE como "estado que deve prevalecer". É o estado operacional atual, na aplicação, dos ciclos envolvidos (RN-BI-I06):
   - na Inclusão de ciclo, é o ciclo vigente do Ativo na aplicação, se houver, ou a informação "Sem ciclo na Base Instalada para este Ativo";
   - na recusa de um Cancelamento, é o estado atual do ciclo na aplicação, que é o estado que ela considera válido para o equipamento (Q-066 c).
3. A recusa não altera dado do ciclo.
4. A decisão, o evento da resposta e a passagem das dependentes para reanálise acontecem numa só transação.

**Dependentes da solicitação recusada**
- Cada solicitação que depende diretamente da recusada e ainda não foi decidida passa a **Em reanálise**, sem decisão automática.
- O motivo registrado é "Depende da solicitação nº {Nº}, recusada em {data}: {motivo da recusa}", com o link para a recusada.
- Para cada dependente, a aplicação envia ao OE o aviso de reanálise.
- As dependentes das dependentes continuam com "Bloqueada por dependência".
- A solicitação que chega depois da recusa já entra Em reanálise, pela regra do recebimento (ABI-01).

**Desbloqueio:** quando uma solicitação é confirmada, as dependentes dela perdem o indicador "Bloqueada por dependência", se não dependerem de outra ainda não decidida.

**Estado operacional do ciclo:** a resposta usa a estrutura da ABI-14, que é a dona dela. A mesma estrutura vai nos eventos de ciclo, no estado diário e na carga inicial (ABI-15).

**Respostas ao OE**
- São eventos de domínio novos, entregues pelo mecanismo de webhooks da aplicação, com assinatura e reenvio:
  - `conciliacao.confirmada`;
  - `conciliacao.recusada`;
  - `conciliacao.reanalise`.
- Cada resposta leva:
  - o Nº e a versão;
  - a decisão e o motivo ou a observação;
  - o usuário, com nome e login, e a data e hora da decisão;
  - o estado operacional de todos os ciclos envolvidos, inclusive os criados;
  - na Inclusão de ciclo, os identificadores do Ativo e do ciclo criados, ligados ao ID do Ciclo no OE recebido.
- A tela mostra a situação da entrega, com as tentativas:

| Situação da entrega | Quando |
|---|---|
| Aguardando entrega | A resposta está gravada e ainda não foi aceita pelo middleware |
| Aceita pelo middleware | O middleware respondeu `202` ao gravar a resposta na fila dele, ou outra resposta que a ABI-14 conta como sucesso. A entrega ao OE ainda não foi confirmada |
| Entregue ao OE | O middleware confirmou a entrega ao OE pela rota nova da aplicação, `POST /v1/integracoes/oe/entregas`, com o identificador do evento (`eventId`), o resultado e a data e hora da entrega ao OE **[proposta]** |
| Falha na entrega | As tentativas de entrega ao middleware se esgotaram |

- A rota de confirmação aceita só chamadas com a chave de acesso e a assinatura válidas, como a rota de entrada (ABI-01) **[proposta]**. A confirmação de um evento que não existe ou que não é resposta ao OE é recusada, sem mudar nada.
- Na falha, o reenvio segue as tentativas automáticas do webhook. A falha definitiva aparece nas pendências de integração (ABI-16) e não desfaz a decisão.
- A falha da entrega do middleware ao OE fica nas pendências do middleware (MID-06). Enquanto isso, a resposta continua Aceita pelo middleware.

**Conflito de versão** (D-005, Q-022)
- **Quando há conflito:** chega a versão nova de uma solicitação já Confirmada ou Recusada (ABI-01), ou o OE não aceita a resposta da versão decidida porque já a substituiu. A decisão gravada não muda, e a versão nova nunca vira solicitação independente.
- **Situação:** a solicitação fica "Conflito de versão", e o conflito fica Em conciliação até o resultado do middleware.
- **Empresa nas rotas do conflito [proposta]:** o Nº da solicitação se repete entre Tenants (ABI-01). Por isso, a consulta e o resultado da conciliação identificam a empresa pelo código do Tenant, no cabeçalho `X-Tenant-Id`, além do Nº. A solicitação é procurada só na empresa do código informado. Sem o cabeçalho, ou com um código sem empresa correspondente, a rota recusa e não muda nada.
- **Consulta pelo middleware [proposta]:** `GET /v1/integracoes/oe/solicitacoes/{numero}`, com o `X-Tenant-Id` e a autenticação da rota de entrada (ABI-01). Devolve a situação, a versão decidida, a decisão e o estado operacional dos ciclos envolvidos, na estrutura da ABI-14.
- **Resultado da conciliação [proposta]:** `POST /v1/integracoes/oe/conciliacoes`, com o `X-Tenant-Id` e a mesma autenticação. Traz o Nº, a versão decidida, a versão vigente no OE, o resultado e, quando não consistente, os campos que divergem. A repetição da mesma tentativa não muda nada.
  - **Consistente:** o estado dos ciclos atende aos dados propostos da versão vigente no OE. O conflito fica Conciliado, e a solicitação volta à situação da decisão (Confirmada ou Recusada), concluída.
  - **Não consistente:** o conflito fica Pendente de regularização. A tela mostra, campo a campo, o estado na Base Instalada e o proposto na versão vigente.
- **Regularização:**
  - é feita por quem tem `solicitacoes_oe` alterar;
  - quando é a Base Instalada que deve mudar, os ciclos são ajustados pelas operações normais da aplicação, com as permissões delas;
  - a ação "Registrar regularização" exige justificativa e grava o usuário, a data e a hora **[proposta]**;
  - o registro gera o evento `conciliacao.regularizada`, que pede ao middleware nova conciliação **[proposta]**. O conflito volta a Em conciliação até o novo resultado.
- **Concluída:** só quando os dois lados reconhecem o resultado consistente: na aplicação, o conflito Conciliado; no OE, a versão vigente "Confirmada pela BI por conciliação".
- **Resposta não aceita pelo OE:** a resposta da versão decidida que o OE não aceitou não chega a "Entregue ao OE". A tela mostra, no lugar, a situação do conflito.

**Fluxo funcional**
1. O analista abre a solicitação e confere a análise.
2. Para confirmar:
   1. o analista clica em Confirmar;
   2. marca a ciência dos alertas e, no cancelamento com NF de Envio, a regularização fiscal;
   3. confirma no diálogo, que resume o efeito na aplicação.
3. Para recusar:
   1. o analista clica em Recusar;
   2. vê o estado que deve prevalecer;
   3. informa o motivo e confirma.
4. A aplicação grava tudo numa transação e mostra a solicitação Confirmada ou Recusada, com a resposta Aguardando entrega.
5. A situação da entrega passa a Aceita pelo middleware quando o middleware aceita a resposta, e a Entregue ao OE quando o middleware confirma a entrega.
6. No conflito de versão, a aplicação responde à consulta do middleware e grava o resultado da conciliação. Se o conflito fica Pendente de regularização, o analista regulariza e registra a regularização.

**Critérios de aceite**

1. **Permissão e concorrência**
   - Dado um usuário só com `solicitacoes_oe` consultar, quando ele tenta confirmar pela rota, então a aplicação nega com 403 e registra a negação.
   - Dados o Projeto ativo P1 e uma solicitação do P2, da abrangência do analista, quando ele confirma, então a confirmação é gravada, sem a recusa `projeto-fora-do-contexto`.
   - Dados dois analistas com a mesma solicitação aberta, quando os dois confirmam, então só a primeira confirmação é gravada, e o segundo recebe "Solicitação já decidida por {usuário} em {data e hora}.".
   - Dada a versão 2 recebida depois de o analista abrir a versão 1, quando ele confirma, então a aplicação recusa com "Esta versão foi substituída pela versão 2.".
2. **Confirmação da Inclusão de ciclo**
   - Dada uma Inclusão de ciclo em Ativo, com Data de Implantação de 05/11/2026, número de série novo, Part Number, Projeto, Contrato e Código de Terceiros cadastrados, quando o analista confirma, então:
     - a aplicação cria o Ativo e o ciclo Ativo, com Data de Implantação de 05/11/2026;
     - grava a decisão;
     - registra o evento `conciliacao.confirmada`, com os identificadores criados e o ID do Ciclo no OE recebido.
   - Dado o mesmo caso com o número de série de um Ativo já existente e sem ciclo vigente, quando o analista confirma, então o ciclo é criado para esse Ativo, sem Ativo novo.
   - Dada uma Inclusão de ciclo com o Projeto PRJ01, o Contrato CT-01 e a loja 000244/04, que não existem na aplicação, com os dados completos, quando o analista confirma, então, na mesma transação:
     - o Projeto PRJ01 é criado com a origem Integração;
     - o Contrato CT-01 é criado no PRJ01;
     - a loja 000244/04 é criada com a origem Integração e o Vínculo de Cliente com o PRJ01, sem Contrato, com a vigência do Projeto;
     - o Ativo e o ciclo são criados, e a decisão é gravada.
   - Dado o mesmo caso em que a criação do ciclo falha por regra da máquina de estados, quando o analista confirma, então nenhum cadastro é criado, e a solicitação continua Aguardando análise.
   - Dados a loja 000244/04 cadastrada na aplicação com o Nome Fantasia "Loja Centro" e a solicitação com "Loja Centro 2", quando o analista confirma, então a loja continua com "Loja Centro".
3. **Confirmação de outros tipos**
   - Dada uma Devolução para Devolvido com NF e XML, de um ciclo Em processo de devolução, quando o analista confirma, então o ciclo passa a Devolvido, com a NF e o XML, e o histórico de status registra o analista e a solicitação.
   - Dado um Cancelamento de ciclo Em implantação com NF de Envio, quando o analista confirma sem marcar "Regularização fiscal concluída", então a confirmação não acontece.
   - Dado o mesmo caso com a marcação e a observação, quando ele confirma, então o ciclo passa a Cancelado.
   - Dada uma Troca técnica com o motivo "Equipamento com defeito" enviado pelo OE (dado preparado no teste até a ABI-17), quando o analista confirma, então:
     - o ciclo da máquina nova é criado com a troca técnica e a referência ao substituído;
     - o substituído passa a Em processo de devolução, com o motivo "Troca técnica", e o motivo do OE fica na justificativa;
     - tudo na mesma transação.
   - Dado um Cancelamento do ciclo novo de uma troca técnica, com o substituído Em processo de devolução e sem NF de devolução (dado preparado no teste até a ABI-17), quando o analista confirma, então o ciclo novo passa a Cancelado, e o substituído volta a Ativo na mesma transação.
   - Dada uma Retirada da cobrança, quando o analista confirma, então nenhum dado do ciclo muda, a resposta é registrada, e a tela oferece "Iniciar devolução deste ciclo".
   - Dada uma Correção de dados do número de série para "abc  123", quando o analista confirma, então o Ativo fica com "ABC 123".
4. **Atomicidade**
   - Dada uma confirmação em que a gravação do evento da resposta falha, quando o analista confirma, então nada é gravado: nem a operação, nem a decisão.
   - Dada uma confirmação em que a passagem de status falha por regra da máquina de estados, quando o analista confirma, então a tela mostra a regra, e a solicitação continua Aguardando análise.
5. **Recusa e dependentes**
   - Dada uma solicitação Aguardando análise, quando o analista recusa sem motivo, então a recusa não acontece.
   - Dado o Cancelamento de um ciclo Em implantação na aplicação, quando o analista recusa com motivo, então:
     - o ciclo não muda;
     - o evento `conciliacao.recusada` leva o estado atual do ciclo, Em implantação, como o que deve prevalecer.
   - Dadas as solicitações nº 300 e nº 301, em que a 301 depende da 300, quando o analista recusa a 300, então:
     - a 301 passa a Em reanálise, com o motivo e o link para a 300;
     - a aplicação registra o evento `conciliacao.reanalise` da 301.
   - Dadas a nº 302, que depende da 301, e a 301, que depende da 300, quando a 300 é recusada, então a 302 continua Aguardando análise, com "Bloqueada por dependência".
   - Dadas a nº 300 e a nº 301, em que a 301 depende da 300, quando a 300 é confirmada, então a 301 perde "Bloqueada por dependência".
6. **Entrega da resposta**
   - Dada uma confirmação gravada, quando o middleware responde `202` à entrega, então a resposta aparece como Aceita pelo middleware.
   - Dada a resposta Aceita pelo middleware, quando o middleware confirma a entrega ao OE pela rota de confirmação, então a resposta aparece como Entregue ao OE, com a data e a hora da entrega.
   - Dada uma chamada à rota de confirmação com assinatura inválida, quando ela chega, então a aplicação recusa, e a situação da entrega não muda.
   - Dado o middleware indisponível até a última tentativa, quando as tentativas se esgotam, então a resposta aparece como Falha na entrega, a solicitação continua Confirmada, e a falha aparece nas pendências de integração (dado preparado no teste até a ABI-16).
7. **Conflito de versão**
   - Dada a nº 100 com a versão 1 Confirmada e a versão 2 em "Conflito de versão", quando o middleware chama a rota de consulta, então recebe a situação, a versão decidida 1, a decisão e o estado dos ciclos.
   - Dado o mesmo caso, quando o middleware envia o resultado consistente, então o conflito fica Conciliado, a nº 100 volta a Confirmada, e a decisão da versão 1 não muda.
   - Dado o mesmo caso, quando o middleware envia o resultado não consistente, com a Data de Implantação divergente, então o conflito fica Pendente de regularização, e a tela mostra a data da aplicação e a proposta.
   - Dada a nº 100 Pendente de regularização, quando o analista com `solicitacoes_oe` alterar registra a regularização sem justificativa, então a aplicação recusa.
   - Dado o mesmo caso com justificativa, quando ele registra, então a regularização é gravada, o evento `conciliacao.regularizada` é registrado, e o conflito volta a Em conciliação, com a nº 100 em "Conflito de versão" até o novo resultado.
   - Dado um usuário só com `solicitacoes_oe` consultar, quando ele tenta registrar a regularização, então a aplicação nega com 403 e registra a negação.
   - Dada uma chamada à rota de conciliação com assinatura inválida, quando ela chega, então a aplicação recusa, e o conflito não muda.
   - Dadas as solicitações nº 100 do T1 e do T2, quando o middleware consulta a nº 100 com o `X-Tenant-Id` T2, então recebe só a do T2.
   - Dadas as nº 100 do T1 e do T2, as duas em "Conflito de versão", quando o middleware envia o resultado consistente da nº 100 com o `X-Tenant-Id` T2, então só o conflito da nº 100 do T2 fica Conciliado, e o do T1 não muda.
   - Dada a consulta da nº 100 sem o `X-Tenant-Id`, quando ela chega, então a aplicação recusa e não devolve nenhuma solicitação.

**Referência técnica (não copiar)**
- Rotas novas do conflito de versão **[proposta]**: `GET /v1/integracoes/oe/solicitacoes/{numero}` e `POST /v1/integracoes/oe/conciliacoes`, com o cabeçalho `X-Tenant-Id` e a autenticação da rota de entrada da ABI-01. O evento `conciliacao.regularizada` entra em `S/DomainEventCatalog.ts`, como as respostas.
- Operações reaproveitadas:
  - criação: `BIS:886-1011`;
  - troca técnica: a operação da ABI-17 (hoje, na inclusão, `BIS:990-1011`);
  - passagem de status: `CicloStateMachine` e `TransicaoController` (`POST /v1/base-instalada/:id/transicionar-status`).
- Rota nova de confirmação da entrega **[proposta]**: `POST /v1/integracoes/oe/entregas`, com a autenticação da rota de entrada da ABI-01. Hoje a entrega conta como sucesso só no `202` e no `409` (`S/WebhookRetryService.ts:15-17`), sem retorno do destino final.
- Webhooks: `S/WebhookDeliveryService.ts`, `S/WebhookDispatcherWorker.ts`, `S/WebhookRetryService.ts`. Os eventos novos entram em `S/DomainEventCatalog.ts`.
- Metadados do evento: `domain_events.metadata_json` e `correlation_id` (`backend/src/database/migrations/20260605000000_create_domain_events.ts:36-41`).

---

#### ABI-05 — Reanálise e pedido de correção ao OE

*Origem: RN-BI-I03 (indicador de reanálise ou de ação necessária no OE), RN-BI-I06; Q-063, Q-066 (a) · Desenvolver depois de: ABI-04*

**História do usuário**
Como analista da Base Instalada, quero reanalisar as solicitações que dependiam de uma solicitação recusada e, quando for o caso, pedir ao OE a correção, para que nenhuma operação seja aprovada com pré-requisito inválido.

**Descrição**
Entrega a decisão das solicitações Em reanálise e o pedido de correção ao OE, com o recebimento da versão corrigida.

**Regras de negócio**

**Permissão:** `solicitacoes_oe` alterar, com o escopo da ABI-04: a abrangência do usuário, e não o Projeto ativo **[proposta]**.

**Opções na reanálise**

A solicitação Em reanálise mostra no cabeçalho o motivo da reanálise e a solicitação recusada de que dependia. O analista escolhe uma destas opções:

| Opção | Quando usar | Efeito |
|---|---|---|
| Confirmar | A operação continua válida sem a recusada | Como na ABI-04, com as mesmas verificações |
| Recusar | A operação ficou impossível | Como na ABI-04, com motivo |
| Pedir correção ao OE | A operação pode valer com correção ou com novo vínculo | Situação Aguardando correção no OE e envio do pedido |

**Pedido de correção**

| Campo | Obrigatório | Regra |
|---|---|---|
| Inconsistência | Sim | Texto: o que impede a confirmação |
| O que corrigir | Sim | Texto: a correção esperada no OE |
| Campos afetados | Não | Seleção entre os campos da solicitação |

- O pedido vai ao OE pelo evento `conciliacao.correcao_solicitada`, com o Nº, a versão, os três campos, o usuário, a data e a hora.
- O pedido existe só para solicitações Em reanálise. Fora da reanálise, o analista confirma ou recusa (RN-BI-I06).

**Versão corrigida**
- A versão nova de uma solicitação Aguardando correção no OE vira a vigente e volta a Aguardando análise.
- Ela ganha o indicador "Nova versão após correção" e mantém no histórico a reanálise e o pedido.
- A contagem de 3 dias não reinicia (RN-BI-I03).

**Fluxo funcional**
1. O analista filtra Em reanálise e abre a solicitação.
2. Confere o motivo, a recusada e as verificações.
3. Confirma, recusa ou pede correção.
4. No pedido, informa a inconsistência e o que corrigir.
5. Quando chega a versão corrigida, a solicitação volta à fila como Aguardando análise.

**Critérios de aceite**

1. **Reanálise**
   - Dada a nº 301 Em reanálise, que dependia da nº 300 recusada, quando o analista abre a análise, então vê o motivo da reanálise e o link para a nº 300.
   - Dada a nº 301 Em reanálise com a operação ainda válida, quando o analista confirma, então ela é confirmada como na ABI-04.
   - Dada a nº 301 Em reanálise, quando o analista recusa com motivo, então ela fica Recusada, e o evento `conciliacao.recusada` é registrado.
2. **Pedido de correção**
   - Dada a nº 301 Em reanálise, quando o analista pede correção sem o campo "O que corrigir", então o pedido não acontece.
   - Dada a nº 301 Em reanálise, quando o analista pede correção com os campos obrigatórios, então ela fica Aguardando correção no OE, e o evento `conciliacao.correcao_solicitada` é registrado, com a inconsistência e o que corrigir.
   - Dada uma solicitação Aguardando análise, sem reanálise, quando o analista abre as ações, então "Pedir correção ao OE" não aparece.
   - Dados o Projeto ativo P1 e a nº 301 Em reanálise, do P2, da abrangência do analista, quando ele pede correção com os campos obrigatórios, então ela fica Aguardando correção no OE.
3. **Versão corrigida**
   - Dada a nº 301 Aguardando correção no OE, quando chega a versão 2, então a 301 volta a Aguardando análise, com "Nova versão após correção", e a versão 1 fica Substituída.
   - Dada a mesma solicitação aberta no OE há 4 dias, quando a versão 2 chega, então continua Atrasada.

---

#### ABI-06 — Decisão das movimentações vindas do OE

*Origem: RN-BI-14, RN-BI-17, RN-BI-I04, RN-BI-I08; Q-050 (a), (b), (e); Q-060 (a), (b), (f); decisão D-BI-1 · Desenvolver depois de: ABI-04, ABI-08 e ABI-09*

**História do usuário**
Como analista da Base Instalada, quero confirmar ou recusar as Troca de Endereço, as desistências e as mudanças de Contrato ou de Projeto abertas no OE, para que a movimentação fique igual nos dois sistemas, sem confirmar uma movimentação obsoleta.

**Descrição**
Entrega a decisão dos tipos:
- Troca de Endereço;
- Desistência da Troca de Endereço;
- Mudança de vínculo de Contrato ou de Projeto a partir de Ativo;
- Mudança de status e Encerramento que saem de Em movimentação.

Usa as operações da ABI-08 e da ABI-09 e as regras comuns de decisão e resposta da ABI-04.

**Regras de negócio**

**Permissões:** `solicitacoes_oe` alterar, com o escopo da ABI-04: a abrangência do usuário, e não o Projeto ativo **[proposta]**.

**Troca de Endereço**
- Pré-condição na aplicação: ciclo de origem Ativo.
- A confirmação executa a operação da ABI-08:
  - a origem passa a Em movimentação, com a Data de Saída da Localidade de Origem;
  - o ciclo de destino é criado na loja (Cliente) do Código de Terceiros recebido, no status proposto, ligado à origem. A loja precisa ter Vínculo de Cliente vigente com o Projeto e o Contrato (AJ-BI-01).
- A resposta leva o estado da origem e do destino, com o ID do Ciclo no OE do destino.
- A verificação "Movimentação obsoleta" impede a confirmação quando há desistência recebida.

**Desistência da Troca de Endereço**

| Situação da Troca de Endereço na aplicação | Efeito da confirmação da desistência |
|---|---|
| Ainda não recebida | A desistência fica com "Bloqueada por dependência" e não pode ser confirmada. Quando a Troca de Endereço chega, ela já entra com "Obsoleta — desistência recebida" (ABI-01), e as duas são resolvidas na mesma ação, como na linha seguinte |
| Não decidida, com o indicador "Obsoleta — desistência recebida" | A desistência é confirmada sem alterar dados, porque a troca nunca foi aplicada. Na mesma ação e na mesma transação, a Troca de Endereço fica Recusada, com o motivo "Movimentação desistida no OE". As duas respostas são registradas. O diálogo de confirmação avisa a recusa da troca antes de o analista confirmar |
| Confirmada, com o destino ainda não Ativo e sem operação posterior | A confirmação executa a desistência da ABI-08: a origem volta a Ativo, e o destino passa a Cancelado, com o motivo "Movimentação desistida" |
| Confirmada, com o destino já Ativo, ou com operação posterior no destino | A confirmação é impedida com "A movimentação já foi efetivada na Base Instalada". O analista recusa a desistência com motivo, e a resposta leva o estado atual dos dois ciclos |
| Recusada | A desistência é confirmada sem alterar dados |

- **Operação posterior no destino:** outro ciclo referencia o destino (Q-060 b). É a mesma definição da desistência da ABI-08.
- A regra geral de dependência da ABI-04 não impede a confirmação da desistência relacionada a uma Troca de Endereço não decidida: as duas são resolvidas na mesma ação.
- A recusa da Troca de Endereço feita nessa ação não manda a desistência para reanálise.

**Mudança de Contrato ou de Projeto a partir de Ativo**
- A confirmação executa a operação da ABI-09:
  - o ciclo atual passa a Encerrado, com o motivo "Mudança de Contrato" ou "Mudança de Projeto" e a data efetiva;
  - o ciclo novo nasce Ativo no novo vínculo, com a Data de Implantação igual à data efetiva, ligado ao anterior.
- Na mudança de Projeto, os dois Projetos precisam estar na abrangência do analista, mesmo com outro Projeto ativo **[proposta]**.

**Saídas de Em movimentação**

| Proposta | Regra |
|---|---|
| Encerramento da origem | Exige o destino Ativo na aplicação. O motivo é o da abertura: "Troca de Endereço" |
| Devolução: Em movimentação → Em processo de devolução | Exige o motivo da devolução |
| Mudança de status: Em movimentação → Ativo | Não é aceita como mudança de status. A volta a Ativo só acontece pela desistência |

**Fluxo funcional**
1. O analista abre a movimentação na fila.
2. Confere a comparação da origem e do destino e as verificações.
3. Confirma ou recusa. Na desistência, lê no diálogo o efeito sobre a Troca de Endereço relacionada.
4. A aplicação aplica a operação, grava a decisão e registra as respostas.

**Critérios de aceite**

1. **Troca de Endereço**
   - Dado o ciclo C1 Ativo na loja L1 e uma Troca de Endereço para o Código de Terceiros da loja L2, vinculada ao Projeto, com Data de Saída de 10/11/2026 e destino Pendente, quando o analista confirma, então:
     - C1 passa a Em movimentação;
     - nasce o ciclo C2 Pendente em L2, ligado a C1, com o motivo Troca de Endereço;
     - a resposta leva C1 e C2.
   - Dado o mesmo caso com L2 inexistente na aplicação, quando a análise abre, então a confirmação fica impedida por cadastro ausente.
2. **Desistência**
   - Dadas a Troca de Endereço nº 200, não decidida, e a desistência nº 201, quando o analista confirma a 201, então a 201 fica Confirmada, a 200 fica Recusada com "Movimentação desistida no OE", nenhum ciclo muda, e as duas respostas são registradas.
   - Dada a nº 200 confirmada, com C1 Em movimentação e C2 Pendente, quando o analista confirma a desistência, então C1 volta a Ativo, e C2 passa a Cancelado, com "Movimentação desistida".
   - Dada a nº 200 confirmada, com C2 já Ativo, quando a análise da desistência abre, então a confirmação fica impedida com "A movimentação já foi efetivada na Base Instalada".
   - Dada a desistência nº 201 recebida antes da Troca de Endereço nº 200, quando a nº 200 chega, então ela já aparece com "Obsoleta — desistência recebida", e o analista resolve as duas na mesma ação.
3. **Mudança de vínculo**
   - Dado o ciclo C1 Ativo no Contrato CT1 e uma mudança para o Contrato CT2 do mesmo Projeto, com data efetiva de 01/12/2026, quando o analista confirma, então C1 passa a Encerrado, com "Mudança de Contrato" em 01/12/2026, e nasce C3 Ativo em CT2, com Data de Implantação de 01/12/2026, ligado a C1.
   - Dada uma mudança de Projeto de P1 para P2 e um analista com acesso só a P1, quando ele tenta confirmar, então a aplicação nega.
   - Dados o Projeto ativo P3 e uma mudança de Projeto de P1 para P2, com P1 e P2 na abrangência do analista, quando ele confirma, então a mudança é feita.
4. **Saídas de Em movimentação**
   - Dado C1 Em movimentação e C2 Pendente, quando chega o Encerramento de C1 e o analista abre a análise, então a confirmação fica impedida até C2 estar Ativo.
   - Dada uma Mudança de status de C1 de Em movimentação para Ativo, quando a análise abre, então aparece "A volta a Ativo só acontece pela desistência da Troca de Endereço.".

---

### Subépico ABI.2 — Máquina de estados e movimentações

#### ABI-07 — Transições iguais às do OE, status Em movimentação e um só caminho para encerrar e cancelar

*Origem: RN-BI-02, RN-BI-03, RN-BI-04, RN-BI-12 do OE; Q-050 (d), Q-060 (d), (f); decisão D-BI-1; ajustes 9, 10 e 14 de integracao-BI-ajustes-aplicacao.md; D-005 (Q-018 e, Q-021 b) da Base Instalada · Desenvolver depois de: —*

**História do usuário**
Como responsável pela Base Instalada, quero que a aplicação siga a mesma tabela de transições do OE, com o status Em movimentação, para que nenhuma passagem feita aqui seja rejeitada no OE.

**Descrição**
Entrega:
- a tabela de transições igual à do OE;
- o status Em movimentação;
- a regra de um ciclo vigente por Ativo;
- o encerramento e o cancelamento só pela máquina de estados, sem exclusão lógica de ciclo;
- a conversão dos ciclos com o status legado Inativo em Encerrado.

As operações que usam Em movimentação estão na ABI-08. A volta do substituído na desistência da troca técnica é da ABI-17.

**Regras de negócio**

**Status do ciclo**
- Pendente, Em implantação, Ativo, Em movimentação (novo), Em processo de devolução, Devolvido, Encerrado e Cancelado.
- Encerrado e Cancelado são finais.
- O status legado Inativo deixa de existir: a migração converte os ciclos que o têm em Encerrado (ver "Conversão do status legado Inativo"). Depois dela, Inativo não está na máquina de estados nem nas opções de status.

**Tabela de transições** (igual à RN-BI-04 do OE)

| De | Para | Exige | Permissão |
|---|---|---|---|
| (inclusão) | Pendente, Em implantação ou Ativo | Campos do status (ABI-10) | `base_instalada` incluir |
| Pendente | Em implantação ou Ativo | Campos do status | `base_instalada` alterar |
| Em implantação | Ativo | Campos do status | `base_instalada` alterar |
| Pendente ou Em implantação | Em processo de devolução ou Devolvido | Campos do status | `base_instalada` alterar |
| Pendente ou Em implantação | Encerrado | Motivo do encerramento | `base_instalada` alterar |
| Pendente ou Em implantação | Cancelado | Motivo do cancelamento | `base_instalada` excluir |
| Ativo | Em movimentação | Só pela Troca de Endereço (ABI-08) | `base_instalada` alterar |
| Ativo | Em processo de devolução | Motivo da devolução | `base_instalada` alterar |
| Ativo ou Em processo de devolução | Devolvido | Número e XML da NF de devolução; motivo da devolução | `base_instalada` alterar |
| Ativo, Em processo de devolução ou Devolvido | Encerrado | Motivo do encerramento | `base_instalada` alterar |
| Em movimentação | Encerrado | Só pela conclusão da Troca de Endereço (ABI-08) | `base_instalada` alterar |
| Em movimentação | Em processo de devolução | Só pela conversão da Troca de Endereço em devolução (ABI-08) | `base_instalada` alterar |
| Em movimentação | Ativo | Só pela desistência da Troca de Endereço (ABI-08) | `base_instalada` alterar |
| Em processo de devolução | Ativo | Só pela desistência da troca técnica (ABI-17): o sistema faz a passagem do substituído no cancelamento do ciclo novo | A do cancelamento do ciclo novo (`base_instalada` excluir) |

- Toda passagem fora da tabela é recusada com "A passagem de {status atual} para {status novo} não é permitida.". Vale para a tela, para a rota de passagem de status, para a confirmação de Solicitação de Conciliação e para a importação.
- Deixam de existir as passagens de Ativo para Cancelado e de Em processo de devolução para Cancelado. Depois de Ativo, o ciclo é encerrado.
- As passagens de e para Em movimentação não são aceitas pela passagem de status genérica. A mensagem é "Use a Troca de Endereço".
- A passagem de Em processo de devolução para Ativo também não é aceita pela passagem de status genérica. Só o sistema a faz, na desistência da troca técnica, como a volta da origem na desistência da Troca de Endereço (D-005, Q-021 b).

**Um ciclo vigente por Ativo** (RN-BI-02 do OE)
- O Ativo tem no máximo um ciclo em Pendente, Em implantação ou Ativo.
- Um ciclo novo do mesmo Ativo pode nascer quando o anterior está Em movimentação, Em processo de devolução, Devolvido, Encerrado ou Cancelado.
- A trava continua no banco, e passa a considerar o status do ciclo, e não a coluna `situacao`.
- A mensagem é "O Ativo {série} já tem o ciclo vigente {código}.".

**Encerramento e cancelamento por um só caminho**
- O encerramento e o cancelamento passam sempre pela máquina de estados, com o histórico de status e a auditoria.
- A rota de encerramento atual passa a fazer a passagem para Encerrado.
- A rota de exclusão do ciclo passa a fazer a passagem para Cancelado, com motivo obrigatório. Não há mais exclusão lógica de ciclo.
- Na tela do ciclo, o botão Excluir vira Cancelar. Ele aparece só em Pendente e Em implantação, para quem tem `base_instalada` excluir.
- Os ciclos que já têm exclusão lógica gravam CANCELADO. A migração os torna visíveis de novo como Cancelados e registra na auditoria "Exclusão lógica descontinuada: ciclo mantido como Cancelado". O ciclo com exclusão lógica em outro status aparece no relatório da migração e não é alterado.
- O segundo mapa de transições, que nenhum código usa, é retirado. Fica uma tabela só.

**Conversão do status legado Inativo** (D-005, Q-018 e)
- A migração converte todo ciclo Inativo em Encerrado, com o motivo "Inativo na Base Instalada".
- O status original, as datas e o histórico ficam guardados. O histórico de status registra a passagem, com o status Inativo como anterior.
- A data de encerramento é a data registrada da inativação. Sem essa data, o ciclo é convertido sem a data de encerramento, e a data não é inventada. Ele entra no relatório da migração, para regularização.
- Depois da conversão, Inativo sai da máquina de estados. A rota de encerramento deixa de aceitar Inativo como status final.

**Fluxo funcional**
1. O usuário abre o ciclo e escolhe a ação.
2. A tela oferece só as passagens permitidas a partir do status atual, pelas próximas transições da aplicação.
3. A aplicação confere a tabela, os campos exigidos e a permissão.
4. A aplicação grava a passagem, o histórico de status e a auditoria.

**Critérios de aceite**

1. **Tabela**
   - Dado um ciclo Ativo, quando o usuário consulta as próximas transições, então recebe Em processo de devolução, Devolvido e Encerrado, sem Cancelado e sem Em movimentação.
   - Dado um ciclo Ativo, quando uma chamada pede a passagem para Cancelado, então a aplicação recusa com "A passagem de Ativo para Cancelado não é permitida.".
   - Dado um ciclo Em processo de devolução, quando uma chamada pede Cancelado, então a aplicação recusa.
   - Dado um ciclo Ativo, quando a passagem genérica pede Em movimentação, então a aplicação recusa com "Use a Troca de Endereço".
   - Dado um ciclo Em processo de devolução, quando a passagem genérica pede Ativo, então a aplicação recusa com "A passagem de Em processo de devolução para Ativo não é permitida.".
2. **Motivos obrigatórios**
   - Dado um ciclo Em implantação, quando o usuário cancela sem motivo, então a aplicação recusa.
   - Dado um ciclo Ativo, quando o usuário encerra sem motivo, então a aplicação recusa.
3. **Ciclo vigente**
   - Dado um Ativo com ciclo Devolvido, quando o usuário cria um ciclo novo Pendente, então o ciclo é criado.
   - Dado um Ativo com ciclo Ativo, quando o usuário cria um ciclo novo, então a aplicação recusa com "O Ativo {série} já tem o ciclo vigente {código}.".
4. **Um só caminho**
   - Dado um ciclo Ativo, quando o usuário encerra pela rota de encerramento, então o histórico de status registra a passagem, com usuário, data e motivo.
   - Dado um ciclo Pendente, quando o usuário com `base_instalada` excluir usa a exclusão, então o ciclo passa a Cancelado, continua visível na consulta, e o histórico registra a passagem.
   - Dado um usuário com `base_instalada` alterar e sem excluir, quando ele tenta cancelar, então a aplicação nega.
   - Dados ciclos CANCELADO com exclusão lógica antes da migração, quando a migração roda, então eles aparecem na consulta como Cancelados, com o registro na auditoria.
5. **Conversão do Inativo**
   - Dado um ciclo Inativo com a inativação registrada em 15/03/2026, quando a migração roda, então ele fica Encerrado, com o motivo "Inativo na Base Instalada" e a data de encerramento 15/03/2026, e o histórico guarda o status Inativo e as datas.
   - Dado um ciclo Inativo sem data registrada da inativação, quando a migração roda, então ele fica Encerrado, sem data de encerramento, e aparece no relatório da migração.
   - Dada a migração concluída, quando o usuário abre as opções de status de um ciclo, então Inativo não aparece.
   - Dada a migração concluída, quando a rota de encerramento recebe Inativo como status final, então a aplicação recusa.

**Referência técnica (não copiar)**
- Mapa de transições: `CSM:19-29`; campos exigidos: `CSM:38-67`; `getSituacao`: `CSM:225-232`.
- Inativo legado: a transição INATIVO → ENCERRADO está em `CSM:27-28`, e `getSituacao` trata INATIVO como encerrado (`CSM:229`). A rota de encerramento grava INATIVO como status final, com `data_fim` igual à data do dia e o registro de auditoria (`BIS:15` e `BIS:1473-1529`). Conferir nessas duas fontes a data registrada da inativação. Enum do banco com INATIVO: `C4:5-11`.
- Mapa não usado: `STATUS_TRANSITIONS`, em `BIS:19-27`.
- Encerramento direto: `BIS:1464-1568`. Exclusão com CANCELADO e exclusão lógica: `BIS:1572-1628`.
- Trava de ciclo único: coluna gerada `single_active_cycle_key` e índice `ux_base_instalada_single_active_cycle` (`FND:333-354`); validação em `BIS:886-909` e `S/OperationalValidationService.ts:194-212`.
- Enum de status: `backend/src/types/CicloStatus.ts`; enum do banco: `backend/src/database/migrations/20260609240000_c4_ciclo_state_machine.ts`.
- Tabela do OE para conferência: `Techub.OE.Domain/InstalledBase/CycleTransitions.cs:59-82`.

---

#### ABI-08 — Troca de Endereço por ciclo novo, com desistência e conclusão

*Origem: RN-BI-02, RN-BI-14, RN-BI-I08 do OE; Q-050 (a), (b), (d), (e); Q-060 (a), (b), (c), (e); decisão D-BI-1; ajuste 2; D-005 (Q-021 a e c) da Base Instalada · Desenvolver depois de: ABI-07 e ABI-14 (evento na transação e estado operacional do ciclo)*

**História do usuário**
Como responsável pela Base Instalada, quero registrar a Troca de Endereço como no OE, com o ciclo de origem Em movimentação e um ciclo novo no destino, para que a mudança de loja chegue ao OE sem virar devolução nem deixar o ciclo inconsistente.

**Descrição**
Entrega:
- a operação Troca de Endereço;
- a conclusão, a desistência e a conversão em devolução;
- a ligação do ciclo novo ao anterior na devolução com ciclo novo;
- os eventos que distinguem a Troca de Endereço da devolução.

**Regras de negócio**

**Permissão:** `base_instalada` alterar, no Projeto do ciclo.

**Campos novos no ciclo**

| Campo | Regra |
|---|---|
| Ciclo de origem (`ciclo_origem_id`) | Ciclo anterior do mesmo Ativo de que este nasceu |
| Motivo da movimentação (`motivo_movimentacao`) | Troca de Endereço; Devolução com ciclo novo; Mudança de Contrato; Mudança de Projeto (ABI-09) |
| Data de Saída da Localidade de Origem (`data_saida_localidade_origem`) | Só na Troca de Endereço |

Os três campos aparecem no detalhe do ciclo, com link para o ciclo de origem. A origem mostra os ciclos que nasceram dela.

**Troca de Endereço**
- Pré-condição: ciclo Ativo.
- **Projeto Bloqueado ou Inativo:** a Troca de Endereço é permitida, como continuidade do equipamento já instalado (D-005, Q-021 a). É uma exceção controlada:
  - o ciclo de origem já existe, e o destino fica no mesmo Projeto e no mesmo Contrato da origem;
  - não há Contrato novo, vínculo novo nem ampliação do parque;
  - a loja de destino já precisa ter Vínculo de Cliente vigente com o Projeto e o Contrato na Data de Saída, porque nesse Projeto não se cria vínculo novo.
- O usuário informa:
  - a loja de destino (Cliente), que precisa estar ativa e ter Vínculo de Cliente vigente com o Projeto e o Contrato do ciclo na data de saída (AJ-BI-01);
  - a Data de Saída da Localidade de Origem, obrigatória, não futura e não anterior à Data de Implantação da origem;
  - o status inicial do destino: Pendente, que é o padrão, ou Ativo, com a Data de Implantação.
- Na mesma transação:
  - a origem passa a Em movimentação;
  - o ciclo de destino é criado com o mesmo Ativo, Projeto e Contrato, na loja de destino;
  - o destino guarda o ciclo de origem, o motivo Troca de Endereço e a Data de Saída.
- A loja de destino não pode ser a de origem.
- Os campos de amortização (Valor Amortização, Parcela Total, Parcela Atual e Saldo Residual) não passam ao destino. O destino nasce sem eles, e os da origem ficam como estão.

  *Ponto de retorno (não vai ao Jira): PH-02 — Q-005 (d) — o financeiro pode decidir que os campos de amortização passam ao ciclo novo, com o saldo, e os do anterior ficam zerados (opção A), ou que passam a ficar no Ativo, e não no ciclo (opção B). Mudam esta regra e o critério dela. A mesma pendência vale para a ABI-09.*

**Conclusão**
- Quando o destino chega a Ativo, a origem mostra "Troca de Endereço: destino ativo — encerre o ciclo de origem".
- O encerramento da origem Em movimentação exige o destino Ativo e grava o motivo "Troca de Endereço".
- A aplicação não encerra a origem sozinha.

**Desistência**
- Só antes da efetivação: o destino ainda não chegou a Ativo e não tem operação posterior. Operação posterior no destino é outro ciclo referenciar o destino (Q-060 b). É a mesma definição da ABI-06.
- A justificativa é obrigatória.
- Na mesma transação:
  - a origem volta a Ativo;
  - o destino passa a Cancelado, com o motivo "Movimentação desistida".
- A desistência não exige `base_instalada` excluir (Q-060 a).
- Depois da efetivação, a desistência é recusada com "A movimentação já foi efetivada. Para voltar à loja anterior, registre uma nova Troca de Endereço." (Q-060 c).

**Destino enquanto a origem está Em movimentação** (D-005, Q-021 c)
- O destino só passa de Pendente a Em implantação e depois a Ativo, ou a Cancelado pela desistência, que devolve a origem a Ativo.
- Até a efetivação, são recusadas no destino a devolução (Em processo de devolução ou Devolvido), o encerramento, o cancelamento fora da desistência e outras movimentações. A mensagem é "O ciclo é o destino de uma Troca de Endereço ainda não efetivada. Conclua a Troca de Endereço ou use a desistência.".
- A trava vale para a tela, para a rota de passagem de status e para a confirmação de Solicitação de Conciliação.

**Conversão em devolução:** a origem Em movimentação pode passar a Em processo de devolução, com o motivo da devolução, quando a transferência vira devolução física (Q-050 b).

**Devolução com ciclo novo:** quando o usuário cria um ciclo novo para um Ativo cujo último ciclo está Em processo de devolução ou Devolvido, o ciclo novo guarda esse ciclo como origem, com o motivo "Devolução com ciclo novo".

**Eventos**
- A Troca de Endereço gera eventos próprios, que identificam sem ambiguidade a operação e os dois ciclos (RN-BI-I08):
  - `ciclo.troca_endereco_iniciada`, com a origem, o destino e a Data de Saída;
  - `ciclo.troca_endereco_concluida`;
  - `ciclo.troca_endereco_desistida`;
  - `ciclo.troca_endereco_convertida_devolucao`.
- Cada etapa gera um só evento, com o estado operacional dos dois ciclos (ABI-14), e não gera `ciclo.status_alterado` das passagens que fazem parte dela. É a mesma política da troca técnica (ABI-17), para o OE não receber a mesma mudança duas vezes **[proposta]**.
- A passagem do destino a Ativo não faz parte de uma etapa e gera `ciclo.status_alterado`, como as demais passagens.

**Fluxo funcional**
1. No ciclo Ativo, o usuário escolhe "Troca de Endereço".
2. Informa o destino, a Data de Saída e o status inicial.
3. A aplicação mostra o resumo, com a origem Em movimentação e o destino novo, e o usuário confirma.
4. Depois, o usuário conclui, desiste ou converte em devolução pela tela da origem.

**Critérios de aceite**

1. **Troca de Endereço**
   - Dado o ciclo C1 Ativo na loja L1, com Data de Implantação de 01/03/2026, quando o usuário faz a Troca de Endereço para L2, com Data de Saída de 10/11/2026 e destino Pendente, então:
     - C1 passa a Em movimentação;
     - nasce C2 Pendente em L2, com origem C1, motivo Troca de Endereço e Data de Saída de 10/11/2026;
     - o evento `ciclo.troca_endereco_iniciada` é registrado na mesma transação, com o estado de C1 e C2, e nenhum `ciclo.status_alterado` dessas passagens é registrado.
   - Dado o mesmo caso com a Data de Saída de 28/02/2026, quando o usuário confirma, então a aplicação recusa: a Data de Saída é anterior à Data de Implantação.
   - Dada a loja L2 inativa, quando o usuário a escolhe como destino, então a aplicação recusa.
   - Dada uma loja sem Vínculo de Cliente vigente com o Projeto, quando o usuário a escolhe, então a aplicação recusa.
   - Dado C1 Em movimentação e C2 Pendente, quando a consulta da Base Instalada é aberta, então os dois ciclos do mesmo Ativo aparecem, sem erro de ciclo duplicado.
   - Dado C1 com Valor Amortização e Saldo Residual preenchidos, quando a Troca de Endereço é registrada, então C2 nasce sem os campos de amortização, e os de C1 não mudam.
   - Dado C1 Ativo no Projeto P1 Bloqueado (dado preparado no teste) e a loja L2 com Vínculo de Cliente vigente com P1 e o Contrato de C1, quando o usuário faz a Troca de Endereço para L2, então a operação é aceita, e C2 nasce em P1, no mesmo Contrato.
   - Dado C1 Ativo no Projeto P1 Bloqueado e a loja L3 sem Vínculo de Cliente vigente com P1, quando o usuário escolhe L3 como destino, então a aplicação recusa.
2. **Conclusão**
   - Dado C2 Pendente, quando o usuário tenta encerrar C1, então a aplicação recusa até C2 estar Ativo.
   - Dado C2 Ativo, quando o usuário encerra C1, então C1 passa a Encerrado, com o motivo "Troca de Endereço", e o evento `ciclo.troca_endereco_concluida` é registrado.
3. **Desistência**
   - Dado C1 Em movimentação e C2 Pendente, quando o usuário desiste sem justificativa, então a aplicação recusa.
   - Dado o mesmo caso com justificativa, quando ele desiste, então C1 volta a Ativo, e C2 passa a Cancelado, com "Movimentação desistida", na mesma transação.
   - Dado C2 Ativo, quando o usuário tenta desistir, então a aplicação recusa com a mensagem da movimentação efetivada.
   - Dado C1 Em movimentação e C2 Pendente, quando o usuário passa C2 a Encerrado, a Em processo de devolução ou a Cancelado pela passagem de status, então a aplicação recusa com "O ciclo é o destino de uma Troca de Endereço ainda não efetivada. Conclua a Troca de Endereço ou use a desistência.".
   - Dado o mesmo caso, quando o usuário passa C2 a Em implantação, então a passagem é aceita, e C1 continua Em movimentação.
4. **Conversão e devolução com ciclo novo**
   - Dado C1 Em movimentação, quando o usuário converte em devolução com motivo, então C1 passa a Em processo de devolução, e o evento de conversão é registrado.
   - Dado um Ativo com o último ciclo Devolvido, quando o usuário cria um ciclo novo, então o ciclo novo guarda a origem e o motivo "Devolução com ciclo novo".

**Referência técnica (não copiar)**
- Troca de loja atual, no próprio ciclo: `BIS:1168-1196` e evento `ciclo.localidade_alterada` (`BIS:1293-1307`), que sai do catálogo pela ABI-14; a troca de loja passa a `ciclo.alterado` (AJ-BI-01). A partir de Ativo, a ABI-09 bloqueia esse caminho.
- OE para conferência: `MovementReason` (`AddressChange`, `ReturnNewCycle`, `ContractChange`, `ProjectChange`) e `OriginCycleId`, `OriginLocationExitDate` (`Techub.OE.Domain/InstalledBase/CycleEnums.cs:47-56`; `InstalledBaseCycle.cs:205-209`).

---

#### ABI-09 — Mudança de Contrato ou de Projeto por ciclo novo e vínculos travados a partir de Ativo

*Origem: RN-BI-17, RN-BI-I14 do OE; Q-036; ajustes 2 e 12; D-005 (Q-021 a) da Base Instalada · Desenvolver depois de: ABI-08 (campos de origem e de motivo da movimentação) e ABI-14 (evento na transação e estado operacional do ciclo)*

**História do usuário**
Como responsável pela Base Instalada, quero que a mudança de Contrato ou de Projeto de um ciclo Ativo gere um ciclo novo, e que a loja, o Projeto e o Contrato não mudem dentro de um ciclo Ativo, para que o OE não marque o ciclo como inconsistente.

**Descrição**
Entrega:
- a operação "Mudar Contrato ou Projeto" a partir de Ativo;
- a trava dos vínculos no próprio ciclo a partir de Ativo;
- a validação completa dos vínculos em Pendente e Em implantação.

**Regras de negócio**

**Permissão:** `base_instalada` alterar. Na mudança de Projeto, os dois Projetos são conferidos contra a abrangência do usuário (AJ-USR-02), e não contra o Projeto ativo: com o Projeto ativo P1, o usuário pode mudar o ciclo para outro Projeto da abrangência dele **[proposta]**. O Projeto fora da abrangência é recusado com 403 `projeto-fora-do-contexto` (CTX-03).

**Mudar Contrato ou Projeto**
- Pré-condição: ciclo Ativo.
- O usuário informa:
  - o Contrato novo, do mesmo Projeto; ou o Projeto novo e um Contrato dele;
  - a data efetiva da mudança, obrigatória, não futura e não anterior à Data de Implantação do ciclo.
- **Destino Ativo:** o Projeto e o Contrato do ciclo novo precisam estar Ativos. Senão, a mudança é recusada com "O Projeto {código} está {situação} e não aceita ciclo novo.", da verificação "Projeto aceita inclusão" da PRJ-03, ou com "O Contrato {número} está {status} e não aceita ciclo novo.", da ABI-03 (D-005, Q-021 a). A exceção do Projeto Bloqueado ou Inativo vale só para a troca técnica e para a Troca de Endereço, e não para esta operação.
- A loja continua a mesma. Ela precisa ter Vínculo de Cliente vigente com o Projeto e o Contrato novos na data efetiva (AJ-BI-01).
- Na mesma transação:
  - o ciclo atual passa a Encerrado, com o motivo "Mudança de Contrato" ou "Mudança de Projeto" e a data efetiva;
  - nasce um ciclo Ativo no novo vínculo, com a Data de Implantação igual à data efetiva, com a origem no ciclo anterior e o motivo da movimentação correspondente.
- Os status Em movimentação e Em processo de devolução não são usados nessa operação.
- Os campos de amortização (Valor Amortização, Parcela Total, Parcela Atual e Saldo Residual) não passam ao ciclo novo. O ciclo novo nasce sem eles, e os do ciclo encerrado ficam como estão.

  *Ponto de retorno (não vai ao Jira): PH-02 — Q-005 (d) — o financeiro pode decidir que os campos de amortização passam ao ciclo novo, com o saldo, e os do anterior ficam zerados (opção A), ou que passam a ficar no Ativo, e não no ciclo (opção B). Mudam esta regra e o critério dela.*

**Evento [proposta]**
- A operação gera um só evento, `ciclo.mudanca_vinculo_registrada`, na mesma transação, com o estado operacional dos dois ciclos (ABI-14): o encerrado e o novo.
- As passagens que fazem parte dela não geram `ciclo.status_alterado` separado, como na troca técnica (ABI-17). Assim, o OE recebe o encerramento e o ciclo novo numa só mensagem.

**Vínculos travados a partir de Ativo**
- Em ciclo Ativo, Em movimentação, Em processo de devolução ou Devolvido, a loja, o Projeto e o Contrato não podem ser alterados no próprio ciclo. As mensagens são:
  - loja: "Para mudar a loja, use a Troca de Endereço.";
  - Projeto ou Contrato: "Para mudar o Projeto ou o Contrato, use Mudar Contrato ou Projeto.".
- Em Pendente e Em implantação, a mudança continua no próprio ciclo. A validação dos vínculos roda sempre, mesmo quando só a loja muda:
  - a loja precisa estar ativa;
  - a loja precisa ter Vínculo de Cliente vigente com o Projeto e o Contrato na data efetiva (AJ-BI-01);
  - o Contrato precisa ser do Projeto.

**Fluxo funcional**
1. No ciclo Ativo, o usuário escolhe "Mudar Contrato ou Projeto".
2. Informa o vínculo novo e a data efetiva.
3. A aplicação mostra o resumo: ciclo atual Encerrado e ciclo novo Ativo. O usuário confirma.

**Critérios de aceite**

1. **Mudança de Contrato**
   - Dado o ciclo C1 Ativo no Contrato CT1, com Data de Implantação de 01/03/2026, quando o usuário muda para o Contrato CT2, do mesmo Projeto, com data efetiva de 01/11/2026, então:
     - C1 passa a Encerrado, com "Mudança de Contrato" em 01/11/2026;
     - nasce C2 Ativo em CT2, com Data de Implantação de 01/11/2026, origem C1 e motivo Mudança de Contrato;
     - há um só evento `ciclo.mudanca_vinculo_registrada`, com o estado de C1 e C2, e nenhum `ciclo.status_alterado` dessa operação.
   - Dada a data efetiva de 01/02/2026, quando o usuário confirma, então a aplicação recusa: a data é anterior à Data de Implantação.
   - Dado C1 com Valor Amortização e Saldo Residual preenchidos, quando a mudança é concluída, então C2 nasce sem os campos de amortização, e os de C1 não mudam.
2. **Mudança de Projeto**
   - Dado C1 Ativo no Projeto P1, quando o usuário com acesso a P1 e P2 muda para o Projeto P2 e o Contrato CT9, com a loja vinculada a P2, então C1 é encerrado com "Mudança de Projeto", e C2 nasce Ativo em P2.
   - Dada a loja sem Vínculo de Cliente vigente com P2, quando o usuário confirma, então a aplicação recusa.
   - Dado um usuário sem acesso a P2, quando ele tenta a mudança, então a aplicação nega com 403 `projeto-fora-do-contexto`.
   - Dados o Projeto ativo P1 e um usuário com P1 e P2 na abrangência, quando ele muda C1, do P1, para o Projeto P2 e o Contrato CT9, então a mudança é aceita, e C2 nasce Ativo em P2.
   - Dado C1 Ativo no Projeto P1 e o Projeto P3 Bloqueado (dado preparado no teste), quando o usuário muda C1 para P3, então a aplicação recusa com "O Projeto P3 está Bloqueado e não aceita ciclo novo.", a mensagem da verificação "Projeto aceita inclusão" da PRJ-03, e C1 não muda.
   - Dado C1 Ativo no Projeto P1 Bloqueado, quando o usuário muda C1 para o Contrato CT2 do mesmo P1, então a aplicação recusa com a mensagem do Projeto.
3. **Trava dos vínculos**
   - Dado C1 Ativo, quando uma alteração tenta mudar a loja no próprio ciclo, então a aplicação recusa com "Para mudar a loja, use a Troca de Endereço.".
   - Dado C1 Ativo, quando uma alteração tenta mudar o Contrato no próprio ciclo, então a aplicação recusa com a mensagem da operação Mudar Contrato ou Projeto.
   - Dado C1 Em implantação, quando o usuário muda só a loja para uma loja inativa, então a aplicação recusa.

**Referência técnica (não copiar)**
- Mudança de vínculo atual, só em Pendente e Em implantação: `BIS:1157-1195`. A validação das entidades não roda quando só a localidade muda: `BIS:1168-1196`. A AJ-BI-01 troca a localidade pela loja.

---

#### ABI-10 — Datas, campos obrigatórios por status e conferência para o OE

*Origem: RN-BI-05, RN-BI-16, RN-BI-I11, RN-BI-19 do OE; ajustes 11 e 12 · Desenvolver depois de: ABI-07*

**História do usuário**
Como responsável pela Base Instalada, quero que a aplicação exija os mesmos dados e a mesma coerência de datas do OE, e mostre o que deixaria o ciclo inconsistente no OE, para que o problema seja corrigido na origem.

**Descrição**
Entrega:
- os campos obrigatórios por status;
- a Data de Implantação informada pelo usuário;
- as regras de coerência entre datas;
- o painel "Conferência para o OE" no ciclo, com o filtro na consulta.

**Regras de negócio**

**Campos obrigatórios por status de destino**

| Status | Exige |
|---|---|
| Pendente | Ativo; Projeto |
| Em implantação | Ativo; Projeto |
| Ativo | Ativo com número de série; Cliente (loja) com Código de Terceiros, pela AJ-BI-01; Projeto; Contrato; Data de Implantação; na troca técnica, o ciclo substituído (ABI-17) |
| Em processo de devolução | Motivo da devolução |
| Devolvido | Número e XML da NF de devolução; motivo da devolução |
| Encerrado | Motivo do encerramento |
| Cancelado | Motivo do cancelamento |

- A tabela segue a RN-BI-05 do OE (D-002). Em Em implantação, a loja não é exigida.
- A loja obrigatória e com Código de Terceiros em Ativo é conferida pela AJ-BI-01, com a mensagem dela: "A loja {Nome Fantasia} não tem Código de Terceiros.". Esta história não repete essa validação.

**Data de Implantação**
- Na passagem a Ativo e na inclusão direta em Ativo, o usuário informa a Data de Implantação (`data_ativacao`).
- A aplicação não preenche a data de hoje sozinha. É a data real de instalação, que é o primeiro dia cobrado no OE (RN-BI-08).

**Coerência entre datas** (as que bloqueiam no OE, RN-BI-16)

| Regra | Mensagem |
|---|---|
| Data de Implantação não anterior à Data de Envio (`data_nf_saida`), quando ela existe | "A Data de Implantação não pode ser anterior à Data de Envio." |
| Data de Devolução e data do encerramento não anteriores à Data de Implantação, quando ela existe | "A data de saída não pode ser anterior à Data de Implantação." |
| Data de Envio, Data de Implantação, Data de Devolução e data do encerramento não futuras | "A {data} não pode ser futura." |

As regras valem na tela, na rota de passagem de status, na confirmação de Solicitação de Conciliação e na importação.

**Painel "Conferência para o OE"**

Fica no detalhe do ciclo e mostra os pontos que deixariam o ciclo inconsistente no OE. O painel é informativo e não bloqueia. Cada item tem a mensagem e o link para corrigir.

| Verificação | Quando aparece |
|---|---|
| Contrato ausente | Ciclo de Ativo em diante sem Contrato |
| Loja ausente | Ciclo de Ativo em diante sem Cliente (loja) |
| Loja sem Código de Terceiros | Ciclo de Ativo em diante cuja loja (Cliente) não tem Código de Terceiros |
| Vínculo de Cliente ausente | Ciclo não encerrado cuja loja não tem hoje Vínculo de Cliente vigente com o Projeto e o Contrato do ciclo, por exemplo porque a Vigência Final passou |
| Número de série ausente | Ciclo de Ativo em diante com Ativo sem número de série |
| Data de Implantação ausente | Ciclo de Ativo em diante sem Data de Implantação |
| Datas incoerentes | Alguma regra de coerência violada em dado antigo |
| Contrato não Ativo ou vencido | Contrato com status diferente de ATIVO ou com data de fim vencida |
| Loja inativa | Cliente (loja) com status Inativo |
| Ativo fora de uso com ciclo não final | Ativo Baixado com ciclo que não está Encerrado nem Cancelado |
| Mais de um ciclo vigente | Dado antigo com mais de um ciclo em Pendente, Em implantação ou Ativo para o mesmo Ativo |

- A consulta da Base Instalada ganha o filtro "Com pendência para o OE" e a coluna com o número de pontos.
- A verificação "Loja sem Código de Terceiros" é desta história. A AJ-BI-01 só impede a passagem a Ativo. O painel mostra os ciclos que já estão de Ativo em diante sem o código, como os das lojas convertidas sem código (CLI-07).
- A ABI-13 acrescenta a este painel a verificação "Aditivo sem Contrato pai".
- **Projeto ativo [proposta]:** o painel e o filtro "Com pendência para o OE" seguem a abrangência do usuário, e não o Projeto ativo (exceção da CTX-03). O filtro de Projeto começa no Projeto ativo, quando houver, e o usuário pode trocá-lo ou limpá-lo.

**Fluxo funcional**
1. O usuário faz a passagem a Ativo, informa a Data de Implantação e os campos exigidos.
2. A aplicação confere os campos e as datas.
3. No detalhe do ciclo, o painel mostra o que falta para o OE.

**Critérios de aceite**

1. **Campos por status**
   - Dado um ciclo Em implantação sem Contrato, quando o usuário passa para Ativo, então a aplicação recusa com "Contrato é obrigatório para Ativo.".
   - Dado um ciclo com Ativo sem número de série, quando o usuário passa para Ativo, então a aplicação recusa.
   - Dado um ciclo Em implantação completo, quando o usuário passa para Ativo sem Data de Implantação, então a aplicação recusa, sem assumir a data de hoje.
   - Dado um ciclo Pendente com Ativo e Projeto, sem loja, quando o usuário passa para Em implantação, então a passagem é aceita.
2. **Datas**
   - Dada a Data de Envio de 10/11/2026, quando o usuário informa a Data de Implantação de 09/11/2026, então a aplicação recusa com "A Data de Implantação não pode ser anterior à Data de Envio.".
   - Dada a Data de Implantação de 01/03/2026, quando o usuário passa para Devolvido com a Data de Devolução de 28/02/2026, então a aplicação recusa.
   - Dada a data de hoje, quando o usuário informa a Data de Implantação de amanhã, então a aplicação recusa.
3. **Painel e filtro**
   - Dado um ciclo Ativo importado sem Data de Implantação, quando o usuário abre o ciclo, então o painel mostra "Data de Implantação ausente".
   - Dado um ciclo Ativo com Contrato vencido, quando o usuário abre o ciclo, então o painel mostra "Contrato não Ativo ou vencido".
   - Dado um ciclo Ativo cuja loja não tem Código de Terceiros, quando o usuário abre o ciclo, então o painel mostra "Loja sem Código de Terceiros".
   - Dados 3 ciclos com pendência para o OE, quando o filtro é aplicado, então a consulta mostra os 3, com o número de pontos.
   - Dados um usuário com P1 e P2 na abrangência, o Projeto ativo P1 e um ciclo com pendência em cada Projeto, quando ele aplica o filtro "Com pendência para o OE", então o filtro de Projeto vem com P1; quando ele limpa o filtro de Projeto, então vê os dois ciclos e abre o painel do ciclo do P2.

**Referência técnica (não copiar)**
- Campos exigidos hoje: `CSM:38-67`. Em Em implantação, hoje o cliente é exigido (`CSM:43-46`) e deixa de ser. A Data de Implantação com a data de hoje: `CSM:243` e `CSM:251-252`.
- Inconsistências do OE para conferência: `Techub.OE.Domain/InstalledBase/CycleInconsistency.cs:7-41`.
- O script de importação grava ciclos ATIVO sem Data de Implantação (`backend/scripts/import_base_instalada.js:386-393`). O painel os mostra.

---

#### ABI-17 — Troca técnica numa só operação

*Origem: RN-BI-15 e US-BI-01-RF5 (regras 9, 10 e 13) do OE; D-004 (Q-004) e D-005 (Q-021 a e b) da Base Instalada · Desenvolver depois de: ABI-07 (transições) e ABI-14 (evento na transação e estado operacional do ciclo)*

**História do usuário**
Como operador, quero registrar a troca técnica de uma vez, com o equipamento novo e a saída do equipamento substituído, para que os dois ciclos fiquem certos e ligados entre si, na Base Instalada e no OE.

**Descrição**
Entrega:
- a operação "Troca técnica", que cria o ciclo do equipamento novo, ligado ao ciclo do substituído;
- a passagem do ciclo substituído a Em processo de devolução, na mesma operação;
- a referência ao ciclo substituído, obrigatória para o ciclo novo chegar a Ativo e visível nos dois ciclos;
- a saída dos eventos dos dois ciclos como uma só operação;
- a desistência da troca técnica: o cancelamento do ciclo novo antes de Ativo devolve o substituído a Ativo.

O que não muda: a devolução do substituído continua pelo fluxo normal, de Em processo de devolução para Devolvido, com a NF de devolução (ABI-07).

**Regras de negócio**

**Permissões:** as do ciclo, que já existem: `base_instalada` incluir, porque a operação cria o ciclo novo, e `base_instalada` alterar, porque passa o substituído a Em processo de devolução. A operação exige as duas **[proposta]**.

**Ciclo substituído**
- É escolhido entre os ciclos Ativos da unidade de negócio e dos Projetos permitidos ao usuário.
- Não pode já ter um ciclo substituto. O ciclo novo Cancelado pela desistência não conta como substituto **[proposta]**.
- **Projeto Bloqueado ou Inativo:** a troca técnica é permitida, como continuidade do equipamento já instalado (D-005, Q-021 a). É uma exceção controlada:
  - o ciclo substituído já existe, e o ciclo novo fica no mesmo Projeto e no mesmo Contrato dele;
  - não há Contrato novo, vínculo novo nem ampliação do parque: o ciclo novo substitui o que já existe.

**Ciclo novo**
- **Ativo:** é outro Ativo, sem ciclo vigente (RN-BI-02). Pode ser de modelo diferente: a elegibilidade comercial é conferida no OE.
- **Herança:** herda do ciclo substituído a loja (Cliente), o Projeto e o Contrato, com o Aditivo, quando houver (ABI-13).
- **Vínculo:** a loja precisa ter Vínculo de Cliente vigente com o Projeto e o Contrato na data da troca (AJ-BI-01).
- **Status:** nasce Pendente, Em implantação ou Ativo, com os campos obrigatórios do status (ABI-10).
- **Referência:** o campo "Ciclo substituído" fica preenchido e não pode ser removido nem trocado. Sem ele, o ciclo não chega a Ativo (RN-BI-15 do OE).

**Mesma operação, numa só gravação**
1. A aplicação cria o ciclo novo com a troca técnica e a referência ao substituído.
2. O ciclo substituído passa de Ativo a Em processo de devolução, com:
   - o motivo "Troca técnica";
   - a Data da Solicitação de Devolução igual à data informada na troca;
   - a referência ao ciclo substituto.
3. Se uma das duas gravações falhar, nenhuma é feita.

O ciclo substituído não é encerrado automaticamente. Ele segue para Devolvido com a NF de devolução, e depois para Encerrado, pelo fluxo normal.

**Desistência da troca técnica** (D-005, Q-021 b)
- O cancelamento do ciclo novo antes de Ativo, com o motivo do cancelamento como justificativa, devolve o ciclo substituído a Ativo, na mesma operação e com auditoria.
- **Condições:**
  - o substituído não está Devolvido;
  - o Ativo do substituído não está Baixado;
  - o substituído não tem NF de devolução registrada.
- **Sem as condições:** o cancelamento é recusado com "A troca técnica não pode ser desfeita: o ciclo substituído já tem devolução registrada ou o equipamento foi baixado. Faça a regularização operacional.".
- **Ciclo vigente único:** a volta respeita a RN-BI-02. Se o Ativo do substituído já tem outro ciclo vigente, o cancelamento é recusado com "O Ativo {série} já tem o ciclo vigente {código}.".
- **Na mesma gravação:**
  - o ciclo novo passa a Cancelado, com o motivo informado;
  - o substituído passa de Em processo de devolução a Ativo. É a passagem que só o sistema faz, nesta operação (ABI-07);
  - se uma das duas gravações falhar, nenhuma é feita.
- **Permissão:** a do cancelamento do ciclo novo, `base_instalada` excluir (ABI-07).
- **Evento [proposta]:** um só evento, `ciclo.troca_tecnica_desistida`, com o estado operacional dos dois ciclos (ABI-14), sem `ciclo.status_alterado` das duas passagens, como no registro da troca.
- **Efeitos financeiros:** são do OE, que recebe o evento.

**Visível nos dois sentidos:**
- o ciclo novo mostra "Substitui o ciclo {código}";
- o substituído mostra "Substituído pelo ciclo {código}";
- os dois têm link para o outro.

**Evento:**
- a operação grava um só evento, `ciclo.troca_tecnica_registrada`, na mesma transação (ABI-14);
- o evento leva o estado operacional dos dois ciclos (ABI-14): o novo e o substituído, já Em processo de devolução;
- a passagem do substituído faz parte da operação e não gera outro `ciclo.status_alterado`, para o OE não receber a mesma mudança duas vezes;
- o middleware entrega o evento ao OE como uma só troca técnica, como a solicitação única do OE para os dois Ativos (US-BI-01-RF5, regra 13).

**Solicitação do OE:** a confirmação de uma Solicitação de Conciliação do tipo Troca técnica (ABI-04) executa esta mesma operação. Esta história é a dona da operação.

**Fluxo funcional**
1. O usuário abre o ciclo Ativo do equipamento a substituir e aciona "Troca técnica", ou inclui um ciclo com "Troca técnica = Sim" e escolhe o ciclo substituído.
2. Informa o Ativo novo, a data, o status inicial do ciclo novo e os campos desse status.
3. A aplicação confere as regras e grava os dois ciclos numa só transação.
4. A aplicação mostra os dois ciclos ligados.
5. Para desistir antes de o ciclo novo chegar a Ativo, o usuário cancela o ciclo novo, com o motivo. A aplicação confere as condições e devolve o substituído a Ativo na mesma transação.

**Critérios de aceite**

1. **Operação**
   - Dado o ciclo C1 Ativo do Ativo A1, na loja L1, Projeto P1 e Contrato CT1, quando o usuário registra a troca técnica com o Ativo A2 e o status Em implantação em 10/12/2026, então:
     - nasce o ciclo C2 do A2, Em implantação, na loja L1, P1 e CT1, com "Substitui o ciclo C1";
     - C1 fica Em processo de devolução, com o motivo "Troca técnica", a Data da Solicitação de Devolução 10/12/2026 e "Substituído pelo ciclo C2".
   - Dado o A2 de outro modelo, quando o usuário registra a troca, então ela é aceita.
   - Dado o ciclo C1 Ativo no Projeto P1 Bloqueado (dado preparado no teste), com a loja L1 com vínculo vigente com P1 e CT1, quando o usuário registra a troca técnica com o Ativo A2, então ela é aceita, e C2 nasce em P1 e CT1.
2. **Recusas**
   - Dado o ciclo C1 Em processo de devolução, quando o usuário tenta usá-lo como substituído, então a aplicação recusa: só ciclo Ativo.
   - Dado o C1 já substituído pelo C2, quando o usuário tenta outra troca técnica sobre C1, então a aplicação recusa.
   - Dado o A2 com ciclo Pendente, quando o usuário o escolhe como Ativo novo, então a aplicação recusa (RN-BI-02).
   - Dada a loja L1 sem vínculo vigente com P1 na data da troca, quando o usuário registra a troca, então a aplicação recusa no campo da loja.
   - Dado um usuário com `base_instalada` alterar e sem incluir, quando ele tenta registrar a troca técnica, então a aplicação nega e registra a negação.
3. **Referência**
   - Dado o C2 com a troca técnica, quando o usuário tenta remover ou trocar o ciclo substituído, então a aplicação recusa.
4. **Transação e eventos**
   - Dada uma falha na gravação do C1, quando a troca é registrada, então o C2 também não é gravado.
   - Dada a troca concluída, quando os eventos são consultados, então há um só `ciclo.troca_tecnica_registrada`, com o estado dos dois ciclos, e nenhum `ciclo.status_alterado` do substituído nessa operação.
5. **Desistência**
   - Dados C2 Em implantação, da troca técnica de C1, e C1 Em processo de devolução, sem NF de devolução, quando o usuário cancela C2 com motivo, então:
     - C2 passa a Cancelado, e C1 volta a Ativo, na mesma transação;
     - há um só evento `ciclo.troca_tecnica_desistida`, com o estado dos dois ciclos, e nenhum `ciclo.status_alterado` dessas passagens.
   - Dado o mesmo caso com a NF de devolução registrada em C1, quando o usuário cancela C2, então a aplicação recusa com "A troca técnica não pode ser desfeita: o ciclo substituído já tem devolução registrada ou o equipamento foi baixado. Faça a regularização operacional.", e nenhum ciclo muda.
   - Dado C1 já Devolvido, quando o usuário cancela C2, então a aplicação recusa com a mesma mensagem.
   - Dado o A1, de C1, com outro ciclo vigente criado depois da troca, quando o usuário cancela C2, então a aplicação recusa com "O Ativo {série} já tem o ciclo vigente {código}.".
   - Dado C1 de volta a Ativo pela desistência, quando o usuário registra nova troca técnica sobre C1, então ela é aceita.

**Referência técnica (não copiar)**
- Hoje a troca técnica é feita na inclusão do ciclo novo, com `troca_tecnica` e `ciclo_substituto_id`, sem mudar o ciclo antigo (`S/BaseInstaladaService.ts:866-870` e `:990-1010`). O nome da coluna é `ciclo_substituto_id`, mas ela guarda o ciclo substituído.
- Eventos atuais: `ciclo.troca_tecnica_iniciada`, `ciclo.troca_tecnica_vinculada`, `ciclo.troca_tecnica_alterada` e `ciclo.troca_tecnica_removida` (`S/DomainEventCatalog.ts`). Com a referência fixa, a remoção deixa de existir. Conferir com a ABI-14.
- Passagem do substituído: pela máquina de estados (`CSM`), não por gravação direta. Na desistência, a volta a Ativo é a passagem nova da ABI-07, que a passagem de status genérica não aceita.

---

### Subépico ABI.3 — Cadastros e chaves de correspondência

#### ABI-12 — Tamanhos e formatos dos códigos, Data de Início do Projeto e status Ativo e Baixado do Ativo

*Origem: RN-BI-I07 (I06.1), RN-PRJ-08, RN-AT-09, RN-BI-I08 do OE; ajustes 4, 6 e 14; D-004 (Q-006) e D-005 (Q-021 d) da Base Instalada · Desenvolver depois de: —*

**História do usuário**
Como responsável pelos cadastros da Base Instalada, quero que os códigos e os nomes caibam nas chaves e nos tamanhos do OE, e que o Projeto tenha a Data de Início, para que o middleware crie e encontre no OE os mesmos cadastros, sem truncar nem falhar.

**Descrição**
Entrega:
- os tamanhos e as normalizações do número do Contrato e do número de série do Ativo;
- a conferência das regras de tamanho e formato que já são de outras histórias: o código da empresa (EMP-05), o código e a Data de Início do Projeto (PRJ-01 e relatório da PRJ-03), os nomes do catálogo e o Part Number (CAT-01, CAT-02 e CAT-05);
- os status do Ativo reduzidos a Ativo e Baixado, com a conversão dos antigos;
- a operação "Reverter baixa", para corrigir a baixa indevida;
- a verificação dos dados existentes antes da migração.

**Regras de negócio**

**Permissões:** as das telas de cadastro, que já existem. "Reverter baixa" exige `ativos_reversao_baixa` alterar, módulo novo incluído no catálogo por esta história **[proposta]**. O papel Administrador recebe o módulo com todas as ações.

**Campos**

| Cadastro | Campo | Hoje | Passa a | Dona da regra e do relatório |
|---|---|---|---|---|
| Empresa | Código (`business_units.code`) | Até 20 caracteres | Até 10 caracteres | EMP-05. Esta história só confere |
| Projeto | Código do Projeto (`codigo_projeto`) | Até 80 caracteres | Até 10 caracteres, gravado em maiúsculas, único na empresa | PRJ-01, com o relatório da PRJ-03. Esta história só confere |
| Projeto | Data de Início (`data_inicio`) | Opcional | Obrigatória. A Data de Fim, quando informada, não pode ser anterior à Data de Início | PRJ-01, com o relatório da PRJ-03. Esta história só confere |
| Contrato | Número do Contrato (`numero_contrato`) | Até 120 caracteres | Até 50 caracteres, único no Projeto sem diferença entre maiúsculas e minúsculas | Esta história |
| Ativo | Número de série (`numero_serie`) | Até 120 caracteres | Até 100 caracteres, gravado sem espaços nas pontas, em maiúsculas e com espaços simples, único na empresa depois dessa normalização | Esta história |
| Modelo | Part Number (`part_number`) | Até 120 caracteres | Até 60 caracteres | CAT-02, com o relatório da CAT-05. Esta história só confere |
| Fabricante, Tecnologia e Modelo | Nome (`nome`) | Até 160 caracteres | Até 120 caracteres | CAT-01 e CAT-02, com o relatório da CAT-05. Esta história só confere |
| Ativo | Status | ATIVO, INATIVO, EM_MANUTENCAO e DESCARTADO no banco; o serviço grava BAIXADO, que o banco não aceita | Só Ativo e Baixado (D-004, Q-006). Na migração: INATIVO e DESCARTADO viram Baixado; EM_MANUTENCAO vira Ativo, e a manutenção passa ao status operacional do ciclo vigente do Ativo, quando houver. A baixa é por status, sem exclusão, e é recusada com ciclo não encerrado (RN-AT-06 do OE) | Esta história |

- Nos campos de outras histórias, esta só confere que a regra já vale na tela, na rota e no banco. Ela não implementa a regra de novo, e o registro fora da regra aparece no relatório da história dona, e não no desta.
- As telas limitam o tamanho de cada campo e mostram "{Campo} permite no máximo {n} caracteres.".
- A importação do escopo contratado confere os mesmos limites. O item fora deles fica com erro.

**Ativo Baixado e reversão da baixa** (D-005, Q-021 d)
- Baixado é final no fluxo normal. A edição comum do Ativo não o reativa: no Ativo Baixado, o campo Status fica só para leitura, e a rota de alteração recusa a mudança com "O Ativo Baixado só volta a Ativo pela operação Reverter baixa.".
- **Reverter baixa [proposta]:** operação administrativa própria, para corrigir a baixa indevida:
  - exige `ativos_reversao_baixa` alterar;
  - a justificativa é obrigatória;
  - confere que o Ativo não tem ciclo não encerrado e que o número de série continua único na empresa. Senão, recusa com "O Ativo {série} tem o ciclo {código} não encerrado." ou "O número de série {série} já pertence ao Ativo {id}.";
  - o Ativo volta a Ativo, e a auditoria registra o usuário, a data e a hora, a justificativa e o status anterior.

**Verificação antes da migração**
- Um comando gera o relatório dos registros fora das regras desta história:
  - número do Contrato acima de 50 caracteres ou repetido no Projeto, sem diferenciar maiúsculas;
  - número de série acima de 100 caracteres ou duplicado na empresa depois da normalização.
- O código da empresa, o código e a Data de Início do Projeto, os nomes do catálogo e o Part Number ficam nos relatórios da EMP-05, da PRJ-03 e da CAT-05.
- O relatório traz a empresa, o cadastro, o identificador, o campo e o valor.
- Com algum registro no relatório, a migração não roda e indica o relatório. Nenhum valor é truncado.
- O usuário corrige os registros pelas telas e roda de novo.

**Fluxo funcional**
1. O responsável roda a verificação e corrige o que o relatório apontar.
2. A migração aplica os tamanhos e as normalizações do número do Contrato e do número de série e a conversão dos status do Ativo.
3. As telas e a importação passam a conferir os limites.
4. Quando a baixa foi indevida, quem tem `ativos_reversao_baixa` alterar usa "Reverter baixa", com justificativa.

**Critérios de aceite**

1. **Projeto (conferência da PRJ-01)**
   - Dado o código "prj01", quando o usuário grava o Projeto, então o código fica "PRJ01".
   - Dado o código com 11 caracteres, quando o usuário grava, então a aplicação recusa com "Código do Projeto permite no máximo 10 caracteres.".
   - Dado o Projeto "PRJ01" na empresa, quando o usuário grava outro com "prj01", então a aplicação recusa por duplicidade.
   - Dado um Projeto sem Data de Início, quando o usuário grava, então a aplicação recusa.
   - Dada a Data de Início de 01/03/2026 e a Data de Fim de 28/02/2026, quando o usuário grava, então a aplicação recusa.
2. **Contrato, Ativo e Modelo**
   - Dado o Contrato "CT-01" no Projeto, quando o usuário grava outro com "ct-01" no mesmo Projeto, então a aplicação recusa.
   - Dado o número de série "  abc   123 ", quando o usuário grava o Ativo, então ele fica "ABC 123".
   - Dado o Ativo "ABC 123" na empresa, quando o usuário grava outro com "abc 123", então a aplicação recusa por duplicidade.
   - Dado um Part Number com 61 caracteres, quando o usuário grava o Modelo, então a aplicação recusa (conferência da CAT-02).
3. **Status do Ativo**
   - Dado um Ativo sem ciclo não encerrado, quando o usuário o baixa pela tela de Ativos, então o status fica "Baixado", e o Ativo continua na lista.
   - Dado um Ativo com ciclo Pendente, quando o usuário tenta baixá-lo, então a aplicação recusa e lista o ciclo.
   - Dados Ativos INATIVO, DESCARTADO e EM_MANUTENCAO, quando a migração roda, então os dois primeiros ficam Baixado, e o terceiro fica Ativo, com o status operacional "Manutenção" no ciclo vigente dele.
   - Dado o formulário do Ativo, quando o usuário abre o campo Status, então vê só Ativo e Baixado.
4. **Verificação e migração**
   - Dado um Contrato com número de 60 caracteres, quando a verificação roda, então ele aparece no relatório, e a migração não é aplicada.
   - Dados os Ativos "ABC 123" e "abc  123" na mesma empresa, quando a verificação roda, então os dois aparecem no relatório como duplicados depois da normalização.
   - Dada a base sem registros fora das regras desta história, quando a migração roda, então os tamanhos e as normalizações do número do Contrato e do número de série e a conversão dos status do Ativo são aplicados.
   - Dados um Projeto com código de 12 caracteres e um Modelo com Part Number de 61, quando a verificação desta história roda, então nenhum dos dois aparece no relatório dela: eles são do relatório da PRJ-03 e do da CAT-05.
5. **Reversão da baixa**
   - Dado um Ativo Baixado, quando a rota de alteração recebe o status Ativo, então a aplicação recusa com "O Ativo Baixado só volta a Ativo pela operação Reverter baixa.".
   - Dado um usuário com `ativos_reversao_baixa` alterar e um Ativo Baixado sem ciclo não encerrado, quando ele reverte a baixa com justificativa, então o Ativo volta a Ativo, e a auditoria registra a reversão, com a justificativa.
   - Dado o mesmo caso sem justificativa, quando ele confirma, então a aplicação recusa.
   - Dado um Ativo Baixado cujo número de série já pertence a outro Ativo da empresa (dado preparado no teste), quando o usuário reverte a baixa, então a aplicação recusa com a mensagem do número de série.
   - Dado um usuário sem `ativos_reversao_baixa` alterar, quando ele chama a reversão pela rota, então a aplicação nega com 403 e registra a negação.

**Referência técnica (não copiar)**
- Edição do status hoje: a rota de alteração troca o status sem conferência, inclusive de Baixado para Ativo (`S/AtivosService.ts:284-288`). A reversão passa a ser só pela operação nova.
- Colunas atuais:
  - `business_units.code` (`INI:53`);
  - `codigo_projeto`, `data_inicio` (`FND:97-113`);
  - `numero_contrato` (`FND:116-141`);
  - `numero_serie` (`FND:277-295`);
  - `part_number` (`backend/src/database/migrations/20260609200000_add_product_identifiers.ts:40-45`);
  - nomes do catálogo (`FND:204, 219, 252`);
  - enum do Ativo (`FND:285`), com BAIXADO gravado em `S/AtivosService.ts:54` e `:410`, e a exclusão lógica com `deleted_at` na baixa (`S/AtivosService.ts:410`), que passa a ser só a mudança de status;
  - status operacional do ciclo: conferir o nome do valor de manutenção usado hoje (`S/BaseInstaladaService.ts:11`, `EM_MANUTENCAO`).
- OE para conferência: `Tenants/Tenant.cs:12`, `Projects/Project.cs:11` e `:44`, `Contracts/Contract.cs:71`, `Assets/Asset.cs:24`, `Catalog/CatalogEntities.cs:19` e `:190`.
- Na planilha de origem da base (110.358 linhas), os maiores valores são:
  - número de série: 20 caracteres;
  - código do produto: 15;
  - nome do modelo: 60;
  - código do Projeto: 9.

  Todos cabem nos limites novos.

---

#### ABI-13 — Aditivo ligado ao Contrato pai e ciclo no Contrato de origem

*Origem: RN-BI-I07 (I06.1); Q-023; ajuste 5; D-004 (Q-009) da Base Instalada · Desenvolver depois de: ABI-10 (painel de conferência)*

**História do usuário**
Como responsável pelos contratos na Base Instalada, quero ligar cada Aditivo ao Contrato pai e manter o ciclo no Contrato de origem, indicando o Aditivo quando o equipamento entrou por ele, para que o OE receba o ciclo no Contrato certo sem perder essa informação.

**Descrição**
Entrega:
- o campo Contrato pai no Aditivo;
- as validações do campo;
- o ciclo sempre no Contrato de origem, com o campo opcional Aditivo;
- a conversão dos ciclos que hoje apontam para um Aditivo;
- o Contrato de origem e o Aditivo nos eventos e no estado do ciclo.

**Regras de negócio**

**Permissões:** as da tela de Contratos, que já existem (`contratos`).

**Campo Contrato pai** (`contrato_pai_id`)

| Regra | Detalhe |
|---|---|
| Quando aparece | Só no contrato do tipo Aditivo |
| Obrigatório | No Aditivo, na inclusão e na alteração |
| Opções | Contratos do tipo Contrato, do mesmo Projeto e da mesma unidade de negócio, que não estejam Cancelados |
| Mudança de tipo | De Aditivo para Contrato, o campo é limpo. De Contrato para Aditivo, o campo passa a ser obrigatório |
| Trava do tipo e do Contrato pai | O tipo e o Contrato pai só mudam enquanto o registro não tem ciclo, Vínculo de Cliente nem Aditivo ligado. No Aditivo, conta também o ciclo que o tem no campo Aditivo. A recusa lista o que está ligado. O primeiro preenchimento do Contrato pai no Aditivo antigo, sem Contrato pai, continua permitido **[proposta]** |
| Auditoria | A inclusão e a alteração do Contrato pai registram o valor anterior e o novo |

**Exibição**
- O Aditivo mostra o número do Contrato pai.
- O Dossiê do Contrato mostra os Aditivos ligados a ele.

**Ciclo no Contrato de origem (D-004, Q-009)**
- O campo Contrato do ciclo oferece só Contratos do tipo Contrato. O Aditivo não é escolhido como Contrato do ciclo.
- O ciclo ganha o campo opcional Aditivo (`aditivo_id`), que lista só os Aditivos do Contrato escolhido. Ele indica que o equipamento entrou pelo Aditivo.
- A troca do Contrato do ciclo limpa o Aditivo.
- O Vínculo de Cliente é sempre do Contrato de origem: o Aditivo usa os vínculos dele (CLI-04).

**Eventos e estado:**
- os eventos do contrato levam o número do Contrato pai quando o contrato é Aditivo;
- o estado operacional do ciclo (ABI-14) leva o número do Contrato de origem e, quando houver, o do Aditivo.

**Dados existentes:**
- Os Aditivos sem Contrato pai ficam como estão, com o aviso "Contrato pai obrigatório para a integração com o OE".
- A lista de Contratos ganha o filtro "Aditivo sem Contrato pai".
- O painel "Conferência para o OE" (ABI-10) ganha a verificação "Aditivo sem Contrato pai" no ciclo ligado a esse Aditivo.
- **Ciclos que apontam para um Aditivo:** na migração, passam a apontar para o Contrato pai, e o Aditivo vai para o campo novo. O ciclo de Aditivo sem Contrato pai fica como está até o Contrato pai ser informado, e a conversão roda de novo.

**Critérios de aceite**

1. **Campo**
   - Dado um Aditivo novo sem Contrato pai, quando o usuário grava, então a aplicação recusa.
   - Dado um Aditivo do Projeto P1, quando o usuário abre as opções de Contrato pai, então vê só os Contratos do tipo Contrato do P1, sem os Cancelados.
   - Dado um Contrato do tipo Contrato, quando o usuário abre o formulário, então o campo Contrato pai não aparece.
   - Dado um Aditivo com Contrato pai, sem ciclo ligado, quando o usuário muda o tipo para Contrato, então o Contrato pai é limpo, e a auditoria registra a mudança.
   - Dado o Contrato CT1 com ciclo, quando o usuário muda o tipo para Aditivo, então a aplicação recusa e lista os ciclos.
   - Dado o Aditivo AD1 indicado num ciclo, quando o usuário troca o Contrato pai do AD1, então a aplicação recusa e lista o ciclo.
   - Dado um Aditivo antigo sem Contrato pai e com ciclo, quando o usuário informa o Contrato pai pela primeira vez, então a gravação é aceita.
2. **Exibição e eventos**
   - Dado o Aditivo AD1 ligado ao CT1, quando o usuário abre o Dossiê do CT1, então vê o AD1.
   - Dado um ciclo do CT1 com o Aditivo AD1, quando o estado operacional é montado, então ele traz o CT1 como Contrato e o AD1 como Aditivo.
3. **Ciclo**
   - Dado o formulário do ciclo, quando o usuário abre o campo Contrato, então vê só Contratos do tipo Contrato.
   - Dado o Contrato CT1 com os Aditivos AD1 e AD2, quando o usuário escolhe CT1, então o campo Aditivo oferece só AD1 e AD2.
   - Dado um ciclo com o Contrato CT1 e o Aditivo AD1, quando o usuário troca o Contrato para CT2, então o Aditivo é limpo.
   - Dado um ciclo que hoje aponta para o AD1, ligado ao CT1, quando a migração roda, então o ciclo fica com o Contrato CT1 e o Aditivo AD1.
4. **Dados existentes**
   - Dado um Aditivo antigo sem Contrato pai, quando o filtro é aplicado, então ele aparece com o aviso.
   - Dado um ciclo desse Aditivo, quando o usuário abre o painel de conferência, então vê "Aditivo sem Contrato pai".

**Referência técnica (não copiar)**
- Tabela: `contratos`, com `tipo` CONTRATO ou ADITIVO, sem ligação com o contrato pai (`FND:116-141`); serviço: `S/ContratosService.ts:41`.
- Dossiê: `frontend/src/pages/ContratoDossie.tsx`; `S/DossieService.ts`.
- Ciclo: `base_instalada_ciclos.contrato_id`. Formulário: `frontend/src/pages/BaseInstalada.tsx:683-695`.

---

### Subépico ABI.4 — Eventos e conciliação diária

#### ABI-14 — Evento gravado na transação da operação e versão do ciclo

*Origem: RN-BI-I01, RN-BI-I02; Q-043; ajustes 7, 13 e 15; D-005 (Q-019 a, Q-021 b) da Base Instalada · Desenvolver depois de: —*

**História do usuário**
Como responsável pela integração, quero que todo evento seja gravado junto com a operação que o gerou e leve a versão do ciclo, para que o OE não perca alteração, não receba evento de operação desfeita e saiba a ordem das alterações.

**Descrição**
Entrega:
- a gravação do evento de domínio na mesma transação da operação;
- a versão do ciclo, com controle de concorrência;
- a estrutura do estado operacional do ciclo, com o bloco `cadastros`, usada nos eventos de ciclo, na resposta à Solicitação de Conciliação (ABI-04), no estado diário e na carga inicial (ABI-15);
- os ajustes no catálogo de eventos, na resposta de sucesso dos webhooks e no XML das NFs.

**Regras de negócio**

**Evento na transação**
- O evento de domínio é gravado na mesma transação da operação que o gera.
- Se a gravação do evento falhar, a operação inteira é desfeita, e o usuário recebe "Não foi possível registrar a operação. Tente de novo.". Nenhum erro é ignorado.
- Vale para todas as operações que geram evento: ciclos, Ativos, cadastros e as histórias deste épico.

**Versão do ciclo**
- O ciclo ganha a versão (`versao`), que começa em 1 e aumenta 1 a cada alteração de dado ou de status.
- A tela e as rotas de alteração enviam a versão carregada. Se o ciclo mudou nesse meio-tempo, a alteração é recusada com "O ciclo foi alterado por {usuário} em {data e hora}. Recarregue antes de salvar.".
- O evento do ciclo leva a versão depois da alteração.
- O estado operacional do ciclo leva a versão do ciclo, no grupo Controle.

**Hora do evento:** o evento leva a data e a hora reais da operação. Quando a operação tem data efetiva, como a Data de Implantação, o evento leva as duas.

**Estado operacional do ciclo**

Esta história é dona da estrutura. A mesma estrutura vai nos eventos de ciclo, na resposta à Solicitação de Conciliação (ABI-04), no estado diário e na carga inicial (ABI-15).

| Grupo | Campos |
|---|---|
| Identificação | Identificador do ciclo na aplicação (`id`); código do ciclo (`ciclo_codigo`); ID do Ciclo no OE, quando veio na solicitação; código da unidade de negócio |
| Ativo | Identificador na aplicação; número de série; Part Number do Modelo; status do Ativo |
| Vínculos | Código do Projeto; número do Contrato e identificador na aplicação; número do Aditivo, quando o ciclo o tem (ABI-13; até a entrega dela, o campo vai vazio, e os cenários com Aditivo usam dado preparado no teste); o Contrato do ciclo é sempre o de origem; loja: Código de Terceiros e, quando o código está pendente (CLI-07), o código vazio e `codigoTerceirosPendente: true` **[proposta]**. Os demais dados desses cadastros vão no grupo Cadastros |
| Status | Status do ciclo; data e hora da última mudança de status |
| Datas e documentos | Data de início do ciclo (`data_inicio`); Data de Envio (`data_nf_saida`); NF de Envio (número, série e chave de acesso); Data de Implantação (`data_ativacao`); Data da Solicitação de Devolução e motivo; Data de Devolução; NF de devolução (número, série, data de emissão e chave de acesso); data e motivo do encerramento; data e motivo do cancelamento |
| Relacionamentos | Troca técnica, ciclo substituído e ciclo substituto (ABI-17); ciclo de origem, motivo da movimentação e Data de Saída da Localidade de Origem, quando existirem (ABI-08 e ABI-09) |
| Controle | Data e hora real da última alteração; versão do ciclo |
| Cadastros (`cadastros`) | Os dados de cada cadastro citado no ciclo, na lista abaixo |

O bloco `cadastros` serve para o middleware criar no OE o cadastro que falta lá (MID-03). Leva:
- Projeto: identificador na aplicação, código, nome, Data de Início e Data de Fim;
- Contrato e Aditivo: identificador na aplicação, número, tipo e, no Aditivo, o Contrato de origem (ABI-13);
- loja: identificador na aplicação, Código de Terceiros, Razão Social, Nome Fantasia, CNPJ e endereço (logradouro, número, complemento, bairro, cidade, UF e CEP), para o middleware criar a loja com as validações do cadastro do OE (RN-GCL-10 do OE);
- Modelo: identificador na aplicação, Part Number, nome, Fabricante e Tecnologia de Equipamento;
- Ativo: descrição.

**Loja com Código de Terceiros pendente** (D-005, Q-019 a): a loja convertida sem código (CLI-07) vai no estado com o Código de Terceiros vazio e `codigoTerceirosPendente: true` **[proposta]**, nos Vínculos e no bloco `cadastros`. O middleware não a procura nem a cria no OE, e o ciclo vai ao OE sem a loja (MID-03). A loja pendente não passa a Ativo (AJ-BI-01).

O XML das NFs não vai no estado. Vai só nos eventos que registram ou alteram a NF (ver "XML das NFs nos eventos").

**Conteúdo dos eventos de ciclo** (atualizado em 26/11/2026; contrato em `analise/integracao-OE.md`, 7.4.2):
- o `data` leva:
  - a operação: inclusão, mudança de status, alteração, troca técnica, desistência da troca técnica, etapas da Troca de Endereço, mudança de vínculo ou correção;
  - o status anterior, na mudança de status;
  - o estado operacional do ciclo, na estrutura acima;
- na troca técnica e na desistência dela (ABI-17), nas etapas da Troca de Endereço (ABI-08) e na Mudança de Contrato ou de Projeto (ABI-09), o `data` leva o estado dos dois ciclos;
- o bloco `cadastros` leva os dados da loja (Código de Terceiros, Razão Social, Nome Fantasia, CNPJ e endereço) e dos demais cadastros do ciclo, para o OE criar o cadastro que falta.

**Resposta de sucesso dos webhooks**
- Qualquer resposta 2xx do destino conta como entrega com sucesso.
- A resposta 409 continua contando como sucesso: indica evento já recebido pelo destino.

**XML das NFs nos eventos**
- O XML vai só nos eventos que registram ou alteram a NF:
  - a passagem a Devolvido;
  - a inclusão ou a troca do XML;
  - a correção da NF de envio ou de devolução.
- Os demais eventos levam só o número, a série, a data de emissão e a chave de acesso.

**Catálogo de eventos**
- Os tipos de evento de ciclo que estão no catálogo e nunca são emitidos saem dele: `ciclo.pendente_criado`, `ciclo.em_implantacao`, `ciclo.ativado`, `ciclo.devolvido`, `ciclo.devolucao_solicitada` e os `ciclo.nf_*`. A passagem de status continua em `ciclo.status_alterado`, com o status anterior e o novo.
- A regra vale só para os eventos de ciclo. Os eventos de cadastro do catálogo não mudam nesta história.
- Também saem, em 26/11/2026:
  - `ciclo.troca_tecnica_iniciada`, `ciclo.troca_tecnica_vinculada`, `ciclo.troca_tecnica_alterada` e `ciclo.troca_tecnica_removida`. Dão lugar ao `ciclo.troca_tecnica_registrada`, novo (ABI-17);
  - `ciclo.localidade_alterada`. A troca de loja em Pendente ou Em implantação sai em `ciclo.alterado`, com o estado operacional (AJ-BI-01).
- Entram os eventos do estado diário e da carga inicial (ABI-15): `base_instalada.estado_ciclos` e `base_instalada.carga_inicial`.
- A assinatura de webhook que usa um tipo retirado mostra o aviso "Tipo de evento retirado do catálogo".

**Critérios de aceite**

1. **Transação**
   - Dada uma passagem de status em que a gravação do evento falha, quando o usuário confirma, então o status do ciclo não muda, e o usuário recebe a mensagem de erro.
   - Dada uma passagem de status com sucesso, quando ela é desfeita por erro posterior na mesma transação, então nenhum evento fica gravado.
2. **Versão**
   - Dado um ciclo na versão 4, quando o usuário altera a observação, então o ciclo passa à versão 5, e o evento leva a versão 5.
   - Dados dois usuários com o ciclo aberto na versão 5, quando o primeiro grava e o segundo grava depois, então o segundo recebe a mensagem de ciclo alterado, e nada do segundo é gravado.
3. **Webhooks**
   - Dado o destino que responde 200, quando a entrega é feita, então ela fica como entregue, sem reenvio.
   - Dado o destino que responde 409, quando a entrega é feita, então ela fica como entregue.
4. **XML e catálogo**
   - Dada uma alteração da observação de um ciclo com NF de devolução, quando o evento é gravado, então ele não leva o XML.
   - Dada a passagem a Devolvido, quando o evento é gravado, então ele leva o XML da NF de devolução.
   - Dada a consulta do catálogo de eventos, quando o usuário abre o formulário de assinatura, então `ciclo.ativado` e `ciclo.pendente_criado` não aparecem, e `base_instalada.estado_ciclos` e `base_instalada.carga_inicial` aparecem.
5. **Conteúdo**
   - Dada a passagem de um ciclo de Em implantação a Ativo, quando o evento é gravado, então o `data` traz a operação "mudança de status", o status anterior Em implantação e o estado operacional do ciclo, com os dados da loja.
   - Dado um ciclo do Projeto P1, do Contrato CT1, da loja L1 e de um Ativo do Modelo M1, quando o evento do ciclo é gravado, então o bloco `cadastros` traz o nome e as datas do P1, o número e o tipo do CT1, os dados da L1, o nome, o Fabricante e a Tecnologia de Equipamento do M1 e a descrição do Ativo.
   - Dada a troca da loja de um ciclo Pendente, quando o evento é gravado, então ele é `ciclo.alterado`, com o estado operacional, e não `ciclo.localidade_alterada`.
   - Dado um ciclo Pendente de uma loja convertida sem Código de Terceiros (dado preparado no teste até a CLI-07), quando o evento é gravado, então o estado leva a loja com o código vazio e `codigoTerceirosPendente: true`, nos Vínculos e no bloco `cadastros`.

**Referência técnica (não copiar)**
- `recordEvent` grava fora da transação e devolve `null` no erro: `S/DomainEventService.ts:175-180`.
- Alterações sem conferência de versão: `BIS:1200` e `BIS:1416`.
- Sucesso só em 202 e 409: `S/WebhookRetryService.ts:15-17`.
- XML em todo evento: `S/EntitySnapshotService.ts:56-113`.
- Catálogo: `S/DomainEventCatalog.ts:286-482`. Nunca emitidos hoje, entre outros: `ciclo.pendente_criado` (`:286`) e `ciclo.em_implantacao` (`:334`).
- Bloco `cadastros`: nome e datas do Projeto (`FND:98` e `FND:101-102`); tipo do Contrato (`FND:121`); Fabricante, Tecnologia e nome do Modelo (`FND:249-252`); descrição do Ativo (`ativos.descricao`, obrigatória, `FND:278`).
- O `occurredAt` do envelope já é a hora da gravação. O `dispatchedAt` vai só no cabeçalho `x-bi-timestamp` (`S/WebhookDispatcherWorker.ts:233, 251`).

---

#### ABI-15 — Estado diário dos ciclos e carga inicial

*Origem: RN-BI-I01 (conciliação diária), RN-BI-I12 (carga inicial); Q-041, Q-047, Q-061 (b); ajustes 8 e 17; D-008 (Q-033) da Base Instalada · Desenvolver depois de: ABI-10 (painel de conferência) e ABI-14 (estado operacional e versão do ciclo)*

**História do usuário**
Como responsável pela integração, quero que a aplicação envie todo dia ao OE o estado dos ciclos e faça a carga inicial pela mesma rotina, para que o OE recupere o que os eventos não trouxeram e comece com a base completa.

**Descrição**
Entrega:
- a rotina diária de envio do estado dos ciclos;
- a carga inicial, com a verificação prévia dos dados;
- o histórico das execuções;
- a retirada das credenciais do script de importação.

**Regras de negócio**

**Permissões:** `integracoes` consultar, para o histórico; `integracoes` alterar, para "Executar agora" e para a carga inicial.

**Rotina diária**
- Roda no horário da configuração da integração (ABI-01), só com a integração habilitada, para cada empresa Ativa. A empresa Bloqueada, Inativa ou Encerrada fica fora da rotina (D-008, Q-033).
- Envia o estado operacional (ABI-14) destes ciclos:
  - todos os que não estão Encerrados nem Cancelados;
  - os que mudaram desde o início da última execução Concluída sem falhas, em qualquer status;
  - os dos lotes com falha de entrega das execuções seguintes a ela, em qualquer status.
- O envio é feito pelo evento `base_instalada.estado_ciclos`, em lotes de até 500 ciclos. Cada lote leva:
  - o identificador da execução;
  - o número do lote e o total de lotes;
  - a data e a hora de referência.
- O identificador da execução e o número do lote formam a chave de idempotência.
- O reenvio de um lote com falha usa o mesmo evento, com a mesma chave. Não é gerado evento novo para o lote.
- Só há uma execução por vez em cada empresa. Uma segunda é recusada com "Já há execução em andamento".

**Histórico das execuções**
- Fica em Configurações > Integração com o OE > Estado diário.
- Cada execução mostra:
  - tipo: Diária, Manual ou Carga inicial;
  - início e fim;
  - situação: Em andamento, Concluída, Concluída com falhas ou Falhou;
  - ciclos enviados;
  - lotes e lotes com falha de entrega;
  - usuário, na execução manual.
- "Executar agora" roda a rotina fora do horário.

**Carga inicial**
1. O usuário escolhe "Carga inicial" e informa "Ciclos encerrados desde", que é uma data.
2. Antes do envio, a aplicação mostra a verificação dos dados:
   - para cada verificação do painel "Conferência para o OE" (ABI-10 e ABI-13), o número de ciclos;
   - a lista em CSV.
3. O usuário confirma o envio, mesmo com pendências, ou cancela para corrigir antes.
4. A carga envia o estado operacional:
   - de todos os ciclos que não estão Encerrados nem Cancelados;
   - dos Encerrados e Cancelados cuja data do encerramento, do cancelamento ou da devolução é igual ou posterior à data informada.
5. O envio é pelo evento `base_instalada.carga_inicial`, com os mesmos lotes e a mesma idempotência da rotina diária.
6. A carga pode ser repetida. Ela não gera Solicitação de Conciliação nem muda a origem das alterações no OE (RN-BI-I12).
7. Como a rotina diária, a carga inicial roda só para as empresas Ativas (D-008, Q-033).

**Script de importação**
- As credenciais do banco saem do código do script `import_base_instalada.js` e passam a vir de variáveis de ambiente.
- O script continua para uso interno da aplicação e não é o caminho da carga inicial do OE.

**Fluxo funcional**
1. No horário configurado, a rotina monta os lotes e os envia.
2. O histórico registra a execução.
3. Na primeira habilitação da integração, o responsável faz a carga inicial: confere a verificação e confirma o envio.

**Critérios de aceite**

1. **Rotina diária**
   - Dada a integração habilitada, com 1.200 ciclos não finais e 30 Encerrados ontem, quando a rotina roda, então envia 1.230 ciclos em 3 lotes, e o histórico registra a execução Concluída.
   - Dada a integração desabilitada, quando chega o horário, então a rotina não roda.
   - Dada uma execução em andamento, quando o usuário usa "Executar agora", então a aplicação recusa com "Já há execução em andamento".
   - Dado o mesmo lote reenviado depois de uma falha, quando o OE o recebe, então ele leva o mesmo identificador da execução e o mesmo número de lote, no mesmo evento.
   - Dadas a empresa T1 Ativa e a empresa T2 Bloqueada, ambas com ciclos não finais, quando a rotina roda, então envia só os ciclos da T1.
   - Dada a empresa T2 Inativa, quando a rotina roda, então nenhum ciclo da T2 é enviado.
   - Dada a execução de ontem Concluída com falhas, com o lote 2 falho e um ciclo Encerrado nele, quando a rotina de hoje roda, então a base é o início da última execução Concluída sem falhas, e o ciclo Encerrado do lote 2 é enviado de novo.
2. **Carga inicial**
   - Dados 50 ciclos Ativos sem Data de Implantação, quando o usuário abre a carga inicial, então a verificação mostra "Data de Implantação ausente: 50", com a lista em CSV.
   - Dada a data "Ciclos encerrados desde" de 01/01/2026, quando a carga é enviada, então vão os ciclos não finais e os finais com data de encerramento, de cancelamento ou de devolução a partir de 01/01/2026.
   - Dadas a empresa T1 Ativa e a empresa T2 Encerrada, quando a carga inicial é enviada, então vão só os ciclos da T1.
   - Dado um usuário sem `integracoes` alterar, quando ele tenta a carga inicial, então a aplicação nega.
3. **Script**
   - Dado o script de importação, quando ele roda sem as variáveis de ambiente do banco, então para com a mensagem de configuração ausente, sem usar credencial escrita no código.

**Referência técnica (não copiar)**
- Hoje só roda o worker de webhooks (`backend/src/index.ts:42`). Não há rotina agendada.
- Credenciais no script: `backend/scripts/import_base_instalada.js:24-41`.

---

#### ABI-16 — Pendências de integração da aplicação

*Origem: RN-BI-I01, RN-BI-I03 (falha técnica separada da recusa); ajuste 16 · Desenvolver depois de: ABI-01 (solicitações recusadas no recebimento) e ABI-14*

**História do usuário**
Como responsável pela integração, quero ver num só lugar o que não chegou ao OE e o que a aplicação não conseguiu processar, para tratar cada falha antes que ela vire divergência entre os sistemas.

**Descrição**
Entrega a tela "Pendências de integração", com quatro abas, os contadores e o registro de ciência.

**Regras de negócio**

**Acesso**
- A tela fica no menu Integrações.
- Cada aba aparece conforme a permissão que já existe:

| Aba | Conteúdo | Permissão | Ações |
|---|---|---|---|
| Entregas com falha | Entregas de webhook em falha ou esgotadas, com o evento, o ciclo, as tentativas, o último erro e as datas | `webhook_events` consultar; para as ações, alterar | Reenviar; Cancelar; Registrar ciência |
| Eventos com erro | Eventos de domínio com erro ou ignorados, com o tipo, o agregado, a mensagem e a data | `eventos_dominio` consultar; para a ciência, `webhook_events` alterar | Registrar ciência |
| Importações com erro | Itens da importação do escopo contratado com erro, com a importação, o item e a mensagem | `integracoes` consultar | Abrir a importação para reparar |
| Solicitações do OE recusadas no recebimento | Recusas da ABI-01, com o Nº, a versão, o motivo e a data | `integracoes` consultar; para a ciência, alterar | Registrar ciência |

**Registro de ciência**
- A observação é obrigatória. A aplicação registra o usuário, a data e a hora.
- O item com ciência sai da lista padrão e continua visível pelo filtro "Com ciência".
- A ciência não reenvia nem apaga nada.

**Contadores e painel**
- No topo da tela ficam o número de itens sem ciência por aba e o resumo da integração:
  - integração habilitada ou não;
  - última execução do estado diário e a situação dela, quando a ABI-15 estiver entregue;
  - solicitações do OE atrasadas (ABI-02).
- O item de menu mostra o total de itens sem ciência.

**Filtros:** período, tipo de evento, Projeto, ciclo, Ativo e "Com ciência".

**Abrangência [proposta]**
- As abas seguem a abrangência do usuário (AJ-USR-02), e não o Projeto ativo (exceção da CTX-03).
- O item ligado a um ciclo ou a uma solicitação aparece quando o Projeto dele está na abrangência.
- O item sem Projeto na aplicação aparece só para o administrador global e para quem tem a abrangência "Todos os Projetos da empresa", como na ABI-02.
- O filtro de Projeto começa no Projeto ativo, quando houver, e o usuário pode trocá-lo ou limpá-lo.

**Critérios de aceite**

1. **Entregas**
   - Dada uma entrega de `conciliacao.confirmada` esgotada, quando o responsável abre a aba, então vê a entrega, com o ciclo, as tentativas e o último erro.
   - Dada a mesma entrega, quando o responsável usa Reenviar, então a entrega volta à fila de envio.
   - Dado um usuário sem `webhook_events` consultar, quando ele abre a tela, então a aba Entregas com falha não aparece.
2. **Ciência**
   - Dado um evento com erro, quando o responsável registra a ciência sem observação, então a aplicação recusa.
   - Dado o mesmo evento, quando ele registra com observação, então o item sai da lista padrão e aparece no filtro "Com ciência", com o usuário e a data.
3. **Solicitações e importações**
   - Dada uma solicitação do OE recusada no recebimento por estrutura inválida, quando o responsável abre a aba, então vê o Nº, a versão e o motivo.
   - Dado um item de importação com erro, quando o responsável o abre, então vai para a importação, com a opção de reparar.
4. **Contadores**
   - Dados 3 itens sem ciência em Entregas com falha e 2 em Eventos com erro, quando o responsável abre a tela, então os contadores mostram 3 e 2, e o menu mostra 5.
5. **Abrangência**
   - Dados um usuário com P1 e P2 na abrangência, o Projeto ativo P1 e uma entrega com falha de um ciclo de cada Projeto, quando ele abre a aba Entregas com falha, então o filtro de Projeto vem com P1; quando ele limpa o filtro, então vê as duas entregas.
   - Dado um usuário com "Projetos selecionados" P1, quando ele abre a aba Entregas com falha, então não vê a entrega do ciclo do P2.
   - Dada uma solicitação do OE recusada no recebimento por estrutura inválida, sem Projeto na aplicação, quando o usuário com "Projetos selecionados" P1 abre a aba, então não a vê, e o administrador global a vê.

**Referência técnica (não copiar)**
- Entregas: `webhook_deliveries` (`backend/src/database/migrations/20260616220000_create_webhook_deliveries.ts`); reenvio e cancelamento já existem: `POST /v1/webhooks/deliveries/:id/retry` e `/cancel`.
- Eventos: `domain_events.status` com RECORDED, PROCESSED, IGNORED e ERROR (`backend/src/database/migrations/20260605000000_create_domain_events.ts:49`).
- Importação: `escopo_contratado_itens.status` e `error_message` (`backend/src/database/migrations/20260615000000_create_integration_tables.ts:67-69`); reparo: `POST /v1/integracoes/importacoes/:id/reparar`.

---

### Mapa de cobertura — ajustes → histórias

| Ajuste em integracao-BI-ajustes-aplicacao.md | História |
|---|---|
| 1. Solicitações de Conciliação, fila, análise e resposta | ABI-01 a ABI-06 |
| 2. Troca de Endereço e mudança de vínculo por ciclo novo, com coexistência | ABI-07, ABI-08, ABI-09 |
| 3. Código de Terceiros | CLI-01, CLI-02 e CLI-07 (substituem a ABI-11) |
| 4. Tamanhos dos códigos e nomes | ABI-12 |
| 5. Aditivo → Contrato pai; ciclo no Contrato de origem | ABI-13 |
| 6. Data de Início do Projeto | ABI-12 |
| 7. Evento na transação | ABI-14 |
| 8. Estado diário e carga inicial | ABI-15 |
| 9. Transições iguais às do OE | ABI-07 |
| 10. Encerramento e cancelamento por um só caminho | ABI-07 |
| 11. Data real de instalação | ABI-10 |
| 12. Contrato e número de série em Ativo; validação na troca de loja | ABI-10, ABI-09, AJ-BI-01 |
| 13. Versão do ciclo | ABI-14 |
| 14. Status do Ativo: Ativo e Baixado, com conversão | ABI-12 |
| 15. Catálogo, sucesso em 2xx, XML | ABI-14 |
| 16. Pendências da própria aplicação | ABI-16 |
| 17. Credenciais do script | ABI-15 |

**Decisões do workspace da Base Instalada (26/11/2026) → histórias**

| Decisão | História |
|---|---|
| D-001 e D-003: loja = Cliente, Vínculo de Cliente, nomes de menu e tela | EP-CLI (CLI-01 a CLI-07, AJ-BI-01, AJ-PRJ-01, AJ-CTR-01, AJ-API-01) e os ajustes de "localidade" → "loja" nas ABI-01 a ABI-10 |
| D-004 (Q-004): troca técnica numa só operação | ABI-17 |
| D-004 (Q-006): Ativo só com Ativo e Baixado | ABI-12 |
| D-004 (Q-009): ciclo no Contrato de origem, com Aditivo opcional | ABI-13 |
| Vínculo de Cliente vencido na conferência para o OE | ABI-10 |
| Dados da loja e bloco `cadastros` no estado do ciclo | ABI-14 (antes, na ABI-04) |
| D-005 (Q-018 a, b e e): vínculo conferido só nas operações que o exigem, na data efetiva; ciclo Inativo convertido em Encerrado | ABI-03, ABI-07 (e AJ-BI-01, no EP-CLI) |
| D-005 (Q-019 a): loja com Código de Terceiros pendente fora da integração | ABI-14 (e MID-03) |
| D-005 (Q-021): exceção em Projeto Bloqueado ou Inativo, destino da Troca de Endereço, desistência da troca técnica e reversão da baixa | ABI-07, ABI-08, ABI-09, ABI-12, ABI-17 |
| D-005 (Q-022): conflito de versão e conciliação | ABI-01, ABI-02, ABI-04 (e MID-04 a MID-06) |

---

## Épico 6 — Middleware da integração Base Instalada ↔ Novo OE (componente separado)

*Arquivo de trabalho: [MID-middleware-BI-OE.md](MID-middleware-BI-OE.md)*

### Notas do épico

- **Data:** 26/11/2026. Atualizada em 26/11/2026 pela revisão e pela D-005 ([registro das correções](../revisao/2026-11-26-correcoes.md), lote 3 e "D-005 — lote B").
- **Sistema:** o middleware da integração, componente novo, separado da aplicação de Base Instalada (BI) e do Novo OE (OE). O projeto do Jira em que estas histórias serão cadastradas ainda não foi definido.
- **Base:**
  - o mapeamento e as APIs em [../integracao-OE.md](../integracao-OE.md), seções 3 a 8;
  - as regras de integração do OE, RN-BI-I00 a RN-BI-I14, e as regras gerais RN-INT-01 a RN-INT-09;
  - as histórias da BI: [ABI-integracao-OE.md](ABI-integracao-OE.md) e [EP-CLI-clientes.md](EP-CLI-clientes.md);
  - a decisão D-005 ([decisoes.md](../decisoes.md)): Q-019 (a), loja com Código de Terceiros pendente, e Q-022, conflito de versão.
- **Situação:** nenhuma história deste arquivo está no Jira.
- **Inventário:** 6 histórias, MID-01 a MID-06.
- **Formato:** só histórias, no template do Jira: História do usuário, Descrição, Regras de negócio, Fluxo funcional e Critérios de aceite. A "Referência técnica (não copiar)" pode virar comentário.
- **Identificadores:** MID-01 a MID-06 são **provisórios**.
- **Rótulos:**
  - `integracao-oe` e `middleware` em todas;
  - o do subépico: `mid-1` ou `mid-2`;
  - o da frente: `frente-1` ou `frente-2`.
- **Dependências externas:**
  - **BI:** a rota de entrada das solicitações (ABI-01), a rota de confirmação das entregas (ABI-04) **[proposta]**, as rotas de consulta da solicitação e de resultado da conciliação (ABI-04) **[proposta]**, os eventos com o estado operacional e o bloco `cadastros` (ABI-14, dona da estrutura) e o estado diário e a carga inicial (ABI-15);
  - **OE:** as rotas de base instalada, inclusive as de consulta da solicitação e de conciliação, o envio das solicitações, a API de Contratos, a conta de integração e os ajustes das APIs de Ativos, de vínculo e de referência externa ([../integracao-OE.md](../integracao-OE.md), seção 10). As APIs de Projetos, Clientes e Ativos (seção 7 do OE) e as de vínculo e catálogo (Épico 14 do OE) já estão especificadas lá;
  - até cada uma existir, os testes usam destino simulado com o contrato da seção 7 do mapeamento.
- **Perguntas abertas:** nenhuma. A Q-017 (c) foi decidida na D-011 (30/11/2026): a tela do middleware tem login próprio, com usuários locais (MID-07).
- **Q-022:** decidida na D-005 (26/11/2026). A regra do conflito de versão está nas MID-04 a MID-06.

### Épico — texto para o Jira

**Nome:** Middleware da integração Base Instalada ↔ Novo OE

**Objetivo:** levar as mensagens entre a aplicação de Base Instalada e o Novo OE, nos dois sentidos, sem perder nem duplicar nada, com os cadastros que faltam criados no OE antes do ciclo e com toda falha visível e tratável.

**Escopo**
- **MID.1 — Entrada, configuração e acompanhamento:**
  - entradas assinadas e fila;
  - configuração e segredos;
  - pendências, reenvio, registro das trocas e alertas;
  - usuários locais e acesso à tela.
- **MID.2 — Entregas:**
  - cadastros no OE;
  - eventos, respostas, estado diário e carga inicial no OE;
  - confirmação à BI da entrega das respostas ao OE;
  - conflito de versão das solicitações, com a conciliação;
  - solicitações na BI.

**Fora do escopo**
- Regras de negócio dos sistemas. O middleware não decide solicitação nem valida regra de ciclo.
- Criação de cadastro na BI: é da própria BI, na confirmação da solicitação (ABI-04; D-010).
- Integração com o ERP: fora desta fase (D-010, Q-016).

**Critério de conclusão**
- Uma mensagem de cada tipo da seção 6 do mapeamento sai de um sistema e chega ao outro, com o mesmo resultado na repetição.
- Uma falha em cada trecho aparece nas pendências e pode ser reenviada.

---

### Como ler

- **"Desenvolver depois de"** indica só a ordem de desenvolvimento entre estas histórias.
- **Sem pendências no texto do Jira:** cada história traz só o que está decidido e funciona sozinha. As escolhas marcadas **[proposta]** vêm do mapeamento e vão ao Jira só depois da sua conferência (lista no topo).
- **"(destino simulado no teste)":** cenário que usa a rota da BI ou do OE ainda não entregue, simulada com o contrato do mapeamento.
- **Termos:**
  - **Mensagem:** uma chamada recebida ou enviada pelo middleware;
  - **Fila:** onde a mensagem fica gravada até a entrega;
  - **Pendência:** mensagem com falha que esgotou as tentativas ou que não pode ser entregue sem ação humana.

#### Permissões (tela de acompanhamento do middleware) [proposta]

| Perfil | Pode |
|---|---|
| Consulta da integração | Ver o registro das trocas, a fila e as pendências |
| Operação da integração | O mesmo, mais reenviar e descartar pendências, com justificativa |
| Administração da integração | O mesmo, mais alterar a configuração, trocar os segredos e manter os usuários locais (MID-07) |

**Acesso à tela** (D-011): a tela tem login próprio, com usuários locais cadastrados à mão. O administrador da integração tem o perfil completo (Administração da integração) e cria os demais usuários, cada um com um perfil: Consulta da integração, para consulta, ou Operação da integração, para os usuários da integração (MID-07). O login da Base Instalada e o do OE não dão acesso à tela.

---

### Subépicos e frentes de trabalho

| Subépico | Histórias | Frente |
|---|---|---|
| MID.1 — Entrada, configuração e acompanhamento | MID-07, MID-01, MID-02, MID-06 | Frente 1 |
| MID.2 — Entregas | MID-03, MID-04, MID-05 | Frente 2 |

**Ordem sugerida:**
- **Frente 1:** MID-07 → MID-01 → MID-02 → MID-06.
- **Frente 2:** MID-03 → MID-04 → MID-05.

**Onde uma frente espera a outra:**
- As entregas da Frente 2 leem a fila da MID-02. A MID-02 é a segunda da Frente 1, e a Frente 2 começa pela MID-03, que pode ser feita com mensagem de teste.
- As entregas gravam falhas nas pendências da MID-06. Até ela ser entregue, a falha fica só no registro da MID-02.

**Donos dos componentes comuns:**
- **MID-02:** a fila e o registro das trocas;
- **MID-03:** a garantia dos cadastros no OE, usada pela MID-04;
- **MID-06:** as pendências e o reenvio.

---

### Subépico MID.1 — Entrada, configuração e acompanhamento

#### MID-07 — Usuários locais e acesso à tela do middleware

*Origem: D-011 (Q-017 c); mapeamento, seção 8 · Desenvolver depois de: —*

**História do usuário**
Como administrador da integração, quero manter os usuários da tela do middleware, cada um com um perfil, para que só pessoas autorizadas acompanhem as trocas, operem as pendências ou alterem a configuração.

**Descrição**
Entrega:
- o login próprio da tela do middleware, com usuário e senha locais;
- o administrador inicial, com o perfil Administração da integração;
- o cadastro manual dos usuários locais pelo administrador, com um perfil cada;
- a conferência do perfil em todas as rotas da tela;
- o registro do usuário nas ações e na auditoria.

Não entrega autenticação AD, solicitação de cadastro nem entrada com o login da Base Instalada ou do OE.

**Regras de negócio**

**Cadastro próprio** (D-011)
- O middleware tem um cadastro de usuários só dele, independente da Base Instalada e do OE. O login da Base Instalada e o do OE não dão acesso à tela.
- Os usuários são locais, com login e senha, criados à mão pelo administrador. Não há AD nem solicitação de cadastro.
- As entradas da Base Instalada e do OE não usam usuário: continuam com a chave de acesso e a assinatura (MID-02).

**Perfis** (seção Permissões)
- Cada usuário tem um perfil:
  - **Administração da integração:** o perfil completo, inclusive a manutenção de usuários;
  - **Operação da integração:** para os usuários da integração, que reenviam e descartam pendências **[proposta]**;
  - **Consulta da integração:** só consulta.
- Só a Administração da integração mantém usuários.

**Administrador inicial**
- A instalação cria um usuário com o perfil Administração da integração. A senha inicial vem da configuração do ambiente e precisa ser trocada no primeiro acesso **[proposta]**.
- Sempre há ao menos um usuário Ativo com a Administração da integração. O último não pode ser inativado nem perder o perfil: "Precisa haver ao menos um usuário ativo com o perfil Administração da integração." **[proposta]**

**Usuário local**

| Campo | Regra |
|---|---|
| Login | Obrigatório e único no middleware. Não muda depois da criação **[proposta]**. Mensagem: "Já existe usuário com este login." |
| Nome | Obrigatório |
| Perfil | Obrigatório. Um dos três perfis |
| Situação | Ativo ou Inativo. Não há exclusão: o usuário é inativado **[proposta]** |

- **Senha:**
  - o administrador define uma senha temporária na criação e na redefinição, e o usuário a troca no primeiro acesso;
  - a política de senha (tamanho e composição) e o bloqueio por tentativas são os mesmos da Base Instalada **[proposta]**;
  - a senha é guardada só como hash.
- **Falha no login:** a mensagem é sempre "Usuário ou senha inválidos.", para login inexistente, senha errada e usuário Inativo ou bloqueado **[proposta]**.

**Autorização e auditoria**
- Toda rota da tela confere o perfil no servidor. Sem o perfil, a resposta é `403`, e a negação é registrada.
- São registrados, com o usuário, a data e a hora:
  - a entrada, a saída e a falha de entrada;
  - a criação, a alteração e a inativação de usuário;
  - a troca de perfil e a redefinição de senha.

  A senha nunca é registrada.
- As ações da MID-01 (configuração e segredos) e da MID-06 (reenvio e descarte) registram o login do usuário local que as fez.

**Fluxo funcional**
1. O administrador entra com o usuário inicial e troca a senha.
2. Cadastra os usuários locais, cada um com o perfil.
3. Cada usuário entra com o próprio login, troca a senha temporária e vê só o que o perfil permite.

**Critérios de aceite**
- Dado o middleware recém-instalado, quando o administrador entra com a senha inicial, então precisa trocá-la antes de usar a tela.
- Dado o administrador, quando cadastra o usuário "consulta01" com o perfil Consulta da integração, então o usuário é criado Ativo e, no primeiro acesso, troca a senha temporária.
- Dado o login "consulta01" já cadastrado, quando o administrador cadastra outro com o mesmo login, então o middleware recusa com "Já existe usuário com este login.".
- Dada a senha errada, quando o usuário tenta entrar, então vê "Usuário ou senha inválidos.", e a tentativa é registrada.
- Dado o usuário "consulta01" Inativo, quando ele tenta entrar com a senha certa, então vê a mesma mensagem.
- Dado um usuário da Base Instalada sem cadastro no middleware, quando ele tenta entrar na tela do middleware, então vê a mesma mensagem.
- Dado um usuário com Consulta da integração, quando ele tenta reenviar uma pendência pela rota (dado preparado no teste até a MID-06), então recebe `403`, e a negação é registrada.
- Dado um usuário com Operação da integração, quando ele reenvia uma pendência (dado preparado no teste até a MID-06), então o reenvio acontece, e o registro mostra o login dele.
- Dado um usuário com Operação da integração, quando ele tenta alterar a configuração ou cadastrar usuário, então recebe `403`.
- Dado um só usuário Ativo com Administração da integração, quando ele tenta se inativar ou trocar o próprio perfil, então o middleware recusa com "Precisa haver ao menos um usuário ativo com o perfil Administração da integração.".
- Dada a troca do perfil de "consulta01" para Operação da integração, quando a auditoria é consultada, então mostra quem trocou, quando, o perfil anterior e o novo.

**Referência técnica (não copiar)**
- O middleware é um componente separado (mapeamento, seção 8). O cadastro de usuários fica na base própria dele.
- Para o hash da senha, serve de referência o algoritmo da Base Instalada (`bcrypt`, `aplicacao/backend/package.json:37`) **[proposta]**.

---

#### MID-01 — Configuração e segredos

*Origem: RN-BI-I00, RN-INT-09; mapeamento 7.2 e 8 · Desenvolver depois de: MID-07*

**História do usuário**
Como administrador da integração, quero configurar os endereços, as credenciais e a habilitação da integração em cada ambiente, com os segredos protegidos, para ligar e desligar a integração sem mexer em código.

**Descrição**
Entrega a configuração da integração por ambiente e a guarda protegida dos segredos.

**Regras de negócio**

| Item | Regra |
|---|---|
| Integração habilitada | Sim ou Não. Com Não, as entradas respondem `503`, com `Retry-After`, e nada é entregue **[proposta]**. As mensagens já na fila ficam paradas, sem perda. Os eventos da BI que esgotarem as tentativas do webhook voltam pelo estado diário (ABI-15) |
| Endereço do OE e credencial OAuth (id e segredo do cliente) | Obrigatórios com a integração habilitada. O token é obtido pelo fluxo client credentials e renovado antes de expirar |
| Endereço da rota de entrada da BI, chave de acesso e segredo de assinatura | Obrigatórios com a integração habilitada. São os gerados na aba "Integração com o OE" da BI (ABI-01) |
| Segredo da assinatura dos webhooks da BI | Para conferir `x-bi-signature` |
| Segredo da assinatura do OE | Para conferir `x-oe-signature` |
| Tentativas | 1 min, 5 min, 15 min, 1 h, 3 h e 6 h **[proposta]**; editável |
| Tamanho do lote | Até 500 ciclos (ABI-15) |
| Correspondência dos Tenants | O código da unidade de negócio é o código do Tenant. A lista mostra os códigos já vistos e se existem nos dois lados |

**Segredos:**
- guardados protegidos;
- mostrados só uma vez, na digitação;
- nunca registrados em log nem devolvidos pela tela;
- só podem ser trocados (RN-INT-09).

**Auditoria:** toda alteração da configuração é registrada, com o usuário local que a fez (MID-07) e quando, sem os segredos.

**Fluxo funcional**
1. O administrador informa a configuração e os segredos.
2. O middleware testa a conexão com o OE e com a BI.
3. O administrador habilita a integração.

**Critérios de aceite**
- Dada a integração desabilitada, quando chega um evento da BI, então a resposta é `503`, com `Retry-After`, e nada entra na fila.
- Dado o segredo do OAuth gravado, quando o administrador abre a configuração, então o campo aparece mascarado, e não há como lê-lo.
- Dado o teste de conexão com credencial errada, quando o administrador testa, então o middleware mostra a falha do OE, sem o segredo.
- Dada a troca do segredo da BI, quando a auditoria é consultada, então mostra quem trocou e quando, sem o valor.

**Referência técnica (não copiar)**
- O OE emite o token com conta de integração (TNOE-10): JWT RS256 de 5 a 60 minutos, `X-Tenant-Id` em cada chamada.
- Na BI, a geração da chave e do segredo está na ABI-01.
- O webhook da BI trata `403` como falha definitiva, sem nova tentativa, e repete o `5xx` (`aplicacao/backend/src/services/WebhookRetryService.ts:8-12` e `:29`). Por isso a entrada desligada responde `503`.

---

#### MID-02 — Entradas assinadas e fila de mensagens

*Origem: RN-BI-I01, RN-BI-I03, RN-INT-01, RN-INT-02, RN-INT-06; mapeamento 7.1 a 7.3 (rotas A e B) · Desenvolver depois de: MID-01*

**História do usuário**
Como middleware, quero receber as mensagens da BI e do OE, conferir de onde vêm e gravá-las antes de responder, para que nenhuma mensagem se perca nem seja processada duas vezes.

**Descrição**
Entrega as duas entradas, a conferência da assinatura e da estrutura, a fila e o registro das trocas.

**Regras de negócio**

**Entradas**
- `POST /v1/bi/eventos`, para os webhooks da BI.
- `POST /v1/oe/solicitacoes`, para as Solicitações de Conciliação do OE.

**Conferência, nesta ordem:**
1. Integração habilitada (MID-01).
2. Assinatura. Na entrada do OE, também o carimbo de tempo de até 5 minutos, que faz parte da assinatura. Na entrada da BI, o carimbo não é conferido, porque a BI assina só o corpo: a proteção contra repetição é a chave de idempotência **[proposta]**. Sem assinatura válida, `401`, nada é gravado, e a tentativa é registrada.
3. Estrutura: campos obrigatórios do envelope ou da solicitação e tipo conhecido. Sem isso, `400 ESTRUTURA_INVALIDA`, com a lista dos erros.

**Fila**
- A mensagem válida é gravada na fila antes da resposta `202`.
- A chave de idempotência é o `eventId` do corpo (BI) ou `numero:versao` (OE). O `x-bi-idempotency-key` da BI não serve de chave, porque hoje inclui o id da assinatura (`eventId_subscriptionId`). A mesma chave recebida de novo responde `202` com o mesmo identificador de rastreio e não entra outra vez.
- A fila guarda a mensagem, o tipo, o Tenant, o ciclo (quando há), a versão do ciclo, a correlação, a situação (Aguardando entrega, Entregue, Em nova tentativa, Pendente, Descartada) e as tentativas.

**Registro das trocas:** toda mensagem recebida ou enviada fica registrada com origem, destino, tipo, chave, correlação, data e hora, tentativas e resultado, sem segredos. O registro é consultável por ciclo, por solicitação, por correlação e por período.

**Formato de erro:** o da seção 7.5 do mapeamento.

**Fluxo funcional**
1. A BI ou o OE chama a entrada.
2. O middleware confere a assinatura e a estrutura.
3. Grava na fila e responde `202`.

**Critérios de aceite**
1. **Assinatura**
   - Dado um evento da BI com `x-bi-signature` errada, quando chega, então a resposta é `401`, e nada entra na fila.
   - Dada uma solicitação do OE com `x-oe-timestamp` de 6 minutos atrás, quando chega, então a resposta é `401`.
   - Dado um evento da BI já gravado, reenviado com assinatura válida e `x-bi-timestamp` de 6 minutos atrás, quando chega, então não é recusado pelo carimbo: a resposta é `202`, e a fila continua com um só registro.
2. **Estrutura**
   - Dado um evento sem `eventId`, quando chega, então a resposta é `400 ESTRUTURA_INVALIDA`, com o campo.
3. **Fila e idempotência**
   - Dado um evento válido, quando chega, então entra na fila como Aguardando entrega, e a resposta é `202`.
   - Dado o mesmo evento recebido duas vezes, quando a segunda chega, então a resposta é `202`, e a fila tem um só registro.
   - Dado o mesmo `eventId` recebido por duas assinaturas da BI, com `x-bi-idempotency-key` diferentes, quando o segundo chega, então a fila tem um só registro.
   - Dada a solicitação SC-100, versão 2, quando chega depois da versão 1, então as duas ficam na fila, cada uma com a sua chave.
4. **Registro**
   - Dada uma troca concluída, quando o operador consulta o registro pela correlação, então vê a entrada e a entrega, com as tentativas.

**Referência técnica (não copiar)**
- Assinatura da BI: HMAC-SHA256 só do corpo, formato `sha256=<hex>` (`aplicacao/backend/src/services/WebhookSignatureService.ts:6-9`); cabeçalhos em `WebhookHttpClientService.ts:11-54`. O `x-bi-timestamp` é a hora da tentativa e fica fora da assinatura (`WebhookDispatcherWorker.ts:233` e `:251`; `WebhookHttpClientService.ts:28-36`).
- `x-bi-idempotency-key` = `${eventId}_${subscriptionId}` (`WebhookDeliveryService.ts:17`).

---

#### MID-06 — Pendências, reenvio, descarte e alertas

*Origem: RN-INT-03, RN-INT-04; mapeamento 7.5, 7.6 e 8; D-005 (Q-022); D-008 (Q-033) · Desenvolver depois de: MID-02*

**História do usuário**
Como operador da integração, quero ver as mensagens que não conseguiram ser entregues, saber o motivo e reenviar ou descartar, para que nenhuma falha fique sem tratamento.

**Descrição**
Entrega as tentativas automáticas, as pendências, o reenvio, o descarte e os alertas.

**Regras de negócio**

**Tentativas automáticas**
- **5xx, tempo esgotado ou sem resposta:** nova tentativa nos intervalos da configuração, com a mesma chave de idempotência.
- **429:** espera o `Retry-After`.
- **400, 401, 403, 404 vindo da BI e 422:** sem nova tentativa automática; viram pendência na hora.
- **409 `SOLICITACAO_JA_DECIDIDA` da BI e 409 `VERSAO_SUBSTITUIDA` do OE:** a mensagem não é repetida e abre o conflito de versão (MID-04; D-005, Q-022). O conflito vira pendência quando a conciliação não atende, ou quando a versão vigente no OE não chega à BI até o fim das tentativas.
- **404 de cadastro no OE:** não é pendência na hora. O middleware cria o cadastro (MID-03) e repete; a pendência vem só se a criação falhar.
- **412 e 428 do OE:** uma nova leitura do registro e uma nova tentativa; depois, pendência.

**Pendência**
- A mensagem fica pendente quando esgota as tentativas ou recebe erro sem nova tentativa.
- A pendência mostra o motivo, a resposta do destino, as tentativas e a mensagem.
- **Conflito de versão:** a pendência mostra a solicitação, a versão decidida na BI, a versão vigente no OE, os estados dos dois lados e os campos que divergem. Reenviar tenta a conciliação de novo. A pendência sai da lista quando a conciliação atende.
- **Ordem por ciclo:** as mensagens seguintes do mesmo ciclo ficam Aguardando, atrás da pendente. As de outros ciclos seguem.
- **Empresa que não está Ativa na BI** (D-008, Q-033): a solicitação recusada pela rota de entrada da BI com `422 EMPRESA_NAO_ATIVA` vira pendência na hora, com o motivo "Empresa {situação} na Base Instalada", para reenvio depois da reativação da empresa na BI.

**Ações**
- **Reenviar:** com a mesma chave. Exige o perfil Operação.
- **Descartar:** com justificativa obrigatória. Exige o perfil Operação. A mensagem descartada libera as seguintes do mesmo ciclo. O descarte de um evento de ciclo avisa que o estado diário da BI vai corrigir o OE na próxima rotina.
- As ações ficam no registro das trocas, com quem e quando.

**Alertas**
- A pendência nova avisa por e-mail os endereços da configuração.
- A falha de credencial (401 ou 403) avisa na primeira ocorrência.

**Tela:**
- abas "Fila" e "Pendências";
- filtros por sistema de destino, tipo, Tenant, ciclo, solicitação, correlação, situação e período;
- detalhe com a mensagem e as tentativas.

**Fluxo funcional**
1. A entrega falha e o middleware tenta de novo.
2. Esgotadas as tentativas, a mensagem fica pendente e o alerta sai.
3. O operador corrige a causa, quando for o caso, e reenvia ou descarta.

**Critérios de aceite**
1. **Tentativas**
   - Dado o OE respondendo 503 (destino simulado no teste), quando o middleware entrega, então tenta de novo nos intervalos da configuração, com a mesma chave.
   - Dado o OE respondendo 422, quando o middleware entrega, então a mensagem fica pendente na hora.
   - Dada a BI respondendo `404 EMPRESA_NAO_ENCONTRADA` a uma solicitação, quando o middleware entrega, então a mensagem fica pendente na hora, sem nova tentativa.
   - Dada a BI respondendo `422 EMPRESA_NAO_ATIVA` a uma solicitação do Tenant T1, com o motivo "Empresa Inativa na Base Instalada", quando o middleware entrega, então a mensagem fica pendente na hora, com o motivo, sem nova tentativa.
   - Dado o OE respondendo `409 VERSAO_SUBSTITUIDA` à resposta da versão 2 de uma solicitação, quando o middleware entrega, então a mensagem não é repetida, e o conflito de versão é aberto, sem pendência enquanto a conciliação não termina.
   - Dado um conflito de versão cuja conciliação não atende, quando o resultado é enviado aos dois lados, então o conflito aparece nas pendências, com os campos que divergem.
   - Dado o mesmo conflito, depois da regularização, quando o operador usa Reenviar e a conciliação atende, então a pendência sai da lista.
2. **Ordem por ciclo**
   - Dadas as versões 5 e 6 do ciclo C1 e a 5 pendente, quando a 6 chega, então fica Aguardando. Uma mensagem do ciclo C2 é entregue normalmente.
3. **Ações**
   - Dada uma pendência, quando o operador descarta sem justificativa, então a ação é recusada.
   - Dada uma pendência corrigida, quando o operador reenvia e o destino responde 202, então a pendência sai da lista, e as mensagens seguintes do ciclo são entregues.
   - Dada a pendência de uma solicitação recusada com "Empresa Bloqueada na Base Instalada", quando a empresa é reativada na BI e o operador reenvia, então a BI responde 201, e a pendência sai da lista.
4. **Alertas**
   - Dada uma pendência nova, quando ela é criada, então sai o e-mail de alerta, sem conteúdo de segredo.

---

### Subépico MID.2 — Entregas

#### MID-03 — Cadastros no OE antes do ciclo

*Origem: RN-BI-I07; mapeamento seção 3; D-005 (Q-019 a) · Desenvolver depois de: MID-01 (com mensagem de teste até a MID-02)*

**História do usuário**
Como middleware, quero garantir no OE os cadastros de que um ciclo da BI depende, na ordem certa, para que o OE receba o ciclo com Projeto, Contrato, loja e Ativo correspondentes.

**Descrição**
Entrega a garantia dos cadastros no OE, a partir do bloco `cadastros` do estado operacional do ciclo (ABI-14).

**Regras de negócio**

**Ordem:**
1. Projeto
2. Contrato
3. Aditivo
4. Cliente (loja)
5. Vínculo da loja com o Projeto
6. Fabricante
7. Tecnologia de Equipamento
8. Modelo
9. Ativo

**Cada cadastro**
1. O middleware procura no OE pela referência externa (o id da BI) e, se não acha, pela chave da seção 3 do mapeamento.
2. Achou: usa o cadastro do OE e não o altera.
3. Não achou: cria pela API do OE, com os dados do bloco `cadastros` do estado do ciclo e a referência externa = id da BI, que vem no mesmo bloco. A criação usa a `Idempotency-Key` `cadastro:{tipo}:{id na BI}`.

**Dados do bloco `cadastros` (ABI-14):**
- Projeto: id, código, nome, Data de Início e Data de Fim;
- Contrato e Aditivo: id, número, tipo e, no Aditivo, o Contrato de origem;
- loja: id, Código de Terceiros, Razão Social, Nome Fantasia, CNPJ e endereço;
- Modelo: id, Part Number, Código do Produto (`codigoProduto`, AJ-ABI-01), nome, Fabricante e Tecnologia de Equipamento;
- Ativo: descrição. Os demais dados do Ativo (id, número de série, Part Number) vêm do grupo Ativo do estado.
4. **Vínculo:** só se a loja não tem vínculo vigente com o Projeto no OE. É criado no nível do Projeto, com a vigência do Projeto. A associação ao Contrato fica para o usuário do OE (RN-BI-I07).
5. **Não cria:**
   - Tecnologia de Cobrança;
   - cadastro com correspondência ambígua. A mensagem fica pendente com o motivo "Correspondência ambígua no OE: {cadastro} {chave}".
6. **Loja com Código de Terceiros pendente** (D-005, Q-019 a): a loja que chega com o código vazio e `codigoTerceirosPendente: true` **[proposta]** não é procurada nem criada no OE, e o vínculo dela também não. Isso não é falha: os demais cadastros seguem a ordem, e o ciclo é entregue sem a loja (MID-04). O OE aceita o ciclo sem loja antes de Ativo, e a BI não deixa a loja sem código passar a Ativo (AJ-BI-01).

**Falha:** se um cadastro não puder ser criado (422 do OE), nada depois dele é feito. A mensagem do ciclo fica pendente com o motivo e o erro do OE (MID-06).

**Fluxo funcional**
1. A entrega de uma mensagem de ciclo (MID-04) pede a garantia dos cadastros.
2. O middleware percorre a ordem, procura e cria o que falta.
3. Libera a entrega do ciclo.

**Critérios de aceite** (destino simulado no teste até as rotas do OE)
- Dado um ciclo da loja "000244/04", que não existe no OE, quando a garantia roda, então o middleware cria a loja com a Razão Social, o CNPJ e o endereço do bloco `cadastros`, a referência externa = id do Cliente na BI, e o vínculo da loja com o Projeto, com a vigência do Projeto.
- Dado um ciclo do Projeto PRJ01, que não existe no OE, quando a garantia roda, então o middleware cria o Projeto com o código, o nome e a Data de Início do bloco `cadastros`, sem inventar valor.
- Dado o Projeto PRJ01 já no OE, encontrado pelo código, quando a garantia roda, então o middleware usa o PRJ01, sem alterar.
- Dado um ciclo cujo Modelo, de Part Number "PN-001" e Código do Produto "PRD-10", não existe no OE, quando a garantia roda, então o middleware cria o Modelo com o Código do Produto "PRD-10" (dado preparado no teste até a AJ-ABI-01).
- Dado um Modelo cujo Fabricante falha no OE com 422, quando a garantia roda, então nem o Modelo nem o Ativo são criados, e a mensagem fica pendente com o erro.
- Dada a mesma garantia repetida, quando roda de novo, então nenhum cadastro é duplicado.
- Dado um ciclo Pendente cuja loja vem com `codigoTerceirosPendente: true`, quando a garantia roda, então o middleware não procura nem cria a loja nem o vínculo, garante os demais cadastros, e o ciclo segue para a entrega sem a loja, sem pendência.

**Referência técnica (não copiar)**
- APIs do OE: seção 7 (Projetos, Clientes, Ativos) e Épico 14 (vínculo e catálogo). A API de Contratos falta no OE (mapeamento, seção 10).
- A API de Ativos do OE exige a Tecnologia de Cobrança, e a procura pela referência externa, a vigência informada no vínculo e a origem do cadastro criado pela BI ainda não existem no OE (mapeamento, seção 10, itens 7 a 10).

---

#### MID-04 — Entrega ao OE: eventos de ciclo, respostas, estado diário e carga inicial

*Origem: RN-BI-I01, RN-BI-I04, RN-BI-I06, RN-BI-I12; mapeamento 6, 7.3 (rotas C e D) e 7.5; D-005 (Q-022) · Desenvolver depois de: MID-03*

**História do usuário**
Como middleware, quero entregar ao OE as mensagens da BI na ordem de cada ciclo, convertidas para o formato do OE, para que o OE tenha o mesmo estado operacional da BI.

**Descrição**
Entrega a conversão e a entrega ao OE dos eventos de ciclo, das respostas às solicitações, do estado diário e da carga inicial, a confirmação à BI da entrega das respostas e o conflito de versão das solicitações, com a conciliação.

**Regras de negócio**

| Mensagem da BI | Rota do OE |
|---|---|
| Evento de ciclo (`ciclo.*`) | `POST /api/v1/base-instalada/eventos` |
| `conciliacao.confirmada`, `.recusada`, `.reanalise`, `.correcao_solicitada` | `POST /api/v1/base-instalada/solicitacoes/{numero}/versoes/{versao}/respostas` |
| `base_instalada.estado_ciclos` e `base_instalada.carga_inicial` | `POST /api/v1/base-instalada/estados` |
| `conciliacao.regularizada` **[proposta]** | Não vai ao OE. Pede nova conciliação do conflito de versão da solicitação (ver "Conflito de versão") |

- **Conversão:**
  - status pela tabela da seção 4 do mapeamento (INATIVO → Encerrado, com o motivo "Inativo na Base Instalada");
  - `tenant` → `X-Tenant-Id`.
- **Cadastros:** antes de cada mensagem com ciclo, a garantia da MID-03.
- **Ordem:** por ciclo, pela `versao`. Na troca técnica e na desistência dela (`ciclo.troca_tecnica_desistida` **[proposta]**), nas etapas da Troca de Endereço e na Mudança de Contrato ou de Projeto (`ciclo.mudanca_vinculo_registrada`), a mensagem leva os dois ciclos e é entregue como uma só **[proposta]**.
- **Loja com Código de Terceiros pendente:** o ciclo vai ao OE sem a loja. A loja segue com o código vazio e `codigoTerceirosPendente: true` **[proposta]**, e o OE trata o ciclo como sem loja (MID-03; mapeamento, seção 10).
- **Idempotência:** a `Idempotency-Key` é o `eventId` da BI; no lote, `execucao:lote`.
- **Resultado do OE:**
  - `NAO_APLICADO` e `INCONSISTENTE` são sucessos de entrega. Ficam no registro, sem pendência, porque o tratamento é do OE (RN-BI-I09);
  - o `409 VERSAO_SUBSTITUIDA` à resposta de uma versão abre o conflito de versão, sem confirmação à BI (ver "Conflito de versão");
  - a falha de entrega segue a MID-06.
- **Confirmação à BI [proposta]:** depois do 2xx do OE a uma resposta (`conciliacao.*`), o middleware confirma a entrega à BI pela rota `POST /v1/integracoes/oe/entregas`, com o `eventId`, o resultado e a data e hora da entrega ao OE. A chamada usa a chave de acesso e a assinatura da rota de entrada da BI (ABI-01). A falha da confirmação segue as tentativas da MID-06, com a mesma chave.
- **Lotes:** são entregues em ordem. A falha de um lote não impede os seguintes.

**Conflito de versão** (D-005, Q-022)
- **Quando abre:** o OE responde `409 VERSAO_SUBSTITUIDA` à resposta de uma versão (esta história), ou a BI responde `409 SOLICITACAO_JA_DECIDIDA` a uma versão nova (MID-05). Há um só conflito por solicitação (Tenant e Nº): o segundo 409 da mesma solicitação entra no conflito aberto **[proposta]**.
- **Registro:** o middleware registra o conflito no registro das trocas (MID-02), com os identificadores, as versões e os estados dos dois lados. A mensagem que recebeu o 409 não é repetida.
- **Conciliação**, antes de exigir ação humana:
  1. espera a versão vigente no OE ser entregue à BI (MID-05), que a grava com a situação "Conflito de versão" **[proposta]**;
  2. consulta a BI, em `GET /v1/integracoes/oe/solicitacoes/{numero}`, com o código do Tenant no cabeçalho `X-Tenant-Id` (situação, versão decidida, decisão e estado dos ciclos), e o OE, em `GET /api/v1/base-instalada/solicitacoes/{numero}` (situação, versão vigente e dados propostos) **[proposta]**;
  3. compara, campo a campo, os dados propostos da versão vigente no OE com o estado dos ciclos na BI depois da decisão. A comparação não decide a solicitação: só diz se o estado atende.
- **Resultado:** o middleware envia o resultado aos dois lados, à BI em `POST /v1/integracoes/oe/conciliacoes`, com o código do Tenant no cabeçalho `X-Tenant-Id`, e ao OE em `POST /api/v1/base-instalada/solicitacoes/{numero}/conciliacoes` **[proposta]**. A `Idempotency-Key` é o identificador da tentativa de conciliação **[proposta]**.
  - **Consistente:** os dois sistemas concluem a solicitação. No OE, a versão vigente fica "Confirmada pela BI por conciliação". Na BI, o conflito fica "Conciliado". O conflito sai do middleware quando os dois lados respondem 2xx.
  - **Não consistente:** o resultado leva os campos que divergem. A solicitação fica pendente de regularização autorizada nos dois lados, e o conflito vai às pendências (MID-06).
- **Nova conciliação:** depois da regularização, o middleware roda a conciliação de novo quando recebe da BI o evento `conciliacao.regularizada` **[proposta]** ou quando o operador usa Reenviar (MID-06).
- **Concluída:** a solicitação só é concluída quando os dois lados reconhecem o resultado consistente. A versão nova nunca vira solicitação independente, e o OE não aplica a resposta da versão anterior.

**Fluxo funcional**
1. O middleware lê a fila na ordem por ciclo.
2. Garante os cadastros.
3. Converte e entrega no OE.
4. Registra o resultado.
5. Na resposta à solicitação, confirma a entrega à BI.
6. No 409 de versão, abre o conflito, consulta os dois lados e envia o resultado da conciliação.

**Critérios de aceite** (destino simulado no teste até as rotas do OE)
- Dado `ciclo.status_alterado` para ATIVO, quando entregue, então o OE recebe o status Ativo, o `X-Tenant-Id` da empresa e a `Idempotency-Key` = `eventId`.
- Dado um ciclo com status INATIVO no estado diário, quando entregue, então o OE recebe Encerrado, com o motivo "Inativo na Base Instalada".
- Dado `ciclo.troca_tecnica_registrada`, quando entregue, então vai uma só chamada, com os dois ciclos.
- Dado `ciclo.troca_tecnica_desistida`, quando entregue, então vai uma só chamada, com o ciclo novo Cancelado e o substituído de volta a Ativo.
- Dado um ciclo Pendente cuja loja vem com `codigoTerceirosPendente: true`, quando entregue, então o OE recebe o ciclo sem a loja procurada nem criada.
- Dado `ciclo.mudanca_vinculo_registrada`, quando entregue, então vai uma só chamada, com o ciclo encerrado e o ciclo novo.
- Dada uma resposta `conciliacao.confirmada`, quando o OE responde `202`, então o middleware confirma a entrega à BI pela rota de confirmação, com o `eventId`, o resultado e a data e hora da entrega (destino simulado no teste até a ABI-04).
- Dado o OE respondendo `409 VERSAO_SUBSTITUIDA` a uma resposta, quando entregue, então nenhuma confirmação vai à BI, e o middleware abre o conflito de versão.
- Dado o conflito da SC-100, com a versão 2 Confirmada na BI, a versão 3 vigente no OE já entregue à BI e o estado dos ciclos na BI igual aos dados propostos da versão 3, quando a conciliação roda, então o middleware envia o resultado consistente aos dois lados: no OE, a versão 3 fica "Confirmada pela BI por conciliação"; na BI, o conflito fica "Conciliado".
- Dado o mesmo conflito com a Data de Implantação diferente, quando a conciliação roda, então os dois lados recebem o resultado não consistente, com o campo que diverge, e o conflito vai às pendências (MID-06).
- Dado o conflito da SC-100 aberto pelo OE, com a versão 3 ainda não entregue à BI, quando a conciliação começa, então o middleware espera a entrega da versão 3 antes de consultar os dois lados.
- Dados o `409 VERSAO_SUBSTITUIDA` do OE e o `409 SOLICITACAO_JA_DECIDIDA` da BI para a SC-100, quando os dois chegam, então há um só conflito.
- Dado o conflito da SC-100 do Tenant T2, quando o middleware consulta a BI e envia o resultado à BI, então as duas chamadas levam o `X-Tenant-Id` T2.
- Dado o conflito pendente de regularização, quando chega da BI o evento `conciliacao.regularizada`, então o middleware roda a conciliação de novo.
- Dado o OE respondendo `NAO_APLICADO` a um evento antigo, quando entregue, então a mensagem fica Entregue, com o resultado no registro.
- Dado um lote do estado diário, quando entregue duas vezes, então o OE recebe a mesma chave `execucao:lote`.

---

#### MID-05 — Entrega à BI: Solicitações de Conciliação

*Origem: RN-BI-I03; ABI-01; mapeamento 7.3 (rota C) e 7.4.3; D-005 (Q-022); D-008 (Q-033) · Desenvolver depois de: MID-02*

**História do usuário**
Como middleware, quero entregar à BI cada versão das Solicitações de Conciliação do OE, para que o analista da BI as receba completas e em ordem.

**Descrição**
Entrega a entrega das solicitações e das desistências à rota de entrada da BI.

**Regras de negócio**
- **Rota:** `POST /v1/integracoes/oe/solicitacoes` da BI, com os cabeçalhos `x-oe-access-key`, `x-oe-timestamp` e `x-oe-signature` **[proposta]**.
- **Corpo:** a solicitação como veio do OE (mapeamento 7.4.3), sem alteração, inclusive os `cadastros` e os documentos.
- **Respostas da BI:**
  - `201` e `200` são entregue;
  - `409 SOLICITACAO_JA_DECIDIDA` também é entregue: a BI gravou a versão com a situação "Conflito de versão". A mensagem não é repetida, e o middleware abre o conflito de versão (MID-04);
  - `400`, `403` e `404` viram pendência na hora (MID-06). O `404 EMPRESA_NAO_ENCONTRADA` diz que o código do Tenant não corresponde a nenhuma empresa da BI;
  - `422 EMPRESA_NAO_ATIVA`, com o motivo "Empresa {situação} na Base Instalada", vira pendência na hora, para reenvio depois da reativação da empresa na BI (D-008, Q-033; MID-06);
  - 5xx segue as tentativas.
- **Ordem:** por número de solicitação, pela versão. A versão nova de uma solicitação ainda não entregue não espera a anterior: a BI trata a versão menor como Substituída (ABI-01).

**Fluxo funcional**
1. O middleware lê a solicitação na fila.
2. Assina e entrega na BI.
3. Registra o resultado.

**Critérios de aceite** (destino simulado no teste até a ABI-01)
- Dada a solicitação SC-100, versão 1, quando entregue, então a BI recebe o corpo sem alteração, com a assinatura válida, e responde 201.
- Dada a mesma solicitação reenviada, quando a BI responde 200, então a mensagem fica Entregue.
- Dada a BI respondendo `409 SOLICITACAO_JA_DECIDIDA`, com a versão decidida, quando entregue, então a mensagem fica Entregue, sem nova tentativa, e o middleware abre o conflito de versão (MID-04).
- Dada a empresa T1 Bloqueada na BI, quando a solicitação SC-100 do Tenant T1 é entregue, então a BI responde `422 EMPRESA_NAO_ATIVA`, com o motivo "Empresa Bloqueada na Base Instalada", e a mensagem fica pendente na hora (MID-06).

---

## Anexo A — Pontos para conferência do responsável pelo produto

*Não é requisito e não vai ao Jira. São as regras traduzidas ou sugeridas pela análise, marcadas [proposta] e [sugestão] nas histórias. Valem como estão escritas até o responsável pelo produto decidir outra coisa.*

### Épico 1 — Gestão de Empresas — empresa, contexto da sessão e filial

- **Pontos para sua conferência antes do cadastro:** são as traduções da D-007 para a Base Instalada, marcadas **[proposta]** aqui e na redação, e as regras sem decisão, marcadas **[sugestão]**.
  1. **Consulta da empresa Inativa ou Encerrada (CTX-01, CTX-02) [proposta]:** só o administrador global a escolhe; toda gravação é recusada com "Empresa {Inativa|Encerrada}: somente consulta."; o cabeçalho mostra "Somente consulta". A Bloqueada não é contexto de ninguém, nem para consulta, como diz a Q-024 (b).
  2. **Justificativa (EMP-03, FIL-01) [proposta]:** até 1000 caracteres. Vale também para a filial, para que todos os cadastros destes épicos mudem de situação do mesmo jeito.
  3. **Mensagem da trava da empresa (EMP-03) [proposta]:** informa as quantidades de Clientes, Projetos, Contratos, Ativos e ciclos.
  4. **Administrador da Empresa (EMP-01) [proposta]:** campo só informativo, que não concede permissão.
  5. **Administrador global (AJ-USR-01), decidido na D-008 (Q-030):** só a conta `master` recebe o privilégio; os usuários com papel Administrador que usavam a passagem vão a um relatório; um administrador global concede o privilégio a quem precisar. O último administrador global ativo é preservado **[proposta]**.
  6. **Empresas convertidas (EMP-05) [proposta]:** a Data de Início de Vigência é a data de cadastro da BU; Razão Social e CNPJ ficam vazios até o administrador global completá-los, sem valor inventado.
  7. **Abrangência dos vínculos atuais (AJ-USR-02) [proposta]:** o vínculo sem abrangência não recebe "Todos os Projetos" automaticamente. Vai ao relatório, e o administrador define, como a D-005 (Q-019 f) fez com as permissões.
  8. **Filial (FIL-01) [proposta]:** o "Código" atual passa a ser o "Código da Filial no ERP", até 30 caracteres; o "Nome" passa a "Descrição", até 120; o "Cód. Terceiros" continua. Confira se o código da filial no ERP é mesmo o "Código" (exemplo "SP01") e não o "Cód. Terceiros" ("Código no sistema legado").
  9. **Trava da inativação da filial (FIL-01) [sugestão]:** recusada quando a filial é a de saída da NF de Envio ou a de entrada da NF de devolução de ciclo não encerrado. O OE não define trava para este uso.
  10. **Nomes técnicos [proposta]:** `business_units`, `business_unit_id` e o `businessUnit` dos eventos continuam no código. A tela diz "Empresa".
  11. **Filial excluída que repete outra (FIL-01) [proposta]:** a filial excluída logicamente que repete o código de outra, sem uso (ciclo ou NF), continua excluída, fora da conversão e da unicidade. A que tem uso vai ao relatório como impedimento.
  12. **Código fora das regras nas empresas convertidas (EMP-02, EMP-05) [proposta]:** até a conversão das Business Units rodar, a trava do código da EMP-02 não vale para a empresa listada no relatório de tamanhos e formatos do código. Depois da conversão, a trava volta.
  13. **Registro do acesso do administrador global (AJ-USR-01) [proposta]:** o que se registra é a escolha da empresa pelo administrador global (CTX-05), e não cada consulta, como no OE ("mediante seleção explícita de Tenant, com o acesso registrado em auditoria").
  14. **Lista de empresas da aprovação por link (AJ-USR-02) [proposta]:** devolve só o código e o nome das empresas Ativas, sem CNPJ nem Razão Social.
  15. **Telas da integração com o OE pela abrangência (CTX-03) [proposta]:** as telas da integração com o OE seguem a abrangência, e não o Projeto ativo: a fila e a análise das Solicitações do OE (ABI-02 a ABI-06), o painel de conferência para o OE (ABI-10) e as pendências de integração (ABI-16). O filtro de Projeto começa no Projeto ativo, quando houver. A Mudança de Contrato ou de Projeto (ABI-09) confere os dois Projetos contra a abrangência.
  16. **Manutenção de usuários sem empresa ativa (CTX-02) [proposta]:** o administrador global mantém usuários e vínculos com ou sem empresa ativa; os demais só mantêm o vínculo com a empresa ativa.

### Épico 2 — Gestão de Projetos

- **Pontos para sua conferência antes do cadastro:**
  1. **Conversão das situações (PRJ-03) [proposta]:** `CONCLUIDO` vira Encerrado, como decidido; `PAUSADO`, que só existe no banco, vira Bloqueado; o Projeto que a aplicação "inativou" com `CANCELADO` e `deleted_at` vira Inativo, sem `deleted_at`.
  2. **Mensagem da exclusão recusada (PRJ-04) [proposta]:** "O projeto possui registros vinculados e não pode ser excluído. Use a inativação ou o encerramento.".
  3. **Origem dos Projetos atuais (PRJ-01) [proposta]:** todos ficam Interno, porque a aplicação ainda não tem credencial técnica que crie Projeto.
  4. **Concorrência na edição (PRJ-02) [sugestão]:** a gravação confere a versão lida, como no OE.
  5. **Código fora das regras (PRJ-02) [proposta]:** até a migração da ABI-12 rodar, a trava do código não vale para o Projeto listado no relatório de tamanhos e formatos dos códigos. Depois da migração, a trava volta.
  6. **Projeto excluído que repete outro e nomes repetidos (PRJ-03) [proposta]:** o Projeto excluído que repete o código ou o nome de um Projeto não excluído continua excluído e vai ao relatório. O relatório também lista os nomes de Projeto já repetidos hoje, que são corrigidos na tela antes da conversão.
  7. **Segmento atual (PRJ-01) [proposta]:** o valor igual a "Corporativo" ou "Governo", sem diferenciar maiúsculas e acentos, é convertido. Os demais vão ao relatório e são corrigidos na tela antes da conversão, sem valor inventado.
  8. **Lista e detalhe de Projetos pela abrangência (PRJ-05) [proposta]:** quem tem "Projetos selecionados" vê só os seus Projetos; quem tem "Todos os Projetos da empresa" e o administrador global veem todos. A lista e o detalhe não seguem o Projeto ativo.

### Épico 3 — Catálogo de Equipamentos e réplica entre empresas

- **Pontos para sua conferência antes do cadastro:**
  1. **Forma normalizada do nome (CAT-01) [proposta]:** sem os espaços das pontas, com os espaços internos reduzidos a um e sem diferenciar maiúsculas.
  2. **Justificativa na inativação do catálogo (CAT-01, CAT-02) [proposta]:** até 1000 caracteres, como nos outros cadastros destes épicos.
  3. **Código do Produto com até 40 caracteres (CAT-02) [proposta]:** o limite do Novo OE, porque o código vai para a integração.
  4. **Modelo em uso (CAT-02) [proposta]:** o Modelo que tem Ativo, em qualquer situação.
  5. **Part Number obrigatório, único e imutável (CAT-02) [proposta]:** segue o OE pela D-006. O Modelo atual sem Part Number vai ao relatório da CAT-05.
  6. **"Empresas com este cadastro" (CAT-03) [sugestão]:** a seção do detalhe que mostra as outras empresas com o mesmo cadastro.
  7. **Cadastro excluído que repete outro (CAT-05) [proposta]:** o excluído logicamente que repete o código ou o nome de outro, sem uso (ciclo, Modelo, Ativo ou NF), continua excluído, fora da conversão e da unicidade. O que tem uso vai ao relatório como impedimento.
  8. **Código do Produto do Modelo em uso antes da conversão (CAT-02, CAT-05) [proposta]:** até a conversão da CAT-05, o primeiro preenchimento e a correção do Código do Produto listado no relatório de verificação são permitidos mesmo no Modelo em uso, como no Part Number. Depois da conversão, vale a trava da D-008 (Q-031).
  9. **Convivência com os dados atuais até a conversão (CAT-01, CAT-02) [proposta]:** as regras novas de unicidade e de tamanho são conferidas no valor incluído ou alterado; o valor já gravado e não alterado é aceito até a conversão da CAT-05.
  10. **Mensagem do resultado "negado" da réplica (CAT-03) [proposta]:** "A empresa não está disponível para a réplica.".

### Épico 4 — Gestão de Clientes — Cliente (loja) e Vínculo de Cliente

- **Pontos para sua conferência antes do cadastro:** são as regras que derivei das decisões, sem decisão explícita. Na redação, estão marcadas como **[sugestão]**. As traduções da D-005 para a Base Instalada estão marcadas como **[proposta]**, aqui e na redação.
  1. **Mensagens do Código de Terceiros (CLI-01 e CLI-02):** são os textos da ABI-11, adaptados ao Cliente.
  2. **E-mail do responsável (CLI-01):** é validado quando informado.
  3. **Ciclos da loja no detalhe do cliente (CLI-03):** a lista mostra ID do Ciclo, ativo e status.
  4. **Exportação:** fica fora. O OE exporta a lista de clientes e a de vínculos, mas a aplicação não exporta em nenhuma tela, e nenhuma decisão pediu a exportação.
  5. **Situação só pela ação (CLI-06):** a D-007 (Q-024 d) tirou o Status do formulário de edição. A inativação e a reativação exigem justificativa, com até 1000 caracteres **[proposta]**.
  6. **Conversão das Localidades (CLI-07):** as regras que não vêm da D-005: a origem dos campos (regra 1), o cliente pai sem Localidade (regra 2), o cliente pai com ciclo próprio (regra 3), os ciclos (regra 4), os vínculos antigos desativados (regra 5) e os casos do relatório de verificação que não vêm da Q-019. A D-004 diz só "preservar os dados e históricos existentes, com mapeamento dos registros de Localidade para seus respectivos Clientes, sem exclusão ou perda de informação". As demais regras da CLI-07 vêm da D-005 (Q-019).
  7. **Importação do escopo (AJ-API-01):** a loja é identificada pelo Código de Terceiros. O vínculo criado pela importação tem a vigência do Projeto, como o middleware faz no OE (RN-BI-I07).
  8. **Operações simultâneas sobre a cobertura dos ciclos (CLI-05) [proposta]:** duas operações que dependem da cobertura dos mesmos ciclos não passam as duas. São elas o encerramento e a edição do vínculo, a inativação do cliente e a inclusão de ciclo. A segunda é recusada com a lista dos ciclos. É escolha técnica, sem texto na redação.
  9. **Eventos do Vínculo de Cliente (CLI-04) [proposta]:** `vinculo_cliente.criado`, `vinculo_cliente.alterado` e `vinculo_cliente.encerrado`, só no catálogo da Base Instalada, sem envio ao OE. É escolha técnica, sem texto na redação.
  10. **Vínculo "Encerrado antes do início" (CLI-06, AJ-PRJ-01 e AJ-CTR-01) [proposta]:** o vínculo encerrado antes de começar fica com a Vigência Final igual à Vigência Inicial e com essa marca. Ele não conta como vínculo vigente em nenhuma data. É a tradução da D-005 (Q-018 c), que pede que esse vínculo fique "inelegível para faturamento, pois nunca entrou efetivamente em vigor". Na redação, está na US-CLI-02-RF2, na US-CLI-04-RF2 e nas RN-CLI-06, RN-CLI-08 e RN-CLI-10.
  11. **"Código da loja na planilha" (CLI-07) [proposta]:** campo novo do Cliente (loja), somente leitura, com o `codigo_localidade` da Localidade convertida. É a tradução da D-005 (Q-019 a), que manda manter o antigo `codigo_localidade` "como referência da planilha para rastreabilidade". Na redação, está na seção 3.

### Épico 5 — Adequação da Base Instalada para a integração com o Novo OE

- **Pontos derivados das regras do OE, para sua conferência antes do cadastro:**
  1. **Código de Terceiros bloqueado na loja com vínculo ou ciclo (CLI-02, que substitui a ABI-11).** No OE, a loja é identificada só pelo código, sem referência externa (RN-BI-I07), e o código da loja criada pela integração não muda no OE (RN-GCL-13). Se a aplicação trocasse o código de uma loja com ciclo, o OE passaria a tratá-la como outra loja. O primeiro preenchimento do código continua permitido, conferida a unicidade (D-005, Q-019 a).
  2. **Ciclos excluídos voltam a aparecer como Cancelados (ABI-07).** Os ciclos com exclusão lógica já gravam CANCELADO. A RN-BI-03 do OE não admite apagar histórico, e o estado diário precisa deles.
  3. **Eventos do catálogo que nunca são emitidos saem do catálogo (ABI-14).** A passagem de status já sai como `ciclo.status_alterado`, e um evento por passagem evita duplicidade no OE.
  4. **Coerência de datas do OE aplicada nas operações da aplicação (ABI-10).** No OE, a data incoerente recebida da aplicação não é recusada: deixa o ciclo inconsistente (RN-BI-16, RN-BI-I09). Bloquear na aplicação corrige o dado na origem.
  5. **Loja = Cliente (D-001).**
     - Onde a versão anterior dizia "localidade", esta diz "loja", que na aplicação é o Cliente.
     - A conferência da loja passa a ser: Cliente ativo, com Vínculo de Cliente vigente com o Projeto e o Contrato na data efetiva da operação, só nas operações que conferem o vínculo (D-005, Q-018 a e b). É a mesma verificação da AJ-BI-01 ("Conferência do vínculo").
     - O nome "Data de Saída da Localidade de Origem" continua, porque é o nome do campo no OE.
  6. **Vínculo de Cliente vencido (ABI-10).**
     - A trava da D-003 (c) impede encerrar um vínculo que deixe ciclo aberto sem cobertura. Mas um vínculo com Vigência Final informada vence sozinho.
     - Por isso, a conferência para o OE ganha "Vínculo de Cliente ausente", a mesma inconsistência que o OE mostra.
  7. **Dados cadastrais no estado do ciclo (ABI-14).**
     - O bloco `cadastros` do estado leva Razão Social, CNPJ e endereço da loja, além do Código de Terceiros, para o middleware criar a loja no OE com as validações do cadastro dele (RN-GCL-10 do OE).
     - Leva também os dados do Projeto, do Contrato, do Aditivo, do Modelo e do Ativo que a API do OE exige para criar o cadastro que falta lá (MID-03).
     - A estrutura do estado passou da ABI-04 para a ABI-14, a primeira da Frente 1, porque as duas frentes a usam.
  8. **Aditivo no ciclo (ABI-13).** Os ciclos que hoje apontam para um Aditivo passam a apontar para o Contrato de origem, com o Aditivo no campo novo. O OE já recebe assim, porque guarda o ciclo no Contrato de origem.
  9. **Troca técnica numa operação (ABI-17).**
     - Na mesma operação, o ciclo substituído passa a Em processo de devolução, com o motivo "Troca técnica".
     - O ciclo novo só chega a Ativo com a referência ao substituído.
     - O evento sai como uma só operação, como a solicitação única do OE (US-BI-01-RF5, regra 13). É um evento novo, `ciclo.troca_tecnica_registrada`, com o estado dos dois ciclos.
  10. **Um só evento por etapa da Troca de Endereço (ABI-08) [proposta]:** cada etapa gera um só evento, com o estado dos dois ciclos, e não gera `ciclo.status_alterado` das passagens que fazem parte dela. É a mesma política da troca técnica (ABI-17).
  11. **Um só evento na Mudança de Contrato ou de Projeto (ABI-09) [proposta]:** a operação gera `ciclo.mudanca_vinculo_registrada`, com os dois ciclos, sem `ciclo.status_alterado` separado.
  12. **Chave de idempotência do recebimento (ABI-01) [proposta]:** a chave única é (Tenant, Nº, versão). A recusa por estrutura não grava a versão, e o reenvio corrigido usa a mesma versão.
  13. **Solicitação de Projeto que não existe na aplicação (ABI-02) [proposta]:** o Projeto da solicitação é o dos dados propostos, resolvido pelo código. Se ele não existe na aplicação, a solicitação aparece só para o administrador global (AJ-USR-01) e para quem tem, no vínculo com a empresa, a abrangência "Todos os Projetos da empresa" (AJ-USR-02).
  14. **Entrega da resposta ao OE (ABI-04) [proposta]:** a situação tem "Aceita pelo middleware", no `202`, e "Entregue ao OE", pela confirmação que o middleware envia à rota nova da aplicação, `POST /v1/integracoes/oe/entregas`.
  15. **Tipo e Contrato pai travados (ABI-13) [proposta]:** só mudam enquanto o registro não tem ciclo, Vínculo de Cliente nem Aditivo ligado. O primeiro preenchimento do Contrato pai no Aditivo antigo continua permitido.
  16. **Permissões da troca técnica (ABI-17) [proposta]:** `base_instalada` incluir, porque cria o ciclo novo, e alterar, porque passa o substituído a Em processo de devolução.
  17. **Conflito de versão e conciliação (ABI-01, ABI-02 e ABI-04) [proposta]:** tradução da D-005 (Q-022) para a aplicação:
      - a versão nova de solicitação já decidida fica gravada com a situação "Conflito de versão", e o conflito fica Em conciliação, Conciliado ou Pendente de regularização;
      - rotas novas da aplicação para o middleware: `GET /v1/integracoes/oe/solicitacoes/{numero}`, com a situação, a versão decidida, a decisão e o estado dos ciclos, e `POST /v1/integracoes/oe/conciliacoes`, com o resultado da conciliação. As duas recebem o código do Tenant no cabeçalho `X-Tenant-Id`, porque o Nº se repete entre Tenants;
      - a regularização é registrada por quem tem `solicitacoes_oe` alterar, com justificativa, e gera o evento `conciliacao.regularizada`, que pede nova conciliação ao middleware.
  18. **Reverter baixa (ABI-12) [proposta]:** operação administrativa própria, com o módulo novo `ativos_reversao_baixa`, ação alterar. É a tradução da "operação administrativa excepcional, com permissão específica" da D-005 (Q-021 d).
  19. **`codigoTerceirosPendente` no estado do ciclo (ABI-14) [proposta]:** a loja com Código de Terceiros pendente vai no estado com o código vazio e `codigoTerceirosPendente: true`. O middleware não a procura nem a cria no OE (D-005, Q-019 a).
  20. **Volta do substituído na desistência da troca técnica (ABI-07 e ABI-17) [proposta]:**
      - a passagem "Em processo de devolução → Ativo", feita só pelo sistema, no cancelamento do ciclo novo antes de Ativo;
      - o evento `ciclo.troca_tecnica_desistida`, com os dois ciclos;
      - o ciclo novo Cancelado pela desistência não conta como substituto, e o substituído pode ter nova troca técnica.
  21. **Telas da integração pela abrangência (ABI-02 a ABI-06, ABI-09, ABI-10 e ABI-16) [proposta]:**
      - a fila e a análise das Solicitações do OE, a decisão, o painel de conferência para o OE e as pendências de integração seguem a abrangência do usuário, e não o Projeto ativo;
      - o filtro de Projeto dessas telas começa no Projeto ativo, quando houver;
      - a Mudança de Contrato ou de Projeto confere os dois Projetos contra a abrangência;
      - é exceção à verificação "Projeto no contexto" da CTX-03.
  22. **Configuração da integração com o OE única e só do administrador global (ABI-01) [proposta]:** uma só configuração para a aplicação, com a mesma chave, o mesmo segredo e o mesmo horário para todos os Tenants. É exceção à regra "todo registro pertence a uma empresa". Quem a mantém é só o administrador global (AJ-USR-01), e não quem tem `integracoes` alterar numa empresa.
  23. **Cadastro existente prevalece (ABI-03 e ABI-04) [proposta]:** a solicitação do OE nunca altera um cadastro que já existe na Base Instalada; a diferença aparece só como informação (D-010, "dono do dado").
  24. **Origem Integração do cadastro criado na confirmação (ABI-04, PRJ-01 e CLI-08) [proposta]:** o Projeto e a loja criados na confirmação recebem a origem Integração, e o código deles não pode mudar.
  25. **Modelo criado na confirmação (ABI-03 e ABI-04) [proposta]:** o analista escolhe o Tipo de Ativo, que o OE não envia; Fabricante e Tecnologia de Equipamento são procurados pelo nome e, se não existem, o analista os cadastra antes.
  26. **Loja existente sem vínculo (ABI-03) [proposta]:** não ganha vínculo automático; vale a verificação do vínculo. O link do cadastro com dados insuficientes abre a tela já preenchida.
  27. **Fila (ABI-02) [proposta]:** modo inicial "Por Projeto"; os grupos com solicitação atrasada vêm primeiro.
  28. **Origem A no OE depois da confirmação (tabela "O que acontece nos dois sistemas") [proposta]:** a consolidação no OE é uma alteração nova, de origem A, e o M fica no histórico. Pede ajuste da RN-BI-10 e da RN-BI-I04 no documento do OE.

### Épico 6 — Middleware da integração Base Instalada ↔ Novo OE (componente separado)

- **Pontos para sua conferência antes do cadastro:** as escolhas técnicas marcadas **[proposta]** na seção 11 do mapeamento:
  1. a assinatura HMAC do OE ao middleware;
  2. os cabeçalhos `x-oe-*` nas rotas da BI (MID-05);
  3. Fabricante e Tecnologia encontrados pelo nome (MID-03);
  4. a não replicação de cadastros: o cadastro é garantido no OE só quando um ciclo precisa dele (MID-03);
  5. os intervalos das tentativas (MID-01 e MID-06);
  6. as rotas novas do OE (MID-04);
  7. o Id Pricing do OE prevalece, e o da BI não vai nas mensagens;
  8. os nomes em camelCase nas mensagens;
  9. a configuração por ambiente (MID-01);
  10. os perfis da tela do middleware (seção Permissões);
  11. a confirmação da entrega à BI pela rota `POST /v1/integracoes/oe/entregas` (MID-04);
  12. um só evento, entregue como uma só mensagem, nas operações de dois ciclos (MID-04);
  13. as chaves de habilitação: cada sistema liga ou desliga só as próprias entradas e saídas (MID-01);
  14. as entradas respondem `503`, com `Retry-After`, com a integração desligada (MID-01);
  15. sem conferência do carimbo na entrada da BI: a proteção contra repetição é a chave de idempotência (MID-02);
  16. o conflito de versão (D-005, Q-022): as rotas de consulta da solicitação e de resultado da conciliação, na BI e no OE; a espera da versão vigente na BI antes da conciliação; um só conflito por solicitação; a chave da tentativa de conciliação; a nova conciliação pelo evento `conciliacao.regularizada` da BI e pela ação Reenviar (MID-04 a MID-06);
  17. a loja com Código de Terceiros pendente (D-005, Q-019 a): `codigoTerceirosPendente: true` no estado do ciclo, e a loja não é procurada nem criada no OE (MID-03);
  18. o evento `ciclo.troca_tecnica_desistida`, com os dois ciclos, entregue como uma só mensagem (MID-04).
  19. os usuários locais da tela (MID-07, D-011): mensagem genérica no login; política de senha e bloqueio iguais aos da Base Instalada; senha inicial do administrador trocada no primeiro acesso; ao menos um administrador ativo; inativação no lugar da exclusão; login fixo; o perfil Operação da integração para os usuários de integração;

  A D-010 (Q-015 e Q-016) não muda estas histórias: quem cria o cadastro que falta na BI é a própria BI, na confirmação da solicitação (ABI-04), e a BI não troca cadastros com o ERP nesta fase.
