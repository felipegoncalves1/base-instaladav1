using System.Net;
using ClosedXML.Excel;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// GET /api/v1/base-instalada/export (ExportController.ciclos do Node: CICLO_COLUMNS, filtros da listagem) e
/// GET /api/v1/base-instalada/:id/alteracoes (histórico genérico).
/// </summary>
public sealed class CiclosExportacaoApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _ciclo;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        _ciclo = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000001", _s.Ativo1, c =>
        {
            c.Status = "EM_PROCESSO_DEVOLUCAO"; c.ClienteId = _s.Cliente; c.ProjetoId = _s.Base.ProjetoAtivo; c.ContratoId = _s.Base.Contrato;
            c.LocalidadeId = _s.Localidade; c.StatusOperacional = "EM_MANUTENCAO"; c.NfSaida = "NF-10"; c.ParcelaTotal = 12; c.ValorAmortizacao = 1500.5m;
            c.IdPricing = "PRC-1"; c.DataFim = new DateTime(2026, 12, 31);
        });
        await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000002", _s.Ativo2, c => c.Monitoramento = false);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    [Fact]
    public async Task Exportacao_xlsx_com_as_colunas_do_Node_e_os_filtros_da_listagem()
    {
        var response = await Admin().GetAsync("/api/v1/base-instalada/export?status=EM_PROCESSO_DEVOLUCAO&page=5&pageSize=1&ativo_id=abc", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("attachment; filename=\"base-instalada-", response.Content.Headers.GetValues("Content-Disposition").Single());
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        var sheet = workbook.Worksheet(1);
        Assert.Equal("Base instalada", sheet.Name);
        // AJ-BI-01: a loja (Código de Terceiros e Nome Fantasia, com a cidade e a UF dela) no lugar da Localidade.
        Assert.Equal(["Ciclo", "Status", "Situação", "Ativo", "Fabricante", "Modelo", "Número de série", "Patrimônio", "Cliente", "Código de Terceiros",
            "Projeto", "Contrato", "Loja (Nome Fantasia)", "Cidade/UF", "Início do ciclo", "Fim do ciclo", "Status operacional", "Monitoramento", "NF de envio",
            "Parcelas", "Valor da parcela", "ID Pricing"], Enumerable.Range(1, 22).Select(c => sheet.Cell(1, c).GetString()));
        Assert.Equal(2, sheet.LastRowUsed()!.RowNumber()); // só o ciclo do filtro (página/tamanho da tela ignorados)
        Assert.Equal(["BI-2026-000001", "Em processo de devolução", "Ativo", "Notebook 1", "Dell", "Latitude", "SN-1", "PAT-1", "Cliente Alfa", "000100/01",
            "PRJ-1 - Projeto Ativo", "CT-001", "Sede Alfa", "Campinas/SP"], Enumerable.Range(1, 14).Select(c => sheet.Cell(2, c).GetString()));
        Assert.Equal((new DateTime(2026, 6, 1), new DateTime(2026, 12, 31)), (sheet.Cell(2, 15).GetDateTime(), sheet.Cell(2, 16).GetDateTime()));
        Assert.Equal("dd/mm/yyyy", sheet.Cell(2, 15).Style.NumberFormat.Format);
        Assert.Equal(["Em manutenção", "Sim", "NF-10", "0/12"], Enumerable.Range(17, 4).Select(c => sheet.Cell(2, c).GetString()));
        Assert.Equal(1500.5, sheet.Cell(2, 21).GetDouble());
        Assert.Equal("PRC-1", sheet.Cell(2, 22).GetString());

        // Os filtros fiscais não chegam à exportação (o ExportController do Node não os repassa).
        var todos = await Admin().GetAsync("/api/v1/base-instalada/export?sort=status&nf_saida=ZZZ&filial_id=999", Ct);
        using var completo = new XLWorkbook(new MemoryStream(await todos.Content.ReadAsByteArrayAsync(Ct)));
        Assert.Equal(["BI-2026-000001", "BI-2026-000002"], new[] { 2, 3 }.Select(r => completo.Worksheet(1).Cell(r, 1).GetString()));
        Assert.Equal(("Não", ""), (completo.Worksheet(1).Cell(3, 18).GetString(), completo.Worksheet(1).Cell(3, 20).GetString()));
    }

    [Fact]
    public async Task Exportacao_exige_leitura_da_base_instalada()
    {
        var response = await factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1).GetAsync("/api/v1/base-instalada/export", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Alteracoes_do_ciclo_pelo_historico_generico()
    {
        await Admin().PatchAsync($"/api/v1/base-instalada/{_ciclo}", Http.Body("""{"observacao":"nova","localizacao":"Sala 1"}"""), Ct);

        var response = await Admin().GetAsync($"/api/v1/base-instalada/{_ciclo}/alteracoes", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = (await response.JsonAsync()).AssertSuccess("Success");
        var evento = Assert.Single(data.EnumerateArray());
        Assert.Equal("edicao_ciclo", evento.GetProperty("action").GetString());
        Assert.Contains("Sala 1", evento.GetProperty("changes").GetRawText());
        var outraBu = await factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu2).GetAsync($"/api/v1/base-instalada/{_ciclo}/alteracoes", Ct);
        Assert.Equal(HttpStatusCode.NotFound, outraBu.StatusCode);
    }
}
