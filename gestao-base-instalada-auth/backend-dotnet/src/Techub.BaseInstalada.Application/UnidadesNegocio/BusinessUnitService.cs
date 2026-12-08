namespace Techub.BaseInstalada.Application.UnidadesNegocio;

/// <summary>Mensagens do BuController do Node.</summary>
public static class BusinessUnitMessages
{
    public const string Listadas = "Business Units carregadas.";
    public const string ListarErro = "Erro ao carregar Business Units.";
}

/// <summary>BU da tela de administração: <c>{ id, name, code }</c>.</summary>
public sealed record BusinessUnitDto(int Id, string Name, string Code);

/// <summary>
/// Empresa da rota pública <c>GET /api/auth/business-units</c> (aprovação por link): só <c>{ code, name }</c> das empresas Ativas (AJ-USR-02 — sem
/// CNPJ, Razão Social nem outro dado da empresa, nem o id interno). A aprovação por link envia o código (<c>business_unit_code</c>).
/// </summary>
public sealed record PublicBusinessUnitDto(string Code, string Name);

/// <summary>Consultas de <c>business_units</c> (o BuController do Node acessa o banco direto).</summary>
public interface IBusinessUnitRepository
{
    /// <summary>BUs não excluídas (por id).</summary>
    Task<IReadOnlyList<BusinessUnitDto>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Empresas Ativas não excluídas: código e nome (pelo nome).</summary>
    Task<IReadOnlyList<PublicBusinessUnitDto>> ListPublicAsync(CancellationToken cancellationToken = default);

    /// <summary>Id da empresa Ativa não excluída pelo código (a aprovação por link envia o código); nulo = nenhuma.</summary>
    Task<int?> FindActiveIdByCodeAsync(string code, CancellationToken cancellationToken = default);
}

/// <summary>
/// Business Units (BuController do Node e a rota pública inline do <c>routes/index.ts</c>). Desde o bloco B01, o cadastro e a manutenção
/// são das Empresas (<c>/api/v1/empresas</c>, só do administrador global — EMP-01 a EMP-04); aqui ficam a lista para a administração de
/// usuários (vincular usuário a empresa) e a rota pública da aprovação por link.
/// </summary>
public sealed class BusinessUnitService(IBusinessUnitRepository repository, Acesso.ICurrentSessionContext session)
{
    /// <summary>
    /// GET /api/business-units (lista das empresas para vincular usuários). CTX-02: quem não é administrador global só mantém o vínculo com a
    /// empresa ativa — a lista traz só ela.
    /// </summary>
    public async Task<IReadOnlyList<BusinessUnitDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        var all = await repository.ListAsync(cancellationToken);
        return session.UserId is not null && !session.IsGlobalAdmin ? all.Where(b => b.Id == session.BusinessUnitId).ToList() : all;
    }

    /// <summary>GET /api/auth/business-units (pública): só código e nome das empresas Ativas (AJ-USR-02).</summary>
    public Task<IReadOnlyList<PublicBusinessUnitDto>> ListPublicAsync(CancellationToken cancellationToken = default) =>
        repository.ListPublicAsync(cancellationToken);

    /// <summary>Empresa Ativa pelo código (aprovação por link); nulo = nenhuma.</summary>
    public Task<int?> FindActiveIdByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        repository.FindActiveIdByCodeAsync(code, cancellationToken);
}
