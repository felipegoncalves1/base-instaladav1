using System.Net;
using System.Text.Json;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B08 (AJ-BI-01) — Cliente (loja) no ciclo, com Vínculo de Cliente vigente: a lista de lojas do formulário (<c>/lookups/lojas-ciclo</c>) e a
/// conferência do vínculo nas passagens de status (Em implantação com loja e Ativo, na data efetiva; as saídas não conferem), pelos critérios de aceite.
/// </summary>
public sealed class CiclosVinculoClienteApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _contratoB;
    private int _l1;
    private int _l2;
    private int _l3;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        (_contratoB, _l1, _l2, _l3) = await factory.WithDbAsync(async db =>
        {
            var contratoB = new Domain.Contratos.Contrato { BusinessUnitId = _s.Base.Bu1, ProjetoId = _s.Base.ProjetoAtivo, NumeroContrato = "CT-B" };
            db.Contratos.Add(contratoB);
            var l1 = Loja("000700/01", "Loja Um", "Sorocaba");
            var l2 = Loja("000700/02", "Loja Dois", "Sorocaba");
            var l3 = Loja("000700/03", "Loja Três", "Sorocaba");
            l3.Status = ClienteStatus.Inativo;
            db.Clientes.AddRange(l1, l2, l3);
            await db.SaveChangesAsync(Ct);
            db.VinculosClientes.AddRange(
                VinculoCliente.Create(_s.Base.Bu1, l1.Id, _s.Base.ProjetoAtivo, null, new DateTime(2027, 1, 1), new DateTime(2027, 6, 30)),
                VinculoCliente.Create(_s.Base.Bu1, l2.Id, _s.Base.ProjetoAtivo, contratoB.Id, new DateTime(2027, 1, 1), null),
                VinculoCliente.Create(_s.Base.Bu1, l3.Id, _s.Base.ProjetoAtivo, null, new DateTime(2027, 1, 1), null));
            await db.SaveChangesAsync(Ct);
            return (contratoB.Id, l1.Id, l2.Id, l3.Id);
        });
    }

    public ValueTask DisposeAsync()
    {
        factory.Time.Set(null);
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private Cliente Loja(string? codigo, string nome, string cidade, string cnpj = "11222333000181")
    {
        var loja = Cliente.Create(_s.Base.Bu1, "Rede Lojas", nome, cnpj, $"Rua {nome}", codigo, null);
        loja.Cidade = cidade;
        loja.Uf = "SP";
        return loja;
    }

    private void Hoje(int ano, int mes, int dia) => factory.Time.Set(new DateTimeOffset(ano, mes, dia, 12, 0, 0, TimeSpan.FromHours(-3)));

    private async Task<List<JsonElement>> LojasAsync(string query)
    {
        var response = await Admin().GetAsync($"/api/v1/lookups/lojas-ciclo?{query}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.JsonAsync()).AssertSuccess("Lookup lojas.").EnumerateArray().ToList();
    }

    /// <summary>Ciclo da loja no Projeto Ativo; com <paramref name="comContrato"/>, no Contrato CT-001 (bloco B11, ABI-10: o Ativo exige Contrato).</summary>
    private Task<int> CicloAsync(string codigo, int ativo, int loja, string status, bool comContrato = false) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, ativo, c =>
        {
            c.ClienteId = loja; c.ProjetoId = _s.Base.ProjetoAtivo; c.Status = status; c.DataInicio = new DateTime(2027, 1, 10);
            if (comContrato) c.ContratoId = _s.Base.Contrato;
        });

    private async Task<JsonElement> TransicionarAsync(int id, object body, HttpStatusCode status = HttpStatusCode.OK)
    {
        var response = await Admin().PostJsonAsync($"/api/v1/base-instalada/{id}/transicionar-status", body);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private static void AssertRecusa(JsonElement json, string message)
    {
        Assert.False(json.GetProperty("success").GetBoolean());
        Assert.Equal(message, json.GetProperty("message").GetString());
    }

    // ── 1. Lista de lojas ──

    [Fact]
    public async Task CA1_lista_so_as_lojas_ativas_com_vinculo_vigente_no_Projeto_sem_Contrato_ou_com_o_Contrato_escolhido()
    {
        Hoje(2027, 3, 1);
        // L1: vínculo com P1 sem Contrato; L2: só com P1 e o Contrato B; L3: Inativa com vínculo vigente. Com P1 e o Contrato A, só L1 (das três).
        var comA = await LojasAsync($"projeto_id={_s.Base.ProjetoAtivo}&contrato_id={_s.Base.Contrato}&search=Sorocaba");
        var l1 = Assert.Single(comA);
        Assert.Equal((_l1, "000700/01 — Loja Um — Sorocaba"), (l1.GetProperty("id").GetInt32(), l1.GetProperty("label").GetString()));
        Assert.Equal("""{"codigo_terceiros":"000700/01","nome_fantasia":"Loja Um","razao_social":"Rede Lojas","cidade":"Sorocaba","uf":"SP","status":"ATIVO"}""",
            l1.GetProperty("meta").GetRawText());

        // Sem busca: as lojas do seed (vínculo com P1 desde 2020) também aparecem; L2 e L3 não.
        var todas = (await LojasAsync($"projeto_id={_s.Base.ProjetoAtivo}&contrato_id={_s.Base.Contrato}")).Select(l => l.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(_l1, todas);
        Assert.Contains(_s.Cliente, todas);
        Assert.DoesNotContain(_l2, todas);
        Assert.DoesNotContain(_l3, todas);

        // Com o Contrato B: L1 (sem Contrato) e L2; busca pelo Código de Terceiros e pelo Nome Fantasia.
        Assert.Equal([_l2, _l1], (await LojasAsync($"projeto_id={_s.Base.ProjetoAtivo}&contrato_id={_contratoB}&search=000700"))
            .Select(l => l.GetProperty("id").GetInt32()));
        Assert.Equal([_l2], (await LojasAsync($"projeto_id={_s.Base.ProjetoAtivo}&contrato_id={_contratoB}&search=Dois")).Select(l => l.GetProperty("id").GetInt32()));
        // Na data efetiva da operação: depois de 30/06/2027 o vínculo de L1 não vale mais.
        Assert.Empty(await LojasAsync($"projeto_id={_s.Base.ProjetoAtivo}&data=2027-07-05&search=Loja Um"));
        // Sem Projeto, nenhuma loja; com o id, só a loja já gravada no ciclo (para mostrar o rótulo), mesmo Inativa.
        Assert.Empty(await LojasAsync("search=Sorocaba"));
        Assert.Equal("000700/03 — Loja Três — Sorocaba", Assert.Single(await LojasAsync($"id={_l3}")).GetProperty("label").GetString());
    }

    // ── 2. Conferência ──

    [Fact]
    public async Task CA2_Em_implantacao_depois_do_fim_do_vinculo_e_recusada_e_a_alteracao_so_da_localizacao_e_aceita()
    {
        var id = await CicloAsync("BI-2027-000001", _s.Ativo1, _l1, CicloStatus.Pendente);
        Hoje(2027, 7, 5);

        AssertRecusa(await TransicionarAsync(id, new { status = "EM_IMPLANTACAO", data_evento = "2027-07-05" }, HttpStatusCode.BadRequest),
            "A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 em 05/07/2027.");
        AssertRecusa(await TransicionarAsync(id, new { status = "EM_IMPLANTACAO" }, HttpStatusCode.BadRequest), // sem data: a do dia
            "A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 em 05/07/2027.");
        Assert.Equal(CicloStatus.Pendente, (await CicloTestData.CicloAsync(factory, id)).Status);

        // A alteração de outro campo não confere o vínculo, mesmo encerrado.
        var response = await Admin().PatchAsync($"/api/v1/base-instalada/{id}", Http.Body("""{"localizacao":"Sala 3"}"""), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        (await response.JsonAsync()).AssertSuccess("Ciclo atualizado com sucesso.");
        Assert.Equal("Sala 3", (await CicloTestData.CicloAsync(factory, id)).Localizacao);

        // Na data em que o vínculo vigia, a passagem é aceita.
        await TransicionarAsync(id, new { status = "EM_IMPLANTACAO", data_evento = "2027-06-20" });
        Assert.Equal(CicloStatus.EmImplantacao, (await CicloTestData.CicloAsync(factory, id)).Status);
    }

    [Fact]
    public async Task CA2_solicitacao_de_devolucao_nao_e_recusada_pelo_vinculo_vencido()
    {
        var id = await CicloAsync("BI-2027-000002", _s.Ativo2, _l1, CicloStatus.Ativo);
        Hoje(2027, 7, 5);

        await TransicionarAsync(id, new { status = "EM_PROCESSO_DEVOLUCAO", motivo = "Fim do atendimento", data_evento = "2027-07-05" });

        Assert.Equal(CicloStatus.EmProcessoDevolucao, (await CicloTestData.CicloAsync(factory, id)).Status);
    }

    [Fact]
    public async Task CA2_Ativo_confere_o_vinculo_na_Data_de_Implantacao_mesmo_encerrado_depois()
    {
        var l4 = await factory.WithDbAsync(async db =>
        {
            var loja = Loja("000700/04", "Loja Quatro", "Itu");
            db.Clientes.Add(loja);
            await db.SaveChangesAsync(Ct);
            db.VinculosClientes.Add(VinculoCliente.Create(_s.Base.Bu1, loja.Id, _s.Base.ProjetoAtivo, null, new DateTime(2027, 1, 1), new DateTime(2027, 7, 31)));
            await db.SaveChangesAsync(Ct);
            return loja.Id;
        });
        var id = await CicloAsync("BI-2027-000003", _s.Ativo3, l4, CicloStatus.EmImplantacao, comContrato: true);
        Hoje(2027, 8, 5);

        AssertRecusa(await TransicionarAsync(id, new { status = "ATIVO", data_evento = "2027-08-05" }, HttpStatusCode.BadRequest),
            "A loja não tem Vínculo de Cliente vigente com o Projeto PRJ-1 e o Contrato CT-001 em 05/08/2027.");
        await TransicionarAsync(id, new { status = "ATIVO", data_evento = "2027-07-20" });

        var ciclo = await CicloTestData.CicloAsync(factory, id);
        Assert.Equal((CicloStatus.Ativo, new DateTime(2027, 7, 20)), (ciclo.Status, ciclo.DataAtivacao!.Value));
    }

    [Fact]
    public async Task CA2_loja_sem_codigo_de_terceiros_nao_passa_a_Ativo_e_a_com_codigo_e_vinculo_sem_Localidade_passa()
    {
        var semCodigo = await factory.WithDbAsync(async db =>
        {
            var loja = Loja(null, "Loja Sem Código", "Itu", "44555666000154");
            db.Clientes.Add(loja);
            await db.SaveChangesAsync(Ct);
            db.VinculosClientes.Add(VinculoCliente.Create(_s.Base.Bu1, loja.Id, _s.Base.ProjetoAtivo, null, new DateTime(2020, 1, 1), null));
            await db.SaveChangesAsync(Ct);
            return loja.Id;
        });
        var recusado = await CicloAsync("BI-2027-000004", _s.Ativo1, semCodigo, CicloStatus.EmImplantacao, comContrato: true);
        Hoje(2027, 3, 1);
        AssertRecusa(await TransicionarAsync(recusado, new { status = "ATIVO", data_evento = "2027-03-01" }, HttpStatusCode.BadRequest),
            "A loja Loja Sem Código não tem Código de Terceiros.");

        // Loja com Código de Terceiros e vínculo vigente, sem Localidade: a Localidade deixou de ser exigida no Ativo.
        var aceito = await CicloAsync("BI-2027-000005", _s.Ativo2, _s.Cliente, CicloStatus.EmImplantacao, comContrato: true);
        await TransicionarAsync(aceito, new { status = "ATIVO", data_evento = "2027-03-01" });
        var ciclo = await CicloTestData.CicloAsync(factory, aceito);
        Assert.Equal((CicloStatus.Ativo, (int?)null), (ciclo.Status, ciclo.LocalidadeId));
    }
}
