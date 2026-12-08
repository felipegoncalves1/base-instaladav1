using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.SolicitacoesOe;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B13 — regras puras do recebimento (ABI-01) e da fila (ABI-02): a credencial técnica (chave, carimbo de tempo de 5 minutos e assinatura do
/// corpo), a leitura e a conferência da estrutura de cada tipo, os dados da fila tirados da solicitação e a contagem de 3 dias.
/// </summary>
public sealed class SolicitacoesOeB13Tests
{
    private const string Chave = "oe_chave";
    private const string Segredo = "segredo";
    private static readonly DateTime Agora = new(2026, 11, 23, 13, 1, 0, DateTimeKind.Utc);

    private static IntegracaoOeConfiguracao Configuracao(bool gerada = true) =>
        new(true, gerada ? IntegracaoOeCredencial.Hash(Chave) : null, gerada ? "cifrado" : null, "02:00", null);

    private static SolicitacaoOeChamada Chamada(string corpo, string? chave = Chave, string? carimbo = null, string? assinatura = null)
    {
        var instante = carimbo ?? new DateTimeOffset(Agora).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new SolicitacaoOeChamada(corpo, chave, assinatura ?? IntegracaoOeCredencial.Assinar(instante, corpo, Segredo), instante, null);
    }

    private static string? Conferir(SolicitacaoOeChamada chamada, bool gerada = true) =>
        IntegracaoOeCredencial.Conferir(Configuracao(gerada), chamada, Agora, _ => Segredo);

    // ── Credencial ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Credencial_valida_com_carimbo_Unix_ou_ISO_com_fuso_dentro_de_5_minutos()
    {
        Assert.Null(Conferir(Chamada("{}")));
        Assert.Null(Conferir(Chamada("{}", carimbo: "2026-11-23T10:05:00-03:00"))); // 4 minutos depois
        Assert.Null(Conferir(Chamada("{}", carimbo: "2026-11-23T12:56:01Z"))); // 4m59s antes
        Assert.Equal(IntegracaoOeCredencial.CarimboForaDoPrazo, Conferir(Chamada("{}", carimbo: "2026-11-23T12:55:59Z")));
        Assert.Equal(IntegracaoOeCredencial.CarimboForaDoPrazo, Conferir(Chamada("{}", carimbo: "2026-11-23T10:00:00"))); // sem fuso
        Assert.Equal(IntegracaoOeCredencial.CarimboForaDoPrazo, Conferir(Chamada("{}", carimbo: "amanhã")));
    }

    [Fact]
    public void Credencial_recusada_sem_chave_chave_errada_sem_assinatura_assinatura_de_outro_corpo_e_sem_credencial_gerada()
    {
        Assert.Equal(IntegracaoOeCredencial.SemChave, Conferir(Chamada("{}", chave: null)));
        Assert.Equal(IntegracaoOeCredencial.ChaveErrada, Conferir(Chamada("{}", chave: "oe_outra")));
        Assert.Equal(IntegracaoOeCredencial.SemAssinatura, Conferir(Chamada("{}", assinatura: "")));
        var assinadaOutroCorpo = Chamada("{\"a\":1}");
        Assert.Equal(IntegracaoOeCredencial.AssinaturaInvalida, Conferir(assinadaOutroCorpo with { Corpo = "{\"a\":2}" }));
        // O carimbo entra na assinatura: trocar o carimbo (dentro da janela) invalida.
        var chamada = Chamada("{}");
        var outroCarimbo = new DateTimeOffset(Agora).AddSeconds(-10).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(IntegracaoOeCredencial.AssinaturaInvalida, Conferir(chamada with { CarimboTempo = outroCarimbo }));
        Assert.Equal(IntegracaoOeCredencial.SemCredencialGerada, Conferir(Chamada("{}"), gerada: false));
        Assert.StartsWith("sha256=", IntegracaoOeCredencial.Assinar("1", "{}", Segredo), StringComparison.Ordinal);
    }

    [Fact]
    public void Chave_e_segredo_gerados_sao_diferentes_a_cada_vez_e_o_horario_e_HH_mm()
    {
        var (chave1, segredo1) = IntegracaoOeCredencial.Gerar();
        var (chave2, segredo2) = IntegracaoOeCredencial.Gerar();
        Assert.NotEqual(chave1, chave2);
        Assert.NotEqual(segredo1, segredo2);
        Assert.StartsWith("oe_", chave1, StringComparison.Ordinal);
        Assert.Equal(64, segredo1.Length);
        Assert.Equal(64, IntegracaoOeCredencial.Hash(chave1).Length);
        Assert.True(IntegracaoOeCredencial.HorarioValido("00:00"));
        Assert.True(IntegracaoOeCredencial.HorarioValido("23:59"));
        Assert.False(IntegracaoOeCredencial.HorarioValido("24:00"));
        Assert.False(IntegracaoOeCredencial.HorarioValido("2:00"));
        Assert.False(IntegracaoOeCredencial.HorarioValido(null));
    }

    // ── Leitura e estrutura ─────────────────────────────────────────────────────────────────────────────────────────

    private static JsonObject Corpo(string tipo, JsonObject dados, string? relacionada = null, string? justificativa = null, JsonArray? documentos = null)
    {
        var corpo = new JsonObject
        {
            ["numeroSolicitacao"] = 100,
            ["versao"] = "2",
            ["tipoOperacao"] = tipo,
            ["codigoTenant"] = "t1",
            ["responsavelOe"] = new JsonObject { ["nome"] = "Fulano", ["login"] = "fulano" },
            ["abertaEm"] = "2026-11-20T13:00:00.750Z",
            ["versaoRegistradaEm"] = "2026-11-21T08:00:00",
            ["itens"] = new JsonArray(
                new JsonObject { ["idCicloOe"] = "OE-D", ["numeroSerie"] = "sn  1", ["papel"] = "destino" },
                new JsonObject { ["idCicloOe"] = "OE-O", ["numeroSerie"] = "sn 2", ["cicloId"] = "12", ["papel"] = "ORIGEM" }),
            ["dadosPropostos"] = dados,
            ["cadastros"] = new JsonObject
            {
                ["projeto"] = new JsonObject { ["codigo"] = "prj-9" },
                ["loja"] = new JsonObject { ["codigoTerceiros"] = "123/4", ["nomeFantasia"] = "Loja Quatro" },
                ["contrato"] = new JsonObject { ["numero"] = "CT-9" },
            },
        };
        if (relacionada is not null) corpo["solicitacaoRelacionada"] = relacionada;
        if (justificativa is not null) corpo["justificativa"] = justificativa;
        if (documentos is not null) corpo["documentos"] = documentos;
        return corpo;
    }

    [Fact]
    public void Leitura_le_o_cabecalho_converte_as_datas_para_Sao_Paulo_e_tira_os_dados_da_fila()
    {
        var leitura = SolicitacaoOeLeitor.Ler(Corpo(SolicitacaoOeTipo.Encerramento,
            new JsonObject { ["dataEncerramento"] = "2026-11-19", ["motivo"] = "Fim" }).ToJsonString());
        Assert.Empty(leitura.Erros);
        var e = leitura.Entrada!;
        Assert.Equal(("100", 2, "T1"), (e.NumeroSolicitacao, e.Versao, e.CodigoTenant));
        Assert.Equal(new DateTime(2026, 11, 20, 10, 0, 0), e.AbertaEm); // 13:00 UTC = 10:00 em São Paulo, sem fração
        Assert.Equal(new DateTime(2026, 11, 21, 8, 0, 0), e.VersaoRegistradaEm); // sem fuso = horário de São Paulo
        Assert.Equal(("OE-O", 12, "SN 2", "ORIGEM"), (e.ItemPrincipal.IdCicloOe, e.ItemPrincipal.CicloId, e.ItemPrincipal.NumeroSerie, e.ItemPrincipal.Papel));
        Assert.Equal("SN 1", e.Itens[0].NumeroSerie);
        Assert.Equal(("PRJ-9", "CT-9", "000123/04", "Loja Quatro"), (e.ProjetoCodigo, e.NumeroContrato, e.LojaCodigoTerceiros, e.LojaNome));
        Assert.Null(e.NumeroSerieProposto);
    }

    [Fact]
    public void Dados_propostos_tem_precedencia_sobre_os_cadastrais_e_o_Ativo_proposto_vem_da_inclusao_e_da_troca_tecnica()
    {
        var inclusao = SolicitacaoOeLeitor.Ler(Corpo(SolicitacaoOeTipo.InclusaoCiclo, new JsonObject
        {
            ["numeroSerie"] = "abc  9", ["partNumber"] = "PN-1", ["codigoProjeto"] = "prj-1", ["status"] = "pendente",
        }).ToJsonString()).Entrada!;
        Assert.Equal(("PRJ-1", "PN-1", "ABC 9"), (inclusao.ProjetoCodigo, inclusao.ModeloPartNumber, inclusao.NumeroSerieProposto));

        var troca = SolicitacaoOeLeitor.Ler(Corpo(SolicitacaoOeTipo.TrocaTecnica, new JsonObject
        {
            ["numeroSerieNovo"] = "nova 1", ["partNumberNovo"] = "PN-2", ["statusCicloNovo"] = "EM_IMPLANTACAO", ["codigoTerceiros"] = "5/1",
            ["codigoProjeto"] = "PRJ-1", ["numeroContrato"] = "CT-1", ["dataDevolucaoSubstituida"] = "2026-11-19", ["motivoDevolucaoSubstituida"] = "Defeito",
        }).ToJsonString()).Entrada!;
        Assert.Equal(("NOVA 1", "PN-2", "000005/01"), (troca.NumeroSerieProposto, troca.ModeloPartNumber, troca.LojaCodigoTerceiros));
    }

    public static TheoryData<string, string, string[]> CamposDoTipo() => new()
    {
        { SolicitacaoOeTipo.InclusaoCiclo, "{}", ["dadosPropostos.numeroSerie", "dadosPropostos.partNumber", "dadosPropostos.codigoProjeto", "dadosPropostos.status"] },
        { SolicitacaoOeTipo.MudancaStatus, """{"statusNovo":"ATIVO"}""", ["dadosPropostos.dataEfetiva", "dadosPropostos.dataImplantacao"] },
        { SolicitacaoOeTipo.MudancaStatus, """{"statusNovo":"ENCERRADO","dataEfetiva":"2026-11-19"}""", ["dadosPropostos.motivo"] },
        { SolicitacaoOeTipo.Devolucao, """{"statusNovo":"EM_PROCESSO_DEVOLUCAO"}""", ["dadosPropostos.motivoDevolucao", "dadosPropostos.dataSolicitacaoDevolucao"] },
        { SolicitacaoOeTipo.Devolucao, """{"statusNovo":"DEVOLVIDO","motivoDevolucao":"x","dataDevolucao":"2026-11-19","nfDevolucao":{"numero":"1"}}""",
            ["dadosPropostos.nfDevolucao.serie", "dadosPropostos.nfDevolucao.dataEmissao", "dadosPropostos.nfDevolucao.chaveAcesso", "documentos"] },
        { SolicitacaoOeTipo.Encerramento, """{"dataEncerramento":"19/11/2026"}""", ["dadosPropostos.dataEncerramento", "dadosPropostos.motivo"] },
        { SolicitacaoOeTipo.Cancelamento, "{}", ["dadosPropostos.dataCancelamento", "dadosPropostos.motivo"] },
        { SolicitacaoOeTipo.TrocaTecnica, """{"statusCicloNovo":"ATIVO"}""",
            ["dadosPropostos.numeroSerieNovo", "dadosPropostos.partNumberNovo", "dadosPropostos.dataImplantacao", "dadosPropostos.codigoTerceiros",
             "dadosPropostos.codigoProjeto", "dadosPropostos.numeroContrato", "dadosPropostos.dataDevolucaoSubstituida", "dadosPropostos.motivoDevolucaoSubstituida"] },
        { SolicitacaoOeTipo.RetiradaCobranca, "{}", ["dadosPropostos.dataRetirada", "justificativa"] },
        { SolicitacaoOeTipo.CorrecaoDados, "{}", ["dadosPropostos"] },
        { SolicitacaoOeTipo.CorrecaoDados, """{"nfDevolucao":{"numero":"1","serie":"1","dataEmissao":"2026-11-19","chaveAcesso":"x"}}""", ["documentos"] },
        { SolicitacaoOeTipo.MudancaVinculo, "{}", ["dadosPropostos", "dadosPropostos.dataEfetiva"] },
        { SolicitacaoOeTipo.TrocaEndereco, """{"statusDestino":"EM_IMPLANTACAO"}""",
            ["dadosPropostos.codigoTerceirosDestino", "dadosPropostos.dataSaidaLocalidadeOrigem", "dadosPropostos.idCicloOeDestino", "dadosPropostos.statusDestino"] },
        { SolicitacaoOeTipo.DesistenciaTrocaEndereco, "{}", ["solicitacaoRelacionada", "justificativa"] },
    };

    [Theory]
    [MemberData(nameof(CamposDoTipo))]
    public void Estrutura_confere_os_campos_obrigatorios_de_cada_tipo(string tipo, string dados, string[] campos)
    {
        var leitura = SolicitacaoOeLeitor.Ler(Corpo(tipo, JsonNode.Parse(dados)!.AsObject()).ToJsonString());
        Assert.Null(leitura.Entrada);
        Assert.Equal(campos, leitura.Erros.Select(e => (string)e["field"]!).ToArray());
        Assert.Equal(("100", 2, tipo, "T1"), (leitura.Numero, leitura.Versao, leitura.Tipo, leitura.CodigoTenant));
    }

    [Fact]
    public void Estrutura_valida_de_cada_tipo_completo()
    {
        var nf = new JsonObject { ["numero"] = "1", ["serie"] = "1", ["dataEmissao"] = "2026-11-19", ["chaveAcesso"] = new string('3', 44) };
        var xml = new JsonArray(new JsonObject { ["tipo"] = "nf_devolucao_xml", ["conteudo"] = "<nfeProc/>" });
        var validos = new (string Tipo, JsonObject Dados, string? Relacionada, string? Justificativa, JsonArray? Documentos)[]
        {
            (SolicitacaoOeTipo.MudancaStatus, new JsonObject { ["statusNovo"] = "EM_IMPLANTACAO", ["dataEfetiva"] = "2026-11-19" }, null, null, null),
            (SolicitacaoOeTipo.Devolucao, new JsonObject { ["statusNovo"] = "DEVOLVIDO", ["motivoDevolucao"] = "x", ["dataDevolucao"] = "2026-11-19",
                ["nfDevolucao"] = nf.DeepClone() }, null, null, (JsonArray)xml.DeepClone()),
            (SolicitacaoOeTipo.Cancelamento, new JsonObject { ["dataCancelamento"] = "2026-11-19", ["motivo"] = "x" }, null, null, null),
            (SolicitacaoOeTipo.RetiradaCobranca, new JsonObject { ["dataRetirada"] = "2026-11-19" }, null, "Retirada no OE", null),
            (SolicitacaoOeTipo.CorrecaoDados, new JsonObject { ["dataImplantacao"] = "2026-11-02" }, null, null, null),
            (SolicitacaoOeTipo.MudancaVinculo, new JsonObject { ["numeroContrato"] = "CT-2", ["dataEfetiva"] = "2026-11-19" }, null, null, null),
            (SolicitacaoOeTipo.TrocaEndereco, new JsonObject { ["codigoTerceirosDestino"] = "1/1", ["dataSaidaLocalidadeOrigem"] = "2026-11-19",
                ["idCicloOeDestino"] = "OE-2", ["statusDestino"] = "ATIVO", ["dataImplantacao"] = "2026-11-19" }, null, null, null),
            (SolicitacaoOeTipo.DesistenciaTrocaEndereco, new JsonObject(), "200", "Desistiu", null),
        };
        foreach (var (tipo, dados, relacionada, justificativa, documentos) in validos)
        {
            var leitura = SolicitacaoOeLeitor.Ler(Corpo(tipo, dados, relacionada, justificativa, documentos).ToJsonString());
            Assert.True(leitura.Erros.Count == 0, $"{tipo}: {string.Join("; ", leitura.Erros.Select(e => e["message"]))}");
        }
    }

    [Fact]
    public void Estrutura_recusa_corpo_que_nao_e_objeto_chave_repetida_documento_ilegivel_ou_com_DTD_e_limites()
    {
        foreach (var corpo in new[] { "", "[]", "\"texto\"", "{\"a\":1,\"a\":2}", "{" })
            Assert.Equal("corpo", (string)Assert.Single(SolicitacaoOeLeitor.Ler(corpo).Erros)["field"]!);

        var comDtd = new JsonArray(new JsonObject
        {
            ["tipo"] = "NF_ENVIO_XML",
            ["conteudo"] = "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]><x>&e;</x>",
        });
        var leitura = SolicitacaoOeLeitor.Ler(Corpo(SolicitacaoOeTipo.Cancelamento,
            new JsonObject { ["dataCancelamento"] = "2026-11-19", ["motivo"] = "x" }, documentos: comDtd).ToJsonString());
        Assert.Equal("documentos[0].conteudo", (string)Assert.Single(leitura.Erros)["field"]!);

        var longo = Corpo(SolicitacaoOeTipo.Cancelamento, new JsonObject { ["dataCancelamento"] = "2026-11-19", ["motivo"] = "x" });
        longo["numeroSolicitacao"] = new string('9', 61);
        longo["dependeDe"] = new JsonArray("100", "99", "99");
        var erros = SolicitacaoOeLeitor.Ler(longo.ToJsonString()).Erros;
        Assert.Equal("numeroSolicitacao", (string)Assert.Single(erros)["field"]!);

        var dependencias = Corpo(SolicitacaoOeTipo.Cancelamento, new JsonObject { ["dataCancelamento"] = "2026-11-19", ["motivo"] = "x" });
        dependencias["dependeDe"] = new JsonArray("100", "99", "99", "98");
        Assert.Equal(["99", "98"], SolicitacaoOeLeitor.Ler(dependencias.ToJsonString()).Entrada!.DependeDe); // sem repetição e sem ela mesma
    }

    // ── Fila: contagem de 3 dias ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Atrasada_depois_de_mais_de_3_dias_corridos_sem_decisao_e_a_idade_em_dias_inteiros()
    {
        var aberta = new DateTime(2026, 11, 20, 10, 0, 0);
        Assert.True(SolicitacaoOeIndicador.EstaAtrasada(SolicitacaoOeSituacao.AguardandoAnalise, aberta, new DateTime(2026, 11, 23, 10, 1, 0)));
        Assert.False(SolicitacaoOeIndicador.EstaAtrasada(SolicitacaoOeSituacao.AguardandoAnalise, aberta, new DateTime(2026, 11, 23, 10, 0, 0)));
        Assert.True(SolicitacaoOeIndicador.EstaAtrasada(SolicitacaoOeSituacao.ConflitoVersao, aberta, new DateTime(2026, 11, 24)));
        Assert.False(SolicitacaoOeIndicador.EstaAtrasada(SolicitacaoOeSituacao.Confirmada, aberta, new DateTime(2026, 12, 24)));
        Assert.False(SolicitacaoOeIndicador.EstaAtrasada(SolicitacaoOeSituacao.Recusada, aberta, new DateTime(2026, 12, 24)));
        Assert.Equal(3, SolicitacaoOeIndicador.IdadeEmDias(aberta, new DateTime(2026, 11, 23, 10, 1, 0)));
        Assert.Equal(2, SolicitacaoOeIndicador.IdadeEmDias(aberta, new DateTime(2026, 11, 23, 9, 59, 0)));
        Assert.Equal(0, SolicitacaoOeIndicador.IdadeEmDias(aberta, aberta.AddHours(-1)));
        Assert.Equal(["AGUARDANDO_ANALISE", "EM_REANALISE", "AGUARDANDO_CORRECAO_OE", "CONFLITO_VERSAO"], SolicitacaoOeSituacao.PadraoDaFila);
        Assert.Equal("Obsoleta — desistência recebida", SolicitacaoOeIndicador.Label(SolicitacaoOeIndicador.Obsoleta));
    }
}
