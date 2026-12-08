using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Dashboard;
using Techub.BaseInstalada.Application.Integracoes;
using Techub.BaseInstalada.Application.Papeis;
using Techub.BaseInstalada.Data;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Consultas que o EF traduz para o SQL Server e que o InMemory não exercita (o relatório da etapa 9b marcou como risco): dashboard com GroupBy/Distinct
/// e junções, <c>Contains</c> de lista (parâmetros/OPENJSON) em subconsulta correlacionada, o LEFT JOIN da matriz de permissões e as transações da
/// integração de escopo contratado (trilha e eventos do item desfeitos junto, SEQUENCE no código do ciclo, reenvio do lote e escopo por projeto).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class TranslatedQueriesTests(SqlServerFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SqlServerTestDatabase Db
    {
        get
        {
            Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
            return fixture.Database;
        }
    }

    [Fact]
    public async Task Empresas_B01_consultas_da_lista_dos_registros_vinculados_da_trava_e_do_administrador_global()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        await using var scope = db.Scope();
        var empresas = scope.ServiceProvider.GetRequiredService<Techub.BaseInstalada.Application.Empresas.IEmpresaRepository>();
        Assert.False(await empresas.HasLinkedRecordsAsync(bu, Ct));
        var code = await db.WithDbAsync(c => c.BusinessUnits.Where(b => b.Id == bu).Select(b => b.Code).SingleAsync(Ct));
        Assert.True(await empresas.CodeTakenAsync(code.ToLowerInvariant(), null, Ct)); // UPPER(code) = @p
        Assert.False(await empresas.CodeTakenAsync(code, bu, Ct));

        var ativo = await db.AtivoAsync(bu);
        await db.WithDbAsync(c => c.SaveAsync(TestData.Ciclo(bu, ativo)));
        Assert.True(await empresas.HasLinkedRecordsAsync(bu, Ct)); // consulta genérica por IBusinessUnitScoped, sem filtros
        var trava = await empresas.CountActiveRecordsAsync(bu, Ct);
        Assert.Equal((0, 0, 0, 1, 1), (trava.Clientes, trava.Projetos, trava.Contratos, trava.Ativos, trava.Ciclos));

        var (itens, total) = await empresas.ListAsync(new Techub.BaseInstalada.Application.Empresas.EmpresaListFilter(
            "unidade", null, [EmpresaStatus.Ativa, EmpresaStatus.Bloqueada], "code", true, 0, 50), Ct);
        Assert.Contains(itens, e => e.Id == bu);
        Assert.True(total >= 1);

        // Privilégio de administrador global e catálogo completo.
        var global = await db.UserAsync();
        await db.WithDbAsync(async c =>
        {
            (await c.Users.SingleAsync(u => u.Id == global, Ct)).IsGlobalAdmin = true;
            return await c.SaveChangesAsync(Ct);
        });
        var access = scope.ServiceProvider.GetRequiredService<IAccessRepository>();
        Assert.True(await access.IsGlobalAdminAsync(global, Ct));
        Assert.Contains(await access.ListBusinessUnitsAsync(Ct), b => b.Id == bu && b.Status == EmpresaStatus.Ativa);
        Assert.Equal(EmpresaStatus.Ativa, await access.FindBusinessUnitStatusAsync(bu, Ct));
        Assert.All(await access.ListAllPermissionsAsync(Ct), p => Assert.True(p.CanCreate && p.CanRead && p.CanUpdate && p.CanDelete));
        var usuarios = scope.ServiceProvider.GetRequiredService<Techub.BaseInstalada.Application.Usuarios.IUsuarioRepository>();
        Assert.True(await usuarios.CountActiveGlobalAdminsAsync(null, Ct) >= 1);
        Assert.DoesNotContain(await usuarios.ListAdministradoresSemPrivilegioAsync(Ct), a => a.UserId == global);
    }

    [Fact]
    public async Task Dashboard_com_GroupBy_Distinct_e_escopo_por_projeto()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var (projetoA, projetoB) = await db.WithDbAsync(async c =>
        {
            var a = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"PA-{TestData.Unique()}", NomeProjeto = $"Projeto A {bu}", DataInicio = new DateTime(2026, 1, 1) });
            var b = await c.SaveAsync(new Projeto { BusinessUnitId = bu, CodigoProjeto = $"PB-{TestData.Unique()}", NomeProjeto = $"Projeto B {bu}", DataInicio = new DateTime(2026, 1, 1) });
            return (a.Id, b.Id);
        });
        var ativos = new List<int>();
        for (var i = 0; i < 4; i++) ativos.Add(await db.AtivoAsync(bu));
        await db.WithDbAsync(async c =>
        {
            var c1 = TestData.Ciclo(bu, ativos[0]);
            c1.ProjetoId = projetoA;
            c1.ValorAmortizacao = 100.50m;
            var c2 = TestData.Ciclo(bu, ativos[1]);
            c2.ProjetoId = projetoB;
            c2.ValorAmortizacao = 10.25m;
            var c3 = TestData.Ciclo(bu, ativos[2], situacao: CicloSituacao.Encerrado);
            c3.ProjetoId = projetoA;
            c3.DataFim = new DateTime(2026, 12, 10);
            var c4 = TestData.Ciclo(bu, ativos[2], situacao: CicloSituacao.Encerrado); // o mesmo ativo em dois ciclos encerrados (Distinct), sem projeto
            c4.DataFim = new DateTime(2026, 12, 5);
            c.BaseInstaladaCiclos.AddRange(c1, c2, c3, c4);
            return await c.SaveChangesAsync();
        });

        await using var scope = db.Scope(bu);
        var repository = scope.ServiceProvider.GetRequiredService<IDashboardRepository>();
        DashboardFilter Filter(IReadOnlyCollection<int>? restrict) => new(bu, restrict, false, null, null, null, null, null, null, null, null, null, null, null, null);

        var all = await repository.GetAsync(Filter(null), Ct);
        Assert.Equal((4, 2, 2, 1, 2), (all.TotalAtivos, all.CiclosAtivos, all.CiclosEncerrados, all.AtivosEncerrados, all.ProjetosAtivos));
        Assert.Equal(2, all.AtivosEmCicloAtivo);
        Assert.Equal(110.75m, all.ValorAmortizacaoTotal);

        // Acesso restrito ao projeto A: ciclos do A e os sem projeto (o Contains da lista vira parâmetros/OPENJSON no SQL Server).
        var restricted = await repository.GetAsync(Filter([projetoA]), Ct);
        Assert.Equal((1, 2, 100.50m), (restricted.CiclosAtivos, restricted.CiclosEncerrados, restricted.ValorAmortizacaoTotal));
        var none = await repository.GetAsync(Filter([]), Ct);
        Assert.Equal((0, 0), (none.CiclosAtivos, none.CiclosEncerrados));
    }

    [Fact]
    public async Task Matriz_de_permissoes_com_LEFT_JOIN_so_nas_linhas_nao_excluidas_do_perfil()
    {
        var db = Db;
        var key = TestData.Unique();
        var (roleId, comLinha, semLinha, excluida) = await db.WithDbAsync(async c =>
        {
            var role = await c.SaveAsync(new Role { Name = $"Perfil {key}" });
            var p1 = await c.SaveAsync(new Permission { ModuleName = $"mod_a_{key}", Description = "A" });
            var p2 = await c.SaveAsync(new Permission { ModuleName = $"mod_b_{key}", Description = "B" });
            var p3 = await c.SaveAsync(new Permission { ModuleName = $"mod_c_{key}", Description = "C" });
            await c.SaveAsync(new RolePermission { RoleId = role.Id, PermissionId = p1.Id, CanRead = true });
            await c.SaveAsync(new RolePermission { RoleId = role.Id, PermissionId = p3.Id, CanRead = true, CanCreate = true, DeletedAt = new DateTime(2026, 1, 1) });
            return (role.Id, p1.Id, p2.Id, p3.Id);
        });

        await using var scope = db.Scope();
        var matrix = await scope.ServiceProvider.GetRequiredService<IPapelRepository>().ListMatrixAsync(roleId, Ct);
        var byId = matrix.ToDictionary(r => r.Id);
        Assert.Equal((false, true), (byId[comLinha].CanCreate!.Value, byId[comLinha].CanRead!.Value));
        Assert.Null(byId[semLinha].CanRead);   // sem linha: NULL do LEFT JOIN
        Assert.Null(byId[excluida].CanRead);   // linha excluída não entra na junção
        var catalogo = await scope.ServiceProvider.GetRequiredService<IPapelRepository>().ListMatrixAsync(null, Ct);
        Assert.Contains(catalogo, r => r.Id == semLinha && r.CanRead is null);
    }

    private static EscopoPayload Payload(string sourceSystem, string externalId, string razao, string projeto, params (string Id, int Quantidade)[] itens)
    {
        var json = JsonSerializer.Serialize(new
        {
            sourceSystem,
            externalId,
            cliente = new { razaoSocial = razao, cnpj = "" },
            projeto = new { codigoProjeto = projeto, nomeProjeto = $"Projeto {projeto}", dataInicio = "2026-06-01" }, // PRJ-01: código até 10 e Data de Início
            itens = itens.Select(i => new
            {
                externalItemId = i.Id,
                // AJ-API-01 (bloco B08): a loja (Cliente) no lugar da Localidade — criada na primeira vez (CLI-01) e achada pelo código depois.
                loja = new
                {
                    codigoTerceiros = "244/4", razaoSocial = razao, nomeFantasia = "Loja Centro", cnpj = "11222333000181", endereco = $"Rua {razao}",
                    numero = "10", bairro = "Centro", cidade = "Recife", uf = "PE", cep = "50000-000", tipo = "LOJA",
                },
                fabricante = new { nome = "Dell" },
                tipoAtivo = new { nome = "Notebook" },
                // B05 (CAT-02/CAT-05): no banco convertido o Modelo não excluído precisa de Part Number e Código do Produto (codigo_terceiros).
                modelo = new { nome = "Latitude", partNumber = "PN-1", codigoTerceiros = "PRD-1" },
                quantidade = i.Quantidade,
            }),
        });
        return new EscopoPayloadReader().Read(JsonDocument.Parse(json).RootElement.Clone());
    }

    private sealed class FailingGenerator : ICicloCodigoGenerator
    {
        public Task<long> NextNumberAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException("falha técnica simulada");
    }

    [Fact]
    public async Task Integracao_item_desfeito_leva_junto_os_cadastros_a_trilha_e_os_eventos_do_item()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var actor = await db.UserAsync();
        var key = TestData.Unique();
        await using var failing = SqlServerTestDatabase.BuildServices(db.ConnectionString, services =>
        {
            foreach (var d in services.Where(d => d.ServiceType == typeof(ICicloCodigoGenerator)).ToList()) services.Remove(d);
            services.AddScoped<ICicloCodigoGenerator, FailingGenerator>();
        });
        await using (var scope = failing.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<Techub.Core.Application.Abstractions.BusinessUnitContext>().Activate(bu);
            scope.ServiceProvider.GetRequiredService<TestUser>().Id = actor;
            var result = await scope.ServiceProvider.GetRequiredService<IntegracaoEscopoService>()
                .ProcessarAsync(Payload("SQLTEST", $"LOTE-{key}", $"Cliente Desfeito {key}", $"P{key}", ("IT-1", 2)), new ProcessHeaders(null, null), Ct);
            Assert.Equal("ERRO", result.Status);
            Assert.Equal("Erro inesperado no processamento do item.", result.Data["items"]![0]!["errors"]![0]!.GetValue<string>());
        }

        // No SQL Server a transação do item desfez TUDO: cliente, projeto, ativo e — desde o Node de 30/11 — a trilha e os eventos do item.
        var (clientes, projetos, ativos, trilha, eventos) = await db.WithDbAsync(async c => (
            await c.Clientes.CountAsync(x => x.RazaoSocial == $"Cliente Desfeito {key}", Ct),
            await c.Projetos.CountAsync(x => x.CodigoProjeto == $"P{key}", Ct),
            await c.Ativos.IgnoreQueryFilters().CountAsync(a => a.BusinessUnitId == bu, Ct),
            await c.AuditLogs.Where(a => a.BusinessUnitId == bu).Select(a => a.Action).ToListAsync(Ct),
            await c.DomainEvents.Where(e => e.BusinessUnitId == bu).OrderBy(e => e.Id).Select(e => e.EventType).ToListAsync(Ct)));
        Assert.Equal((0, 0, 0), (clientes, projetos, ativos));
        Assert.Empty(trilha);
        Assert.Equal(["integracao.escopo_contratado_recebido", "integracao.escopo_contratado_processado_com_erros"], eventos);
        Assert.Equal(422, await db.WithDbAsync(c => c.IntegrationLogs.Where(l => l.BusinessUnitId == bu).Select(l => l.HttpStatus!.Value).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Integracao_processa_com_a_sequence_reenvio_do_lote_e_consultas_com_escopo_por_projeto()
    {
        var db = Db;
        var bu = await db.BusinessUnitAsync();
        var actor = await db.UserAsync();
        var key = TestData.Unique();

        async Task<EscopoProcessResult> Process(EscopoPayload payload, string? idempotencyKey = null)
        {
            await using var scope = db.Scope(bu, actor);
            return await scope.ServiceProvider.GetRequiredService<IntegracaoEscopoService>().ProcessarAsync(payload, new ProcessHeaders(null, idempotencyKey), Ct);
        }

        // 1º envio: IT-1 ok, IT-2 recusado (quantidade 0) → PROCESSADO_COM_ERROS.
        var first = await Process(Payload("SQLTEST", $"LOTE-{key}", $"Cliente {key}", $"P{key}", ("IT-1", 2), ("IT-2", 0)));
        Assert.Equal("PROCESSADO_COM_ERROS", first.Status);
        var codigos = await db.WithDbAsync(c => c.BaseInstaladaCiclos.Where(x => x.BusinessUnitId == bu).OrderBy(x => x.Id).Select(x => x.CicloCodigo).ToListAsync(Ct));
        Assert.Equal(2, codigos.Count);
        Assert.All(codigos, code => Assert.Matches(@"^BI-\d{4}-\d{6,}$", code)); // SEQUENCE, não INT-TMP
        Assert.Equal(2, await db.WithDbAsync(c => c.AuditLogs.CountAsync(a => a.BusinessUnitId == bu && a.Action == "criacao_ativo_integracao", Ct)));

        // Reenvio do mesmo lote (item 82): IT-1 VALIDADO da importação anterior é atualizado, sem ativo novo; IT-2 é processado.
        var second = await Process(Payload("SQLTEST", $"LOTE-{key}", $"Cliente {key}", $"P{key}", ("IT-1", 2), ("IT-2", 1)));
        Assert.Equal("PROCESSADO", second.Status);
        var items = second.Data["items"]!.AsArray();
        Assert.Equal(("UPDATED", 0, "CREATED", 1), (items[0]!["action"]!.GetValue<string>(), items[0]!["ativosCreated"]!.GetValue<int>(),
            items[1]!["action"]!.GetValue<string>(), items[1]!["ativosCreated"]!.GetValue<int>()));
        Assert.Equal(3, await db.WithDbAsync(c => c.Ativos.CountAsync(a => a.BusinessUnitId == bu, Ct)));
        // Item 107 (Node de 30/11): o IT-1 atualizado passa para a importação atual (o mesmo registro, sem duplicar).
        var secondImportId = second.Data["importId"]!.GetValue<int>();
        Assert.Equal(secondImportId, await db.WithDbAsync(c => c.EscopoContratadoItens
            .Where(i => i.BusinessUnitId == bu && i.ExternalItemId == "IT-1").Select(i => i.IntegrationImportId).SingleAsync(Ct)));

        // Escopo por projeto (item 90): restrito ao projeto importado vê; restrito a outro não vê a importação com itens do projeto (subconsulta com
        // a lista de projetos). Efeito do item 107: a 1ª importação ficou só com o IT-2 recusado (sem projeto) — sem item de projeto fora dos
        // liberados, ela (só metadados e o item recusado) fica visível a qualquer acesso restrito, como no Node (seção 6, item 107).
        var projeto = items[0]!["projetoId"]!.GetValue<int>();
        var importId = first.Data["importId"]!.GetValue<int>();
        async Task<(int Imports, int Itens, bool Visible)> Query(Application.Acesso.OperationalScope scope)
        {
            await using var s = db.Scope(bu, actor, scope);
            var consultas = s.ServiceProvider.GetRequiredService<IntegracaoQueryService>();
            var imports = (await consultas.ListImportsAsync(new ImportListQuery(), Ct)).Value;
            var itens = (await consultas.ListEscopoItensAsync(new EscopoItemQuery(), Ct)).Value;
            return (imports.Total, itens.Total, (await consultas.GetImportAsync(importId, Ct)).IsSuccess);
        }
        Assert.Equal((2, 3, true), await Query(TestData.Restricted(actor, bu, projeto)));
        Assert.Equal((1, 1, true), await Query(TestData.Restricted(actor, bu, projeto + 100_000)));
        Assert.Equal((2, 3, true), await Query(TestData.Global(actor, bu)));
        await using (var s = db.Scope(bu, actor, TestData.Restricted(actor, bu, projeto + 100_000)))
            Assert.False((await s.ServiceProvider.GetRequiredService<IntegracaoQueryService>().GetImportAsync(secondImportId, Ct)).IsSuccess);

        // Busca única da lista (contém no ID externo, no sistema de origem, na correlação ou na descrição), traduzida.
        await using (var s = db.Scope(bu, actor, TestData.Global(actor, bu)))
        {
            var consultas = s.ServiceProvider.GetRequiredService<IntegracaoQueryService>();
            Assert.Equal(2, (await consultas.ListImportsAsync(new ImportListQuery(Search: $"lote-{key}"), Ct)).Value.Total);
            Assert.Equal(2, (await consultas.ListImportsAsync(new ImportListQuery(Search: "sqltest"), Ct)).Value.Total);
            Assert.Equal(0, (await consultas.ListImportsAsync(new ImportListQuery(Search: "nada-casa"), Ct)).Value.Total);
        }
    }
}
