using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Filiais;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B02 — AJ-BI-03: filial nas NFs do ciclo. As opções (lookup) só com as filiais Ativas, no formato "Código - Descrição"; a filial já
/// gravada aparece mesmo Inativa (o detalhe traz a situação, para a tela marcar "(inativa)"); a gravação confere a filial de saída e a de entrada
/// (empresa ativa e Ativa), salvo quando o valor não muda. Dados do <see cref="CicloTestData"/>: SP01 Ativa e RJ01 Inativa.
/// </summary>
public sealed class FilialNasNfsDoCicloApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        await factory.GrantAdminAsync("filiais");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string url, string? json, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(status == response.StatusCode, $"{method} {url}: {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    // ── CA 1 — Opções ────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_Opcoes_da_NF_so_com_as_filiais_Ativas_no_formato_Codigo_Descricao()
    {
        var items = (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/lookups/filiais?pageSize=200", null, HttpStatusCode.OK)).AssertSuccess("Lookup filiais.");

        var item = Assert.Single(items.EnumerateArray()); // RJ01 (Inativa) fora
        Assert.Equal((_s.Filial, "SP01 - São Paulo"), (item.GetProperty("id").GetInt32(), item.GetProperty("label").GetString()));
    }

    [Fact]
    public async Task CA1_Ciclo_com_a_filial_de_saida_inativada_depois_mostra_a_filial_com_a_situacao()
    {
        var rj = await factory.WithDbAsync(async db =>
        {
            var filial = new Filial { BusinessUnitId = _s.Base.Bu1, Codigo = "RJ02", Nome = "Rio Centro" };
            db.Filiais.Add(filial);
            await db.SaveChangesAsync(Ct);
            return filial.Id;
        });
        var ciclo = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000001", _s.Ativo1, c =>
        {
            c.FilialSaidaId = rj;
            c.NfDevolucaoFilialEntradaId = rj;
            c.NfDevolucaoNumero = "77";
        });
        await factory.WithDbAsync(async db => // inativada depois de gravada no ciclo (dado preparado no teste)
        {
            (await db.Filiais.SingleAsync(f => f.Id == rj, Ct)).Status = FilialStatus.Inativo;
            return await db.SaveChangesAsync(Ct);
        });

        var detail = (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/base-instalada/{ciclo}", null, HttpStatusCode.OK)).AssertSuccess("Ciclo encontrado.");

        Assert.Equal((rj, "RJ02", "Rio Centro", "INATIVO"), (detail.GetProperty("filial_saida_id").GetInt32(), detail.GetProperty("filial_saida_codigo").GetString(),
            detail.GetProperty("filial_saida_nome").GetString(), detail.GetProperty("filial_saida_status").GetString()));
        Assert.Equal((rj, "RJ02", "Rio Centro", "INATIVO", "77"), (detail.GetProperty("nf_devolucao_filial_entrada_id").GetInt32(),
            detail.GetProperty("nf_devolucao_filial_entrada_codigo").GetString(), detail.GetProperty("nf_devolucao_filial_entrada_nome").GetString(),
            detail.GetProperty("nf_devolucao_filial_entrada_status").GetString(), detail.GetProperty("nf_devolucao_numero").GetString()));
    }

    // ── CA 2 — Gravação ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_NF_de_devolucao_com_filial_de_entrada_Inativa_recusada_com_a_mensagem_da_filial_de_entrada()
    {
        var id = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000003", _s.Ativo2, c => c.Status = CicloStatus.EmProcessoDevolucao);
        object Corpo(int filial) => new
        {
            status = "DEVOLVIDO", motivo = "fim", nf_devolucao_numero = "77", nf_devolucao_xml = "<nfe/>", nf_devolucao_filial_entrada_id = filial,
        };

        var inativa = await (await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", Corpo(_s.FilialInativa))).JsonAsync();
        Assert.Equal("""{"success":false,"message":"Filial de entrada não está ativa."}""", inativa.GetRawText());
        var outraEmpresa = await factory.WithDbAsync(async db =>
        {
            var filial = new Filial { BusinessUnitId = _s.Base.Bu2, Codigo = "SP01", Nome = "Outra empresa" };
            db.Filiais.Add(filial);
            await db.SaveChangesAsync(Ct);
            return filial.Id;
        });
        var naoEncontrada = await (await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", Corpo(outraEmpresa))).JsonAsync();
        Assert.Equal("""{"success":false,"message":"Filial não encontrada ou não pertence à empresa ativa."}""", naoEncontrada.GetRawText());

        var c = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal((CicloStatus.EmProcessoDevolucao, (int?)null, (string?)null), (c.Status, c.NfDevolucaoFilialEntradaId, c.NfDevolucaoNumero)); // nada gravado
        Assert.Empty(await factory.WithDbAsync(db => db.CicloStatusHistories.ToListAsync(Ct)));

        var aceita = await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", Corpo(_s.Filial));
        Assert.Equal(HttpStatusCode.OK, aceita.StatusCode);
        Assert.Equal(_s.Filial, (await CicloTestData.CicloAsync(factory, id)).NfDevolucaoFilialEntradaId);
    }

    [Fact]
    public async Task CA2_Ciclo_com_a_filial_inativa_ja_gravada_aceita_a_alteracao_de_outro_campo()
    {
        var id = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000004", _s.Ativo3, c => c.FilialSaidaId = _s.FilialInativa);

        // A tela manda a filial gravada de volta junto com o campo alterado: o valor não muda, a conferência não vale.
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/v1/base-instalada/{id}",
            $$"""{"observacao":"Conferido","filial_saida_id":{{_s.FilialInativa}},"nf_saida":"123"}""", HttpStatusCode.OK))
            .AssertSuccess("Ciclo atualizado com sucesso.");
        var c = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal(("Conferido", (int?)_s.FilialInativa, "123"), (c.Observacao, c.FilialSaidaId, c.NfSaida));

        // Trocar para outra filial Inativa (ou de outra empresa) continua recusado; trocar para a Ativa, aceito.
        var outra = await factory.WithDbAsync(async db =>
        {
            var filial = new Filial { BusinessUnitId = _s.Base.Bu1, Codigo = "MG01", Nome = "Minas", Status = FilialStatus.Inativo };
            db.Filiais.Add(filial);
            await db.SaveChangesAsync(Ct);
            return filial.Id;
        });
        var erro = (await SendAsync(Admin(), HttpMethod.Patch, $"/api/v1/base-instalada/{id}", $$"""{"filial_saida_id":{{outra}}}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Filial de saída não está ativa.");
        Assert.Equal("filial_saida_id", erro.GetProperty("details")[0].GetProperty("field").GetString());
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/v1/base-instalada/{id}", $$"""{"filial_saida_id":{{_s.Filial}}}""", HttpStatusCode.OK))
            .AssertSuccess("Ciclo atualizado com sucesso.");
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/v1/base-instalada/{id}", """{"filial_saida_id":null}""", HttpStatusCode.OK)) // limpar
            .AssertSuccess("Ciclo atualizado com sucesso.");
        Assert.Null((await CicloTestData.CicloAsync(factory, id)).FilialSaidaId);
    }
}
