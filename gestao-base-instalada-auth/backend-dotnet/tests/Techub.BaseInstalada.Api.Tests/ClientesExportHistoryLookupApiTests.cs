using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// GET /api/v1/clientes/export (.xlsx), GET /api/v1/clientes/:id/alteracoes (histórico) e GET /api/v1/lookups/clientes
/// (autocomplete), comparados ao Node.
/// </summary>
public sealed class ClientesExportHistoryLookupApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;

    public async ValueTask InitializeAsync() => _seed = await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_seed.Admin, "admin", bu ?? _seed.Bu1);

    private int _codigo;

    /// <summary>
    /// Cliente (loja) pela Api (bloco B06 — CLI-01: endereço em campos e Código de Terceiros único, um por cliente). A situação nasce Ativa; o Inativo
    /// é gravado direto no banco (a inativação com situação é da CLI-06).
    /// </summary>
    private async Task<int> CreateAsync(HttpClient client, string razaoSocial, string cnpj, string endereco, string? status = null)
    {
        var codigo = $"{Interlocked.Increment(ref _codigo)}/1";
        var response = await client.PostJsonAsync("/api/v1/clientes", new
        {
            razao_social = razaoSocial, nome_fantasia = "Fantasia", cnpj, endereco, numero = "1", bairro = "Centro", cidade = "Campinas", uf = "SP",
            cep = "13010-000", codigo_terceiros = codigo,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await response.JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
        if (status is not null)
            await factory.WithDbAsync(async db =>
            {
                (await db.Clientes.SingleAsync(c => c.Id == id, Ct)).Status = status;
                return await db.SaveChangesAsync(Ct);
            });
        return id;
    }

    private static IEnumerable<string> FileNamesAroundNow()
    {
        var offset = TimeSpan.FromHours(-3);
        var now = DateTime.UtcNow + offset;
        return new[] { now.AddMinutes(-5), now, now.AddMinutes(5) }.Select(d => $"clientes-{d:yyyy-MM-dd}.xlsx").Distinct();
    }

    // ── Exportação ───────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Exportacao_xlsx_com_os_filtros_da_listagem()
    {
        var client = Admin();
        await CreateAsync(client, "Beta Comércio Ltda", "12.abc.345/01de-35", "Rua B");
        await CreateAsync(client, "Alfa Serviços", "11.222.333/0001-81", "Av. A");
        await CreateAsync(client, "Gama Inativa", "11.222.333/0001-81", "Rua G", status: "INATIVO");
        await CreateAsync(Admin(_seed.Bu2), "Outra BU", "11.222.333/0001-81", "Rua O");

        var response = await client.GetAsync("/api/v1/clientes/export?status=ATIVO&sort=razao_social&page=9&pageSize=1", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType!.ToString());
        var disposition = response.Content.Headers.GetValues("Content-Disposition").Single();
        Assert.Contains(disposition, FileNamesAroundNow().Select(f => $"attachment; filename=\"{f}\"; filename*=UTF-8''{f}"));
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        var bytes = await response.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(bytes.Length, response.Content.Headers.ContentLength);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = Assert.Single(workbook.Worksheets);
        Assert.Equal("Clientes", sheet.Name);
        Assert.Equal("Gestão Base Instalada", workbook.Properties.Author);
        Assert.Equal(["Razão Social", "Nome Fantasia", "CNPJ", "Código de Terceiros", "Endereço", "Bairro", "Cidade", "UF", "CEP", "Situação", "Origem"],
            Enumerable.Range(1, 11).Select(c => sheet.Cell(1, c).GetString()));
        Assert.Equal(["Alfa Serviços", "Fantasia", "11.222.333/0001-81", "000002/01", "Av. A, 1", "Centro", "Campinas", "SP", "13010-000", "Ativo", "Interno"],
            Enumerable.Range(1, 11).Select(c => sheet.Cell(2, c).GetString())); // página e tamanho da tela são ignorados
        Assert.Equal("12.ABC.345/01DE-35", sheet.Cell(3, 3).GetString());
        Assert.True(sheet.Cell(4, 1).IsEmpty()); // só os ATIVO da BU 1
        Assert.True(sheet.Cell(1, 1).Style.Font.Bold);
        Assert.Equal(XLColor.FromArgb(0xE2, 0xE8, 0xF0), sheet.Cell(1, 1).Style.Fill.BackgroundColor);
        Assert.Equal(1, sheet.SheetView.SplitRow); // cabeçalho congelado
        Assert.Equal("A1:K3", sheet.AutoFilter.Range.RangeAddress.ToStringRelative());
        Assert.Equal([40d, 17d, 20d, 23d, 40d, 12d, 12d, 12d, 12d, 12d, 12d], Enumerable.Range(1, 11).Select(c => sheet.Column(c).Width));
    }

    [Fact]
    public async Task Exportacao_vazia_tem_so_o_cabecalho()
    {
        var response = await Admin().GetAsync("/api/v1/clientes/export?search=nada-encontrado", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        var sheet = workbook.Worksheet(1);
        Assert.Equal("Razão Social", sheet.Cell(1, 1).GetString());
        Assert.True(sheet.Cell(2, 1).IsEmpty());
    }

    [Fact]
    public async Task Exportacao_acima_de_10_mil_linhas_e_400_EXPORT_TOO_LARGE()
    {
        await factory.WithDbAsync(async db =>
        {
            for (var i = 0; i < 10_001; i++)
                db.Clientes.Add(Cliente.Create(_seed.Bu1, $"Cliente {i:D5}", null, "11222333000181", $"Rua {i}", null, null));
            return await db.SaveChangesAsync(Ct);
        });

        var response = await Admin().GetAsync("/api/v1/clientes/export", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = (await response.JsonAsync()).AssertError("EXPORT_TOO_LARGE",
            "A exportação tem 10.001 linhas; o limite é 10.000. Refine os filtros e exporte de novo.");
        Assert.Empty(error.GetProperty("details").EnumerateArray());
    }

    [Fact]
    public async Task Exportacao_exige_a_BU_ativa()
    {
        var response = await factory.ClientFor(_seed.Admin, "admin").GetAsync("/api/v1/clientes/export", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        (await response.JsonAsync()).AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
    }

    // ── Histórico de alterações ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Historico_campo_a_campo_mais_recente_primeiro()
    {
        var client = Admin();
        var id = await CreateAsync(client, "Techub Comércio", "11.222.333/0001-81", "Rua A");
        var update = await client.PutAsync($"/api/v1/clientes/{id}", Http.Body("""{"razao_social":"Techub Comércio e Serviços","status":"ATIVO"}"""), Ct);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var response = await client.GetAsync($"/api/v1/clientes/{id}/alteracoes", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Techub Comércio e Serviços", raw); // acentos sem escape, como o JSON.stringify
        var entries = (await response.JsonAsync()).AssertSuccess("Success").EnumerateArray().ToList();
        Assert.Equal(2, entries.Count);
        Assert.Equal(["id", "at", "actor", "action", "type", "changes"], entries[0].Keys());
        Assert.Equal(("edicao_cliente", "update"), (entries[0].GetProperty("action").GetString(), entries[0].GetProperty("type").GetString()));
        entries[0].GetProperty("at").AssertIsoUtc();
        Assert.Equal(["id", "name"], entries[0].GetProperty("actor").Keys());
        Assert.Equal("Usuário admin", entries[0].GetProperty("actor").GetProperty("name").GetString());
        var change = Assert.Single(entries[0].GetProperty("changes").EnumerateArray()); // status igual: fora
        Assert.Equal(["field", "oldValue", "newValue"], change.Keys());
        Assert.Equal(("razao_social", "Techub Comércio", "Techub Comércio e Serviços"),
            (change.GetProperty("field").GetString(), change.GetProperty("oldValue").GetString(), change.GetProperty("newValue").GetString()));

        Assert.Equal(("criacao_cliente", "create"), (entries[1].GetProperty("action").GetString(), entries[1].GetProperty("type").GetString()));
        Assert.Equal(["razao_social", "cnpj", "status"], entries[1].GetProperty("changes").EnumerateArray().Select(c => c.GetProperty("field").GetString()));
    }

    [Fact]
    public async Task Historico_de_cliente_inativado_continua_visivel()
    {
        // Bloco B07 (CLI-06): a inativação é pela ação própria, com justificativa, e não exclui.
        var client = Admin();
        var id = await CreateAsync(client, "Vai Sair", "11.222.333/0001-81", "Rua S");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/clientes/{id}/inativar", new { justificativa = "Fechou" }, Ct)).StatusCode);

        var response = await client.GetAsync($"/api/v1/clientes/{id}/alteracoes", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = (await response.JsonAsync()).GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(["inativacao_cliente", "criacao_cliente"], entries.Select(e => e.GetProperty("action").GetString()));
    }

    [Fact]
    public async Task Historico_de_outra_BU_ou_id_invalido_e_404()
    {
        var idBu2 = await CreateAsync(Admin(_seed.Bu2), "Da BU 2", "11.222.333/0001-81", "Rua 2");

        var outraBu = await Admin().GetAsync($"/api/v1/clientes/{idBu2}/alteracoes", Ct);
        Assert.Equal(HttpStatusCode.NotFound, outraBu.StatusCode);
        var error = (await outraBu.JsonAsync()).AssertError("NOT_FOUND", "Registro não encontrado ou não pertence à BU ativa.");
        Assert.Empty(error.GetProperty("details").EnumerateArray());

        var invalido = await Admin().GetAsync("/api/v1/clientes/abc/alteracoes", Ct);
        Assert.Equal(HttpStatusCode.NotFound, invalido.StatusCode);
        (await invalido.JsonAsync()).AssertError("NOT_FOUND", "Registro não encontrado.");
    }

    // ── Lookup ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Lookup_de_clientes_no_formato_do_Node()
    {
        var client = Admin();
        var beta = await CreateAsync(client, "Beta Comércio", "12.abc.345/01de-35", "Rua B");
        await CreateAsync(client, "Alfa Serviços", "11.222.333/0001-81", "Rua A");
        await CreateAsync(client, "Inativo", "11.222.333/0001-81", "Rua I", status: "INATIVO");

        var all = (await (await factory.ClientFor(_seed.Ana, "ana", _seed.Bu1).GetAsync("/api/v1/lookups/clientes", Ct)).JsonAsync())
            .AssertSuccess("Lookup clientes.").EnumerateArray().ToList();
        Assert.Equal(["Alfa Serviços", "Beta Comércio"], all.Select(o => o.GetProperty("label").GetString()));
        Assert.Equal(["id", "label", "meta"], all[0].Keys());
        Assert.Equal(["nome_fantasia", "cnpj", "codigo_terceiros"], all[0].GetProperty("meta").Keys());

        var search = (await (await client.GetAsync("/api/v1/lookups/clientes?search=%2012ABC%20&pageSize=1", Ct)).JsonAsync())
            .GetProperty("data").EnumerateArray().ToList();
        var option = Assert.Single(search);
        Assert.Equal(beta, option.GetProperty("id").GetInt32());
        Assert.Equal("12ABC34501DE35", option.GetProperty("meta").GetProperty("cnpj").GetString());

        var limited = (await (await client.GetAsync("/api/v1/lookups/clientes?pageSize=1", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(1, limited.GetArrayLength());
    }

    [Fact]
    public async Task Lookup_de_clientes_exige_BU_ativa()
    {
        // Mais de uma empresa disponível: a sessão sem empresa fica sem empresa (com uma só, ela seria assumida — CTX-01).
        await factory.LinkExtraCompanyAsync(_seed.Ana);
        var response = await factory.ClientFor(_seed.Ana, "ana").GetAsync("/api/v1/lookups/clientes", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        (await response.JsonAsync()).AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
    }
}
