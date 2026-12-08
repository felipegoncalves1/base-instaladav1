using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Data;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>Dados de cada teste com chaves únicas (o banco dedicado é compartilhado pela coleção).</summary>
public static class TestData
{
    private static int _sequence;

    /// <summary>Sufixo único curto (cabe nos códigos de 10 caracteres).</summary>
    public static string Unique() => $"{Interlocked.Increment(ref _sequence):D4}{Random.Shared.Next(100, 999)}";

    public static async Task<int> BusinessUnitAsync(this SqlServerTestDatabase db) => await db.WithDbAsync(async context =>
    {
        var key = Unique();
        var bu = new BusinessUnit { Name = $"Unidade {key}", Code = $"T{key}" };
        context.BusinessUnits.Add(bu);
        await context.SaveChangesAsync();
        return bu.Id;
    });

    public static async Task<int> UserAsync(this SqlServerTestDatabase db, string? login = null, string status = UserStatus.Ativo) =>
        await db.WithDbAsync(async context =>
        {
            var key = Unique();
            var user = new User
            {
                Name = $"Usuário {key}", Login = login ?? $"user.{key}", Email = $"user.{key}@techub.test", Status = status, AuthType = UserAuthType.Local,
            };
            context.Users.Add(user);
            await context.SaveChangesAsync();
            return user.Id;
        });

    public static async Task<int> AtivoAsync(this SqlServerTestDatabase db, int businessUnitId, string? numeroSerie = null) =>
        await db.WithDbAsync(async context =>
        {
            var ativo = new Ativo { BusinessUnitId = businessUnitId, Descricao = $"Ativo {Unique()}", NumeroSerie = numeroSerie };
            context.Ativos.Add(ativo);
            await context.SaveChangesAsync();
            return ativo.Id;
        });

    public static BaseInstaladaCiclo Ciclo(int businessUnitId, int ativoId, string? codigo = null, string situacao = CicloSituacao.Ativo) => new()
    {
        BusinessUnitId = businessUnitId,
        AtivoId = ativoId,
        CicloCodigo = codigo ?? $"T-{Guid.NewGuid():N}"[..20],
        Status = situacao == CicloSituacao.Ativo ? CicloStatus.Ativo : CicloStatus.Encerrado,
        Situacao = situacao,
        DataInicio = new DateTime(2026, 11, 30),
    };

    public static OperationalScope Restricted(int userId, int businessUnitId, params int[] projetos) =>
        new(userId, businessUnitId, 1, false, projetos, Permissoes, AccessModes.ProjectRestricted);

    public static OperationalScope Global(int userId, int businessUnitId) => new(userId, businessUnitId, 1, true, [], Permissoes, AccessModes.GlobalBu);

    /// <summary>Permissões do usuário dos escopos de teste: o módulo novo do bloco B07 (os Vínculos de Cliente aparecem no detalhe do Cliente).</summary>
    private static readonly IReadOnlyList<EffectivePermissionDto> Permissoes = [new("vinculos_clientes", null, true, true, true, true)];

    public static async Task<T> SaveAsync<T>(this BaseInstaladaDbContext context, T entity) where T : class
    {
        context.Add(entity);
        await context.SaveChangesAsync();
        return entity;
    }
}
