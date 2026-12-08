using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Data.Migrations;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Localidades;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B08 em SQL Server real: a migration <c>B08_ConversaoLocalidades</c> com dados (banco até a B07, dados gravados antes, depois a B08) — a
/// conversão com o relatório vazio (lojas, cliente pai, ciclos, Vínculos de Cliente com as origens, retirada do módulo e a marca), nada convertido com
/// impedimento e a conversão pela aplicação depois da correção chegando ao mesmo resultado do SQL da migration; as regras da tabela das origens no banco.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class LocalidadesB08Tests
{
    private const string B07 = "20261201114656_B07_VinculoCliente";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Chave_da_marca_igual_na_migration_e_na_aplicacao()
    {
        Assert.Equal(B08_ConversaoLocalidades.ConversaoConfigKey, LocalidadeConversaoService.MarcaConfigKey);
    }

    /// <summary>A conversão pela Api é registrada só na Api (AddApplicationAdministration): aqui, à mão.</summary>
    private static void ComConversao(IServiceCollection services) => services.AddScoped<LocalidadeConversaoService>();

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

    /// <summary>Os ids dos dados gravados antes da B08 (a mesma ordem nos dois bancos).</summary>
    private sealed record Dados(int Bu, int Projeto, int Contrato, int Rede, int Solo, int Centro, int Sul, int Norte, int Fechada, int CicloCentro,
        int LigacaoRede, int LigacaoContrato, int LigacaoSolo, int? Impedimento);

    /// <summary>
    /// Banco na B07 com: a Rede X (três Localidades Ativas — Centro, Sul e Norte sem código — e a Fechada, excluída, com ciclo Encerrado), ligações
    /// antigas com o Projeto e com o Contrato; o Cliente Solo, sem Localidade, com ciclo próprio e a ligação desativada; e, opcional, uma Localidade com
    /// o código fora do formato (impedimento). Os clientes vão por SQL (o modelo do EF já tem as colunas da B08).
    /// </summary>
    private static async Task<Dados> SeedAsync(SqlServerTestDatabase db, bool comImpedimento)
    {
        var bu = await db.BusinessUnitAsync();
        await ExecAsync(db, """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[permissions] WHERE [module_name] = N'localidades')
                INSERT INTO [dbo].[permissions] ([module_name], [description], [created_at], [updated_at]) VALUES (N'localidades', N'Localidades', SYSDATETIME(), SYSDATETIME());
            """);
        var projeto = await db.WithDbAsync(async c =>
        {
            var p = new Projeto { BusinessUnitId = bu, CodigoProjeto = "PRJ-L", NomeProjeto = "Projeto L", DataInicio = new DateTime(2026, 1, 1) };
            c.Projetos.Add(p);
            await c.SaveChangesAsync(Ct);
            return p.Id;
        });
        // O Contrato e os ciclos vão por SQL: o modelo do EF já tem as colunas do bloco B11 (contrato_pai_id, aditivo_id).
        var contrato = await Scalar<int>(db, $"""
            INSERT INTO [dbo].[contratos] ([business_unit_id], [projeto_id], [numero_contrato], [tipo]) OUTPUT INSERTED.[id]
            VALUES ({bu}, {projeto}, N'CT-L', N'{ContratoTipo.Contrato}')
            """);
        var rede = await Scalar<int>(db, $"""
            INSERT INTO [dbo].[clientes] ([business_unit_id], [razao_social], [cnpj], [endereco], [codigo_terceiros], [status])
            OUTPUT INSERTED.[id] VALUES ({bu}, N'Rede X Comércio', N'11222333000181', N'Rua da Rede, 1', NULL, N'ATIVO')
            """);
        var solo = await Scalar<int>(db, $"""
            INSERT INTO [dbo].[clientes] ([business_unit_id], [razao_social], [cnpj], [endereco], [codigo_terceiros], [status])
            OUTPUT INSERTED.[id] VALUES ({bu}, N'Cliente Solo', N'11444777000161', N'Rua Solo, 2', N' 77/1 ', N'ATIVO')
            """);

        Localidade Loc(string nome, string? codigo, string? planilha, string numero, string status = "ATIVO", DateTime? excluida = null) => new()
        {
            BusinessUnitId = bu, ClienteId = rede, Nome = nome, CodigoTerceiros = codigo, CodigoLocalidade = planilha, TipoLocalidade = "LOJA",
            Endereco = $"  Rua  {nome} ", Numero = numero, Bairro = "Centro", Cidade = "Campinas", Estado = "SP", Cep = "13010000", Status = status,
            ResponsavelNome = $"Gerente {nome}", DeletedAt = excluida,
        };
        var (centro, sul, norte, fechada) = await db.WithDbAsync(async c =>
        {
            var l = new[]
            {
                Loc("Loja Centro", "100/1", "C1", "10"), Loc("Loja Sul", "100/2", "S1", "20"), Loc("Loja Norte", null, "0012", "30"),
                Loc("Loja Fechada", "100/4", "F1", "40", "INATIVO", new DateTime(2026, 6, 30, 18, 0, 0)),
            };
            c.Localidades.AddRange(l);
            await c.SaveChangesAsync(Ct);
            return (l[0].Id, l[1].Id, l[2].Id, l[3].Id);
        });

        async Task<int> CicloAsync(int cliente, int? localidade, Action<BaseInstaladaCiclo> configure)
        {
            var ativo = await db.AtivoAsync(bu);
            var y = TestData.Ciclo(bu, ativo);
            (y.ClienteId, y.LocalidadeId, y.ProjetoId, y.DataInicio) = (cliente, localidade, projeto, new DateTime(2026, 6, 11));
            configure(y);
            static string Valor(object? v) => v switch
            {
                null => "NULL",
                DateTime d => $"'{d:yyyy-MM-dd}'",
                int i => i.ToString(CultureInfo.InvariantCulture),
                _ => $"N'{v}'",
            };
            return await Scalar<int>(db, $"""
                INSERT INTO [dbo].[base_instalada_ciclos] ([business_unit_id], [ciclo_codigo], [ativo_id], [status], [situacao], [data_inicio], [cliente_id],
                                                           [localidade_id], [projeto_id], [contrato_id], [data_nf_saida], [data_ativacao], [version])
                OUTPUT INSERTED.[id]
                VALUES ({bu}, {Valor(y.CicloCodigo)}, {ativo}, {Valor(y.Status)}, {Valor(y.Situacao)}, {Valor(y.DataInicio)}, {Valor(y.ClienteId)},
                        {Valor(y.LocalidadeId)}, {Valor(y.ProjetoId)}, {Valor(y.ContratoId)}, {Valor(y.DataNfSaida)}, {Valor(y.DataAtivacao)}, {Valor(y.Version)})
                """);
        }
        var cicloCentro = await CicloAsync(rede, centro, y => { y.ContratoId = contrato; y.DataNfSaida = new DateTime(2026, 3, 10); });
        await CicloAsync(rede, centro, y => { y.Status = CicloStatus.Pendente; y.DataAtivacao = new DateTime(2026, 3, 20); });
        await CicloAsync(rede, sul, _ => { }); // só a data_inicio da carga da planilha
        await CicloAsync(solo, null, y => y.DataNfSaida = new DateTime(2026, 1, 5));
        await CicloAsync(rede, fechada, y => { y.Status = CicloStatus.Encerrado; y.Situacao = CicloSituacao.Encerrado; y.DataNfSaida = new DateTime(2026, 2, 1); });

        var (ligacaoRede, ligacaoContrato, ligacaoSolo) = await db.WithDbAsync(async c =>
        {
            var cp = new ClienteProjeto { BusinessUnitId = bu, ClienteId = rede, ProjetoId = projeto };
            var cc = new ClienteContrato { BusinessUnitId = bu, ClienteId = rede, ContratoId = contrato };
            var desativada = new ClienteProjeto { BusinessUnitId = bu, ClienteId = solo, ProjetoId = projeto, Ativo = false, DeletedAt = new DateTime(2026, 4, 1, 9, 0, 0) };
            c.AddRange(cp, cc, desativada);
            await c.SaveChangesAsync(Ct);
            return (cp.Id, cc.Id, desativada.Id);
        });

        int? impedimento = null;
        if (comImpedimento)
            impedimento = await db.WithDbAsync(async c =>
            {
                var l = Loc("Loja Errada", "XX-1", null, "50");
                c.Localidades.Add(l);
                await c.SaveChangesAsync(Ct);
                return l.Id;
            });
        return new Dados(bu, projeto, contrato, rede, solo, centro, sul, norte, fechada, cicloCentro, ligacaoRede, ligacaoContrato, ligacaoSolo, impedimento);
    }

    /// <summary>O retrato do resultado da conversão, sem os ids gerados nela (as lojas pelo nome da Localidade de origem).</summary>
    private static Task<List<string>> RetratoAsync(SqlServerTestDatabase db) => db.WithDbAsync(async c =>
    {
        var localidades = await c.Localidades.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Nome, Ct);
        var clientes = await c.Clientes.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct);
        string Nome(int? id)
        {
            var x = clientes.Single(k => k.Id == id);
            return x.LocalidadeOrigemId is { } lid ? $"loja:{localidades[lid]}" : $"cliente:{x.RazaoSocial}";
        }
        var linhas = clientes.Select(x => string.Join("|", Nome(x.Id), x.RazaoSocial, x.NomeFantasia, x.Cnpj, x.Endereco, x.Numero, x.Complemento, x.Bairro,
            x.Cidade, x.Uf, x.Cep, x.CodigoTerceiros, x.CodigoTerceirosConferido, x.CodigoLojaPlanilha, x.Status, x.Tipo, x.Origem, x.Observacao,
            x.ResponsavelNome, x.Version)).ToList();
        var ciclos = await c.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct);
        linhas.AddRange(ciclos.Select(y => $"ciclo:{y.DataNfSaida:yyyy-MM-dd}/{y.DataAtivacao:yyyy-MM-dd}/{y.Status}|{Nome(y.ClienteId)}|{y.LocalidadeId is not null}|{y.Version}"));
        var origens = await c.VinculosClientesOrigens.AsNoTracking().ToListAsync(Ct);
        var vinculos = await c.VinculosClientes.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct);
        linhas.AddRange(vinculos.Select(v => string.Join("|", $"vinculo:{Nome(v.ClienteId)}", v.ProjetoId, v.ContratoId,
            v.VigenciaInicial.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), v.VigenciaFinal?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            v.Status, v.EncerradoAntesDoInicio, v.Justificativa,
            string.Join(",", origens.Where(o => o.VinculoClienteId == v.Id).Select(o => $"{o.TabelaOrigem}:{o.RegistroOrigemId}").Order(StringComparer.Ordinal)))));
        var trilha = await c.AuditLogs.AsNoTracking().Where(a => a.Action.StartsWith("conversao_")).OrderBy(a => a.Id).ToListAsync(Ct);
        foreach (var grupo in trilha.GroupBy(a => (a.Action, a.Entity)))
        {
            var chaves = grupo.Select(a => string.Join(",", Chaves(a.OldValues)) + "→" + string.Join(",", Chaves(a.NewValues))).Distinct().Order(StringComparer.Ordinal);
            linhas.Add($"trilha:{grupo.Key.Action}|{grupo.Key.Entity}|{grupo.Count()}|{string.Join(";", chaves)}");
        }
        linhas.Add($"modulo-localidades:{await c.Permissions.IgnoreQueryFilters().CountAsync(p => p.ModuleName == "localidades" && p.DeletedAt == null, Ct)}");
        linhas.Add($"marca:{await c.SystemConfigs.CountAsync(s => s.ConfigKey == LocalidadeConversaoService.MarcaConfigKey, Ct)}");
        return linhas.Order(StringComparer.Ordinal).ToList();
    });

    private static IEnumerable<string> Chaves(string? json)
    {
        if (string.IsNullOrEmpty(json)) return [];
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToList();
    }

    [Fact]
    public async Task Migration_converte_com_o_relatorio_vazio_e_a_aplicacao_depois_da_correcao_chega_ao_mesmo_resultado()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);

        // 1. Relatório vazio: a migration converte.
        await using var db = await SqlServerTestDatabase.CreateAsync(ComConversao, Ct, targetMigration: B07);
        var d = await SeedAsync(db, comImpedimento: false);
        await db.MigrateAsync(cancellationToken: Ct);

        var lojas = await db.WithDbAsync(c => c.Clientes.IgnoreQueryFilters().AsNoTracking().Where(x => x.LocalidadeOrigemId != null)
            .ToDictionaryAsync(x => x.LocalidadeOrigemId!.Value, Ct));
        Assert.Equal(4, lojas.Count);
        var centro = lojas[d.Centro];
        Assert.Equal(("Rede X Comércio", "Loja Centro", "11222333000181", "Rua Loja Centro", "10", "13010-000", "000100/01", true, "C1", "ATIVO", "LOJA", "INTERNO"),
            (centro.RazaoSocial, centro.NomeFantasia, centro.Cnpj, centro.Endereco, centro.Numero, centro.Cep, centro.CodigoTerceiros,
                centro.CodigoTerceirosConferido, centro.CodigoLojaPlanilha, centro.Status, centro.Tipo, centro.Origem));
        Assert.Equal(((string?)null, false, "0012"), (lojas[d.Norte].CodigoTerceiros, lojas[d.Norte].CodigoTerceirosConferido, lojas[d.Norte].CodigoLojaPlanilha));
        Assert.Equal("INATIVO", lojas[d.Fechada].Status);
        var rede = await db.WithDbAsync(c => c.Clientes.AsNoTracking().SingleAsync(x => x.Id == d.Rede, Ct));
        Assert.Equal(("INATIVO", "Convertido em lojas"), (rede.Status, rede.Observacao));
        var solo = await db.WithDbAsync(c => c.Clientes.AsNoTracking().SingleAsync(x => x.Id == d.Solo, Ct));
        Assert.Equal(("ATIVO", "000077/01", true), (solo.Status, solo.CodigoTerceiros, solo.CodigoTerceirosConferido));
        var ciclo = await db.WithDbAsync(c => c.BaseInstaladaCiclos.AsNoTracking().SingleAsync(y => y.Id == d.CicloCentro, Ct));
        Assert.Equal((centro.Id, (int?)d.Centro), (ciclo.ClienteId!.Value, ciclo.LocalidadeId));

        var vinculos = await db.WithDbAsync(c => c.VinculosClientes.AsNoTracking().ToListAsync(Ct));
        Assert.Equal(4, vinculos.Count);
        var vinculoContrato = vinculos.Single(v => v.ContratoId == d.Contrato);
        Assert.Equal((centro.Id, new DateTime(2026, 3, 10), (DateTime?)null, "ATIVO"),
            (vinculoContrato.ClienteId, vinculoContrato.VigenciaInicial, vinculoContrato.VigenciaFinal, vinculoContrato.Status));
        var vinculoFechada = vinculos.Single(v => v.ClienteId == lojas[d.Fechada].Id);
        Assert.Equal((new DateTime(2026, 2, 1), (DateTime?)new DateTime(2026, 6, 30), "ENCERRADO"),
            (vinculoFechada.VigenciaInicial, vinculoFechada.VigenciaFinal, vinculoFechada.Status));
        var vinculoSolo = vinculos.Single(v => v.ClienteId == d.Solo);
        Assert.Equal((new DateTime(2026, 1, 5), (DateTime?)new DateTime(2026, 4, 1), "ENCERRADO"), (vinculoSolo.VigenciaInicial, vinculoSolo.VigenciaFinal, vinculoSolo.Status));
        Assert.DoesNotContain(vinculos, v => v.ClienteId == lojas[d.Sul].Id || v.ClienteId == d.Rede);
        Assert.Equal(1, await Scalar<int>(db, $"""
            SELECT COUNT(*) FROM [dbo].[vinculos_clientes_origens] WHERE [vinculo_cliente_id] = {vinculoContrato.Id}
                AND [tabela_origem] = N'cliente_contratos' AND [registro_origem_id] = {d.LigacaoContrato}
            """));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'CLIENTES_CONVERSAO_CLI07'"));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[permissions] WHERE [module_name] = N'localidades' AND [deleted_at] IS NULL"));
        Assert.Equal(4, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[localidades]")); // as tabelas antigas ficam
        Assert.Equal(2, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[cliente_projetos]"));

        // A tabela das origens no banco: CHECK da tabela de origem e a origem única por vínculo.
        await Assert.ThrowsAnyAsync<SqlException>(() => ExecAsync(db, $"""
            INSERT INTO [dbo].[vinculos_clientes_origens] ([business_unit_id], [vinculo_cliente_id], [tabela_origem], [registro_origem_id], [created_at], [updated_at])
            VALUES ({d.Bu}, {vinculoContrato.Id}, N'outra', 1, SYSDATETIME(), SYSDATETIME())
            """));
        await Assert.ThrowsAnyAsync<SqlException>(() => ExecAsync(db, $"""
            INSERT INTO [dbo].[vinculos_clientes_origens] ([business_unit_id], [vinculo_cliente_id], [tabela_origem], [registro_origem_id], [created_at], [updated_at])
            VALUES ({d.Bu}, {vinculoContrato.Id}, N'cliente_contratos', {d.LigacaoContrato}, SYSDATETIME(), SYSDATETIME())
            """));

        // O relatório da aplicação no mesmo banco: executada.
        await using (var scope = db.Scope(userId: null))
            Assert.True((await scope.ServiceProvider.GetRequiredService<LocalidadeConversaoService>().RelatorioAsync(Ct)).ConversaoExecutada);
        var retratoDaMigration = await RetratoAsync(db);

        // 2. Com impedimento, a migration não converte nada; corrigida a origem, a conversão pela aplicação chega ao mesmo resultado.
        await using var outro = await SqlServerTestDatabase.CreateAsync(ComConversao, Ct, targetMigration: B07);
        var e = await SeedAsync(outro, comImpedimento: true);
        await outro.MigrateAsync(cancellationToken: Ct);
        Assert.Equal(0, await Scalar<int>(outro, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'CLIENTES_CONVERSAO_CLI07'"));
        Assert.Equal(2, await Scalar<int>(outro, "SELECT COUNT(*) FROM [dbo].[clientes]"));
        Assert.Equal(0, await Scalar<int>(outro, "SELECT COUNT(*) FROM [dbo].[vinculos_clientes]"));
        Assert.Equal(0, await Scalar<int>(outro, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] LIKE N'conversao[_]%'"));
        Assert.Equal(1, await Scalar<int>(outro, "SELECT COUNT(*) FROM [dbo].[permissions] WHERE [module_name] = N'localidades' AND [deleted_at] IS NULL"));

        await using (var scope = outro.Scope(userId: null))
        {
            var conversao = scope.ServiceProvider.GetRequiredService<LocalidadeConversaoService>();
            var relatorio = await conversao.RelatorioAsync(Ct);
            Assert.Equal([("localidade", e.Impedimento!.Value, LocalidadeConversaoMotivo.CodigoForaDoFormato)],
                relatorio.Impedimentos.Select(i => (i.Origem, i.Id, i.Motivo)));
            Assert.True((await conversao.ConverterAsync(Ct)).IsFailure);
        }
        await ExecAsync(outro, $"DELETE FROM [dbo].[localidades] WHERE [id] = {e.Impedimento!.Value}"); // a origem corrigida (aqui, retirada)
        await using (var scope = outro.Scope(userId: null))
        {
            var resultado = await scope.ServiceProvider.GetRequiredService<LocalidadeConversaoService>().ConverterAsync(Ct);
            Assert.True(resultado.IsSuccess, resultado.IsFailure ? resultado.Error.Message : null);
            Assert.Equal((4, 1, 1, 4, 4), (resultado.Value.ClientesCriados, resultado.Value.ClientesPaiInativados, resultado.Value.CodigosCompletados,
                resultado.Value.CiclosRepontados, resultado.Value.VinculosCriados));
        }
        var retratoDaAplicacao = await RetratoAsync(outro);
        Assert.Empty(retratoDaMigration.Except(retratoDaAplicacao).Select(l => $"só no SQL: {l}")
            .Concat(retratoDaAplicacao.Except(retratoDaMigration).Select(l => $"só na aplicação: {l}")));
        Assert.Equal(retratoDaMigration, retratoDaAplicacao);
    }
}
