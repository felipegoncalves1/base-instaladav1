using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using static Techub.BaseInstalada.Api.Tests.SolicitacoesOeTestData;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B15 — ABI-06 (Decisão das movimentações vindas do OE), pelos critérios de aceite: a Troca de Endereço (a operação da ABI-08 e a loja de
/// destino que não existe), a desistência (não decidida, confirmada antes e depois da efetivação, recebida antes da Troca), a mudança de Contrato ou de
/// Projeto a partir de Ativo (a operação da ABI-09 e a abrangência) e as saídas de Em movimentação (o encerramento exige o destino Ativo; a volta a Ativo
/// não é mudança de status).
/// </summary>
public sealed class MovimentacoesOeB15ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _p2;
    private int _ct2;
    private int _ctP2;
    private int _p3;
    private const string Fila = "/api/v1/solicitacoes-oe";

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        factory.Time.Set(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(-3)));
        await factory.GrantAdminAsync(SolicitacaoOeMessages.Module);
        await HabilitarAsync(factory);
        (_p2, _ct2, _ctP2, _p3) = await factory.WithDbAsync(async db =>
        {
            var p2 = new Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = "PRJ-20", NomeProjeto = "Projeto Dois", DataInicio = new DateTime(2026, 1, 1) };
            var p3 = new Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = "PRJ-30", NomeProjeto = "Projeto Três", DataInicio = new DateTime(2026, 1, 1) };
            db.Projetos.AddRange(p2, p3);
            (await db.Projetos.SingleAsync(p => p.Id == _s.Base.ProjetoAtivo, Ct)).DataInicio = new DateTime(2026, 1, 1);
            await db.SaveChangesAsync(Ct);
            var ct2 = new Contrato { BusinessUnitId = _s.Base.Bu1, ProjetoId = _s.Base.ProjetoAtivo, NumeroContrato = "CT-002", Tipo = ContratoTipo.Contrato };
            var ctP2 = new Contrato { BusinessUnitId = _s.Base.Bu1, ProjetoId = p2.Id, NumeroContrato = "CT-P2", Tipo = ContratoTipo.Contrato };
            db.Contratos.AddRange(ct2, ctP2);
            // A loja (Cliente Alfa) também tem Vínculo de Cliente com o P2 (a mudança de Projeto confere o vínculo com o Projeto novo).
            db.VinculosClientes.Add(VinculoCliente.Create(_s.Base.Bu1, _s.Cliente, p2.Id, null, new DateTime(2020, 1, 1), null));
            await db.SaveChangesAsync(Ct);
            return (p2.Id, ct2.Id, ctP2.Id, p3.Id);
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? projetoAtivo = null) => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1, projetoAtivo);

    private async Task<int> ReceberAsync(JsonObject corpo)
    {
        var resposta = await EnviarAsync(factory, corpo);
        Assert.True(resposta.StatusCode == HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync(Ct));
        return (await SolicitacoesAsync(factory, corpo["numeroSolicitacao"]!.GetValue<string>())).Single().Id;
    }

    private Task<HttpResponseMessage> ConfirmarAsync(int id, HttpClient? cliente = null) =>
        (cliente ?? Admin()).PostAsJsonAsync($"{Fila}/{id}/confirmar", new { versao = 1, ciente_alertas = true }, Ct);

    private static async Task<JsonElement> Sucesso(HttpResponseMessage resposta, string mensagem)
    {
        var corpo = await resposta.Content.ReadAsStringAsync(Ct);
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, corpo);
        return JsonDocument.Parse(corpo).RootElement.Clone().AssertSuccess(mensagem);
    }

    private async Task<JsonElement> AnaliseAsync(int id, HttpClient? cliente = null)
    {
        var resposta = await (cliente ?? Admin()).GetAsync($"{Fila}/{id}", Ct);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.JsonAsync()).AssertSuccess(SolicitacaoOeMessages.AnaliseCarregada);
    }

    private static List<(string Codigo, string Resultado, string Mensagem)> Verificacoes(JsonElement a) =>
        a.GetProperty("verificacoes").EnumerateArray()
            .Select(v => (v.GetProperty("codigo").GetString()!, v.GetProperty("resultado").GetString()!, v.GetProperty("mensagem").GetString()!)).ToList();

    private Task<int> CicloAsync(string codigo, int ativo, Action<BaseInstaladaCiclo>? ajustar = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, ativo, c =>
        {
            c.ProjetoId = _s.Base.ProjetoAtivo;
            c.ContratoId = _s.Base.Contrato;
            c.ClienteId = _s.Cliente;
            c.Status = CicloStatus.Ativo;
            c.DataAtivacao = new DateTime(2026, 6, 1);
            ajustar?.Invoke(c);
        });

    private static JsonObject Troca(string numero, int origem, string lojaDestino = "000200/01", string dataSaida = "2026-11-10") =>
        Cabecalho(numero, 1, SolicitacaoOeTipo.TrocaEndereco, "BU1", "2026-12-01T10:00:00-03:00",
            new JsonObject
            {
                ["codigoTerceirosDestino"] = lojaDestino, ["dataSaidaLocalidadeOrigem"] = dataSaida, ["idCicloOeDestino"] = $"OE-D{numero}",
                ["statusDestino"] = "PENDENTE",
            },
            new JsonArray(new JsonObject { ["idCicloOe"] = $"OE-O{numero}", ["numeroSerie"] = "SN-1", ["cicloId"] = origem, ["papel"] = "ORIGEM" },
                new JsonObject { ["idCicloOe"] = $"OE-D{numero}", ["numeroSerie"] = "SN-1", ["papel"] = "DESTINO" }),
            new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } });

    private static JsonObject Desistencia(string numero, string troca, int origem)
    {
        var corpo = Cabecalho(numero, 1, SolicitacaoOeTipo.DesistenciaTrocaEndereco, "BU1", "2026-12-02T10:00:00-03:00", new JsonObject(),
            Item($"OE-O{troca}", "SN-1", origem, "ORIGEM"), new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } });
        corpo["solicitacaoRelacionada"] = troca;
        corpo["justificativa"] = "Cliente desistiu da mudança";
        return corpo;
    }

    private static JsonObject Simples(string numero, string tipo, int cicloId, JsonObject dados, string projeto = "PRJ-1") =>
        Cabecalho(numero, 1, tipo, "BU1", "2026-12-01T10:00:00-03:00", dados, Item($"OE-{numero}", "SN-1", cicloId),
            new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = projeto } });

    private Task<List<(string Type, int? CicloId, JsonNode Data)>> EventosAsync() => CicloTestData.EventsAsync(factory);

    private Task<SolicitacaoOe> SolicitacaoAsync(int id) => factory.WithDbAsync(db => db.SolicitacoesOe.AsNoTracking().SingleAsync(s => s.Id == id, Ct));

    private Task<BaseInstaladaCiclo?> DestinoDeAsync(int origem) =>
        factory.WithDbAsync(db => db.BaseInstaladaCiclos.AsNoTracking().FirstOrDefaultAsync(c => c.CicloOrigemId == origem, Ct));

    // ── CA1: Troca de Endereço ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_troca_de_endereco_confirmada_passa_a_origem_a_Em_movimentacao_cria_o_destino_e_a_resposta_leva_os_dois()
    {
        var c1 = await CicloAsync("BI-2026-000301", _s.Ativo1);
        var id = await ReceberAsync(Troca("700", c1));
        var analise = await AnaliseAsync(id);
        Assert.True(analise.GetProperty("pode_confirmar").GetBoolean(), string.Join(" | ", Verificacoes(analise).Select(v => v.Mensagem)));
        Assert.Contains("Em movimentação", analise.GetProperty("comparacao")[0].GetProperty("linhas")[0].GetProperty("proposto").GetString());

        var data = await Sucesso(await ConfirmarAsync(id), SolicitacaoOeMessages.Confirmada);
        var origem = await CicloTestData.CicloAsync(factory, c1);
        var destino = (await DestinoDeAsync(c1))!;
        Assert.Equal(CicloStatus.EmMovimentacao, origem.Status);
        // A Data de Saída da Localidade de Origem fica no destino, ligado à origem (a gravação da ABI-08).
        Assert.Equal((CicloStatus.Pendente, _s.ClienteB, CicloMotivoMovimentacao.TrocaEndereco, _s.Ativo1, new DateTime(2026, 11, 10)),
            (destino.Status, destino.ClienteId, destino.MotivoMovimentacao, destino.AtivoId, destino.DataSaidaLocalidadeOrigem));
        Assert.Equal(["origem", "destino"], data.GetProperty("ciclos").EnumerateArray().Select(c => c.GetProperty("papel").GetString()!).ToList());

        var eventos = await EventosAsync();
        Assert.Single(eventos, e => e.Type == "ciclo.troca_endereco_iniciada");
        var resposta = eventos.Single(e => e.Type == SolicitacaoOeEventos.Confirmada).Data;
        Assert.Equal((c1, destino.Id), (resposta["estadosOperacionais"]!["origem"]!["identificacao"]!["id"]!.GetValue<int>(),
            resposta["estadosOperacionais"]!["destino"]!["identificacao"]!["id"]!.GetValue<int>()));
        Assert.Equal(("OE-D700", destino.Id), (resposta["identificadores"]!["idCicloOeDestino"]!.GetValue<string>(),
            resposta["identificadores"]!["cicloDestinoId"]!.GetValue<int>()));
        // O evento da operação leva o Nº da solicitação nos metadados (ABI-04).
        var metadados = await factory.WithDbAsync(db => db.DomainEvents.AsNoTracking().Where(e => e.EventType == "ciclo.troca_endereco_iniciada")
            .Select(e => e.MetadataJson).SingleAsync(Ct));
        Assert.Equal("700", JsonNode.Parse(metadados!)!["solicitacaoOe"]!["numeroSolicitacao"]!.GetValue<string>());
    }

    [Fact]
    public async Task CA1_loja_de_destino_inexistente_impede_por_cadastro_ausente()
    {
        var c1 = await CicloAsync("BI-2026-000302", _s.Ativo1);
        var id = await ReceberAsync(Troca("701", c1, lojaDestino: "000999/01"));
        var a = await AnaliseAsync(id);
        Assert.False(a.GetProperty("pode_confirmar").GetBoolean());
        Assert.Contains(Verificacoes(a), v => v.Codigo == "CADASTRO_INSUFICIENTE" && v.Resultado == "IMPEDE"
                                             && v.Mensagem == SolicitacaoOeMessages.LojaDestinoAusente("000999/01"));
        Assert.Contains(a.GetProperty("indicadores").EnumerateArray(), i => i.GetProperty("codigo").GetString() == "CADASTRO_AUSENTE");
        var negada = await ConfirmarAsync(id);
        Assert.Equal((HttpStatusCode)422, negada.StatusCode);
        Assert.Equal(CicloStatus.Ativo, (await CicloTestData.CicloAsync(factory, c1)).Status);
        Assert.Null(await DestinoDeAsync(c1));
    }

    // ── CA2: Desistência ───────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_desistencia_de_troca_nao_decidida_confirma_a_201_recusa_a_200_sem_mudar_ciclos_e_registra_as_duas_respostas()
    {
        var c1 = await CicloAsync("BI-2026-000303", _s.Ativo1);
        var s200 = await ReceberAsync(Troca("200", c1));
        var s201 = await ReceberAsync(Desistencia("201", "200", c1));
        Assert.True((await SolicitacaoAsync(s200)).Obsoleta);
        var versao = (await CicloTestData.CicloAsync(factory, c1)).Version;

        // O diálogo avisa a recusa da Troca de Endereço antes de confirmar (o efeito e o alerta que pede a ciência).
        var a = await AnaliseAsync(s201);
        Assert.True(a.GetProperty("pode_confirmar").GetBoolean(), string.Join(" | ", Verificacoes(a).Select(v => v.Mensagem)));
        Assert.Contains("fica Recusada", a.GetProperty("acoes").GetProperty("efeito_confirmacao").GetString());
        Assert.Contains(Verificacoes(a), v => v.Resultado == "ALERTA" && v.Mensagem.Contains("recusa a Troca de Endereço nº 200"));

        var data = await Sucesso(await ConfirmarAsync(s201), SolicitacaoOeMessages.Confirmada);
        Assert.Equal("CONFIRMADA", data.GetProperty("situacao").GetString());
        var r200 = await SolicitacaoAsync(s200);
        Assert.Equal((SolicitacaoOeSituacao.Recusada, "Movimentação desistida no OE"), (r200.Situacao, r200.MotivoDecisao));
        var c = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.Ativo, versao), (c.Status, c.Version));
        Assert.Null(await DestinoDeAsync(c1));
        var eventos = await EventosAsync();
        Assert.Equal("201", eventos.Single(e => e.Type == SolicitacaoOeEventos.Confirmada).Data["numeroSolicitacao"]!.GetValue<string>());
        var recusa = eventos.Single(e => e.Type == SolicitacaoOeEventos.Recusada).Data;
        Assert.Equal(("200", "Movimentação desistida no OE"), (recusa["numeroSolicitacao"]!.GetValue<string>(), recusa["motivo"]!.GetValue<string>()));
        // A recusa feita nessa ação não manda a desistência para reanálise.
        Assert.DoesNotContain(eventos, e => e.Type == SolicitacaoOeEventos.Reanalise);
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(l => l.Action == "recusa_solicitacao_oe" && l.RecordId == s200, Ct)));
    }

    [Fact]
    public async Task CA2_desistencia_da_troca_confirmada_volta_a_origem_a_Ativo_e_cancela_o_destino_e_com_o_destino_Ativo_impede()
    {
        var c1 = await CicloAsync("BI-2026-000304", _s.Ativo1);
        await Sucesso(await ConfirmarAsync(await ReceberAsync(Troca("210", c1))), SolicitacaoOeMessages.Confirmada);
        var c2 = (await DestinoDeAsync(c1))!.Id;
        var s211 = await ReceberAsync(Desistencia("211", "210", c1));
        var a = await AnaliseAsync(s211);
        Assert.True(a.GetProperty("pode_confirmar").GetBoolean(), string.Join(" | ", Verificacoes(a).Select(v => v.Mensagem)));
        await Sucesso(await ConfirmarAsync(s211), SolicitacaoOeMessages.Confirmada);
        var origem = await CicloTestData.CicloAsync(factory, c1);
        var destino = await CicloTestData.CicloAsync(factory, c2);
        Assert.Equal(CicloStatus.Ativo, origem.Status);
        Assert.Equal((CicloStatus.Cancelado, "Movimentação desistida"), (destino.Status, destino.MotivoCancelamento));
        Assert.Single(await EventosAsync(), e => e.Type == "ciclo.troca_endereco_desistida");

        // Outra Troca confirmada, com o destino já Ativo: a análise da desistência impede com "A movimentação já foi efetivada na Base Instalada".
        var c3 = await CicloAsync("BI-2026-000305", _s.Ativo2);
        await Sucesso(await ConfirmarAsync(await ReceberAsync(Troca("220", c3))), SolicitacaoOeMessages.Confirmada);
        var c4 = (await DestinoDeAsync(c3))!.Id;
        await factory.WithDbAsync(async db =>
        {
            var d = await db.BaseInstaladaCiclos.SingleAsync(x => x.Id == c4, Ct);
            d.Status = CicloStatus.Ativo;
            d.DataAtivacao = new DateTime(2026, 11, 20);
            return await db.SaveChangesAsync(Ct);
        });
        var s221 = await ReceberAsync(Desistencia("221", "220", c3));
        var efetivada = await AnaliseAsync(s221);
        Assert.False(efetivada.GetProperty("pode_confirmar").GetBoolean());
        Assert.Contains(Verificacoes(efetivada), v => v.Resultado == "IMPEDE" && v.Mensagem == "A movimentação já foi efetivada na Base Instalada.");
        // O analista recusa a desistência com motivo: a resposta leva o estado atual dos dois ciclos.
        await Sucesso(await Admin().PostAsJsonAsync($"{Fila}/{s221}/recusar", new { versao = 1, motivo = "Troca já efetivada" }, Ct), SolicitacaoOeMessages.Recusada);
        var recusa = (await EventosAsync()).Last(e => e.Type == SolicitacaoOeEventos.Recusada).Data;
        Assert.Equal((CicloStatus.EmMovimentacao, CicloStatus.Ativo), (recusa["estadosOperacionais"]!["origem"]!["status"]!["status"]!.GetValue<string>(),
            recusa["estadosOperacionais"]!["destino"]!["status"]!["status"]!.GetValue<string>()));
    }

    [Fact]
    public async Task CA2_desistencia_recebida_antes_da_troca_fica_bloqueada_e_a_troca_chega_obsoleta_e_as_duas_se_resolvem_na_mesma_acao()
    {
        var c1 = await CicloAsync("BI-2026-000306", _s.Ativo1);
        var s231 = await ReceberAsync(Desistencia("231", "230", c1));
        var bloqueada = await AnaliseAsync(s231);
        Assert.False(bloqueada.GetProperty("pode_confirmar").GetBoolean());
        Assert.Contains(Verificacoes(bloqueada), v => v.Codigo == "DEPENDENCIA_NAO_DECIDIDA" && v.Mensagem == "Depende da solicitação nº 230, ainda não recebida.");

        var s230 = await ReceberAsync(Troca("230", c1));
        Assert.True((await SolicitacaoAsync(s230)).Obsoleta);
        var troca = await AnaliseAsync(s230);
        Assert.Contains(troca.GetProperty("indicadores").EnumerateArray(), i => i.GetProperty("codigo").GetString() == "OBSOLETA");
        Assert.False(troca.GetProperty("pode_confirmar").GetBoolean());

        await Sucesso(await ConfirmarAsync(s231), SolicitacaoOeMessages.Confirmada);
        Assert.Equal(SolicitacaoOeSituacao.Recusada, (await SolicitacaoAsync(s230)).Situacao);
        Assert.Equal(SolicitacaoOeSituacao.Confirmada, (await SolicitacaoAsync(s231)).Situacao);
    }

    // ── CA3: Mudança de vínculo a partir de Ativo ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_mudanca_de_Contrato_encerra_o_ciclo_e_cria_o_ciclo_Ativo_no_Contrato_novo_ligado_ao_anterior()
    {
        var c1 = await CicloAsync("BI-2026-000307", _s.Ativo1);
        var id = await ReceberAsync(Simples("710", SolicitacaoOeTipo.MudancaVinculo, c1,
            new JsonObject { ["numeroContrato"] = "CT-002", ["dataEfetiva"] = "2026-12-01" }));
        var a = await AnaliseAsync(id);
        Assert.True(a.GetProperty("pode_confirmar").GetBoolean(), string.Join(" | ", Verificacoes(a).Select(v => v.Mensagem)));
        var data = await Sucesso(await ConfirmarAsync(id), SolicitacaoOeMessages.Confirmada);

        var encerrado = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.Encerrado, "Mudança de Contrato", new DateTime(2026, 12, 1)),
            (encerrado.Status, encerrado.MotivoEncerramento, encerrado.DataEncerramento));
        var novo = (await DestinoDeAsync(c1))!;
        Assert.Equal((CicloStatus.Ativo, _ct2, new DateTime(2026, 12, 1), CicloMotivoMovimentacao.MudancaContrato),
            (novo.Status, novo.ContratoId, novo.DataAtivacao, novo.MotivoMovimentacao));
        Assert.Equal(novo.Id, data.GetProperty("ciclos").EnumerateArray().Single(c => c.GetProperty("papel").GetString() == "novo").GetProperty("id").GetInt32());
        Assert.Single(await EventosAsync(), e => e.Type == "ciclo.mudanca_vinculo_registrada");
    }

    [Fact]
    public async Task CA3_mudanca_de_Projeto_nega_quem_so_tem_P1_e_com_P1_e_P2_na_abrangencia_e_outro_Projeto_ativo_e_feita()
    {
        var c1 = await CicloAsync("BI-2026-000308", _s.Ativo1);
        var id = await ReceberAsync(Simples("711", SolicitacaoOeTipo.MudancaVinculo, c1,
            new JsonObject { ["codigoProjeto"] = "PRJ-20", ["numeroContrato"] = "CT-P2", ["dataEfetiva"] = "2026-12-01" }, projeto: "PRJ-20"));

        await factory.GrantAsync("Operador", true, true, true, true, SolicitacaoOeMessages.Module, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);
        var negada = await ConfirmarAsync(id, factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1));
        Assert.Equal(HttpStatusCode.Forbidden, negada.StatusCode);
        Assert.Equal(CicloStatus.Ativo, (await CicloTestData.CicloAsync(factory, c1)).Status);

        // O Projeto ativo é outro (P3); P1 e P2 estão na abrangência do administrador: a mudança é feita.
        await Sucesso(await ConfirmarAsync(id, Admin(_p3)), SolicitacaoOeMessages.Confirmada);
        var novo = (await DestinoDeAsync(c1))!;
        Assert.Equal((_p2, _ctP2, CicloMotivoMovimentacao.MudancaProjeto), (novo.ProjetoId, novo.ContratoId, novo.MotivoMovimentacao));
        Assert.Equal((CicloStatus.Encerrado, "Mudança de Projeto"), ((await CicloTestData.CicloAsync(factory, c1)).Status,
            (await CicloTestData.CicloAsync(factory, c1)).MotivoEncerramento));
    }

    // ── CA4: Saídas de Em movimentação ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA4_encerramento_da_origem_exige_o_destino_Ativo_e_a_volta_a_Ativo_so_pela_desistencia()
    {
        var c1 = await CicloAsync("BI-2026-000309", _s.Ativo1);
        await Sucesso(await ConfirmarAsync(await ReceberAsync(Troca("240", c1))), SolicitacaoOeMessages.Confirmada);
        var c2 = (await DestinoDeAsync(c1))!;

        var encerramento = await ReceberAsync(Simples("241", SolicitacaoOeTipo.Encerramento, c1,
            new JsonObject { ["dataEncerramento"] = "2026-12-05", ["motivo"] = "Mudança concluída" }));
        var a = await AnaliseAsync(encerramento);
        Assert.False(a.GetProperty("pode_confirmar").GetBoolean());
        Assert.Contains(Verificacoes(a), v => v.Resultado == "IMPEDE"
                                             && v.Mensagem == $"O ciclo de origem só é encerrado depois que o ciclo de destino {c2.CicloCodigo} estiver Ativo.");

        var volta = await ReceberAsync(Simples("242", SolicitacaoOeTipo.MudancaStatus, c1,
            new JsonObject { ["statusNovo"] = "ATIVO", ["dataEfetiva"] = "2026-12-05", ["dataImplantacao"] = "2026-12-05" }));
        Assert.Contains(Verificacoes(await AnaliseAsync(volta)),
            v => v.Resultado == "IMPEDE" && v.Mensagem == "A volta a Ativo só acontece pela desistência da Troca de Endereço.");

        // Com o destino Ativo, o encerramento conclui a Troca: a origem passa a Encerrado com o motivo "Troca de Endereço" na data do OE.
        await factory.WithDbAsync(async db =>
        {
            var d = await db.BaseInstaladaCiclos.SingleAsync(x => x.Id == c2.Id, Ct);
            d.Status = CicloStatus.Ativo;
            d.DataAtivacao = new DateTime(2026, 12, 2);
            return await db.SaveChangesAsync(Ct);
        });
        var b = await AnaliseAsync(encerramento);
        Assert.True(b.GetProperty("pode_confirmar").GetBoolean(), string.Join(" | ", Verificacoes(b).Select(v => v.Mensagem)));
        await Sucesso(await ConfirmarAsync(encerramento), SolicitacaoOeMessages.Confirmada);
        var origem = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.Encerrado, "Troca de Endereço", new DateTime(2026, 12, 5)), (origem.Status, origem.MotivoEncerramento, origem.DataEncerramento));
        Assert.Single(await EventosAsync(), e => e.Type == "ciclo.troca_endereco_concluida");
    }

    [Fact]
    public async Task CA4_devolucao_da_origem_Em_movimentacao_converte_a_troca_com_o_motivo_e_a_saida_para_outro_status_nao_e_permitida()
    {
        var c1 = await CicloAsync("BI-2026-000310", _s.Ativo1);
        await Sucesso(await ConfirmarAsync(await ReceberAsync(Troca("250", c1))), SolicitacaoOeMessages.Confirmada);
        // O motivo da devolução já é exigido no recebimento (estrutura) e pela máquina de estados; a saída de Em movimentação para outro status
        // (Devolvido) não está na tabela.
        var devolvido = await ReceberAsync(Simples("251", SolicitacaoOeTipo.MudancaStatus, c1,
            new JsonObject { ["statusNovo"] = "CANCELADO", ["dataEfetiva"] = "2026-12-05", ["motivo"] = "x" }));
        Assert.Contains(Verificacoes(await AnaliseAsync(devolvido)),
            v => v.Resultado == "IMPEDE" && v.Mensagem == "A passagem de Em movimentação para Cancelado não é permitida.");

        var com = await ReceberAsync(Simples("252", SolicitacaoOeTipo.MudancaStatus, c1,
            new JsonObject { ["statusNovo"] = "EM_PROCESSO_DEVOLUCAO", ["dataEfetiva"] = "2026-12-05", ["motivo"] = "Equipamento volta ao estoque" }));
        await Sucesso(await ConfirmarAsync(com), SolicitacaoOeMessages.Confirmada);
        var origem = await CicloTestData.CicloAsync(factory, c1);
        Assert.Equal((CicloStatus.EmProcessoDevolucao, "Equipamento volta ao estoque"), (origem.Status, origem.MotivoDevolucao));
        Assert.Single(await EventosAsync(), e => e.Type == "ciclo.troca_endereco_convertida_devolucao");
    }
}
