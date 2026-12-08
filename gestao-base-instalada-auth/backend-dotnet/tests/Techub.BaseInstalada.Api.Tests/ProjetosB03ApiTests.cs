using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B03 — a verificação "Projeto aceita inclusão" no ciclo com a exceção da Troca Técnica (PRJ-03, D-005) e as conversões dos projetos
/// atuais pela Api (relatórios e execução da PRJ-01 — Segmento — e da PRJ-03 — situações), no InMemory; o SQL das mesmas conversões na migration
/// é provado em SQL Server real (SqlServer.Tests/ProjetosB03Tests).
/// </summary>
public sealed class ProjetosB03ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<int> ProjetoAsync(int bu, string codigo, string nome, string status = ProjetoStatus.Ativo, string? segmento = null, bool semInicio = false,
        DateTime? excluidoEm = null) =>
        factory.WithDbAsync(async db =>
        {
            var projeto = new Projeto
            {
                BusinessUnitId = bu, CodigoProjeto = codigo, NomeProjeto = nome, Status = status, Segmento = segmento, DeletedAt = excluidoEm,
                DataInicio = semInicio ? null : new DateTime(2026, 1, 1),
            };
            db.Projetos.Add(projeto);
            await db.SaveChangesAsync(Ct);
            return projeto.Id;
        });

    /// <summary>Os projetos do seed recebem Data de Início (senão entram no relatório da PRJ-03 como pendência).</summary>
    private Task ComDataDeInicioAsync() => factory.WithDbAsync(async db =>
    {
        foreach (var p in await db.Projetos.IgnoreQueryFilters().ToListAsync(Ct)) p.DataInicio ??= new DateTime(2026, 1, 1);
        return await db.SaveChangesAsync(Ct);
    });

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    // ── PRJ-03: ciclo novo e a exceção da Troca Técnica ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task PRJ03_Troca_Tecnica_no_Projeto_Inativo_e_aceita_e_o_ciclo_comum_nao()
    {
        var s = await CicloTestData.SeedAsync(factory);
        var substituido = await CicloTestData.AddCicloAsync(factory, s.Base.Bu1, "BI-2026-000010", s.Ativo2, c =>
        {
            c.ProjetoId = s.Base.ProjetoAtivo;
            c.ClienteId = s.Cliente;
            c.ContratoId = s.Base.Contrato;
            c.Status = CicloStatus.Ativo;
        });
        await factory.WithDbAsync(async db =>
        {
            (await db.Projetos.SingleAsync(p => p.Id == s.Base.ProjetoAtivo, Ct)).Status = ProjetoStatus.Inativo;
            return await db.SaveChangesAsync(Ct);
        });
        var admin = factory.ClientFor(s.Base.Admin, "admin", s.Base.Bu1);
        object Corpo(bool troca) => new Dictionary<string, object?>
        {
            ["ativo_id"] = s.Ativo1, ["monitoramento"] = "SIM", ["status"] = "ATIVO", ["cliente_id"] = s.Cliente, ["projeto_id"] = s.Base.ProjetoAtivo,
            ["contrato_id"] = s.Base.Contrato, ["troca_tecnica"] = troca, ["ciclo_substituto_id"] = troca ? substituido : null,
            ["data_ativacao"] = "2026-06-12", // bloco B11 (ABI-10): a inclusão em Ativo informa a Data de Implantação
        };

        var comum = await JsonAsync(await admin.PostJsonAsync("/api/v1/base-instalada", Corpo(troca: false)), HttpStatusCode.BadRequest);
        var detalhe = Assert.Single(comum.AssertError("VALIDATION_ERROR", "O Projeto PRJ-1 está Inativo e não aceita ciclo novo.").GetProperty("details").EnumerateArray());
        Assert.Equal("projeto_id", detalhe.GetProperty("field").GetString());

        var troca = await admin.PostJsonAsync("/api/v1/base-instalada", Corpo(troca: true));
        Assert.Equal(HttpStatusCode.Created, troca.StatusCode);
    }

    // ── PRJ-01: conversão do Segmento ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task PRJ01_conversao_do_Segmento_so_roda_sem_pendencia_e_grava_na_forma_da_lista()
    {
        var seed = await factory.ResetAsync();
        await factory.GrantGlobalAdminAsync(seed.Admin);
        var admin = factory.ClientFor(seed.Admin, "admin", seed.Bu1);
        var corporativo = await ProjetoAsync(seed.Bu1, "S1", "Um", segmento: "corporativo");
        var governo = await ProjetoAsync(seed.Bu1, "S2", "Dois", segmento: "GOVERNO");
        var estadual = await ProjetoAsync(seed.Bu2, "S3", "Três", segmento: "Governo Estadual");

        var relatorio = (await JsonAsync(await admin.GetAsync("/api/v1/projetos/conversao/segmento", Ct), HttpStatusCode.OK))
            .AssertSuccess("Relatório da conversão do Segmento dos projetos carregado.");
        Assert.Equal([estadual], relatorio.GetProperty("pendencias").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()));
        Assert.Equal(2, relatorio.GetProperty("a_converter").GetInt32());
        Assert.False(relatorio.GetProperty("conversao_executada").GetBoolean());

        var bloqueada = await JsonAsync(await admin.PostAsync("/api/v1/projetos/conversao/segmento", null, Ct), HttpStatusCode.Conflict);
        bloqueada.AssertError("CONVERSION_BLOCKED_BY_REPORT",
            "A conversão do Segmento não foi executada: corrija na tela os projetos listados no relatório da conversão do Segmento.");
        Assert.Equal("corporativo", await factory.WithDbAsync(db => db.Projetos.IgnoreQueryFilters().Where(p => p.Id == corporativo).Select(p => p.Segmento).SingleAsync(Ct)));

        // Correção na tela (dado preparado no teste) e a conversão.
        await factory.WithDbAsync(async db =>
        {
            (await db.Projetos.IgnoreQueryFilters().SingleAsync(p => p.Id == estadual, Ct)).Segmento = "Governo";
            return await db.SaveChangesAsync(Ct);
        });
        var executada = (await JsonAsync(await admin.PostAsync("/api/v1/projetos/conversao/segmento", null, Ct), HttpStatusCode.OK))
            .AssertSuccess("Conversão do Segmento dos projetos executada com sucesso.");
        Assert.Equal(2, executada.GetProperty("projetos_convertidos").GetInt32());
        var segmentos = await factory.WithDbAsync(db => db.Projetos.IgnoreQueryFilters().ToDictionaryAsync(p => p.Id, p => p.Segmento, Ct));
        Assert.Equal(("Corporativo", "Governo"), (segmentos[corporativo], segmentos[governo]));
        Assert.Equal(2, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "conversao_segmento_projeto", Ct)));

        (await JsonAsync(await admin.PostAsync("/api/v1/projetos/conversao/segmento", null, Ct), HttpStatusCode.Conflict))
            .AssertError("CONVERSION_ALREADY_EXECUTED", "A conversão do Segmento dos projetos já foi executada.");
    }

    [Fact]
    public async Task Conversoes_sao_so_do_administrador_global()
    {
        var seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("projetos");
        var admin = factory.ClientFor(seed.Admin, "admin", seed.Bu1);

        foreach (var rota in new[] { "segmento", "situacoes" })
        {
            (await JsonAsync(await admin.GetAsync($"/api/v1/projetos/conversao/{rota}", Ct), HttpStatusCode.Forbidden))
                .AssertError("GLOBAL_ADMIN_REQUIRED", "Acesso restrito ao administrador global.");
            Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync($"/api/v1/projetos/conversao/{rota}", null, Ct)).StatusCode);
        }
    }

    // ── PRJ-03: conversão das situações ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task PRJ03_relatorio_lista_as_pendencias_e_a_conversao_nao_roda()
    {
        var seed = await factory.ResetAsync();
        await factory.GrantGlobalAdminAsync(seed.Admin);
        await ComDataDeInicioAsync();
        var admin = factory.ClientFor(seed.Admin, "admin", seed.Bu1);
        var norte1 = await ProjetoAsync(seed.Bu1, "N1", "Projeto Norte");
        var norte2 = await ProjetoAsync(seed.Bu1, "N2", "PROJETO NORTE");
        var longo = await ProjetoAsync(seed.Bu1, "PRJNORTE001", "Código longo");
        var minusculo = await ProjetoAsync(seed.Bu1, "prj01", "Minúsculo");
        var maiusculo = await ProjetoAsync(seed.Bu1, "PRJ01", "Maiúsculo");
        var semInicio = await ProjetoAsync(seed.Bu1, "SI1", "Sem início", semInicio: true);

        var relatorio = (await JsonAsync(await admin.GetAsync("/api/v1/projetos/conversao/situacoes", Ct), HttpStatusCode.OK))
            .AssertSuccess("Relatório da conversão das situações dos projetos carregado.");
        var pendencias = relatorio.GetProperty("pendencias").EnumerateArray()
            .ToDictionary(p => p.GetProperty("id").GetInt32(), p => p.GetProperty("motivos").EnumerateArray().Select(m => m.GetString()!).ToArray());
        Assert.Equal(["NOME_REPETIDO"], pendencias[norte1]);
        Assert.Equal(["NOME_REPETIDO"], pendencias[norte2]);
        Assert.Equal(["CODIGO_TAMANHO"], pendencias[longo]);
        Assert.Equal(["CODIGO_REPETIDO"], pendencias[minusculo]);
        Assert.Equal(["CODIGO_REPETIDO"], pendencias[maiusculo]);
        Assert.Equal(["SEM_DATA_INICIO"], pendencias[semInicio]);
        Assert.Equal(6, pendencias.Count);

        var bloqueada = await JsonAsync(await admin.PostAsync("/api/v1/projetos/conversao/situacoes", null, Ct), HttpStatusCode.Conflict);
        Assert.Equal(6, bloqueada.AssertError("CONVERSION_BLOCKED_BY_REPORT",
            "A conversão das situações não foi executada: corrija na tela os projetos listados no relatório da conversão das situações.")
            .GetProperty("details").GetArrayLength());
        Assert.Equal("prj01", await factory.WithDbAsync(db => db.Projetos.Where(p => p.Id == minusculo).Select(p => p.CodigoProjeto).SingleAsync(Ct)));
        Assert.False(await factory.WithDbAsync(db => db.SystemConfigs.AnyAsync(c => c.ConfigKey == "PROJETOS_CONVERSAO_PRJ03", Ct)));
    }

    [Fact]
    public async Task PRJ03_conversao_sem_pendencia_converte_cada_caso_e_registra()
    {
        var seed = await factory.ResetAsync();
        await factory.GrantGlobalAdminAsync(seed.Admin);
        await factory.GrantAdminAsync("projetos");
        await ComDataDeInicioAsync();
        var admin = factory.ClientFor(seed.Admin, "admin", seed.Bu1);
        var maio = new DateTime(2026, 5, 1);
        var pausado = await ProjetoAsync(seed.Bu1, "PAU1", "Pausado", ProjetoStatus.Pausado);
        var concluido = await ProjetoAsync(seed.Bu1, "CON1", "Concluído", ProjetoStatus.Concluido);
        var inativadoAntigo = await ProjetoAsync(seed.Bu1, "CAN1", "Inativado antigo", ProjetoStatus.Cancelado, excluidoEm: maio);
        var repete = await ProjetoAsync(seed.Bu1, "PRJ01", "Excluído que repete", ProjetoStatus.Cancelado, excluidoEm: maio);
        var minusculo = await ProjetoAsync(seed.Bu1, "prj01", "Não excluído");
        var prj02 = await ProjetoAsync(seed.Bu1, "prj02", "Código minúsculo");

        var relatorio = (await JsonAsync(await admin.GetAsync("/api/v1/projetos/conversao/situacoes", Ct), HttpStatusCode.OK))
            .AssertSuccess("Relatório da conversão das situações dos projetos carregado.");
        Assert.Empty(relatorio.GetProperty("pendencias").EnumerateArray());
        var casos = relatorio.GetProperty("casos").EnumerateArray()
            .ToDictionary(p => p.GetProperty("id").GetInt32(), p => p.GetProperty("motivos").EnumerateArray().Select(m => m.GetString()!).ToArray());
        Assert.Equal(["PAUSADO_BLOQUEADO"], casos[pausado]);
        Assert.Equal(["CONCLUIDO_ENCERRADO"], casos[concluido]);
        Assert.Equal(["EXCLUIDO_INATIVO"], casos[inativadoAntigo]);
        Assert.Equal(["PERMANECE_EXCLUIDO", "REPETE_CODIGO"], casos[repete]);
        Assert.Equal(["CODIGO_MAIUSCULAS"], casos[prj02]);

        var executada = (await JsonAsync(await admin.PostAsync("/api/v1/projetos/conversao/situacoes", null, Ct), HttpStatusCode.OK))
            .AssertSuccess("Conversão das situações dos projetos executada com sucesso.");
        Assert.Equal((5, 1), (executada.GetProperty("projetos_convertidos").GetInt32(), executada.GetProperty("permaneceram_excluidos").GetInt32()));

        var projetos = await factory.WithDbAsync(db => db.Projetos.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(p => p.Id, Ct));
        Assert.Equal(ProjetoStatus.Bloqueado, projetos[pausado].Status);
        Assert.Equal(ProjetoStatus.Encerrado, projetos[concluido].Status);
        Assert.Equal((ProjetoStatus.Inativo, (DateTime?)null), (projetos[inativadoAntigo].Status, projetos[inativadoAntigo].DeletedAt));
        Assert.Equal((ProjetoStatus.Cancelado, (DateTime?)maio), (projetos[repete].Status, projetos[repete].DeletedAt));
        Assert.Equal(("PRJ01", "PRJ02"), (projetos[minusculo].CodigoProjeto, projetos[prj02].CodigoProjeto));
        Assert.Equal(5, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "conversao_projeto", Ct)));
        Assert.True(await factory.WithDbAsync(db => db.SystemConfigs.AnyAsync(c => c.ConfigKey == "PROJETOS_CONVERSAO_PRJ03", Ct)));

        // O inativado antigo volta às consultas.
        var lista = (await JsonAsync(await admin.GetAsync("/api/v1/projetos?search=CAN1", Ct), HttpStatusCode.OK)).AssertSuccess("Projetos listados com sucesso.");
        Assert.Equal("INATIVO", Assert.Single(lista.GetProperty("data").EnumerateArray()).GetProperty("status").GetString());
    }
}
