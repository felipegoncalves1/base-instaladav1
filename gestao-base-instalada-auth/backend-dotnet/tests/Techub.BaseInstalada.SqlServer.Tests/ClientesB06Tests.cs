using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// Bloco B06 em SQL Server real: a migration <c>B06_ClienteLoja</c> com os clientes atuais (banco até a B05, clientes gravados por SQL — o esquema
/// ainda não tem o endereço em campos —, depois a B06) — a migration não falha com dados antigos que repetiriam as unicidades novas, porque eles ficam
/// fora dos índices filtrados —, os índices únicos novos comparando pela collation <c>_CI_AI</c>, e as consultas novas traduzidas (busca com várias
/// palavras sem acento, rede, UF, Projeto, detalhe com os vínculos e os ciclos, trava do código).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ClientesB06Tests
{
    private const string B05 = "20261201032513_B05_CatalogoEquipamentos";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Cliente gravado por SQL no esquema anterior à B06 (endereço numa linha só, código livre).</summary>
    private static async Task<int> ClienteAntigoAsync(SqlServerTestDatabase db, int bu, string razao, string cnpj, string endereco, string? codigo,
        bool excluido = false)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new SqlCommand("""
            INSERT INTO [dbo].[clientes] ([business_unit_id], [razao_social], [cnpj], [endereco], [codigo_terceiros], [status], [deleted_at])
            OUTPUT INSERTED.[id]
            VALUES (@bu, @razao, @cnpj, @endereco, @codigo, @status, @deleted)
            """, connection);
        command.Parameters.AddWithValue("@bu", bu);
        command.Parameters.AddWithValue("@razao", razao);
        command.Parameters.AddWithValue("@cnpj", cnpj);
        command.Parameters.AddWithValue("@endereco", endereco);
        command.Parameters.AddWithValue("@codigo", (object?)codigo ?? DBNull.Value);
        command.Parameters.AddWithValue("@status", excluido ? "INATIVO" : "ATIVO");
        command.Parameters.AddWithValue("@deleted", excluido ? new DateTime(2026, 5, 1) : DBNull.Value);
        return (int)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<T> Scalar<T>(SqlServerTestDatabase db, string sql)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T), CultureInfo.InvariantCulture);
    }

    private static CreateClienteInput Loja(string razao, string cnpj, string endereco, string numero, string codigo, string cidade = "Campinas",
        string? fantasia = null, string uf = "SP") => new()
    {
        RazaoSocial = razao, NomeFantasia = fantasia, Cnpj = cnpj, Endereco = endereco, Numero = numero, Bairro = "Centro", Cidade = cidade, Uf = uf,
        Cep = "13010-000", CodigoTerceiros = codigo,
    };

    [Fact]
    public async Task Migration_com_os_clientes_atuais_nao_falha_e_os_deixa_Interno_e_fora_das_unicidades_novas()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: B05);
        var bu = await db.BusinessUnitAsync();
        // Atuais que repetiriam as unicidades da CLI-01: mesmo CNPJ e endereço (um excluído — o índice antigo só via os não excluídos), o mesmo código
        // no formato CCCCCC/LL e um código livre.
        var a = await ClienteAntigoAsync(db, bu, "Antigo A", "11222333000181", "Rua 1, 10 - Campinas", "000244/04");
        await ClienteAntigoAsync(db, bu, "Antigo B", "11222333000181", "Rua 1, 10 - Campinas", "000244/04", excluido: true);
        await ClienteAntigoAsync(db, bu, "Antigo C", "11444777000161", "Av. Brasil, 5", "TCH-LIVRE-17CHARS");

        await db.MigrateAsync(cancellationToken: Ct);

        Assert.Equal(3, await Scalar<int>(db, $"SELECT COUNT(*) FROM [dbo].[clientes] WHERE [business_unit_id] = {bu} AND [origem] = N'INTERNO' "
                                               + "AND [codigo_terceiros_conferido] = 0 AND [numero] IS NULL"));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.indexes WHERE [name] = N'ux_clientes_bu_cnpj_endereco_active'"));
        Assert.Equal("([numero] IS NOT NULL)",
            await Scalar<string>(db, "SELECT [filter_definition] FROM sys.indexes WHERE [name] = N'ux_clientes_bu_cnpj_endereco' AND [is_unique] = 1"));
        Assert.Equal("([codigo_terceiros_conferido]=(1))",
            await Scalar<string>(db, "SELECT [filter_definition] FROM sys.indexes WHERE [name] = N'ux_clientes_bu_codigo_terceiros' AND [is_unique] = 1"));
        Assert.Equal(510, await Scalar<int>(db, "SELECT [max_length] FROM sys.columns WHERE [object_id] = OBJECT_ID(N'[dbo].[clientes]') AND [name] = N'razao_social'"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[permissions] WHERE [module_name] = N'clientes' AND [deleted_at] IS NULL"));

        await using (var scope = db.Scope(businessUnitId: bu))
        {
            var service = scope.ServiceProvider.GetRequiredService<ClienteService>();
            // O código atual no formato conta para a unicidade da aplicação (inclusive o do excluído), mesmo fora do índice.
            var repetido = await service.CreateAsync(Loja("Nova", "12ABC34501DE35", "Rua Nova", "1", "244/4"), Ct);
            Assert.Equal("O Código de Terceiros 000244/04 já pertence ao cliente Antigo A.", repetido.Error!.Message);
            // O endereço numa linha só não é comparável: o mesmo CNPJ com o endereço em campos é aceito.
            Assert.True((await service.CreateAsync(Loja("Nova", "11222333000181", "Rua 1", "10", "245/1"), Ct)).IsSuccess);
            // O atual com o código livre continua editável sem trocar o código (devolvido igual) — depois de completar o endereço.
            var detalhe = (await service.GetAsync(a, Ct)).Value;
            Assert.Equal(("000244/04", false), (detalhe.CodigoTerceiros, detalhe.CodigoTerceirosBloqueado));
        }
    }

    [Fact]
    public async Task Indices_unicos_comparam_sem_caixa_e_sem_acento_e_valem_para_inativos_e_so_para_o_endereco_em_campos_e_o_codigo_conferido()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct);
        var bu = await db.BusinessUnitAsync();
        await using var scope = db.Scope(businessUnitId: bu);
        var context = scope.ServiceProvider.GetRequiredService<Data.BaseInstaladaDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        Cliente Novo(string razao, string endereco, string? numero, string? codigo, bool conferido)
        {
            var c = Cliente.Create(bu, razao, null, "11222333000181", endereco, codigo, null);
            (c.Numero, c.Cep, c.CodigoTerceirosConferido) = (numero, numero is null ? null : "13010-000", conferido);
            return c;
        }

        var primeiro = Novo("A", "Rua das Flores", "10", "000300/01", conferido: true);
        primeiro.Inativar(); // inativo também conta (CLI-06: sem exclusão lógica)
        primeiro.MarkAsDeleted(new DateTime(2026, 6, 1)); // e o excluído logicamente antes da CLI-06
        context.Clientes.Add(primeiro);
        await unitOfWork.SaveChangesAsync(Ct);

        context.Clientes.Add(Novo("B", "RUA DAS FLÓRES", "10", "000301/01", conferido: true));
        Assert.Equal("ux_clientes_bu_cnpj_endereco",
            (await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => unitOfWork.SaveChangesAsync(Ct))).IndexName);
        context.ChangeTracker.Clear();

        context.Clientes.Add(Novo("C", "Rua das Flores", "20", "000300/01", conferido: true));
        Assert.Equal("ux_clientes_bu_codigo_terceiros",
            (await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => unitOfWork.SaveChangesAsync(Ct))).IndexName);
        context.ChangeTracker.Clear();

        // Fora dos índices: o código anterior à CLI-01 (não conferido) e o endereço numa linha só (sem número).
        context.Clientes.AddRange(Novo("D", "Rua das Flores", "30", "000300/01", conferido: false),
            Novo("E", "Rua X, 1", null, null, conferido: false), Novo("F", "Rua X, 1", null, null, conferido: false));
        Assert.Equal(3, await unitOfWork.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Consultas_da_lista_do_detalhe_e_da_trava_traduzidas()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct);
        var bu = await db.BusinessUnitAsync();
        var user = await db.UserAsync();
        var (p1, p2, contrato) = await db.WithDbAsync(async c =>
        {
            var um = await c.SaveAsync(Projeto.Create(bu, "P1", "Projeto Um", null, null, new DateTime(2026, 1, 1), null, ProjetoOrigem.Interno));
            var dois = await c.SaveAsync(Projeto.Create(bu, "P2", "Projeto Dois", null, null, new DateTime(2026, 1, 1), null, ProjetoOrigem.Interno));
            var ct = await c.SaveAsync(new Contrato { BusinessUnitId = bu, ProjetoId = um.Id, NumeroContrato = "CT-1" });
            return (um.Id, dois.Id, ct.Id);
        });

        int alfa, beta;
        await using (var scope = db.Scope(businessUnitId: bu, userId: user, operationalScope: TestData.Global(user, bu)))
        {
            var service = scope.ServiceProvider.GetRequiredService<ClienteService>();
            alfa = (await service.CreateAsync(Loja("São Paulo Comércio", "12.345.678/0001-95", "Rua das Flores", "100", "244/1", cidade: "Jundiaí",
                fantasia: "Filial Centro"), Ct)).Value.Id;
            beta = (await service.CreateAsync(Loja("Mercado Beta", "11.222.333/0001-81", "Rua B", "1", "244/2", uf: "RJ"), Ct)).Value.Id;
            Assert.True((await service.CreateAsync(Loja("Outra Rede", "11.444.777/0001-61", "Rua C", "1", "245/1"), Ct)).IsSuccess);

            Assert.Equal(["São Paulo Comércio"], (await service.ListAsync(new ClienteListQuery(Search: "sao paulo JUNDIAI"), Ct)).Data.Select(c => c.RazaoSocial));
            Assert.Equal([alfa], (await service.ListAsync(new ClienteListQuery(Search: "12.345.678/0001-95"), Ct)).Data.Select(c => c.Id));
            Assert.Equal([alfa], (await service.ListAsync(new ClienteListQuery(Search: "centro 000244/01"), Ct)).Data.Select(c => c.Id));
            Assert.Empty((await service.ListAsync(new ClienteListQuery(Search: "%"), Ct)).Data); // curinga digitado vale como texto
            Assert.Equal([beta, alfa], (await service.ListAsync(new ClienteListQuery(Rede: "244", Sort: "razao_social"), Ct)).Data.Select(c => c.Id));
            Assert.Equal([alfa], (await service.ListAsync(new ClienteListQuery(Rede: "12.345.678"), Ct)).Data.Select(c => c.Id));
            Assert.Equal([beta], (await service.ListAsync(new ClienteListQuery(Uf: "rj"), Ct)).Data.Select(c => c.Id));
        }

        // Bloco B07 (CLI-04): os Vínculos de Cliente no lugar das ligações antigas — com P1 (Ativo), com P2 (Encerrado) e com o Contrato de P1.
        await db.WithDbAsync(async c =>
        {
            c.VinculosClientes.Add(VinculoCliente.Create(bu, alfa, p1, null, new DateTime(2026, 1, 1), null));
            var encerrado = VinculoCliente.Create(bu, alfa, p2, null, new DateTime(2026, 1, 1), null);
            encerrado.Encerrar(new DateTime(2026, 6, 30), "Fim");
            c.VinculosClientes.Add(encerrado);
            c.VinculosClientes.Add(VinculoCliente.Create(bu, alfa, p1, contrato, new DateTime(2026, 3, 1), null));
            var ativo = await db.AtivoAsync(bu, "SN-1");
            var ciclo = TestData.Ciclo(bu, ativo);
            (ciclo.ClienteId, ciclo.ProjetoId) = (alfa, p2);
            c.BaseInstaladaCiclos.Add(ciclo);
            return await c.SaveChangesAsync(Ct);
        });

        await using (var scope = db.Scope(businessUnitId: bu, userId: user, operationalScope: TestData.Global(user, bu)))
        {
            var service = scope.ServiceProvider.GetRequiredService<ClienteService>();
            Assert.Equal([alfa], (await service.ListAsync(new ClienteListQuery(ProjetoId: p1), Ct)).Data.Select(c => c.Id));
            Assert.Equal([alfa], (await service.ListAsync(new ClienteListQuery(ContratoId: contrato), Ct)).Data.Select(c => c.Id));
            Assert.Empty((await service.ListAsync(new ClienteListQuery(ProjetoId: p2), Ct)).Data); // vínculo Encerrado: não é Ativo

            var detalhe = (await service.GetAsync(alfa, Ct)).Value;
            Assert.Equal([p1, p2, p1], detalhe.Vinculos.Select(v => v.ProjetoId)); // cronológica (Vigência Inicial)
            Assert.Equal(["ATIVO", "ENCERRADO", "ATIVO"], detalhe.Vinculos.Select(v => v.Status));
            Assert.Equal(("2026-01-01", "2026-06-30"), (detalhe.Vinculos[1].VigenciaInicial, detalhe.Vinculos[1].VigenciaFinal));
            Assert.Equal("CT-1", detalhe.Vinculos[2].NumeroContrato);
            var ciclo = Assert.Single(detalhe.Ciclos);
            Assert.Equal(("SN-1", "P2"), (ciclo.NumeroSerie, ciclo.CodigoProjeto));
            Assert.True(detalhe.CodigoTerceirosBloqueado); // com vínculo e ciclo (CLI-02)
            Assert.False((await service.GetAsync(beta, Ct)).Value.CodigoTerceirosBloqueado);
        }

        await using (var scope = db.Scope(businessUnitId: bu, userId: user, operationalScope: TestData.Restricted(user, bu, p1)))
        {
            var detalhe = (await scope.ServiceProvider.GetRequiredService<ClienteService>().GetAsync(alfa, Ct)).Value;
            Assert.Equal([p1, p1], detalhe.Vinculos.Select(v => v.ProjetoId)); // o vínculo com P1 e o com o contrato de P1
            Assert.Empty(detalhe.Ciclos); // o ciclo é de P2
        }
    }
}
