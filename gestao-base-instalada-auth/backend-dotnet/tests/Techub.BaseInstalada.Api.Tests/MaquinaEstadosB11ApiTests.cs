using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B11 — ABI-07: transições iguais às do OE, status Em movimentação e um só caminho para encerrar e cancelar (critérios de aceite pela Api; a
/// conversão do Inativo e dos Cancelados com exclusão lógica, que é da migration, está na suíte SQL Server — CiclosB11Tests).
/// </summary>
public sealed class MaquinaEstadosB11ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;

    public async ValueTask InitializeAsync() => _s = await CicloTestData.SeedAsync(factory);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private Task<int> CicloAsync(string codigo, int ativo, string status, Action<BaseInstaladaCiclo>? configure = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, ativo, c =>
        {
            c.Status = status;
            c.Situacao = CicloStateMachine.SituacaoOf(status);
            c.ClienteId = _s.Cliente;
            c.ProjetoId = _s.Base.ProjetoAtivo;
            c.ContratoId = _s.Base.Contrato;
            configure?.Invoke(c);
        });

    private async Task<JsonElement> TransicionarAsync(int id, object body, HttpStatusCode status, HttpClient? client = null)
    {
        var response = await (client ?? Admin()).PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", body);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private static string Mensagem(JsonElement json) => json.GetProperty("message").GetString()!;

    [Fact]
    public async Task CA1_tabela_igual_a_do_OE_na_passagem_de_status()
    {
        var ativo = await CicloAsync("BI-2026-000101", _s.Ativo1, CicloStatus.Ativo, c => c.DataAtivacao = new DateTime(2026, 6, 1));
        var devolvendo = await CicloAsync("BI-2026-000102", _s.Ativo2, CicloStatus.EmProcessoDevolucao);

        // Próximas transições do Ativo: Em processo de devolução, Devolvido e Encerrado — sem Cancelado e sem Em movimentação.
        var proximas = await (await Admin().GetAsync($"/api/v1/base-instalada/{ativo}/proximas-transicoes", Ct)).JsonAsync();
        Assert.Equal(["EM_PROCESSO_DEVOLUCAO", "DEVOLVIDO", "ENCERRADO"],
            proximas.GetProperty("data").GetProperty("proximas_transicoes").EnumerateArray().Select(p => p.GetProperty("status").GetString()));

        Assert.Equal("A passagem de Ativo para Cancelado não é permitida.",
            Mensagem(await TransicionarAsync(ativo, new { status = "CANCELADO", motivo = "x" }, HttpStatusCode.BadRequest)));
        Assert.Equal("A passagem de Em processo de devolução para Cancelado não é permitida.",
            Mensagem(await TransicionarAsync(devolvendo, new { status = "CANCELADO", motivo = "x" }, HttpStatusCode.BadRequest)));
        Assert.Equal("Use a Troca de Endereço",
            Mensagem(await TransicionarAsync(ativo, new { status = "EM_MOVIMENTACAO", motivo = "x" }, HttpStatusCode.BadRequest)));
        Assert.Equal("A passagem de Em processo de devolução para Ativo não é permitida.",
            Mensagem(await TransicionarAsync(devolvendo, new { status = "ATIVO", data_evento = "2026-06-10" }, HttpStatusCode.BadRequest)));

        // Nada mudou; cada recusa ficou na trilha como tentativa.
        Assert.Equal((CicloStatus.Ativo, CicloStatus.EmProcessoDevolucao),
            ((await CicloTestData.CicloAsync(factory, ativo)).Status, (await CicloTestData.CicloAsync(factory, devolvendo)).Status));
        Assert.Equal(4, (await CicloTestData.AuditAsync(factory)).Count(a => a.Action == "tentativa_transicao_invalida"));
        Assert.Empty(await CicloTestData.EventsAsync(factory));
    }

    [Fact]
    public async Task CA2_motivos_obrigatorios_para_cancelar_e_encerrar()
    {
        var implantacao = await CicloAsync("BI-2026-000201", _s.Ativo1, CicloStatus.EmImplantacao);
        var ativo = await CicloAsync("BI-2026-000202", _s.Ativo2, CicloStatus.Ativo);

        Assert.Equal("Informe o motivo do cancelamento.",
            Mensagem(await TransicionarAsync(implantacao, new { status = "CANCELADO" }, HttpStatusCode.BadRequest)));
        using var cancelar = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/base-instalada/{implantacao}") { Content = Http.Body("""{"motivo":"  "}""") };
        var semMotivo = await Admin().SendAsync(cancelar, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, semMotivo.StatusCode);
        (await semMotivo.JsonAsync()).AssertError("VALIDATION_ERROR", "Informe o motivo do cancelamento.");

        Assert.Equal("Informe o motivo do encerramento.", Mensagem(await TransicionarAsync(ativo, new { status = "ENCERRADO" }, HttpStatusCode.BadRequest)));
        var encerrar = await Admin().PostJsonAsync($"/api/v1/base-instalada/{ativo}/encerrar", new { });
        Assert.Equal(HttpStatusCode.BadRequest, encerrar.StatusCode);
        (await encerrar.JsonAsync()).AssertError("VALIDATION_ERROR", "Motivo de encerramento é obrigatório.");
        Assert.Equal((CicloStatus.EmImplantacao, CicloStatus.Ativo),
            ((await CicloTestData.CicloAsync(factory, implantacao)).Status, (await CicloTestData.CicloAsync(factory, ativo)).Status));
    }

    [Fact]
    public async Task CA3_um_ciclo_vigente_por_Ativo_pelo_status()
    {
        // O ciclo Devolvido (e o Em movimentação) deixa nascer o ciclo novo do mesmo Ativo.
        await CicloAsync("BI-2026-000301", _s.Ativo2, CicloStatus.Devolvido);
        await CicloAsync("BI-2026-000302", _s.Ativo3, CicloStatus.EmMovimentacao);
        foreach (var ativo in new[] { _s.Ativo2, _s.Ativo3 })
        {
            var criado = await Admin().PostJsonAsync("/api/v1/base-instalada", new { ativo_id = ativo, monitoramento = "SIM", projeto_id = _s.Base.ProjetoAtivo });
            Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        }

        // O Ativo com ciclo Ativo não recebe outro: "O Ativo {série} já tem o ciclo vigente {código}.".
        await CicloAsync("BI-2026-000303", _s.Ativo1, CicloStatus.Ativo);
        var recusado = await Admin().PostJsonAsync("/api/v1/base-instalada", new { ativo_id = _s.Ativo1, monitoramento = "SIM", projeto_id = _s.Base.ProjetoAtivo });
        Assert.Equal(HttpStatusCode.Conflict, recusado.StatusCode);
        (await recusado.JsonAsync()).AssertError("CONFLICT", "O Ativo SN-1 já tem o ciclo vigente BI-2026-000303.");
    }

    [Fact]
    public async Task CA4_cancelamento_pela_passagem_de_status_exige_excluir_e_tudo_passa_pela_maquina_de_estados()
    {
        var pendente = await CicloAsync("BI-2026-000401", _s.Ativo1, CicloStatus.Pendente);
        var ativo = await CicloAsync("BI-2026-000402", _s.Ativo2, CicloStatus.Ativo);

        // Usuário com base_instalada alterar e sem excluir: a passagem para Cancelado é negada, com a negação na trilha.
        await factory.GrantAsync("Operador", true, true, true, false, "base_instalada");
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        await TransicionarAsync(pendente, new { status = "CANCELADO", motivo = "x" }, HttpStatusCode.Forbidden, ana);
        Assert.Equal(CicloStatus.Pendente, (await CicloTestData.CicloAsync(factory, pendente)).Status);
        var negacao = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "acesso_negado_operacional", Ct));
        Assert.Contains("Permissão delete negada para o módulo base_instalada.", negacao.OldValues, StringComparison.Ordinal);

        // Com excluir, a passagem genérica cancela (como a exclusão): Cancelado, visível, com o histórico e o evento ciclo.cancelado.
        Assert.True((await TransicionarAsync(pendente, new { status = "CANCELADO", motivo = "Duplicado" }, HttpStatusCode.OK)).GetProperty("success").GetBoolean());
        var cancelado = await CicloTestData.CicloAsync(factory, pendente);
        Assert.Equal((CicloStatus.Cancelado, CicloSituacao.Encerrado, "Duplicado", (DateTime?)null), (cancelado.Status, cancelado.Situacao,
            cancelado.MotivoCancelamento, cancelado.DeletedAt));
        Assert.Equal(HttpStatusCode.OK, (await Admin().GetAsync($"/api/v1/base-instalada/{pendente}", Ct)).StatusCode);

        // O encerramento pela passagem genérica gera o mesmo evento da rota de encerramento (um só caminho).
        await TransicionarAsync(ativo, new { status = "ENCERRADO", motivo = "Fim" }, HttpStatusCode.OK);
        Assert.Equal(["ciclo.cancelado", "ciclo.encerrado"], (await CicloTestData.EventsAsync(factory)).Select(e => e.Type));
        var historico = await factory.WithDbAsync(db => db.CicloStatusHistories.OrderBy(h => h.Id).ToListAsync(Ct));
        Assert.Equal([("PENDENTE", "CANCELADO", "Duplicado"), ("ATIVO", "ENCERRADO", "Fim")],
            historico.Select(h => (h.StatusAnterior!, h.StatusNovo, h.Motivo!)));
    }

    [Fact]
    public async Task CA5_status_legado_Inativo_fora_da_maquina_de_estados()
    {
        // O Inativo que restou (o com exclusão lógica não é convertido) não tem próxima passagem nem chega a Encerrado.
        var inativo = await CicloAsync("BI-2026-000501", _s.Ativo1, CicloStatus.Inativo);
        var proximas = await (await Admin().GetAsync($"/api/v1/base-instalada/{inativo}/proximas-transicoes", Ct)).JsonAsync();
        Assert.Empty(proximas.GetProperty("data").GetProperty("proximas_transicoes").EnumerateArray());
        Assert.Equal("Ciclo já está encerrado.", (await (await Admin().PostJsonAsync($"/api/v1/base-instalada/{inativo}/encerrar",
            new { motivoEncerramento = "x" })).JsonAsync()).GetProperty("error").GetProperty("message").GetString());
        var ativo = await CicloAsync("BI-2026-000502", _s.Ativo2, CicloStatus.Ativo);
        var comInativo = await Admin().PostJsonAsync($"/api/v1/base-instalada/{ativo}/encerrar", new { statusFinal = "INATIVO", motivoEncerramento = "x" });
        (await comInativo.JsonAsync()).AssertError("VALIDATION_ERROR", "Status de encerramento inválido. Use: ENCERRADO.");
        Assert.DoesNotContain(CicloStatus.Inativo, CicloStatus.Todos);
    }

    [Fact]
    public async Task Relatorio_da_conversao_lista_o_que_ficou_para_regularizacao_so_para_o_administrador_global()
    {
        var semData = await CicloAsync("BI-2026-000601", _s.Ativo1, CicloStatus.Encerrado, c => c.MotivoEncerramento = CicloConversaoInativo.Motivo);
        await CicloAsync("BI-2026-000602", _s.Ativo2, CicloStatus.Encerrado, c =>
        {
            c.MotivoEncerramento = CicloConversaoInativo.Motivo;
            c.DataEncerramento = new DateTime(2026, 3, 15);
        });
        var inativoExcluido = await CicloAsync("BI-2026-000603", _s.Ativo3, CicloStatus.Inativo, c => c.DeletedAt = new DateTime(2026, 2, 1));
        var aditivo = await factory.WithDbAsync(async db =>
        {
            var a = new Domain.Contratos.Contrato { BusinessUnitId = _s.Base.Bu1, ProjetoId = _s.Base.ProjetoAtivo, NumeroContrato = "AD-SEM-PAI", Tipo = "ADITIVO" };
            db.Contratos.Add(a);
            await db.SaveChangesAsync(Ct);
            return a.Id;
        });
        var noAditivo = await CicloAsync("BI-2026-000604", _s.AtivoInativo, CicloStatus.Pendente, c => c.ContratoId = aditivo);

        var naoGlobal = await Admin().GetAsync("/api/v1/base-instalada/conversao/relatorio", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, naoGlobal.StatusCode);
        (await naoGlobal.JsonAsync()).AssertError("GLOBAL_ADMIN_REQUIRED", "Acesso restrito ao administrador global.");

        await factory.GrantGlobalAdminAsync(_s.Base.Admin);
        var relatorio = (await (await Admin().GetAsync("/api/v1/base-instalada/conversao/relatorio", Ct)).JsonAsync())
            .AssertSuccess("Relatório da conversão dos ciclos.");
        Assert.Equal(["convertido_em", "inativos_nao_convertidos", "convertidos_sem_data_encerramento", "excluidos_fora_de_cancelado",
            "ciclos_em_aditivo_sem_contrato_pai"], relatorio.Keys());
        int[] Ids(string grupo) => relatorio.GetProperty(grupo).EnumerateArray().Select(i => i.GetProperty("ciclo_id").GetInt32()).ToArray();
        Assert.Equal([inativoExcluido], Ids("inativos_nao_convertidos"));
        Assert.Equal([semData], Ids("convertidos_sem_data_encerramento"));
        Assert.Equal([inativoExcluido], Ids("excluidos_fora_de_cancelado"));
        Assert.Equal([noAditivo], Ids("ciclos_em_aditivo_sem_contrato_pai"));
        Assert.Equal(["ciclo_id", "ciclo_codigo", "business_unit_id", "codigo_empresa", "status", "data"],
            relatorio.GetProperty("convertidos_sem_data_encerramento")[0].Keys());
    }
}
