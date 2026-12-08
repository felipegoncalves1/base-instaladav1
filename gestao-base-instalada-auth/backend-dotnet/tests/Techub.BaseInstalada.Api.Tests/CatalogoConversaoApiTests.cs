using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Conversão do catálogo atual (bloco B05, CAT-05) pela Api: o relatório de verificação da empresa ativa (quem tem <c>modelos_ativo</c> consultar) e
/// o de todas as empresas com a execução (administrador global). Os cadastros dos "dados atuais" são gravados direto no banco, inclusive os excluídos
/// logicamente. O índice único e os tamanhos aplicados no banco são provados na suíte em SQL Server real.
/// </summary>
public sealed class CatalogoConversaoApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("fabricantes", "tecnologias", "tipos_ativo", "modelos_ativo");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_seed.Admin, "admin", _seed.Bu1);

    private Task<int> SeedAsync<T>(T cadastro) where T : class =>
        factory.WithDbAsync(async db =>
        {
            db.Add(cadastro);
            await db.SaveChangesAsync(Ct);
            return (int)db.Entry(cadastro).Property("Id").CurrentValue!;
        });

    private static readonly DateTime Excluido = new(2026, 5, 1, 10, 0, 0);

    /// <summary>Fabricante, Tecnologia e Tipo de Ativo válidos da empresa, para os modelos.</summary>
    private async Task<(int Fabricante, int Tecnologia, int Tipo)> RelacoesAsync(int bu)
    {
        var f = await SeedAsync(new Fabricante { BusinessUnitId = bu, Nome = $"Fabricante {bu}" });
        var t = await SeedAsync(new Tecnologia { BusinessUnitId = bu, Nome = $"Tecnologia {bu}" });
        var ta = await SeedAsync(new TipoAtivo { BusinessUnitId = bu, Nome = $"Tipo {bu}" });
        return (f, t, ta);
    }

    private Task<int> ModeloAsync(int bu, (int F, int T, int Ta) r, string nome, string? pn, string? codigo, DateTime? excluido = null) =>
        SeedAsync(new ModeloAtivo
        {
            BusinessUnitId = bu, FabricanteId = r.F, TecnologiaId = r.T, TipoAtivoId = r.Ta, Nome = nome, PartNumber = pn, CodigoTerceiros = codigo,
            DeletedAt = excluido,
        });

    private static Dictionary<(string, int), JsonElement> Pendencias(JsonElement relatorio) =>
        relatorio.GetProperty("pendencias").EnumerateArray().ToDictionary(p => (p.GetProperty("cadastro").GetString()!, p.GetProperty("id").GetInt32()));

    private static string[] Motivos(JsonElement item) => item.GetProperty("descricao_motivos").EnumerateArray().Select(m => m.GetString()!).ToArray();

    [Fact]
    public async Task CA1_relatorio_com_os_motivos_da_historia()
    {
        var r = await RelacoesAsync(_seed.Bu1);
        var semPn = await ModeloAsync(_seed.Bu1, r, "Sem PN", null, "PRD-1");
        var pnLongo = await ModeloAsync(_seed.Bu1, r, "PN longo", new string('P', 70), "PRD-2");
        var marca = await SeedAsync(new Fabricante { BusinessUnitId = _seed.Bu1, Nome = "Marca X" });
        var marcaExcluida = await SeedAsync(new Fabricante { BusinessUnitId = _seed.Bu1, Nome = "MARCA X", Status = "INATIVO", DeletedAt = Excluido });
        await SeedAsync(new ModeloAtivo
        {
            BusinessUnitId = _seed.Bu1, FabricanteId = marcaExcluida, TecnologiaId = r.Tecnologia, TipoAtivoId = r.Tipo, Nome = "Usa a excluída",
            PartNumber = "PN-3", CodigoTerceiros = "PRD-3",
        });
        var tipoLongo = await SeedAsync(new TipoAtivo { BusinessUnitId = _seed.Bu1, Nome = new string('T', 130) });

        var relatorio = (await (await Admin().GetAsync("/api/v1/cadastros/modelos-ativo/relatorio-conversao", Ct)).JsonAsync())
            .AssertSuccess("Relatório de verificação do catálogo carregado.");

        Assert.Equal(["conversao_executada", "conversao_executada_em", "a_converter", "permanecem_excluidos", "pendencias", "casos"], relatorio.Keys());
        Assert.False(relatorio.GetProperty("conversao_executada").GetBoolean());
        var pendencias = Pendencias(relatorio);
        Assert.Equal(["Part Number não informado"], Motivos(pendencias[("modelos_ativo", semPn)]));
        Assert.Equal(["Part Number acima de 60 caracteres"], Motivos(pendencias[("modelos_ativo", pnLongo)]));
        Assert.Equal(["Nome repetido na empresa pela forma normalizada"], Motivos(pendencias[("fabricantes", marca)]));
        Assert.Equal(["Nome repetido na empresa pela forma normalizada"], Motivos(pendencias[("fabricantes", marcaExcluida)]));
        Assert.True(pendencias[("fabricantes", marcaExcluida)].GetProperty("excluido").GetBoolean());
        Assert.Equal(["Nome acima de 120 caracteres"], Motivos(pendencias[("tipos_ativo", tipoLongo)]));
        Assert.Equal(["cadastro", "id", "business_unit_id", "empresa_codigo", "nome", "part_number", "codigo_produto", "status", "excluido", "motivos",
            "descricao_motivos"], pendencias[("modelos_ativo", semPn)].Keys());
    }

    [Fact]
    public async Task CA2_com_pendencia_a_conversao_nao_roda_e_informa_as_pendencias()
    {
        await factory.GrantGlobalAdminAsync(_seed.Admin);
        var r = await RelacoesAsync(_seed.Bu2);
        var semCodigo = await ModeloAsync(_seed.Bu2, r, "Sem código", "PN-1", null);
        var excluido = await SeedAsync(new Fabricante { BusinessUnitId = _seed.Bu1, Nome = "Excluído", Status = "INATIVO", DeletedAt = Excluido });

        // O relatório de todas as empresas (administrador global) mostra a pendência da outra empresa.
        var relatorio = (await (await Admin().GetAsync("/api/v1/cadastros/conversao", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["Código de Terceiros não informado"], Motivos(Pendencias(relatorio)[("modelos_ativo", semCodigo)]));
        Assert.Equal("BU2", Pendencias(relatorio)[("modelos_ativo", semCodigo)].GetProperty("empresa_codigo").GetString());

        var response = await Admin().PostAsync("/api/v1/cadastros/conversao", null, Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = (await response.JsonAsync()).AssertError("CONVERSION_BLOCKED_BY_REPORT",
            "A conversão do catálogo não foi executada: corrija as pendências listadas no relatório de verificação.");
        var detalhe = error.GetProperty("details")[0];
        Assert.Equal(("CATALOGO_COM_PENDENCIA", "modelos_ativo", semCodigo, "BU2", "Código de Terceiros não informado"),
            (detalhe.GetProperty("code").GetString(), detalhe.GetProperty("cadastro").GetString(), detalhe.GetProperty("id").GetInt32(),
             detalhe.GetProperty("empresa").GetString(), detalhe.GetProperty("motivos").GetString()));
        Assert.NotNull(await factory.WithDbAsync(db => db.Fabricantes.IgnoreQueryFilters().Where(f => f.Id == excluido).Select(f => f.DeletedAt).SingleAsync(Ct)));
        Assert.False(await factory.WithDbAsync(db => db.SystemConfigs.AnyAsync(c => c.ConfigKey == "CATALOGO_CONVERSAO_CAT05", Ct)));
    }

    [Fact]
    public async Task CA2_modelo_em_uso_sem_codigo_corrigido_na_edicao_sai_do_relatorio_e_a_conversao_roda()
    {
        await factory.GrantGlobalAdminAsync(_seed.Admin);
        var r = await RelacoesAsync(_seed.Bu1);
        var semCodigo = await ModeloAsync(_seed.Bu1, r, "Sem código", "PN-1", null);
        await SeedAsync(new Ativo { BusinessUnitId = _seed.Bu1, Descricao = "Em uso", ModeloId = semCodigo });
        var comCodigo = await ModeloAsync(_seed.Bu1, r, "Com código", "PN-2", "PRD-10");
        var excluido = await SeedAsync(new Fabricante { BusinessUnitId = _seed.Bu1, Nome = "Fabricante excluído", Status = "INATIVO", DeletedAt = Excluido });
        var marca = await SeedAsync(new Fabricante { BusinessUnitId = _seed.Bu1, Nome = "Marca X" });
        var marcaSemUso = await SeedAsync(new Fabricante { BusinessUnitId = _seed.Bu1, Nome = "MARCA X", Status = "INATIVO", DeletedAt = Excluido });

        var antes = (await (await Admin().GetAsync("/api/v1/cadastros/modelos-ativo/relatorio-conversao", Ct)).JsonAsync()).GetProperty("data");
        Assert.True(Pendencias(antes).ContainsKey(("modelos_ativo", semCodigo)));
        Assert.False(Pendencias(antes).ContainsKey(("fabricantes", marcaSemUso))); // excluído sem uso que repete outro: não aparece
        Assert.False(Pendencias(antes).ContainsKey(("fabricantes", marca)));
        Assert.Equal(1, antes.GetProperty("permanecem_excluidos").GetInt32());

        (await (await Admin().PatchAsync($"/api/v1/cadastros/modelos-ativo/{semCodigo}", Http.Body("""{"codigo_produto":"PRD-11"}"""), Ct)).JsonAsync())
            .AssertSuccess("Modelo de ativo atualizado com sucesso.");
        var depois = (await (await Admin().GetAsync("/api/v1/cadastros/modelos-ativo/relatorio-conversao", Ct)).JsonAsync()).GetProperty("data");
        Assert.Empty(depois.GetProperty("pendencias").EnumerateArray());
        Assert.Equal(["Excluído logicamente: passa a Inativo e volta às consultas"],
            Motivos(depois.GetProperty("casos").EnumerateArray().Single(c => c.GetProperty("id").GetInt32() == excluido)));

        var converter = await Admin().PostAsync("/api/v1/cadastros/conversao", null, Ct);
        var resultado = (await converter.JsonAsync()).AssertSuccess("Conversão do catálogo executada com sucesso.");
        Assert.Equal((1, 1), (resultado.GetProperty("cadastros_convertidos").GetInt32(), resultado.GetProperty("permaneceram_excluidos").GetInt32()));

        // O Código de Terceiros do Modelo é o Código do Produto; o excluído volta como Inativo; o excluído sem uso que repete continua excluído.
        var modelo = (await (await Admin().GetAsync($"/api/v1/cadastros/modelos-ativo/{comCodigo}", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal("PRD-10", modelo.GetProperty("codigo_produto").GetString());
        var fabricante = (await (await Admin().GetAsync($"/api/v1/cadastros/fabricantes/{excluido}", Ct)).JsonAsync()).AssertSuccess("Fabricante carregado.");
        Assert.Equal("INATIVO", fabricante.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Admin().GetAsync($"/api/v1/cadastros/fabricantes/{marcaSemUso}", Ct)).StatusCode);
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "conversao_fabricantes", Ct));
        Assert.Equal((excluido, "{\"status\":\"INATIVO\",\"deleted_at\":null,\"justificativa\":\"Conversão CAT-05: cadastro excluído logicamente passa a Inativo.\"}"),
            (trilha.RecordId!.Value, trilha.NewValues));

        var marcaRelatorio = (await (await Admin().GetAsync("/api/v1/cadastros/conversao", Ct)).JsonAsync()).GetProperty("data");
        Assert.True(marcaRelatorio.GetProperty("conversao_executada").GetBoolean());
        var deNovo = await Admin().PostAsync("/api/v1/cadastros/conversao", null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, deNovo.StatusCode);
        (await deNovo.JsonAsync()).AssertError("CONVERSION_ALREADY_EXECUTED", "A conversão do catálogo já foi executada.");
    }

    [Fact]
    public async Task Permissoes_do_relatorio_e_da_conversao()
    {
        // O relatório da empresa é de quem tem modelos_ativo consultar; o de todas as empresas e a execução, só do administrador global.
        var ana = factory.ClientFor(_seed.Ana, "ana", _seed.Bu1);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync("/api/v1/cadastros/modelos-ativo/relatorio-conversao", Ct)).StatusCode);
        await factory.GrantAsync("Operador", false, true, false, false, "modelos_ativo");
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync("/api/v1/cadastros/modelos-ativo/relatorio-conversao", Ct)).StatusCode);

        var global = await Admin().GetAsync("/api/v1/cadastros/conversao", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, global.StatusCode);
        Assert.Equal("GLOBAL_ADMIN_REQUIRED", (await global.JsonAsync()).GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await Admin().PostAsync("/api/v1/cadastros/conversao", null, Ct)).StatusCode);
    }
}
