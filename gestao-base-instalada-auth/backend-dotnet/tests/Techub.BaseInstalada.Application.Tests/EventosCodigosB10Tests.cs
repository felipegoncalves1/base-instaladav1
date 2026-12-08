using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B10 — peças puras: a estrutura do estado operacional do ciclo (ABI-14) com o Código do Produto do Modelo (AJ-ABI-01), o evento gravado na
/// transação (falha = operação não registrada) e sem a máscara no estado, a normalização do número de série e o relatório de verificação da ABI-12.
/// </summary>
public sealed class EventosCodigosB10Tests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static BaseInstaladaCiclo Ciclo() => new()
    {
        BusinessUnitId = 1, CicloCodigo = "BI-2026-000123", AtivoId = 55, ClienteId = 10, ProjetoId = 20, ContratoId = 30, Status = CicloStatus.Ativo,
        DataInicio = new DateTime(2026, 7, 1), DataAtivacao = new DateTime(2026, 7, 20), NfSaida = "123", Version = 5,
        UpdatedAt = new DateTime(2026, 7, 20, 10, 0, 0), UltimoStatusEm = new DateTime(2026, 7, 20, 10, 0, 0),
    };

    private static CicloEstadoRelacionados Relacionados(string? codigoLoja = "000244/04", string? codigoProduto = "PRD-10") => new("BU1",
        new CicloEstadoAtivo(55, "SN-1", "ATIVO", "Ativo do M1", new CicloEstadoModelo(7, "PN-001", codigoProduto, "M1", "Fabricante F", "Tecnologia T")),
        new CicloEstadoProjeto(20, "PRJ01", "Projeto 1", new DateTime(2026, 1, 1), null),
        new CicloEstadoContrato(30, "CT-01", "CONTRATO"),
        new CicloEstadoLoja(10, codigoLoja, "Rede X Ltda", "Loja Centro", "11222333000181", "Rua A", "10", null, "Centro", "São Paulo", "SP", "01001-000"),
        null);

    [Fact]
    public void AJ_ABI_01_o_bloco_do_Modelo_leva_o_Codigo_do_Produto_e_nao_leva_o_Tipo_de_Ativo()
    {
        var estado = CicloEstadoOperacional.Montar(Ciclo(), Relacionados(), TimeSpan.FromHours(-3));
        var modelo = estado["cadastros"]!["modelo"]!.AsObject();
        Assert.Equal("PRD-10", modelo["codigoProduto"]!.GetValue<string>());
        Assert.Equal("PN-001", modelo["partNumber"]!.GetValue<string>());
        Assert.Equal(["id", "partNumber", "codigoProduto", "nome", "fabricante", "tecnologia"], modelo.Select(p => p.Key));
        Assert.DoesNotContain("tipoAtivo", estado.ToJsonString(), StringComparison.Ordinal);

        // O Modelo ainda sem Código do Produto (antes da conversão da CAT-05): o campo vai vazio — nada é inventado.
        var semCodigo = CicloEstadoOperacional.Montar(Ciclo(), Relacionados(codigoProduto: "  "), TimeSpan.FromHours(-3));
        Assert.Null(semCodigo["cadastros"]!["modelo"]!["codigoProduto"]);
    }

    [Fact]
    public void ABI_14_estrutura_do_estado_com_os_grupos_a_versao_e_as_datas()
    {
        var estado = CicloEstadoOperacional.Montar(Ciclo(), Relacionados(), TimeSpan.FromHours(-3));
        Assert.Equal(["identificacao", "ativo", "vinculos", "status", "datasDocumentos", "relacionamentos", "controle", "cadastros"], estado.Select(p => p.Key));
        Assert.Equal(5, estado["controle"]!["versao"]!.GetValue<int>());
        Assert.Equal("2026-07-20T13:00:00.000Z", estado["controle"]!["ultimaAlteracaoEm"]!.GetValue<string>()); // horário de São Paulo → UTC
        Assert.Equal(("2026-07-01", "2026-07-20"), (estado["datasDocumentos"]!["dataInicio"]!.GetValue<string>(),
            estado["datasDocumentos"]!["dataImplantacao"]!.GetValue<string>()));
        Assert.Null(estado["identificacao"]!["idCicloOe"]); // ABI-01 ainda não existe
        Assert.Null(estado["cadastros"]!["aditivo"]); // ABI-13 ainda não existe
        Assert.Equal("""{"codigoTerceiros":"000244/04","codigoTerceirosPendente":false}""", estado["vinculos"]!["loja"]!.ToJsonString());
    }

    [Fact]
    public void ABI_14_loja_sem_Codigo_de_Terceiros_vai_com_o_codigo_vazio_e_pendente_nos_dois_lugares()
    {
        var estado = CicloEstadoOperacional.Montar(Ciclo(), Relacionados(codigoLoja: null), TimeSpan.FromHours(-3));
        Assert.Equal("""{"codigoTerceiros":null,"codigoTerceirosPendente":true}""", estado["vinculos"]!["loja"]!.ToJsonString());
        Assert.True(estado["cadastros"]!["loja"]!["codigoTerceirosPendente"]!.GetValue<bool>());
        Assert.Null(estado["cadastros"]!["loja"]!["codigoTerceiros"]);
    }

    private static (DomainEventService Service, FakeDomainEventStore Store) Eventos(bool strict = false)
    {
        var store = new FakeDomainEventStore();
        var bu = new BusinessUnitContext();
        bu.Activate(1);
        return (Fakes.DomainEvents(store, bu, new FixedClock(new DateTime(2026, 12, 1, 10, 0, 0)), strict), store);
    }

    [Fact]
    public async Task ABI_14_evento_na_transacao_falha_vira_operacao_nao_registrada_e_nenhum_erro_e_ignorado()
    {
        var (service, store) = Eventos(strict: true);
        var recusado = await Assert.ThrowsAsync<OperationNotRecordedException>(() =>
            service.AddAsync(new DomainEventRequest("ciclo.inventado", "ciclo", 1) { BusinessUnitId = 1 }, Ct));
        Assert.Equal("Não foi possível registrar a operação. Tente de novo.", recusado.Message);
        Assert.Empty(store.Events);

        await service.AddAsync(new DomainEventRequest("ciclo.status_alterado", "ciclo", 1) { BusinessUnitId = 1 }, Ct);
        Assert.Single(store.Events); // acrescentado ao contexto (vai para o banco no SaveChanges da operação)
    }

    [Fact]
    public async Task ABI_14_o_estado_operacional_vai_sem_a_mascara_e_o_resto_do_data_continua_mascarado()
    {
        var (service, store) = Eventos();
        var estado = new JsonObject { ["cadastros"] = new JsonObject { ["loja"] = new JsonObject { ["cnpj"] = "11222333000181" } },
            ["ativo"] = new JsonObject { ["numeroSerie"] = "12345678901" } };
        await service.AddAsync(new DomainEventRequest("ciclo.alterado", "ciclo", 1)
        {
            BusinessUnitId = 1,
            Payload = new JsonObject { ["cnpj"] = "11222333000181", ["estadoOperacional"] = estado },
            SemMascara = CicloEventos.SemMascara,
        }, Ct);
        var data = JsonNode.Parse(Assert.Single(store.Events).PayloadJson)!["data"]!;
        Assert.Equal("**********0181", data["cnpj"]!.GetValue<string>());
        Assert.Equal("11222333000181", data["estadoOperacional"]!["cadastros"]!["loja"]!["cnpj"]!.GetValue<string>());
        Assert.Equal("12345678901", data["estadoOperacional"]!["ativo"]!["numeroSerie"]!.GetValue<string>()); // não vira "CPF" mascarado
        Assert.Equal(["cnpj", "estadoOperacional"], data.AsObject().Select(p => p.Key)); // no mesmo lugar
    }

    [Theory]
    [InlineData("  abc   123 ", "ABC 123")]
    [InlineData("ABC 123", "ABC 123")]
    [InlineData("sn-1", "SN-1")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void ABI_12_numero_de_serie_sem_espacos_nas_pontas_em_maiusculas_e_com_espacos_simples(string? valor, string? esperado) =>
        Assert.Equal(esperado, Ativo.NormalizarNumeroSerie(valor));

    [Fact]
    public void ABI_12_relatorio_so_com_as_regras_desta_historia()
    {
        var contratos = new[]
        {
            new ContratoConversaoRow(1, 1, "BU1", 10, new string('C', 60)),
            new ContratoConversaoRow(2, 1, "BU1", 10, "CT-01"),
            new ContratoConversaoRow(3, 1, "BU1", 10, " ct-01"),
            new ContratoConversaoRow(4, 1, "BU1", 11, "CT-01"), // outro Projeto: não repete
        };
        var ativos = new[]
        {
            new AtivoConversaoRow(1, 1, "BU1", "ABC 123", "ATIVO", false),
            new AtivoConversaoRow(2, 1, "BU1", "abc  123", "INATIVO", false),
            new AtivoConversaoRow(3, 2, "BU2", "ABC 123", "ATIVO", false), // outra empresa: não repete
            new AtivoConversaoRow(4, 1, "BU1", "ABC 123", "ATIVO", true), // excluído: fora
            new AtivoConversaoRow(5, 1, "BU1", new string('S', 101), "ATIVO", false),
        };
        var itens = AtivoConversaoRelatorio.Gerar(contratos, ativos);
        Assert.Equal([("Ativo", 1), ("Ativo", 2), ("Ativo", 5), ("Contrato", 1), ("Contrato", 2), ("Contrato", 3)], itens.Select(i => (i.Cadastro, i.Id)));
        Assert.Equal(["NUMERO_SERIE_TAMANHO"], itens[2].Motivos);
        Assert.Equal(["NUMERO_CONTRATO_TAMANHO"], itens[3].Motivos);
        Assert.Equal(["NUMERO_CONTRATO_REPETIDO"], itens[4].Motivos);

        Assert.True(AtivoConversaoRelatorio.SerieMuda(ativos[1]));
        Assert.False(AtivoConversaoRelatorio.SerieMuda(ativos[0]));
        Assert.False(AtivoConversaoRelatorio.SerieMuda(ativos[3])); // excluído: o número não é normalizado
        Assert.True(AtivoConversaoRelatorio.ContratoMuda(contratos[2]));
        Assert.Equal(("BAIXADO", "BAIXADO", "ATIVO", (string?)null), (AtivoConversaoRelatorio.StatusConvertido("INATIVO"),
            AtivoConversaoRelatorio.StatusConvertido("DESCARTADO"), AtivoConversaoRelatorio.StatusConvertido("EM_MANUTENCAO"),
            AtivoConversaoRelatorio.StatusConvertido("ATIVO")));
    }
}
