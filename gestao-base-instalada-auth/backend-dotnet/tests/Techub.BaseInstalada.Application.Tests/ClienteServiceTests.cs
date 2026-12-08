using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// ClienteService com dublês (bloco B06): cadastro do Cliente (loja) (CLI-01), edição e trava do Código de Terceiros (CLI-02), consulta e detalhe
/// (CLI-03), origem (CLI-08); bloco B07: a trava e o detalhe pelo Vínculo de Cliente (CLI-04), a inativação e a reativação (CLI-06); bloco B08: os
/// avisos, o "Código da loja na planilha" e o filtro "Sem Código de Terceiros" (CLI-07; as rotas antigas dos vínculos saíram).
/// </summary>
public sealed class ClienteServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CreateClienteInput NovaLoja(string? cnpj = "12.abc.345/01de-35", string? endereco = " Rua das  Flores ", string? numero = "100",
        string? codigo = "244/4", string? complemento = null, string? razao = "  Techub Ltda  ") => new()
    {
        RazaoSocial = razao,
        NomeFantasia = "Filial Centro",
        Cnpj = cnpj,
        Endereco = endereco,
        Numero = numero,
        Complemento = complemento,
        Bairro = "Centro",
        Cidade = "Campinas",
        Uf = "sp",
        Cep = "13010000",
        CodigoTerceiros = codigo,
    };

    private static ErrorDetail FieldError(Result result, string field)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        return Assert.Single(result.Error.DetailsOrEmpty, d => Equals(d["field"], field));
    }

    private static void AssertFieldError(Result result, string field, string message) => Assert.Equal(message, FieldError(result, field)["message"]);

    // ── CLI-01 — cadastro ──

    [Fact]
    public async Task CLI01_inclui_Ativo_na_empresa_do_contexto_com_origem_Interno_codigo_completado_e_trilha_na_transacao()
    {
        var f = new ClienteFixture();

        var result = await f.Service.CreateAsync(NovaLoja(), Ct);

        Assert.True(result.IsSuccess);
        var cliente = Assert.Single(f.Repository.Clientes);
        Assert.Equal(result.Value.Id, cliente.Id);
        Assert.Equal((ClienteFixture.BusinessUnitId, ClienteStatus.Ativo, ClienteOrigem.Interno), (cliente.BusinessUnitId, cliente.Status, cliente.Origem));
        Assert.Equal(("Techub Ltda", "12ABC34501DE35", "Rua das Flores", "100"), (cliente.RazaoSocial, cliente.Cnpj, cliente.Endereco, cliente.Numero));
        Assert.Equal(("SP", "13010-000", "000244/04"), (cliente.Uf, cliente.Cep, cliente.CodigoTerceiros));
        Assert.True(cliente.CodigoTerceirosConferido);
        Assert.Null(cliente.Tipo); // Tipo e Responsável vazios: aceitos (CA1)
        Assert.Null(cliente.ResponsavelEmail);
        var audit = Assert.Single(f.Repository.AuditLogs);
        Assert.Equal(("criacao_cliente", "clientes", cliente.Id, ClienteFixture.BusinessUnitId), (audit.Action, audit.Entity, audit.RecordId, audit.BusinessUnitId));
        Assert.Equal(["business_unit_id", "razao_social", "cnpj", "status"], JsonNode.Parse(audit.NewValues!)!.AsObject().Select(kv => kv.Key));
        Assert.Equal(1, f.UnitOfWork.Transactions);
        Assert.Empty(f.Events.Events); // a inclusão não gera evento (como antes)
    }

    [Fact]
    public async Task CLI01_todos_os_erros_de_uma_vez_um_por_campo_com_as_mensagens_da_historia()
    {
        var f = new ClienteFixture();

        var result = await f.Service.CreateAsync(new CreateClienteInput(), Ct);

        Assert.True(result.IsFailure);
        Assert.Equal(
            ["razao_social", "cnpj", "endereco", "numero", "bairro", "cidade", "uf", "cep", "codigo_terceiros"],
            result.Error!.DetailsOrEmpty.Select(d => (string)d["field"]!));
        Assert.Equal("O campo Razão Social é obrigatório.", result.Error.Message);
        AssertFieldError(result, "codigo_terceiros", "O campo Código de Terceiros é obrigatório.");
        Assert.Empty(f.Repository.Clientes);
        Assert.Empty(f.Repository.AuditLogs);
    }

    [Theory]
    [InlineData("razao_social", 256, "O campo Razão Social permite no máximo 255 caracteres.")]
    [InlineData("numero", 11, "O campo Número permite no máximo 10 caracteres.")]
    [InlineData("complemento", 101, "O campo Complemento permite no máximo 100 caracteres.")]
    [InlineData("responsavel_nome", 151, "O campo Responsável – Nome permite no máximo 150 caracteres.")]
    [InlineData("responsavel_telefone", 21, "O campo Responsável – Telefone permite no máximo 20 caracteres.")]
    public async Task CLI01_tamanho_excedido_no_campo(string field, int tamanho, string message)
    {
        var texto = new string('x', tamanho);
        var input = field switch
        {
            "razao_social" => NovaLoja() with { RazaoSocial = texto },
            "numero" => NovaLoja() with { Numero = texto },
            "complemento" => NovaLoja() with { Complemento = texto },
            "responsavel_nome" => NovaLoja() with { ResponsavelNome = texto },
            _ => NovaLoja() with { ResponsavelTelefone = texto },
        };

        AssertFieldError(await new ClienteFixture().Service.CreateAsync(input, Ct), field, message);
    }

    [Theory]
    [InlineData("joao@")]
    [InlineData("joao@techub")]
    [InlineData("joao silva@techub.com.br")]
    public async Task CLI01_email_do_responsavel_invalido_recusado_no_campo(string email) =>
        AssertFieldError(await new ClienteFixture().Service.CreateAsync(NovaLoja() with { ResponsavelEmail = email }, Ct),
            "responsavel_email", ClienteMessages.EmailInvalido);

    [Fact]
    public async Task CLI01_tipo_responsavel_UF_e_CEP()
    {
        var f = new ClienteFixture();
        var ok = await f.Service.CreateAsync(NovaLoja() with
        {
            Tipo = "Escritório", ResponsavelNome = "João", ResponsavelEmail = "joao@techub.com.br", ResponsavelTelefone = "(19) 3333-4444",
        }, Ct);
        Assert.True(ok.IsSuccess);
        var cliente = Assert.Single(f.Repository.Clientes);
        Assert.Equal(("ESCRITORIO", "João", "joao@techub.com.br"), (cliente.Tipo, cliente.ResponsavelNome, cliente.ResponsavelEmail));

        AssertFieldError(await f.Service.CreateAsync(NovaLoja(codigo: "1/1") with { Tipo = "Galpão" }, Ct), "tipo", ClienteMessages.TipoInvalido);
        AssertFieldError(await f.Service.CreateAsync(NovaLoja(codigo: "1/1") with { Uf = "XX" }, Ct), "uf", ClienteMessages.UfInvalida);
        AssertFieldError(await f.Service.CreateAsync(NovaLoja(codigo: "1/1") with { Cep = "1301-000" }, Ct), "cep", ClienteMessages.CepInvalido);
    }

    [Theory]
    [InlineData("11222333000182")] // DV errado
    [InlineData("123")] // fora do formato
    public async Task CLI01_CNPJ_invalido(string cnpj) =>
        AssertFieldError(await new ClienteFixture().Service.CreateAsync(NovaLoja(cnpj), Ct), "cnpj", "O CNPJ informado é inválido.");

    [Fact]
    public async Task CLI01_CNPJ_alfanumerico_em_minusculas_gravado_em_maiusculas_sem_mascara()
    {
        var f = new ClienteFixture();
        Assert.True((await f.Service.CreateAsync(NovaLoja("12.abc.345/01de-35"), Ct)).IsSuccess);
        Assert.Equal("12ABC34501DE35", Assert.Single(f.Repository.Clientes).Cnpj);
    }

    [Theory]
    [InlineData("RUA DAS FLORES ", "100")]
    [InlineData("Rua  das   Flôres", "100")] // espaços extras e acento
    public async Task CLI01_CNPJ_e_endereco_de_cliente_inativo_recusados(string endereco, string numero)
    {
        var f = new ClienteFixture();
        var inativo = f.AddCliente(cnpj: "12ABC34501DE35", endereco: "Rua das Flores", numero: "100", codigo: "000001/01");
        inativo.Inativar(); // inativo também conta (CLI-06: sem exclusão lógica)
        inativo.MarkAsDeleted(f.Clock.Now); // e o excluído logicamente antes da CLI-06 (até a migração trazê-lo de volta)

        AssertFieldError(await f.Service.CreateAsync(NovaLoja(endereco: endereco, numero: numero), Ct), "cnpj",
            "Já existe cliente cadastrado com o CNPJ e endereço informados.");
    }

    [Fact]
    public async Task CLI01_mesmo_CNPJ_com_outro_numero_ou_em_outra_empresa_e_outra_loja()
    {
        var f = new ClienteFixture();
        f.AddCliente(cnpj: "12ABC34501DE35", endereco: "Rua das Flores", numero: "100", codigo: "000001/01");
        f.AddCliente(cnpj: "12ABC34501DE35", endereco: "Rua das Flores", numero: "300", codigo: "000001/02", businessUnitId: 2);

        Assert.True((await f.Service.CreateAsync(NovaLoja(numero: "200"), Ct)).IsSuccess);
        Assert.True((await f.Service.CreateAsync(NovaLoja(numero: "300", codigo: "245/1"), Ct)).IsSuccess);
        // Complemento diferente também é outra loja; o mesmo complemento, não.
        Assert.True((await f.Service.CreateAsync(NovaLoja(numero: "100", complemento: "Sala 2", codigo: "245/2"), Ct)).IsSuccess);
        AssertFieldError(await f.Service.CreateAsync(NovaLoja(numero: "100", complemento: "SALA 2", codigo: "245/3"), Ct), "cnpj",
            ClienteMessages.CnpjEnderecoRepetido);
    }

    [Fact]
    public async Task CLI01_cliente_com_endereco_numa_linha_so_nao_entra_na_unicidade_de_endereco()
    {
        var f = new ClienteFixture();
        f.AddClienteLegado(cnpj: "12ABC34501DE35", endereco: "Rua das Flores");

        Assert.True((await f.Service.CreateAsync(NovaLoja(), Ct)).IsSuccess);
    }

    [Theory]
    [InlineData("24A/04")]
    [InlineData("1234567/01")]
    [InlineData("000244/123")]
    [InlineData("000244-04")]
    public async Task CLI01_codigo_fora_do_formato(string codigo) =>
        AssertFieldError(await new ClienteFixture().Service.CreateAsync(NovaLoja(codigo: codigo), Ct), "codigo_terceiros",
            "Informe o Código de Terceiros no formato 000000/00 (cliente/loja).");

    [Fact]
    public async Task CLI01_codigo_repetido_na_empresa_inclusive_contra_inativo_e_contra_o_codigo_antigo_sem_zeros()
    {
        var f = new ClienteFixture();
        var dono = f.AddCliente(codigo: "000244/04");
        dono.Inativar();

        AssertFieldError(await f.Service.CreateAsync(NovaLoja(codigo: "244/4"), Ct), "codigo_terceiros",
            "O Código de Terceiros 000244/04 já pertence ao cliente Cliente Teste – Fantasia.");

        f.AddClienteLegado(cnpj: "11444777000161", codigo: "245/1"); // anterior à CLI-01, sem os zeros
        AssertFieldError(await f.Service.CreateAsync(NovaLoja(codigo: "000245/01"), Ct), "codigo_terceiros",
            "O Código de Terceiros 000245/01 já pertence ao cliente Cliente Legado.");

        f.AddCliente(cnpj: "11444777000161", codigo: "000246/01", businessUnitId: 2); // outra empresa: aceito
        Assert.True((await f.Service.CreateAsync(NovaLoja(codigo: "246/1"), Ct)).IsSuccess);
    }

    [Theory]
    [InlineData("244/4", "000244/04")]
    [InlineData(" 1/12 ", "000001/12")]
    [InlineData("123456/99", "123456/99")]
    public void CLI01_codigo_completado_com_zeros(string informado, string gravado) =>
        Assert.Equal(gravado, Cliente.CompletarCodigoTerceiros(informado));

    // ── CLI-02 — edição e trava do Código de Terceiros ──

    [Fact]
    public async Task CLI02_altera_o_Nome_Fantasia_com_o_valor_anterior_e_o_novo_na_trilha_e_o_evento()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();

        var result = await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { NomeFantasia = " Filial Norte " }, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal("Filial Norte", cliente.NomeFantasia);
        var audit = Assert.Single(f.Repository.AuditLogs);
        Assert.Equal("edicao_cliente", audit.Action);
        Assert.Equal("""{"nome_fantasia":"Fantasia"}""", audit.OldValues);
        Assert.Equal("""{"nome_fantasia":"Filial Norte"}""", audit.NewValues);
        var evento = Assert.Single(f.Events.Events);
        Assert.Equal(("cliente.alterado", "cliente", cliente.Id), (evento.EventType, evento.AggregateType, evento.AggregateId));
        var payload = JsonNode.Parse(evento.PayloadJson)!;
        Assert.Equal(["nome_fantasia"], payload["data"]!["camposAlterados"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal("Rua A", payload["data"]!["clienteLogradouro"]!.GetValue<string>()); // o endereço em campos no evento
        Assert.Equal("**********0181", payload["data"]!["clienteCnpj"]!.GetValue<string>()); // mascarado como no Node
    }

    [Fact]
    public async Task CLI02_apagar_a_Cidade_e_recusado_e_nada_muda()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();

        AssertFieldError(await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { Cidade = "  " }, Ct), "cidade", "O campo Cidade é obrigatório.");
        Assert.Equal("Campinas", cliente.Cidade);
        Assert.Empty(f.Repository.AuditLogs);
    }

    [Fact]
    public async Task CLI02_mudar_o_endereco_para_o_mesmo_CNPJ_e_endereco_de_outro_cliente_e_recusado()
    {
        var f = new ClienteFixture();
        f.AddCliente(cnpj: "12ABC34501DE35", endereco: "Rua B", numero: "10", codigo: "000001/01");
        var a = f.AddCliente(cnpj: "12ABC34501DE35", endereco: "Rua A", numero: "10", codigo: "000001/02");

        AssertFieldError(await f.Service.UpdateAsync(a.Id, new UpdateClienteInput { Endereco = "rua b" }, Ct), "cnpj", ClienteMessages.CnpjEnderecoRepetido);
        AssertFieldError(await f.Service.UpdateAsync(a.Id, new UpdateClienteInput { Cnpj = "12.ABC.345/01DE-35", Endereco = "Rua B" }, Ct), "cnpj",
            ClienteMessages.CnpjEnderecoRepetido);
    }

    [Fact]
    public async Task CLI02_codigo_com_ciclo_em_qualquer_situacao_nao_e_trocado_e_o_detalhe_mostra_o_campo_bloqueado()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente(codigo: "000244/04");
        f.Repository.ClientesComCiclo.Add(cliente.Id); // ex.: ciclo Encerrado

        var detalhe = (await f.Service.GetAsync(cliente.Id, Ct)).Value;
        Assert.True(detalhe.CodigoTerceirosBloqueado);
        Assert.Equal(ClienteMessages.CodigoTerceirosTravado, detalhe.MotivoCodigoTerceirosBloqueado);

        AssertFieldError(await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { CodigoTerceiros = "245/1" }, Ct), "codigo_terceiros",
            "Não pode ser alterado: o cliente tem vínculos ou ciclos, e o OE identifica a loja por este código.");
        Assert.Equal("000244/04", cliente.CodigoTerceiros);

        // Só a Razão Social (com o código devolvido igual, como a tela manda): aceita.
        Assert.True((await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { RazaoSocial = "Nova Razão", CodigoTerceiros = "244/4" }, Ct)).IsSuccess);
        Assert.Equal(("Nova Razão", "000244/04"), (cliente.RazaoSocial, cliente.CodigoTerceiros));
    }

    [Fact]
    public async Task CLI02_codigo_com_vinculo_encerrado_e_sem_ciclo_nao_e_trocado()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente(codigo: "000244/04");
        f.AddVinculo(cliente.Id, 10, new DateTime(2026, 1, 1), new DateTime(2026, 3, 31), VinculoClienteStatus.Encerrado); // Vínculo de Cliente (CLI-04)

        AssertFieldError(await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { CodigoTerceiros = "245/1" }, Ct), "codigo_terceiros",
            ClienteMessages.CodigoTerceirosTravado);
    }

    [Fact]
    public async Task CLI02_sem_vinculo_e_sem_ciclo_o_codigo_e_corrigido_e_completado_com_a_trilha()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente(codigo: "000244/04");

        Assert.False((await f.Service.GetAsync(cliente.Id, Ct)).Value.CodigoTerceirosBloqueado);
        Assert.True((await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { CodigoTerceiros = "245/1" }, Ct)).IsSuccess);

        Assert.Equal("000245/01", cliente.CodigoTerceiros);
        var audit = Assert.Single(f.Repository.AuditLogs);
        Assert.Equal("""{"codigo_terceiros":"000244/04"}""", audit.OldValues);
        Assert.Equal("""{"codigo_terceiros":"000245/01"}""", audit.NewValues);
    }

    [Fact]
    public async Task CLI02_codigo_pendente_recebe_o_primeiro_preenchimento_mesmo_com_ciclo_Ativo()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente(codigo: null);
        f.Repository.ClientesComCicloAtivo.Add(cliente.Id);

        Assert.False((await f.Service.GetAsync(cliente.Id, Ct)).Value.CodigoTerceirosBloqueado);
        Assert.True((await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { CodigoTerceiros = "246/1" }, Ct)).IsSuccess);

        Assert.Equal("000246/01", cliente.CodigoTerceiros);
        Assert.True(cliente.CodigoTerceirosConferido);
        var audit = Assert.Single(f.Repository.AuditLogs);
        Assert.Equal("""{"codigo_terceiros":null}""", audit.OldValues);
        Assert.Equal("""{"codigo_terceiros":"000246/01"}""", audit.NewValues);
    }

    [Fact]
    public async Task CLI02_codigo_pendente_com_vinculo_recusa_o_codigo_de_outro_cliente()
    {
        var f = new ClienteFixture();
        f.AddCliente(cnpj: "11444777000161", codigo: "000246/01");
        var pendente = f.AddCliente(codigo: null);
        f.AddVinculo(pendente.Id, 10, new DateTime(2026, 1, 1));

        AssertFieldError(await f.Service.UpdateAsync(pendente.Id, new UpdateClienteInput { CodigoTerceiros = "246/1" }, Ct), "codigo_terceiros",
            "O Código de Terceiros 000246/01 já pertence ao cliente Cliente Teste – Fantasia.");
        Assert.Null(pendente.CodigoTerceiros);
    }

    [Fact]
    public async Task CLI02_codigo_pendente_sem_codigo_na_edicao_e_obrigatorio()
    {
        var f = new ClienteFixture();
        var pendente = f.AddCliente(codigo: null);

        AssertFieldError(await f.Service.UpdateAsync(pendente.Id, new UpdateClienteInput { RazaoSocial = "Outra" }, Ct), "codigo_terceiros",
            "O campo Código de Terceiros é obrigatório.");
    }

    [Fact]
    public async Task CLI02_codigo_anterior_a_CLI01_devolvido_igual_e_aceito_e_trocado_segue_o_formato()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente(codigo: "TCH-ANTIGO-17CHAR");
        cliente.CodigoTerceirosConferido = false;

        Assert.True((await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { NomeFantasia = "Nova", CodigoTerceiros = "TCH-ANTIGO-17CHAR" }, Ct)).IsSuccess);
        Assert.False(cliente.CodigoTerceirosConferido);
        AssertFieldError(await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { CodigoTerceiros = "TCH-1" }, Ct), "codigo_terceiros",
            ClienteMessages.CodigoTerceirosFormato);
    }

    [Fact]
    public async Task CLI02_cliente_com_o_endereco_numa_linha_so_completa_os_obrigatorios_para_gravar()
    {
        var f = new ClienteFixture();
        var legado = f.AddClienteLegado(codigo: "000300/01");

        var recusa = await f.Service.UpdateAsync(legado.Id, new UpdateClienteInput { RazaoSocial = "Nova" }, Ct);
        Assert.Equal(["numero", "bairro", "cidade", "uf", "cep"], recusa.Error!.DetailsOrEmpty.Select(d => (string)d["field"]!));

        var completo = await f.Service.UpdateAsync(legado.Id, new UpdateClienteInput
        {
            Endereco = "Rua A", Numero = "1", Bairro = "Centro", Cidade = "Campinas", Uf = "SP", Cep = "13010-000",
        }, Ct);
        Assert.True(completo.IsSuccess);
        Assert.True(legado.EnderecoEmCampos);
    }

    [Fact]
    public async Task CLI02_cadastro_antigo_com_DV_fora_do_padrao_continua_editavel_sem_trocar_o_CNPJ()
    {
        var f = new ClienteFixture();
        var legado = f.AddCliente(cnpj: "11222333000182"); // DV inválido gravado antes da validação

        Assert.True((await f.Service.UpdateAsync(legado.Id, new UpdateClienteInput { Cnpj = "11.222.333/0001-82", RazaoSocial = "Novo nome" }, Ct)).IsSuccess);
        Assert.Equal("Novo nome", legado.RazaoSocial);
        AssertFieldError(await f.Service.UpdateAsync(legado.Id, new UpdateClienteInput { Cnpj = "11222333000183" }, Ct), "cnpj", ClienteMessages.CnpjInvalido);
    }

    [Fact]
    public async Task CLI02_nada_mudou_nada_e_gravado_nem_trilha_nem_evento()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();

        Assert.True((await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { RazaoSocial = cliente.RazaoSocial, Cidade = "Campinas" }, Ct)).IsSuccess);

        Assert.Empty(f.Repository.AuditLogs);
        Assert.Empty(f.Events.Events);
        Assert.Equal(0, f.UnitOfWork.Saves);
    }

    [Fact]
    public async Task CLI02_alterar_cliente_inexistente_ou_de_outra_empresa_e_nao_encontrado()
    {
        var f = new ClienteFixture();
        var outraBu = f.AddCliente(businessUnitId: 2);

        var result = await f.Service.UpdateAsync(outraBu.Id, new UpdateClienteInput { RazaoSocial = "X" }, Ct);

        Assert.Equal((ErrorType.NotFound, "Cliente não encontrado."), (result.Error!.Type, result.Error.Message));
    }

    // ── CLI-08 — origem e trava na origem Integração ──

    [Fact]
    public async Task CLI08_origem_Integracao_sem_vinculo_nem_ciclo_nao_troca_o_codigo_mas_altera_o_Nome_Fantasia()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente(codigo: "000244/04", origem: ClienteOrigem.Integracao); // dado preparado no teste

        var detalhe = (await f.Service.GetAsync(cliente.Id, Ct)).Value;
        Assert.Equal((ClienteOrigem.Integracao, true), (detalhe.Origem, detalhe.CodigoTerceirosBloqueado));
        AssertFieldError(await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { CodigoTerceiros = "245/1" }, Ct), "codigo_terceiros",
            "O Código de Terceiros de Cliente de origem Integração não pode ser alterado.");
        Assert.True((await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { NomeFantasia = "Outra Fantasia" }, Ct)).IsSuccess);
        Assert.Equal(("000244/04", "Outra Fantasia", ClienteOrigem.Integracao), (cliente.CodigoTerceiros, cliente.NomeFantasia, cliente.Origem));
    }

    // ── CLI-03 — consulta e detalhe ──

    [Fact]
    public async Task CLI03_listagem_resolve_pagina_ordenacao_busca_rede_e_UF()
    {
        var f = new ClienteFixture();

        var page = await f.Service.ListAsync(new ClienteListQuery(Page: 0, PageSize: 500, Sort: "senha", Cnpj: "12.abc", Search: " centro  12.345.678/0001-90 ",
            Rede: "244", Uf: "sp, rj", Order: "desc"), Ct);

        Assert.Equal((1, 100), (page.Page, page.PageSize));
        var filter = f.Repository.LastFilter!;
        Assert.Equal(("razao_social", true, "12ABC", 0), (filter.Sort, filter.Descending, filter.Cnpj, filter.Offset));
        Assert.Equal([new ClienteBuscaPalavra("centro", "CENTRO"), new ClienteBuscaPalavra("12.345.678/0001-90", "12345678000190")], filter.Palavras);
        Assert.Equal(("000244", (string?)null, false), (filter.RedeCodigo, filter.RedeCnpjRaiz, filter.RedeInvalida));
        Assert.Equal(["SP", "RJ"], filter.Ufs!);

        await f.Service.ListAsync(new ClienteListQuery(Rede: "12.345.678"), Ct);
        Assert.Equal(((string?)null, "12345678"), (f.Repository.LastFilter!.RedeCodigo, f.Repository.LastFilter.RedeCnpjRaiz));
        await f.Service.ListAsync(new ClienteListQuery(Rede: "1234567"), Ct);
        Assert.True(f.Repository.LastFilter!.RedeInvalida);
    }

    [Fact]
    public async Task CLI03_projeto_ou_contrato_fora_dos_permitidos_devolve_a_lista_vazia_sem_consultar()
    {
        var f = new ClienteFixture();
        f.AddCliente();
        f.Repository.Contratos.Add(new ContratoRef(20, 11, "ATIVO"));
        f.RestrictTo(10);

        Assert.Equal(0, (await f.Service.ListAsync(new ClienteListQuery(ProjetoId: 11), Ct)).Total);
        Assert.Equal(0, (await f.Service.ListAsync(new ClienteListQuery(ContratoId: 20), Ct)).Total);
        Assert.Null(f.Repository.LastFilter);
        Assert.Equal(1, (await f.Service.ListAsync(new ClienteListQuery(), Ct)).Total); // sem filtro: toda a empresa
    }

    [Fact]
    public async Task CLI03_detalhe_com_os_vinculos_e_os_ciclos_so_dos_Projetos_permitidos()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();
        f.AddVinculo(cliente.Id, 10, new DateTime(2027, 1, 1));
        f.AddVinculo(cliente.Id, 11, new DateTime(2026, 1, 1), new DateTime(2026, 12, 31));
        f.Repository.Ciclos.AddRange([
            new ClienteCicloDto(1, "BI-2026-000001", 7, "SN-1", "Impressora", "ATIVO", 10, "P10"),
            new ClienteCicloDto(2, "BI-2026-000002", 8, "SN-2", "Impressora", "ENCERRADO", 11, "P11"),
        ]);

        var todos = (await f.Service.GetAsync(cliente.Id, Ct)).Value;
        Assert.Equal((2, 2, 2), (todos.Vinculos.Count, todos.Ciclos.Count, todos.CiclosTotal));
        Assert.True(todos.VinculosVisiveis);
        Assert.Equal([11, 10], todos.Vinculos.Select(v => v.ProjetoId)); // cronológica, pela Vigência Inicial
        Assert.Equal(("2026-01-01", "2026-12-31"), (todos.Vinculos[0].VigenciaInicial, todos.Vinculos[0].VigenciaFinal));

        f.RestrictTo(10);
        var restrito = (await f.Service.GetAsync(cliente.Id, Ct)).Value;
        Assert.Equal([10], restrito.Vinculos.Select(v => v.ProjetoId));
        Assert.Equal(["BI-2026-000001"], restrito.Ciclos.Select(c => c.CicloCodigo));
        Assert.Equal("Cliente Teste", restrito.RazaoSocial); // os dados cadastrais aparecem para toda a empresa

        f.RestrictTo();
        var semProjeto = (await f.Service.GetAsync(cliente.Id, Ct)).Value;
        Assert.Empty(semProjeto.Vinculos);
        Assert.Empty(semProjeto.Ciclos);
    }

    [Fact]
    public async Task CLI03_sem_consultar_Vinculos_de_Clientes_os_vinculos_nao_aparecem_no_detalhe()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();
        f.AddVinculo(cliente.Id, 10, new DateTime(2027, 1, 1));
        f.SemConsultarVinculos();

        var detalhe = (await f.Service.GetAsync(cliente.Id, Ct)).Value;

        Assert.False(detalhe.VinculosVisiveis);
        Assert.Empty(detalhe.Vinculos);
    }

    // ── CLI-06 — inativação e reativação (bloco B07) ──

    private static ClienteSituacaoInput Justificativa(string? texto = "Loja fechada") => new() { Justificativa = texto };

    [Fact]
    public async Task CLI06_inativa_sem_excluir_e_encerra_os_vinculos_Ativos_pela_regra_na_mesma_gravacao()
    {
        var f = new ClienteFixture(); // hoje: 26/11/2026
        var cliente = f.AddCliente();
        var vigente = f.AddVinculo(cliente.Id, 10, new DateTime(2026, 1, 1));
        var vigenteComFim = f.AddVinculo(cliente.Id, 11, new DateTime(2026, 6, 1), new DateTime(2027, 12, 31));
        var futuro = f.AddVinculo(cliente.Id, 12, new DateTime(2027, 1, 1));
        var vencido = f.AddVinculo(cliente.Id, 13, new DateTime(2026, 1, 1), new DateTime(2026, 10, 31));
        var encerrado = f.AddVinculo(cliente.Id, 14, new DateTime(2026, 1, 1), new DateTime(2026, 3, 31), VinculoClienteStatus.Encerrado);

        var result = await f.Service.InativarAsync(cliente.Id, Justificativa(), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal((ClienteStatus.Inativo, (DateTime?)null), (cliente.Status, cliente.DeletedAt)); // continua na lista
        Assert.Equal(ClienteStatus.Inativo, result.Value.Status);
        Assert.All([vigente, vigenteComFim, futuro, vencido], v => Assert.Equal((VinculoClienteStatus.Encerrado, "Inativação do cliente"), (v.Status, v.Justificativa)));
        Assert.Equal((new DateTime(2026, 11, 26), false), (vigente.VigenciaFinal, vigente.EncerradoAntesDoInicio));
        Assert.Equal(new DateTime(2026, 11, 26), vigenteComFim.VigenciaFinal);
        Assert.Equal((new DateTime(2027, 1, 1), true), (futuro.VigenciaFinal, futuro.EncerradoAntesDoInicio)); // "Encerrado antes do início"
        Assert.False(futuro.VigenteEm(new DateTime(2027, 1, 1)));
        Assert.Equal(new DateTime(2026, 10, 31), vencido.VigenciaFinal); // a Final anterior é mantida
        Assert.Equal((new DateTime(2026, 3, 31), (string?)null), (encerrado.VigenciaFinal, encerrado.Justificativa)); // já Encerrado: não muda

        Assert.Equal(4, f.Repository.AuditLogs.Count(a => a.Action == "encerramento_vinculo_cliente"));
        var inativacao = Assert.Single(f.Repository.AuditLogs, a => a.Action == "inativacao_cliente");
        Assert.Equal("""{"status":"ATIVO"}""", inativacao.OldValues);
        Assert.Equal($$"""{"status":"INATIVO","justificativa":"Loja fechada","vinculos_encerrados":[{{vigente.Id}},{{vencido.Id}},{{vigenteComFim.Id}},{{futuro.Id}}]}""",
            inativacao.NewValues);
        Assert.Equal(4, f.VinculosRepository.Events.Count(e => e.EventType == "vinculo_cliente.encerrado"));
        Assert.Equal("cliente.alterado", Assert.Single(f.Events.Events).EventType);
        Assert.Equal((1, 1), (f.VinculosRepository.Toques, f.UnitOfWork.Transactions)); // a cobertura da loja travada na transação
    }

    [Fact]
    public async Task CLI06_inativacao_recusada_com_ciclo_nao_encerrado_lista_os_ciclos_e_nada_muda()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();
        var vinculo = f.AddVinculo(cliente.Id, 10, new DateTime(2026, 1, 1));
        f.VinculosRepository.CiclosDaLoja[cliente.Id] =
        [
            new CicloDaLojaRow(1, "BI-2026-000001", 10, null, "PENDENTE"),
            new CicloDaLojaRow(2, "BI-2026-000002", 10, null, "ENCERRADO"),
        ];

        var result = await f.Service.InativarAsync(cliente.Id, Justificativa(), Ct);

        Assert.Equal((ErrorType.Conflict, "O cliente não pode ser inativado: tem os ciclos BI-2026-000001 não encerrados.", "CLIENTE_COM_CICLOS_NAO_ENCERRADOS"),
            (result.Error!.Type, result.Error.Message, result.Error.Code));
        var detalhe = Assert.Single(result.Error.DetailsOrEmpty);
        Assert.Equal(("CICLO_NAO_ENCERRADO", "BI-2026-000001"), (detalhe["code"], detalhe["ciclo_codigo"]));
        Assert.Equal(ClienteStatus.Ativo, cliente.Status);
        Assert.Equal(VinculoClienteStatus.Ativo, vinculo.Status);
        Assert.DoesNotContain(f.Repository.AuditLogs, a => a.Action == "inativacao_cliente");
    }

    [Fact]
    public async Task CLI06_cliente_cujo_unico_ciclo_esta_Encerrado_e_inativado()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();
        f.VinculosRepository.CiclosDaLoja[cliente.Id] = [new CicloDaLojaRow(1, "BI-2026-000001", 10, null, "ENCERRADO")];

        Assert.True((await f.Service.InativarAsync(cliente.Id, Justificativa(), Ct)).IsSuccess);
        Assert.Equal(ClienteStatus.Inativo, cliente.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task CLI06_inativar_e_reativar_sem_justificativa_sao_recusados(string? texto)
    {
        var f = new ClienteFixture();
        var ativo = f.AddCliente();
        AssertFieldError(await f.Service.InativarAsync(ativo.Id, Justificativa(texto), Ct), "justificativa", "Informe a justificativa.");
        Assert.Equal(ClienteStatus.Ativo, ativo.Status);

        var inativo = f.AddCliente(cnpj: "11444777000161", codigo: "000002/01");
        inativo.Inativar();
        AssertFieldError(await f.Service.ReativarAsync(inativo.Id, Justificativa(texto), Ct), "justificativa", "Informe a justificativa.");
        AssertFieldError(await f.Service.ReativarAsync(inativo.Id, Justificativa(new string('x', 1001)), Ct), "justificativa",
            "O campo Justificativa permite no máximo 1000 caracteres.");
        Assert.Equal(ClienteStatus.Inativo, inativo.Status);
    }

    [Fact]
    public async Task CLI06_transicao_que_nao_cabe_na_situacao_atual_e_recusada()
    {
        var f = new ClienteFixture();
        var ativo = f.AddCliente();
        var inativo = f.AddCliente(cnpj: "11444777000161", codigo: "000002/01");
        inativo.Inativar();

        var reativarAtivo = await f.Service.ReativarAsync(ativo.Id, Justificativa(), Ct);
        var inativarInativo = await f.Service.InativarAsync(inativo.Id, Justificativa(), Ct);

        Assert.Equal((ErrorType.Validation, "Transição de situação não permitida para o cliente."), (reativarAtivo.Error!.Type, reativarAtivo.Error.Message));
        Assert.Equal("Transição de situação não permitida para o cliente.", inativarInativo.Error!.Message);
        Assert.Equal(ErrorType.NotFound, (await f.Service.InativarAsync(999, Justificativa(), Ct)).Error!.Type);
    }

    [Fact]
    public async Task CLI06_reativa_com_justificativa_e_os_vinculos_encerrados_continuam_encerrados()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();
        var vinculo = f.AddVinculo(cliente.Id, 10, new DateTime(2026, 1, 1));
        Assert.True((await f.Service.InativarAsync(cliente.Id, Justificativa(), Ct)).IsSuccess);

        var result = await f.Service.ReativarAsync(cliente.Id, Justificativa("Voltou a ser atendido"), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(ClienteStatus.Ativo, cliente.Status);
        Assert.Equal(VinculoClienteStatus.Encerrado, vinculo.Status);
        var reativacao = Assert.Single(f.Repository.AuditLogs, a => a.Action == "reativacao_cliente");
        Assert.Equal("""{"status":"ATIVO","justificativa":"Voltou a ser atendido"}""", reativacao.NewValues);
        Assert.Equal(["cliente.alterado", "cliente.alterado"], f.Events.Events.Select(e => e.EventType));
    }

    [Fact]
    public async Task CLI06_reativacao_confere_de_novo_a_unicidade_do_codigo_e_de_CNPJ_e_endereco()
    {
        var f = new ClienteFixture();
        var inativo = f.AddCliente(codigo: "000244/04");
        inativo.Inativar();
        f.AddClienteLegado(cnpj: "11444777000161", codigo: "244/4"); // o mesmo código gravado sem os zeros (anterior à CLI-01)

        var codigo = await f.Service.ReativarAsync(inativo.Id, Justificativa(), Ct);
        Assert.Equal((ErrorType.Conflict, "O Código de Terceiros 000244/04 já pertence ao cliente Cliente Legado."),
            (codigo.Error!.Type, codigo.Error.Message));

        var semCodigo = f.AddCliente(cnpj: "11222333000181", endereco: "Rua B", numero: "7", codigo: null);
        semCodigo.Inativar();
        f.AddCliente(cnpj: "11222333000181", endereco: "RUA B", numero: "7", codigo: "000300/01"); // mesmo CNPJ e endereço
        Assert.Equal(ClienteMessages.CnpjEnderecoRepetido, (await f.Service.ReativarAsync(semCodigo.Id, Justificativa(), Ct)).Error!.Message);
        Assert.Equal(ClienteStatus.Inativo, inativo.Status);
        Assert.Equal(ClienteStatus.Inativo, semCodigo.Status);
    }

    // ── CLI-07 (bloco B08): avisos, "Código da loja na planilha" e o filtro "Sem Código de Terceiros" (as rotas antigas dos vínculos saíram) ──

    [Fact]
    public async Task CLI07_detalhe_traz_os_avisos_o_codigo_da_loja_na_planilha_e_a_observacao()
    {
        var f = new ClienteFixture();
        var legado = f.AddClienteLegado(cnpj: "11444777000161", codigo: null);
        legado.CodigoLojaPlanilha = "0012";
        legado.LocalidadeOrigemId = 15;
        legado.Observacao = Cliente.ObservacaoConvertidoEmLojas;
        var completo = f.AddCliente(codigo: "000300/01");

        var detalhe = (await f.Service.GetAsync(legado.Id, Ct)).Value;
        Assert.Equal([Cliente.AvisoEnderecoACompletar, Cliente.AvisoCodigoTerceirosObrigatorio], detalhe.Avisos);
        Assert.Equal(("0012", 15, "Convertido em lojas"), (detalhe.CodigoLojaPlanilha, detalhe.LocalidadeOrigemId, detalhe.Observacao));
        Assert.Empty((await f.Service.GetAsync(completo.Id, Ct)).Value.Avisos!);
    }

    [Fact]
    public async Task CLI07_filtro_sem_codigo_de_terceiros_chega_ao_repositorio()
    {
        var f = new ClienteFixture();
        await f.Service.ListAsync(new ClienteListQuery(SemCodigoTerceiros: true), Ct);
        Assert.True(f.Repository.LastFilter!.SemCodigoTerceiros);
        await f.Service.ListAsync(new ClienteListQuery(), Ct);
        Assert.False(f.Repository.LastFilter!.SemCodigoTerceiros);
    }

    [Fact]
    public void Optional_distingue_nao_enviado_de_null()
    {
        Assert.False(new UpdateClienteInput().RazaoSocial.HasValue);
        Assert.True(new UpdateClienteInput { NomeFantasia = null }.NomeFantasia.HasValue);
        Assert.False(Optional<string?>.Unset.HasValue);
    }
}
