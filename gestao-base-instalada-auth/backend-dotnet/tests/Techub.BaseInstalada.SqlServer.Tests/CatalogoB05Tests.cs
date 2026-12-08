using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Data.Migrations;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B05 em SQL Server real: a migration <c>B05_CatalogoEquipamentos</c> com dados (banco até a B04, catálogo gravado por SQL, depois a B05) —
/// a conversão com o relatório vazio e as regras no banco (tamanhos, índice único do nome normalizado, do Part Number e do Código do Produto, CHECK
/// dos obrigatórios), nada convertido com pendência e a conversão pela Api depois da correção (o DDL na mesma transação); as consultas novas traduzidas
/// e a réplica gravando no destino numa transação própria, com a liberação só durante a operação.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class CatalogoB05Tests
{
    private const string B04 = "20261130232340_B04_ContextoSessao";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Chaves_e_indices_iguais_na_migration_e_na_aplicacao()
    {
        Assert.Equal(B05_CatalogoEquipamentos.ConversaoConfigKey, CatalogoConversaoService.MarcaConfigKey);
        Assert.Contains($"[{CatalogoIndices.NomeNormalizado("fabricantes")}]", B05_CatalogoEquipamentos.RegrasNoBancoSql, StringComparison.Ordinal);
        Assert.Contains($"[{CatalogoIndices.ModeloPartNumber}]", B05_CatalogoEquipamentos.RegrasNoBancoSql, StringComparison.Ordinal);
        Assert.Contains($"[{CatalogoIndices.ModeloCodigoProduto}]", B05_CatalogoEquipamentos.RegrasNoBancoSql, StringComparison.Ordinal);
    }

    private static async Task<int> InsertAsync(SqlServerTestDatabase db, string tabela, int bu, string nome, string? codigo = null, bool excluido = false,
        string status = "ATIVO")
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand($"""
            INSERT INTO [dbo].[{tabela}] ([business_unit_id], [nome], [codigo_terceiros], [status], [deleted_at])
            OUTPUT INSERTED.[id] VALUES (@bu, @nome, @codigo, @status, @excluido)
            """, connection);
        command.Parameters.AddWithValue("@bu", bu);
        command.Parameters.AddWithValue("@nome", nome);
        command.Parameters.AddWithValue("@codigo", (object?)codigo ?? DBNull.Value);
        command.Parameters.AddWithValue("@status", status);
        command.Parameters.AddWithValue("@excluido", excluido ? new DateTime(2026, 5, 1, 10, 0, 0) : DBNull.Value);
        return (int)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<int> ModeloAsync(SqlServerTestDatabase db, int bu, int fabricante, int tecnologia, int tipo, string nome, string? pn,
        string? codigo, bool excluido = false)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand("""
            INSERT INTO [dbo].[modelos_ativo] ([business_unit_id], [fabricante_id], [tecnologia_id], [tipo_ativo_id], [nome], [part_number], [codigo_terceiros],
                                               [status], [deleted_at])
            OUTPUT INSERTED.[id] VALUES (@bu, @fabricante, @tecnologia, @tipo, @nome, @pn, @codigo, N'ATIVO', @excluido)
            """, connection);
        command.Parameters.AddWithValue("@bu", bu);
        command.Parameters.AddWithValue("@fabricante", fabricante);
        command.Parameters.AddWithValue("@tecnologia", tecnologia);
        command.Parameters.AddWithValue("@tipo", tipo);
        command.Parameters.AddWithValue("@nome", nome);
        command.Parameters.AddWithValue("@pn", (object?)pn ?? DBNull.Value);
        command.Parameters.AddWithValue("@codigo", (object?)codigo ?? DBNull.Value);
        command.Parameters.AddWithValue("@excluido", excluido ? new DateTime(2026, 5, 1, 10, 0, 0) : DBNull.Value);
        return (int)(await command.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task Migration_converte_com_o_relatorio_vazio_e_aplica_as_regras_no_banco()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: B04);
        var bu = await db.BusinessUnitAsync();
        var marca = await InsertAsync(db, "fabricantes", bu, "Marca X");
        var repeteSemUso = await InsertAsync(db, "fabricantes", bu, " MÁRCA   x", excluido: true, status: "INATIVO"); // repete pela collation e espaços
        var excluido = await InsertAsync(db, "fabricantes", bu, "Excluído sem repetir", excluido: true, status: "INATIVO");
        var tecnologia = await InsertAsync(db, "tecnologias", bu, "Laser");
        var tipo = await InsertAsync(db, "tipos_ativo", bu, "Impressora");
        var modelo = await ModeloAsync(db, bu, marca, tecnologia, tipo, "Modelo", "PN-1", "PRD-10");
        var modeloExcluido = await ModeloAsync(db, bu, marca, tecnologia, tipo, "Excluído", "pn-1 ", "PRD-99", excluido: true); // repete o PN, sem uso

        await db.MigrateAsync(cancellationToken: Ct);

        var fabricantes = await db.WithDbAsync(c => c.Fabricantes.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(f => f.Id, Ct));
        Assert.Equal((CadastroStatus.Inativo, (DateTime?)null), (fabricantes[excluido].Status, fabricantes[excluido].DeletedAt));
        Assert.NotNull(fabricantes[repeteSemUso].DeletedAt);
        Assert.NotNull(await db.WithDbAsync(c => c.ModelosAtivo.IgnoreQueryFilters().Where(m => m.Id == modeloExcluido).Select(m => m.DeletedAt).SingleAsync(Ct)));
        Assert.Equal("PRD-10", await db.WithDbAsync(c => c.ModelosAtivo.Where(m => m.Id == modelo).Select(m => m.CodigoTerceiros).SingleAsync(Ct)));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] LIKE N'conversao[_]%' AND [entity] IN (N'fabricantes', N'tecnologias', N'tipos_ativo', N'modelos_ativo')"));
        Assert.Equal("""{"status":"INATIVO","deleted_at":null,"justificativa":"Conversão CAT-05: cadastro excluído logicamente passa a Inativo."}""",
            await Scalar<string>(db, $"SELECT [new_values] FROM [dbo].[audit_logs] WHERE [action] = N'conversao_fabricantes' AND [record_id] = {excluido}"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'CATALOGO_CONVERSAO_CAT05'"));
        Assert.Equal(4, await Scalar<int>(db,
            "SELECT COUNT(*) FROM [dbo].[permissions] WHERE [module_name] IN (N'fabricantes', N'tecnologias', N'tipos_ativo', N'modelos_ativo') AND [deleted_at] IS NULL"));
        await AssertRegrasNoBancoAsync(db, bu, marca, tecnologia, tipo);

        // O relatório da aplicação no mesmo banco: executada, nada pendente.
        await using var scope = db.Scope();
        var relatorio = await scope.ServiceProvider.GetRequiredService<CatalogoConversaoService>().RelatorioAsync(Ct);
        Assert.True(relatorio.ConversaoExecutada);
        Assert.Empty(relatorio.Pendencias);
    }

    [Fact]
    public async Task Migration_nao_converte_com_pendencia_e_a_conversao_pela_Api_roda_depois_da_correcao()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: B04);
        var bu = await db.BusinessUnitAsync();
        var fabricante = await InsertAsync(db, "fabricantes", bu, "Dell");
        var longo = await InsertAsync(db, "tipos_ativo", bu, new string('T', 130));
        var tecnologia = await InsertAsync(db, "tecnologias", bu, "Laser");
        var semPn = await ModeloAsync(db, bu, fabricante, tecnologia, longo, "Sem PN", null, "PRD-1");
        var excluido = await InsertAsync(db, "fabricantes", bu, "Excluído", excluido: true, status: "INATIVO");

        await db.MigrateAsync(cancellationToken: Ct);

        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'CATALOGO_CONVERSAO_CAT05'"));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.indexes WHERE [name] = N'ux_fabricantes_bu_nome_normalizado'"));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.indexes WHERE [name] = N'ux_modelos_ativo_bu_nome_active'")); // saiu sempre (CAT-02)
        Assert.Equal(320, await Scalar<int>(db, "SELECT [max_length] FROM sys.columns WHERE [object_id] = OBJECT_ID(N'[dbo].[fabricantes]') AND [name] = N'nome'"));
        Assert.Equal("DELL", await Scalar<string>(db, $"SELECT UPPER([nome_normalizado]) FROM [dbo].[fabricantes] WHERE [id] = {fabricante}")); // a coluna já existe

        await using (var scope = db.Scope(userId: null))
        {
            var conversao = scope.ServiceProvider.GetRequiredService<CatalogoConversaoService>();
            var relatorio = await conversao.RelatorioAsync(Ct);
            Assert.Equal([("modelos_ativo", semPn), ("tipos_ativo", longo)], relatorio.Pendencias.Select(p => (p.Cadastro, p.Id)).Order());
            Assert.True((await conversao.ConverterAsync(Ct)).IsFailure);
        }

        // Correção na tela (aqui direto) e a conversão pela Api, com o DDL na mesma transação.
        await db.WithDbAsync(async c =>
        {
            (await c.TiposAtivo.SingleAsync(t => t.Id == longo, Ct)).Nome = "Tipo corrigido";
            (await c.ModelosAtivo.SingleAsync(m => m.Id == semPn, Ct)).PartNumber = "PN-1";
            return await c.SaveChangesAsync(Ct);
        });
        await using (var scope = db.Scope(userId: null))
        {
            var resultado = await scope.ServiceProvider.GetRequiredService<CatalogoConversaoService>().ConverterAsync(Ct);
            Assert.True(resultado.IsSuccess, resultado.IsFailure ? resultado.Error.Message : null);
            Assert.Equal(1, resultado.Value.CadastrosConvertidos);
        }
        Assert.Equal(CadastroStatus.Inativo, await db.WithDbAsync(c => c.Fabricantes.Where(f => f.Id == excluido).Select(f => f.Status).SingleAsync(Ct)));
        await AssertRegrasNoBancoAsync(db, bu, fabricante, tecnologia, longo);
    }

    /// <summary>As regras da CAT-01/CAT-02 no banco depois da conversão.</summary>
    private static async Task AssertRegrasNoBancoAsync(SqlServerTestDatabase db, int bu, int fabricante, int tecnologia, int tipo)
    {
        foreach (var tabela in new[] { "fabricantes", "tecnologias", "tipos_ativo", "modelos_ativo" })
            Assert.Equal(240, await Scalar<int>(db, $"SELECT [max_length] FROM sys.columns WHERE [object_id] = OBJECT_ID(N'[dbo].[{tabela}]') AND [name] = N'nome'"));
        Assert.Equal(120, await Scalar<int>(db, "SELECT [max_length] FROM sys.columns WHERE [object_id] = OBJECT_ID(N'[dbo].[modelos_ativo]') AND [name] = N'part_number'"));
        Assert.Equal(80, await Scalar<int>(db, "SELECT [max_length] FROM sys.columns WHERE [object_id] = OBJECT_ID(N'[dbo].[modelos_ativo]') AND [name] = N'codigo_terceiros'"));
        Assert.Equal(5, await Scalar<int>(db, """
            SELECT COUNT(*) FROM sys.indexes WHERE [is_unique] = 1 AND [has_filter] = 1 AND [name] IN (N'ux_fabricantes_bu_nome_normalizado',
                N'ux_tecnologias_bu_nome_normalizado', N'ux_tipos_ativo_bu_nome_normalizado', N'ux_modelos_ativo_bu_part_number', N'ux_modelos_ativo_bu_codigo_produto')
            """));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.indexes WHERE [name] LIKE N'ux[_]%[_]bu[_]nome[_]active' AND [object_id] IN (OBJECT_ID(N'[dbo].[fabricantes]'), OBJECT_ID(N'[dbo].[tecnologias]'), OBJECT_ID(N'[dbo].[tipos_ativo]'), OBJECT_ID(N'[dbo].[modelos_ativo]'))"));

        await using var scope = db.Scope(bu);
        var context = scope.ServiceProvider.GetRequiredService<Data.BaseInstaladaDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var key = TestData.Unique();
        context.Fabricantes.Add(new Fabricante { BusinessUnitId = bu, Nome = $"Regra  {key}", Status = CadastroStatus.Inativo });
        await unitOfWork.SaveChangesAsync(Ct);

        // O banco recusa o nome repetido pela forma normalizada (inclusive com o Inativo) e o nome acima de 120.
        context.ChangeTracker.Clear();
        context.Fabricantes.Add(new Fabricante { BusinessUnitId = bu, Nome = $" REGRA {key} " });
        var nome = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => unitOfWork.SaveChangesAsync(Ct));
        Assert.Equal("ux_fabricantes_bu_nome_normalizado", nome.IndexName);
        context.ChangeTracker.Clear();
        context.Tecnologias.Add(new Tecnologia { BusinessUnitId = bu, Nome = new string('L', 121) });
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => unitOfWork.SaveChangesAsync(Ct));

        // Part Number e Código do Produto únicos na empresa e obrigatórios no Modelo não excluído.
        context.ChangeTracker.Clear();
        context.ModelosAtivo.Add(ModeloAtivo.Create(bu, fabricante, tecnologia, tipo, "Novo", $"PN-{key}", $"PRD-{key}", null));
        await unitOfWork.SaveChangesAsync(Ct);
        context.ChangeTracker.Clear();
        context.ModelosAtivo.Add(ModeloAtivo.Create(bu, fabricante, tecnologia, tipo, "Novo", $"pn-{key}", $"OUTRO-{key}", null));
        Assert.Equal("ux_modelos_ativo_bu_part_number", (await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => unitOfWork.SaveChangesAsync(Ct))).IndexName);
        context.ChangeTracker.Clear();
        context.ModelosAtivo.Add(ModeloAtivo.Create(bu, fabricante, tecnologia, tipo, "Novo", $"PN2-{key}", $"prd-{key}", null));
        Assert.Equal("ux_modelos_ativo_bu_codigo_produto", (await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => unitOfWork.SaveChangesAsync(Ct))).IndexName);
        context.ChangeTracker.Clear();
        context.ModelosAtivo.Add(ModeloAtivo.Create(bu, fabricante, tecnologia, tipo, "Sem PN", null, $"PRD3-{key}", null));
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => unitOfWork.SaveChangesAsync(Ct)); // chk_modelos_ativo_pn_codigo_obrigatorios
        context.ChangeTracker.Clear();
        context.ModelosAtivo.Add(ModeloAtivo.Create(bu, fabricante, tecnologia, tipo, new string('N', 121), $"PN4-{key}", $"PRD4-{key}", null));
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => unitOfWork.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Consultas_novas_traduzidas_e_a_replica_grava_no_destino_numa_transacao_propria()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct);
        var a = await db.BusinessUnitAsync();
        var b = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        await db.WithDbAsync(async c =>
        {
            (await c.Users.SingleAsync(u => u.Id == user, Ct)).IsGlobalAdmin = true; // todas as empresas Ativas, todas as ações
            return await c.SaveChangesAsync(Ct);
        });
        var (fabricante, tecnologia, tipo, modelo) = await db.WithDbAsync(async c =>
        {
            var f = await c.SaveAsync(new Fabricante { BusinessUnitId = a, Nome = "Dell", CodigoTerceiros = "DL" });
            var t = await c.SaveAsync(new Tecnologia { BusinessUnitId = a, Nome = "Notebook" });
            var ta = await c.SaveAsync(new TipoAtivo { BusinessUnitId = a, Nome = "Computador" });
            var m = await c.SaveAsync(ModeloAtivo.Create(a, f.Id, t.Id, ta.Id, "Latitude", "PN-1", "PRD-1", null));
            await c.SaveAsync(new Ativo { BusinessUnitId = a, Descricao = "Em uso", ModeloId = m.Id, Status = AtivoStatus.Baixado, DeletedAt = new DateTime(2026, 5, 1) });
            await c.SaveAsync(new Fabricante { BusinessUnitId = b, Nome = "  DELL ", Status = CadastroStatus.Inativo });
            return (f.Id, t.Id, ta.Id, m.Id);
        });

        await using (var scope = db.Scope(a, user))
        {
            var cadastros = scope.ServiceProvider.GetRequiredService<ICadastroRepository>();
            Assert.Equal(["Dell"], (await cadastros.ListNomesAsync(CadastroTipo.Fabricantes, Ct)).Select(r => r.Nome)); // só a empresa ativa
            Assert.Equal([("PN-1", "PRD-1")], (await cadastros.ListChavesModelosAsync(Ct)).Select(m => (m.PartNumber!, m.CodigoProduto!)));
            Assert.True(await cadastros.ModeloEmUsoAsync(modelo, Ct)); // o Ativo excluído logicamente conta
            var (simples, modelos) = await cadastros.ListConversaoAsync(Ct);
            Assert.Contains(simples, s => s.Id == fabricante && s.Usado);
            Assert.True(Assert.Single(modelos).Usado);

            var replica = scope.ServiceProvider.GetRequiredService<ICatalogoReplicaRepository>();
            Assert.Equal([(b, "  DELL ", CadastroStatus.Inativo)],
                (await replica.ListCadastrosAsync(CadastroTipo.Fabricantes, [b], Ct)).Select(r => (r.BusinessUnitId, r.Nome, r.Status)));

            // Réplica: B já tem "DELL" Inativo (impedido) — Tecnologia e Tipo de Ativo vão como cópias novas, numa transação por destino.
            var servico = scope.ServiceProvider.GetRequiredService<CatalogoReplicaService>();
            var fab = await servico.ReplicarSimplesAsync(CadastroTipo.Fabricantes, fabricante, [b], Ct);
            Assert.Equal(ReplicaResultado.Impedido, Assert.Single(fab.Value).Resultado);
            var tec = await servico.ReplicarSimplesAsync(CadastroTipo.Tecnologias, tecnologia, [b], Ct);
            Assert.Equal(ReplicaResultado.Criado, Assert.Single(tec.Value).Resultado);
            var previa = Assert.Single((await servico.PreviaModeloAsync(modelo, Ct)).Value, p => p.BusinessUnitId == b);
            Assert.Equal(["Fabricante inativo no destino"], previa.Impedimentos);
            Assert.False(scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().IsWriteGranted(b)); // a liberação acaba com a operação
        }

        var emB = await db.WithDbAsync(c => c.Tecnologias.IgnoreQueryFilters().Where(t => t.BusinessUnitId == b).ToListAsync(Ct));
        Assert.Equal(("Notebook", CadastroStatus.Ativo), (Assert.Single(emB).Nome, emB[0].Status));
        Assert.Equal(1, await Scalar<int>(db, $"SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'criacao_replica_tecnologias' AND [business_unit_id] = {b}"));
        Assert.Equal(tipo, await db.WithDbAsync(c => c.TiposAtivo.Where(t => t.BusinessUnitId == a).Select(t => t.Id).SingleAsync(Ct)));
    }

    private static async Task<T> Scalar<T>(SqlServerTestDatabase db, string sql)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T), CultureInfo.InvariantCulture);
    }
}
