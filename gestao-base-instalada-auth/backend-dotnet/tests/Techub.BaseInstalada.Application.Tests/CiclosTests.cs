using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Ciclos;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>Regras puras da etapa 5: XML da NF-e, toBool, parseIds/validarDadosEncerramento do lote e a timeline.</summary>
public sealed class CiclosTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Nfe_le_chave_numero_serie_e_emissao_como_o_parser_do_Node()
    {
        var chave = new string('1', 44);
        var nfeProc = $"""<nfeProc xmlns="http://www.portalfiscal.inf.br/nfe"><NFe><infNFe Id="NFe{chave}"><ide><nNF>10</nNF><serie> 2 </serie><dhEmi>2026-03-04T08:00:00-03:00</dhEmi></ide></infNFe></NFe></nfeProc>""";
        Assert.Equal(new NfeChaves("10", "2", "2026-03-04", chave), NfeXmlKeys.TryRead(nfeProc));

        // Sem Id de 44 caracteres: chave do protNFe; dEmi no lugar de dhEmi.
        var protocolo = $"""<nfeProc><NFe><infNFe Id="NFe123"><ide><nNF>5</nNF><dEmi>2025-12-01</dEmi></ide></infNFe></NFe><protNFe><infProt><chNFe>{chave}</chNFe></infProt></protNFe></nfeProc>""";
        Assert.Equal(new NfeChaves("5", null, "2025-12-01", chave), NfeXmlKeys.TryRead(protocolo));

        Assert.Equal(new NfeChaves("7", null, null, null), NfeXmlKeys.TryRead("<NFe><infNFe><ide><nNF>7</nNF></ide></infNFe></NFe>"));
        // <infNFe/> vazio é "" no fast-xml-parser (falso): "infNFe não encontrado" → o updateCiclo ignora o XML.
        Assert.Null(NfeXmlKeys.TryRead("<infNFe/>"));
        Assert.Equal(new NfeChaves("8", null, null, null), NfeXmlKeys.TryRead("<infNFe><ide><nNF>8</nNF></ide></infNFe>"));
        Assert.Null(NfeXmlKeys.TryRead("<outro><infNFe/></outro>"));
        Assert.Null(NfeXmlKeys.TryRead("não é xml"));
    }

    [Fact]
    public void Lote_valida_o_motivo_aparado_e_o_limite_de_500_como_o_Node()
    {
        static JsonElement Body(string motivo) => JsonSerializer.SerializeToElement(new { statusFinal = "ENCERRADO", motivoEncerramento = motivo });
        // validarDadosEncerramento (Node, 30/11): 501 depois de aparar = 400 no campo; 500 passa; U+FEFF é espaço para o trim() do JS.
        var longo = CicloLoteService.ValidarDados(Body(new string('x', 501))).Error!;
        Assert.Equal(("Motivo de encerramento deve ter no máximo 500 caracteres.", "motivoEncerramento"), (longo.Message, longo.Details![0]["field"]));
        Assert.Equal(new string('x', 500), CicloLoteService.ValidarDados(Body($"\ufeff {new string('x', 500)} \ufeff")).Value.MotivoEncerramento);
        Assert.Equal("motivoEncerramento", CicloLoteService.ValidarDados(Body("\ufeff")).Error!.Details![0]["field"]);
    }

    [Theory]
    [InlineData("\"SIM\"", true)]
    [InlineData("\"NAO\"", false)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("1", true)]
    [InlineData("0", false)]
    [InlineData("\"abc\"", true)]
    [InlineData("\"\"", false)]
    [InlineData("null", false)]
    public void ToBool_como_o_Node(string json, bool expected) => Assert.Equal(expected, CicloValues.ToBool(Json(json)));

    [Fact]
    public void Lote_le_ids_e_dados_como_o_Node()
    {
        Assert.Equal([3, 5, 1], CicloLoteService.ParseIds(Json("""[3, "5", 3, 0, -2, 1.5, null, true, "x"]""")).Value);
        Assert.Equal("ids", CicloLoteService.ParseIds(Json("\"1,2\"")).Error!.DetailsOrEmpty[0]["field"]);
        Assert.Equal("Selecione no máximo 200 ciclos por vez.",
            CicloLoteService.ParseIds(Json($"[{string.Join(",", Enumerable.Range(1, 201))}]")).Error!.Message);

        // Bloco B11 (ABI-07): o lote faz a passagem para Encerrado — sem status final ou com ENCERRADO; os antigos (Devolvido, Inativo, Cancelado) são recusados.
        var dados = CicloLoteService.ValidarDados(Json("""{"motivoEncerramento":"  m  ","observacao":"obs"}""")).Value;
        Assert.Equal(("ENCERRADO", "m", "obs"), (dados.StatusFinal, dados.MotivoEncerramento, dados.Observacao.Value));
        Assert.Equal("ENCERRADO", CicloLoteService.ValidarDados(Json("""{"statusFinal":"ENCERRADO","motivoEncerramento":"m"}""")).Value.StatusFinal);
        foreach (var antigo in new[] { "DEVOLVIDO", "INATIVO", "CANCELADO" })
            Assert.Equal(("statusFinal", "Status final inválido. Use: ENCERRADO."),
                ((string)CicloLoteService.ValidarDados(Json($$"""{"statusFinal":"{{antigo}}","motivoEncerramento":"m"}""")).Error!.DetailsOrEmpty[0]["field"]!,
                 CicloLoteService.ValidarDados(Json($$"""{"statusFinal":"{{antigo}}","motivoEncerramento":"m"}""")).Error!.Message));
        Assert.Equal("motivoEncerramento", CicloLoteService.ValidarDados(null).Error!.DetailsOrEmpty[0]["field"]);
    }

    [Fact]
    public void Motivo_da_falha_no_lote_repassa_regra_e_esconde_erro_tecnico()
    {
        // fase5-correcoes.test.ts do Node (motivoDaFalha).
        Assert.Equal("Transição inválida.", CicloLoteService.MotivoDaFalha(Techub.Core.Application.Results.Error.Validation("Transição inválida.")));
        Assert.Equal("Registro alterado por outro usuário.",
            CicloLoteService.MotivoDaFalha(Techub.Core.Application.Results.Error.Conflict("Registro alterado por outro usuário.")));
        Assert.Equal("Falha ao encerrar.", CicloLoteService.MotivoDaFalha(Techub.Core.Application.Results.Error.Unexpected("boom")));
        Assert.Equal("Falha ao encerrar.", CicloLoteService.MotivoDaFalha(Techub.Core.Application.Results.Error.Validation("  ")));
        Assert.Equal("Falha ao encerrar.", CicloLoteService.MotivoDaFalha((Techub.Core.Application.Results.Error?)null));

        Assert.Equal("Falha ao encerrar.", CicloLoteService.MotivoDaFalha(new InvalidOperationException("ER_LOCK_DEADLOCK: Deadlock found when trying to get lock")));
        Assert.Equal("Falha ao encerrar.", CicloLoteService.MotivoDaFalha((Exception?)null));
        Assert.Equal(Techub.Core.Application.Abstractions.ConcurrencyConflictException.DefaultMessage,
            CicloLoteService.MotivoDaFalha(new Techub.Core.Application.Abstractions.ConcurrencyConflictException())); // 409 = regra
    }

    [Fact]
    public void Timeline_encerramento_fecha_o_periodo_e_cancelamento_registra()
    {
        var ciclo = new CicloResumoRow(1, "BI-2026-000001", null, "INATIVO", "ENCERRADO", new DateTime(2026, 1, 1), new DateTime(2026, 1, 3), new DateTime(2026, 1, 1));
        var logs = new List<CicloTimelineLog>
        {
            new(1, "criacao_ciclo_integracao", new DateTime(2026, 1, 1, 9, 0, 0), "Sistema", null, JsonNode.Parse("""{"status":null}""")),
            new(2, "edicao_ciclo", new DateTime(2026, 1, 1, 10, 0, 0), "Ana", null, JsonNode.Parse("""{"cliente_id":1,"contrato_id":2}""")),
            new(3, "edicao_ciclo", new DateTime(2026, 1, 1, 11, 0, 0), "Ana", null, JsonNode.Parse("""{"monitoramento":false}""")),
            new(4, "edicao_ciclo", new DateTime(2026, 1, 1, 12, 0, 0), "Ana", null, JsonNode.Parse("""{"observacao":"x"}""")),
            new(5, "encerramento_ciclo", new DateTime(2026, 1, 2, 9, 30, 0), "Ana", JsonNode.Parse("""{"status":"PENDENTE"}"""),
                JsonNode.Parse("""{"status":"INATIVO","motivo_encerramento":"fim"}""")),
        };

        var timeline = CicloTimeline.Build(ciclo, logs, new DateTime(2026, 2, 1), TimeSpan.FromHours(-3));

        var eventos = timeline["timeline"]!.AsArray();
        Assert.Equal(["CRIACAO", "ALTERACAO_VINCULO", "ALTERACAO_MONITORAMENTO", "ALTERACAO", "ENCERRAMENTO"],
            eventos.Select(e => e!["tipo"]!.GetValue<string>()));
        Assert.Equal("Ciclo criado com status PENDENTE", eventos[0]!["descricao"]!.GetValue<string>()); // null ?? 'PENDENTE'
        Assert.Equal("Cliente, Contrato alterado(s)", eventos[1]!["descricao"]!.GetValue<string>());
        Assert.Equal("→ false", eventos[2]!["descricao"]!.GetValue<string>());
        Assert.Equal("""{"motivo":"fim","observacao":null,"nf_devolucao":null}""", eventos[4]!["metadados"]!.ToJsonString());
        Assert.Equal("""{"dias":1,"horas":0,"minutos":30,"texto":"1 dia 30min"}""", eventos[4]!["duracao_status_anterior"]!.ToJsonString());
        var periodos = timeline["resumo"]!["periodos_status"]!.AsArray();
        Assert.Equal("""[{"status":"PENDENTE","inicio":"2026-01-01T12:00:00.000Z","fim":"2026-01-02T12:30:00.000Z","vigente":false,"inicio_formatado":"01/01/2026 12:00","fim_formatado":"02/01/2026 12:30"}]""",
            periodos.ToJsonString());
        Assert.Null(timeline["limitacao"]);

        var cancelado = CicloTimeline.Build(ciclo with { Situacao = "ATIVO", DataFim = null },
            [logs[0], new(9, "cancelamento_ciclo", new DateTime(2026, 1, 1, 9, 0, 0), "Ana", JsonNode.Parse("""{"status":"PENDENTE"}"""), null)],
            new DateTime(2026, 2, 1), TimeSpan.FromHours(-3));
        var evento = cancelado["timeline"]!.AsArray()[1]!;
        Assert.Equal(("CANCELAMENTO", "CANCELADO", "0min"), (evento["tipo"]!.GetValue<string>(), evento["status_novo"]!.GetValue<string>(),
            evento["duracao_status_anterior"]!["texto"]!.GetValue<string>()));
    }
}
