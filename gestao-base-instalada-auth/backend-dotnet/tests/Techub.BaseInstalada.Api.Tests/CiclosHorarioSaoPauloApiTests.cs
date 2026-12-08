using System.Net;
using Microsoft.EntityFrameworkCore;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// "Hoje" e "agora" no horário de São Paulo (correção do Node de 29/11: <c>todaySaoPaulo</c>/<c>nowSaoPauloDateTime</c>): às 22h30
/// de São Paulo (01h30 UTC do dia seguinte) a inclusão, a transição, o encerramento e o nome do arquivo exportado usam o dia de
/// São Paulo, e <c>ultimo_status_em</c> é o horário de parede (não o UTC).
/// </summary>
public sealed class CiclosHorarioSaoPauloApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    /// <summary>29/11/2026 22:30 em São Paulo.</summary>
    private static readonly DateTimeOffset Instante = new(2026, 11, 30, 1, 30, 0, TimeSpan.Zero);

    private static readonly DateTime DiaDeSaoPaulo = new(2026, 11, 29);

    private CicloSeed _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        factory.Time.Set(Instante);
    }

    public ValueTask DisposeAsync()
    {
        factory.Time.Set(null);
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Inclusao_transicao_encerramento_e_exportacao_usam_o_dia_e_a_hora_de_Sao_Paulo()
    {
        var admin = factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

        // Inclusão sem data_inicio: o dia de São Paulo (o Node gravava o dia UTC, 30/11).
        var criado = await admin.PostJsonAsync("/api/v1/base-instalada", new
        {
            ativo_id = _s.Ativo1, monitoramento = "SIM", cliente_id = _s.Cliente, projeto_id = _s.Base.ProjetoAtivo, contrato_id = _s.Base.Contrato,
            localidade_id = _s.Localidade,
        });
        Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        var id = (await criado.JsonAsync()).AssertSuccess("Ciclo criado com sucesso.").GetProperty("id").GetInt32();
        var ciclo = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal((DiaDeSaoPaulo, new DateTime(2026, 11, 29, 22, 30, 0)), (ciclo.DataInicio, ciclo.CreatedAt));
        Assert.EndsWith("\"data_inicio\":\"2026-11-29\"}", (await CicloTestData.AuditAsync(factory)).Single().NewValues);
        Assert.StartsWith("BI-2026-", ciclo.CicloCodigo); // ano de São Paulo

        // Transição: a Data de Implantação é informada (bloco B11, ABI-10: sem assumir a de hoje) e não pode ser futura — o "hoje" é o dia de São Paulo
        // (29/11 às 22h30, já 30/11 em UTC); ultimo_status_em = 22:30 (horário de parede, sem estar 3 h adiantado).
        var amanha = await admin.PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", new { status = "ATIVO", data_evento = "2026-11-30" });
        Assert.Equal(HttpStatusCode.BadRequest, amanha.StatusCode);
        Assert.Equal("A Data de Implantação não pode ser futura.", (await amanha.JsonAsync()).GetProperty("message").GetString());
        var transicao = await admin.PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", new { status = "ATIVO", data_evento = "2026-11-29" });
        Assert.Equal(HttpStatusCode.OK, transicao.StatusCode);
        ciclo = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal((DiaDeSaoPaulo, new DateTime(2026, 11, 29, 22, 30, 0)), (ciclo.DataAtivacao!.Value, ciclo.UltimoStatusEm!.Value));
        var mudanca = await factory.WithDbAsync(db => db.CicloStatusHistories.SingleAsync(h => h.CicloId == id, Ct));
        Assert.Equal(new DateTime(2026, 11, 29, 22, 30, 0), mudanca.ChangedAt);

        // Encerramento: data_fim = dia de São Paulo (trilha e evento também).
        var encerrar = await admin.PostJsonAsync($"/api/v1/base-instalada/{id}/encerrar", new { motivoEncerramento = "Fim" });
        Assert.Equal(HttpStatusCode.OK, encerrar.StatusCode);
        Assert.Equal(DiaDeSaoPaulo, (await CicloTestData.CicloAsync(factory, id)).DataFim);
        var trilha = await CicloTestData.AuditAsync(factory);
        Assert.Contains("\"data_fim\":\"2026-11-29\"", trilha.Single(a => a.Action == "encerramento_ciclo").NewValues);
        var evento = (await CicloTestData.EventsAsync(factory)).Single(e => e.Type == "ciclo.encerrado");
        Assert.Equal("2026-11-29", evento.Data["dataFim"]!.GetValue<string>());

        // Nome do arquivo exportado com o dia de São Paulo (exportFileName/todaySaoPaulo).
        var export = await admin.GetAsync("/api/v1/base-instalada/export", Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.StartsWith("attachment; filename=\"base-instalada-2026-11-29.xlsx\"", export.Content.Headers.GetValues("Content-Disposition").Single());
    }
}
