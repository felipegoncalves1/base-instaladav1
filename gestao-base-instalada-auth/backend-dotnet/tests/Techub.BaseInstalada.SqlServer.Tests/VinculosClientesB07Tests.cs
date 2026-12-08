using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B07 em SQL Server real: a migration <c>B07_VinculoCliente</c> (as tabelas novas com os CHECKs, o módulo <c>vinculos_clientes</c> com o papel
/// Administrador e os clientes inativados com exclusão lógica de volta como Inativos — CLI-06), as consultas da tela "Vínculos de Clientes" traduzidas
/// (busca do cliente sem acento, período, opções, ciclos da loja) e a corrida da cobertura dos ciclos (CLI-05, operações simultâneas): a segunda gravação
/// sobre a mesma loja falha na concorrência — também quando as duas criam a primeira linha da cobertura.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class VinculosClientesB07Tests
{
    private const string B06 = "20261201043249_B06_ClienteLoja";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<T> Scalar<T>(SqlServerTestDatabase db, string sql)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T), CultureInfo.InvariantCulture);
    }

    private static async Task ExecAsync(SqlServerTestDatabase db, string sql)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static Cliente Loja(int bu, string razao, string? fantasia, string cidade, string numero)
    {
        var c = Cliente.Create(bu, razao, fantasia, "11222333000181", $"Rua {razao}", null, ClienteStatus.Ativo);
        (c.Numero, c.Bairro, c.Cidade, c.Uf, c.Cep) = (numero, "Centro", cidade, "SP", "13010-000");
        return c;
    }

    [Fact]
    public async Task Migration_traz_os_excluidos_de_volta_como_Inativos_e_poe_o_modulo_com_o_Administrador()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: B06);
        var bu = await db.BusinessUnitAsync();
        await ExecAsync(db, $"""
            IF NOT EXISTS (SELECT 1 FROM [dbo].[roles] WHERE [name] = N'Administrador')
                INSERT INTO [dbo].[roles] ([name], [created_at], [updated_at]) VALUES (N'Administrador', SYSDATETIME(), SYSDATETIME());
            INSERT INTO [dbo].[clientes] ([business_unit_id], [razao_social], [cnpj], [endereco], [status], [deleted_at])
            VALUES ({bu}, N'Inativado Antes', N'11222333000181', N'Rua 1, 10', N'INATIVO', '2026-05-01'),
                   ({bu}, N'Ativo', N'11444777000161', N'Rua 2, 20', N'ATIVO', NULL);
            """);

        await db.MigrateAsync(cancellationToken: Ct);

        // CLI-06: o inativado antes (exclusão lógica) volta como Inativo, com a trilha da conversão; o ativo não muda.
        Assert.Equal(0, await Scalar<int>(db, $"SELECT COUNT(*) FROM [dbo].[clientes] WHERE [business_unit_id] = {bu} AND [deleted_at] IS NOT NULL"));
        Assert.Equal("INATIVO", await Scalar<string>(db, "SELECT [status] FROM [dbo].[clientes] WHERE [razao_social] = N'Inativado Antes'"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT [version] FROM [dbo].[clientes] WHERE [razao_social] = N'Inativado Antes'"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_cliente'"));
        Assert.Contains("\"deleted_at\":\"2026-05-01T00:00:00\"",
            await Scalar<string>(db, "SELECT [old_values] FROM [dbo].[audit_logs] WHERE [action] = N'conversao_cliente'"));
        Assert.Equal("ATIVO", await Scalar<string>(db, "SELECT [status] FROM [dbo].[clientes] WHERE [razao_social] = N'Ativo'"));

        // Catálogo: o módulo novo, com o Administrador com todas as ações (e a concessão na trilha); nenhum outro perfil.
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[permissions] WHERE [module_name] = N'vinculos_clientes' AND [deleted_at] IS NULL"));
        Assert.Equal(1, await Scalar<int>(db, """
            SELECT COUNT(*) FROM [dbo].[role_permissions] rp
            JOIN [dbo].[permissions] p ON p.[id] = rp.[permission_id]
            JOIN [dbo].[roles] r ON r.[id] = rp.[role_id]
            WHERE p.[module_name] = N'vinculos_clientes' AND r.[name] = N'Administrador' AND rp.[deleted_at] IS NULL
              AND rp.[can_create] = 1 AND rp.[can_read] = 1 AND rp.[can_update] = 1 AND rp.[can_delete] = 1
            """));
        Assert.Equal(1, await Scalar<int>(db, """
            SELECT COUNT(*) FROM [dbo].[role_permissions] rp JOIN [dbo].[permissions] p ON p.[id] = rp.[permission_id]
            WHERE p.[module_name] = N'vinculos_clientes'
            """));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'alteracao_papel_permissao' AND [new_values] LIKE N'%migracao_b07%'"));

        // Esquema: as duas tabelas com os CHECKs (situação e Final ≥ Inicial).
        Assert.Equal(2, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.check_constraints WHERE [parent_object_id] = OBJECT_ID(N'[dbo].[vinculos_clientes]')"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.tables WHERE [name] = N'vinculos_clientes_cobertura'"));
        var projeto = await db.WithDbAsync(async c =>
            (await c.SaveAsync(Projeto.Create(bu, "PB07", "Projeto B07", null, null, new DateTime(2026, 1, 1), null, ProjetoOrigem.Interno))).Id);
        var cliente = await Scalar<int>(db, $"SELECT TOP 1 [id] FROM [dbo].[clientes] WHERE [business_unit_id] = {bu}");
        await Assert.ThrowsAnyAsync<SqlException>(() => ExecAsync(db, $"""
            INSERT INTO [dbo].[vinculos_clientes] ([business_unit_id], [cliente_id], [projeto_id], [vigencia_inicial], [vigencia_final])
            VALUES ({bu}, {cliente}, {projeto}, '2027-03-01', '2027-02-28')
            """));
    }

    [Fact]
    public async Task Consultas_da_tela_do_detalhe_e_da_inativacao_traduzidas()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct);
        var bu = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        var (alfa, beta, p1, p2, contrato) = await db.WithDbAsync(async c =>
        {
            var a = await c.SaveAsync(Loja(bu, "São Paulo Comércio", "Filial Centro", "Jundiaí", "10"));
            var b = await c.SaveAsync(Loja(bu, "Mercado Beta", null, "Campinas", "20"));
            var um = await c.SaveAsync(Projeto.Create(bu, "P1", "Projeto Um", null, null, new DateTime(2026, 1, 1), null, ProjetoOrigem.Interno));
            var dois = await c.SaveAsync(Projeto.Create(bu, "P2", "Projeto Dois", null, null, new DateTime(2026, 1, 1), null, ProjetoOrigem.Interno));
            var ct = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = um.Id, NumeroContrato = "CT-1" });
            await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = um.Id, NumeroContrato = "AD-1", Tipo = ContratoTipo.Aditivo });
            return (a.Id, b.Id, um.Id, dois.Id, ct.Id);
        });

        await using (var scope = db.Scope(businessUnitId: bu, userId: user, operationalScope: TestData.Global(user, bu)))
        {
            var service = scope.ServiceProvider.GetRequiredService<VinculoClienteService>();
            var v1 = (await service.CreateAsync(new CreateVinculoClienteInput { ClienteId = alfa, ProjetoId = p1, VigenciaInicial = "2026-01-01" }, Ct)).Value.Id;
            Assert.True((await service.CreateAsync(new CreateVinculoClienteInput
                { ClienteId = alfa, ProjetoId = p1, ContratoId = contrato, VigenciaInicial = "2026-03-01", VigenciaFinal = "2026-12-31" }, Ct)).IsSuccess);
            Assert.True((await service.CreateAsync(new CreateVinculoClienteInput { ClienteId = beta, ProjetoId = p2, VigenciaInicial = "2099-01-01" }, Ct)).IsSuccess);
            var duplicado = await service.CreateAsync(new CreateVinculoClienteInput { ClienteId = alfa, ProjetoId = p1, VigenciaInicial = "2026-06-01" }, Ct);
            Assert.Equal("VINCULO_CLIENTE_DUPLICADO", duplicado.Error!.Code);

            Assert.Equal([v1], (await service.ListAsync(new VinculoClienteListQuery(Cliente: "sao paulo JUNDIAI", ContratoId: null, Sort: "vigencia_inicial"), Ct))
                .Data.Where(v => v.ContratoId is null).Select(v => v.Id));
            Assert.Equal(2, (await service.ListAsync(new VinculoClienteListQuery(Cliente: "rua são paulo"), Ct)).Total);
            // Busca única: todas as palavras, cada uma no cliente, no Projeto ou no Contrato (sem acento nem caixa).
            Assert.Equal(["CT-1"], (await service.ListAsync(new VinculoClienteListQuery(Busca: "ct-1 JUNDIAI"), Ct)).Data.Select(v => v.NumeroContrato));
            Assert.Equal(["P2"], (await service.ListAsync(new VinculoClienteListQuery(Busca: "projeto dois"), Ct)).Data.Select(v => v.CodigoProjeto));
            Assert.Equal(2, (await service.ListAsync(new VinculoClienteListQuery(Busca: "sao paulo um"), Ct)).Total);
            Assert.Equal(0, (await service.ListAsync(new VinculoClienteListQuery(Busca: "beta um"), Ct)).Total);
            Assert.Equal(["P1", "P1"], (await service.ListAsync(new VinculoClienteListQuery(PeriodoInicio: "2026-01-01", PeriodoFim: "2026-12-31"), Ct))
                .Data.Select(v => v.CodigoProjeto));
            Assert.Equal(["Mercado Beta", "São Paulo Comércio", "São Paulo Comércio"],
                (await service.ListAsync(new VinculoClienteListQuery(Sort: "cliente"), Ct)).Data.Select(v => v.ClienteRazaoSocial));
            Assert.Equal(["CT-1"], (await service.OpcoesContratosAsync(p1, cancellationToken: Ct)).Select(c => c.NumeroContrato));
            Assert.Equal(["P1"], (await service.OpcoesProjetosAsync("um", null, cancellationToken: Ct)).Select(p => p.CodigoProjeto));
            Assert.Equal([alfa], (await service.OpcoesClientesAsync("centro sao", false, null, null, Ct)).Select(c => c.Id));
            Assert.Equal("São Paulo Comércio (Filial Centro) — Rua São Paulo Comércio, 10 — Centro — Jundiaí/SP",
                Assert.Single(await service.OpcoesClientesAsync(null, true, alfa, null, Ct)).Label);

            // Ciclo não encerrado coberto só por V1: o encerramento é recusado com a lista (consulta dos ciclos da loja traduzida).
            await db.WithDbAsync(async c =>
            {
                var ativo = await db.AtivoAsync(bu, "SN-B07");
                var ciclo = TestData.Ciclo(bu, ativo, "BI-2027-B07001");
                (ciclo.ClienteId, ciclo.ProjetoId, ciclo.Status) = (alfa, p1, "PENDENTE");
                c.BaseInstaladaCiclos.Add(ciclo);
                return await c.SaveChangesAsync(Ct);
            });
            var recusa = await service.EncerrarAsync(v1, new EncerrarVinculoClienteInput { DataEncerramento = "2027-06-30", Justificativa = "Fim" }, Ct);
            Assert.Equal("VINCULO_CLIENTE_SEM_COBERTURA", recusa.Error!.Code);
            Assert.Contains("BI-2027-B07001", recusa.Error.Message);

            var clientes = scope.ServiceProvider.GetRequiredService<ClienteService>();
            var detalhe = (await clientes.GetAsync(alfa, Ct)).Value;
            Assert.Equal(["2026-01-01", "2026-03-01"], detalhe.Vinculos.Select(v => v.VigenciaInicial));
            Assert.Equal("CT-1", detalhe.Vinculos[1].NumeroContrato);
            Assert.Equal([alfa], (await clientes.ListAsync(new ClienteListQuery(ContratoId: contrato), Ct)).Data.Select(c => c.Id));
            var inativacao = await clientes.InativarAsync(alfa, new ClienteSituacaoInput { Justificativa = "Fechou" }, Ct);
            Assert.Equal("CLIENTE_COM_CICLOS_NAO_ENCERRADOS", inativacao.Error!.Code);
            Assert.True((await clientes.InativarAsync(beta, new ClienteSituacaoInput { Justificativa = "Fechou" }, Ct)).IsSuccess);
        }

        var vinculoBeta = await db.WithDbAsync(c => c.VinculosClientes.AsNoTracking().SingleAsync(v => v.ClienteId == beta, Ct));
        Assert.Equal((VinculoClienteStatus.Encerrado, (DateTime?)new DateTime(2099, 1, 1), true),
            (vinculoBeta.Status, vinculoBeta.VigenciaFinal, vinculoBeta.EncerradoAntesDoInicio)); // começava depois de hoje
    }

    [Fact]
    public async Task Corrida_na_cobertura_da_mesma_loja_a_segunda_gravacao_falha_inclusive_na_primeira_linha()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct);
        var bu = await db.BusinessUnitAsync();
        var loja = await db.WithDbAsync(async c => (await c.SaveAsync(Loja(bu, "Loja Corrida", null, "Campinas", "1"))).Id);

        // As duas operações criam a primeira linha da cobertura da loja ao mesmo tempo: a segunda esbarra na chave (corrida perdida).
        await using (var a = db.Scope(businessUnitId: bu))
        await using (var b = db.Scope(businessUnitId: bu))
        {
            var repoA = a.ServiceProvider.GetRequiredService<IVinculoClienteRepository>();
            var repoB = b.ServiceProvider.GetRequiredService<IVinculoClienteRepository>();
            await repoA.TocarCoberturaAsync(await repoA.CoberturaAsync(loja, bu, Ct), Ct);
            await repoB.TocarCoberturaAsync(await repoB.CoberturaAsync(loja, bu, Ct), Ct);
            await b.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            var chave = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => a.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct));
            Assert.True(CoberturaConcorrente.PerdeuACorrida(chave));
        }

        // As duas leem a mesma versão: a que grava depois falha na concorrência otimista.
        await using (var a = db.Scope(businessUnitId: bu))
        await using (var b = db.Scope(businessUnitId: bu))
        {
            var repoA = a.ServiceProvider.GetRequiredService<IVinculoClienteRepository>();
            var repoB = b.ServiceProvider.GetRequiredService<IVinculoClienteRepository>();
            var coberturaA = await repoA.CoberturaAsync(loja, bu, Ct);
            var coberturaB = await repoB.CoberturaAsync(loja, bu, Ct);
            Assert.Equal(coberturaA.Version, coberturaB.Version);
            await repoB.TocarCoberturaAsync(coberturaB, Ct);
            await b.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            await repoA.TocarCoberturaAsync(coberturaA, Ct);
            var conflito = await Assert.ThrowsAsync<ConcurrencyConflictException>(() => a.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct));
            Assert.True(CoberturaConcorrente.PerdeuACorrida(conflito));
        }
        Assert.Equal(1, await Scalar<int>(db, $"SELECT [version] FROM [dbo].[vinculos_clientes_cobertura] WHERE [cliente_id] = {loja}"));
    }
}
