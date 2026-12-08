using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Usuarios;

/// <summary>Mensagens do UserController, UserService e UserAccessService do Node (copiadas como estão).</summary>
public static class UsuarioMessages
{
    public const string Listados = "Usuários listados com sucesso.";
    public const string Detalhes = "Detalhes do usuário carregados.";
    public const string Criado = "Usuário criado com sucesso por administração direta.";
    public const string PerfilAtualizado = "Perfil do usuário atualizado com sucesso.";
    public const string StatusAtualizado = "Status do usuário atualizado.";
    public const string BusinessUnitAssociada = "Associação de Business Unit efetuada com sucesso.";
    public const string Excluido = "Usuário excluído com sucesso.";
    public const string AcessoCarregado = "Acesso do usuário carregado.";
    public const string AcessoAtualizado = "Acesso do usuário atualizado com sucesso.";
    public const string ProjetosListados = "Projetos listados.";

    public const string ListarErro = "Erro ao listar usuários.";
    public const string DetalhesErro = "Erro ao carregar detalhes do usuário.";
    public const string CriarErro = "Erro ao criar usuário.";
    public const string PerfilErro = "Erro ao atualizar perfil do usuário.";
    public const string StatusErro = "Erro ao atualizar status.";
    public const string BusinessUnitErro = "Erro ao associar Business Unit.";
    public const string ExcluirErro = "Erro ao excluir usuário.";
    public const string AcessoCarregarErro = "Erro ao carregar acesso do usuário.";
    public const string AcessoAtualizarErro = "Erro ao atualizar acesso do usuário.";
    public const string ProjetosErro = "Erro ao listar projetos da BU.";

    public const string NaoEncontrado = UserAdminMessages.UserNotFound;
    public const string CamposObrigatorios = "Campos obrigatórios ausentes (nome, e-mail, login e tipo de autenticação).";
    public const string SenhaObrigatoria = "A senha é obrigatória para cadastro manual local.";
    public const string NomeObrigatorio = "Nome é obrigatório para usuários manuais.";
    public const string EmailObrigatorio = "E-mail é obrigatório para usuários manuais.";
    public const string LoginObrigatorio = "Login é obrigatório para usuários manuais.";
    public const string StatusObrigatorio = "Status é obrigatório.";
    public const string BusinessUnitEPapelObrigatorios = "Business Unit e Papel são obrigatórios.";
    public const string NaoPodeExcluir = "Este usuário não pode ser excluído.";
    public const string BusinessUnitsNaoEArray = UserAdminMessages.LinksNotArray;
}

/// <summary>Item de GET /api/users (as colunas do <c>select</c> do listUsers, na ordem).</summary>
public sealed record UserListItemDto(
    int Id,
    string Name,
    string Email,
    string Login,
    string AuthType,
    string Status,
    string? Department,
    string? Position,
    DateTime CreatedAt);

/// <summary>
/// Página de GET /api/users: <c>{ data, total, page, limit }</c> (o Node usa <c>limit</c>, não <c>pageSize</c>). <c>page</c>/<c>limit</c> são
/// os do <c>resolvePagination</c> (inválido ou ≤ 0 = 1 e 10; limite até 100).
/// </summary>
public sealed record UserListPageDto(
    IReadOnlyList<UserListItemDto> Data,
    int Total,
    long Page,
    int Limit);

/// <summary>Query de GET /api/users, como veio.</summary>
public sealed record UserListQuery(string? Status = null, string? Query = null, string? Page = null, string? Limit = null);

/// <summary>Resposta do POST /api/users: <c>{ userId, mustChangePassword }</c>.</summary>
public sealed record CreatedUserDto(
    [property: JsonPropertyName("userId")] int UserId,
    [property: JsonPropertyName("mustChangePassword")] bool MustChangePassword);

/// <summary>
/// Corpo do POST /api/users. Os textos distinguem "não enviado" (o <c>undefined</c>, que some da trilha) de <c>null</c>; <see cref="Password"/>
/// é o texto enviado (outro tipo = "", o <c>typeof === 'string'</c> do Node); <see cref="BusinessUnits"/> é o valor como veio (nulo = não enviado).
/// </summary>
public sealed record CreateUserInput(
    Optional<string?> Name,
    Optional<string?> Email,
    Optional<string?> Login,
    Optional<string?> AuthType,
    string Password,
    Optional<string?> Position,
    Optional<string?> Department,
    JsonElement? BusinessUnits);

/// <summary>
/// Corpo do PATCH /api/users/:id: só os campos do perfil presentes no corpo (<c>pickProfileFields</c> do Node de 30/11) — ausente não é exigido
/// nem apagado.
/// </summary>
public sealed record UpdateProfileInput(
    Optional<string?> Name,
    Optional<string?> Email,
    Optional<string?> Login,
    Optional<string?> Department,
    Optional<string?> Position);

/// <summary>Usuário no GET /access (só os campos do Node, na ordem).</summary>
public sealed record AccessUserDto(int Id, string Name, string Email, string Login, string Status, string AuthType);

/// <summary>Projeto no acesso restrito e no GET /projects-by-bu: <c>{ id, codigo_projeto, nome_projeto }</c>.</summary>
public sealed record ProjectInfoDto(int Id, string CodigoProjeto, string NomeProjeto);

/// <summary>Acesso do usuário numa BU (BuAccessInfo do Node).</summary>
public sealed record BuAccessDto(
    [property: JsonPropertyName("businessUnitId")] int BusinessUnitId,
    [property: JsonPropertyName("businessUnitName")] string BusinessUnitName,
    [property: JsonPropertyName("roleId")] long RoleId,
    [property: JsonPropertyName("roleName")] string RoleName,
    [property: JsonPropertyName("accessMode")] string? AccessMode,
    [property: JsonPropertyName("projectIds")] IReadOnlyList<int> ProjectIds,
    [property: JsonPropertyName("projects")] IReadOnlyList<ProjectInfoDto> Projects,
    [property: JsonPropertyName("permissionsSummary")] IReadOnlyList<EffectivePermissionDto> PermissionsSummary);

/// <summary>Perfil disponível: <c>{ id, name }</c>.</summary>
public sealed record RoleOptionDto(long Id, string Name);

/// <summary>BU disponível: <c>{ id, name, code }</c>.</summary>
public sealed record BusinessUnitOptionDto(int Id, string Name, string Code);

/// <summary>GET /api/v1/admin/users/:userId/access (UserAccessPayload do Node).</summary>
public sealed record UserAccessDto(
    [property: JsonPropertyName("user")] AccessUserDto User,
    [property: JsonPropertyName("businessUnits")] IReadOnlyList<BuAccessDto> BusinessUnits,
    [property: JsonPropertyName("availableRoles")] IReadOnlyList<RoleOptionDto> AvailableRoles,
    [property: JsonPropertyName("availableBusinessUnits")] IReadOnlyList<BusinessUnitOptionDto> AvailableBusinessUnits);

/// <summary>Vínculo ativo do usuário (BU e perfil não excluídos), como o <c>select</c> do getAccess.</summary>
public sealed record AccessAssignmentRow(int BusinessUnitId, string BusinessUnitName, long RoleId, string RoleName);

/// <summary>
/// Consultas e gravações da administração de usuários e acessos (UserService, UserAccessService e UserController do Node). Os filtros
/// de exclusão lógica valem salvo onde o método diz o contrário; projetos são procurados em qualquer BU (a BU vem do corpo/rota).
/// </summary>
public interface IUsuarioRepository
{
    /// <summary>Usuários não excluídos com os filtros já resolvidos; <paramref name="skip"/> nulo = só o total (página além do fim).</summary>
    Task<(int Total, IReadOnlyList<UserListItemDto> Data)> ListAsync(string? status, string? search, int? skip, int take,
        CancellationToken cancellationToken = default);

    /// <summary>Usuário não excluído, rastreado.</summary>
    Task<User?> FindForUpdateAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Linha que ocupa o e-mail ou o login (<paramref name="field"/> = "email"/"login") — inclusive de usuário excluído, porque os índices únicos
    /// valem para a tabela inteira —, fora <paramref name="exceptUserId"/> (<c>findIdentityConflict</c> do Node).
    /// </summary>
    Task<UniqueKeyHolder?> FindIdentityHolderAsync(string field, string value, int? exceptUserId, CancellationToken cancellationToken = default);

    /// <summary>BU não excluída.</summary>
    Task<BusinessUnit?> FindActiveBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Perfil não excluído.</summary>
    Task<bool> ActiveRoleExistsAsync(long roleId, CancellationToken cancellationToken = default);

    /// <summary>Projeto não excluído, em qualquer BU.</summary>
    Task<Projeto?> FindActiveProjetoAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>Vínculo não excluído do usuário com a BU, rastreado.</summary>
    Task<UserBusinessUnit?> FindActiveAssignmentAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Vínculos não excluídos do usuário (qualquer BU, mesmo excluída), rastreados, por id.</summary>
    Task<IReadOnlyList<UserBusinessUnit>> ListActiveAssignmentsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Vínculos ativos com BU e perfil não excluídos, pelo nome da BU (getAccess).</summary>
    Task<IReadOnlyList<AccessAssignmentRow>> ListAccessAssignmentsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Acesso GLOBAL_BU ativo (não excluído) do usuário na BU.</summary>
    Task<bool> HasGlobalAccessAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Quantas entradas PROJECT_RESTRICTED ativas (não excluídas) o usuário tem na BU.</summary>
    Task<int> CountRestrictedEntriesAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Projetos (não excluídos) do acesso PROJECT_RESTRICTED ativo do usuário na BU, pelo nome.</summary>
    Task<IReadOnlyList<ProjectInfoDto>> ListRestrictedProjectsAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Entradas de <c>user_project_access</c> ativas e não excluídas do usuário na BU, rastreadas.</summary>
    Task<IReadOnlyList<UserProjectAccess>> ListActiveProjectAccessAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Entradas de <c>user_project_access</c> não excluídas do usuário (qualquer BU, ativas ou não), rastreadas — a exclusão do usuário.</summary>
    Task<IReadOnlyList<UserProjectAccess>> ListUndeletedProjectAccessAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Perfis não excluídos pelo nome.</summary>
    Task<IReadOnlyList<RoleOptionDto>> ListRolesAsync(CancellationToken cancellationToken = default);

    /// <summary>BUs não excluídas pelo nome.</summary>
    Task<IReadOnlyList<BusinessUnitOptionDto>> ListBusinessUnitsAsync(CancellationToken cancellationToken = default);

    /// <summary>Até 50 projetos ATIVOS não excluídos da BU, pelo nome; <paramref name="search"/> (já aparado) no nome ou no código.</summary>
    Task<IReadOnlyList<ProjectInfoDto>> ListProjectsByBusinessUnitAsync(int businessUnitId, string? search,
        CancellationToken cancellationToken = default);

    /// <summary>Refresh tokens do usuário (rastreados), para encerrar as sessões.</summary>
    Task<IReadOnlyList<RefreshToken>> ListRefreshTokensAsync(int userId, CancellationToken cancellationToken = default);

    void AddUser(User user);

    void AddAssignment(UserBusinessUnit assignment);

    void AddProjectAccess(UserProjectAccess access);

    void RemoveRefreshTokens(IEnumerable<RefreshToken> tokens);

    /// <summary>Registro da trilha gravado junto com o caso de uso (o insert direto do Node — <see cref="Auditoria.DirectAuditLog"/>).</summary>
    void AddAuditLog(AuditLog row);

    /// <summary>Administradores globais ativos (situação ATIVO, não excluídos), fora <paramref name="exceptUserId"/> (AJ-USR-01).</summary>
    Task<int> CountActiveGlobalAdminsAsync(int? exceptUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Relatório dos Administradores (AJ-USR-01): usuários não excluídos, sem o privilégio de administrador global, com vínculo ativo de perfil
    /// "Administrador" (vínculo, empresa e perfil não excluídos), com as empresas desse perfil; pelo nome do usuário.
    /// </summary>
    Task<IReadOnlyList<AdministradorSemPrivilegioDto>> ListAdministradoresSemPrivilegioAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// AJ-USR-02: vínculos ativos (vínculo, usuário, empresa e perfil não excluídos) sem nenhuma linha ativa de acesso a Projeto — nem "Todos os
    /// Projetos da empresa" (GLOBAL_BU) nem Projeto selecionado; com <paramref name="businessUnitId"/>, só os da empresa.
    /// </summary>
    Task<IReadOnlyList<VinculoSemAbrangenciaDto>> ListVinculosSemAbrangenciaAsync(int? businessUnitId, CancellationToken cancellationToken = default);
}

/// <summary>Empresa no relatório dos Administradores.</summary>
public sealed record EmpresaRefDto(int Id, string Code, string Name);

/// <summary>Linha do relatório dos vínculos sem abrangência (AJ-USR-02): usuário, empresa e papel.</summary>
public sealed record VinculoSemAbrangenciaDto(int UserId, string UserName, string UserLogin, string UserStatus, int BusinessUnitId, string BusinessUnitCode,
    string BusinessUnitName, long RoleId, string RoleName);

/// <summary>Linha do relatório dos Administradores (AJ-USR-01): usuário, situação e as empresas em que tem o perfil Administrador.</summary>
public sealed record AdministradorSemPrivilegioDto(int UserId, string Name, string Login, string Email, string Status, IReadOnlyList<EmpresaRefDto> Empresas);

/// <summary>Resultado da concessão ou retirada do privilégio de administrador global.</summary>
public sealed record GlobalAdminDto(int UserId, bool IsGlobalAdmin);

/// <summary>Regras puras do cadastro de usuário (as da etapa 8a que continuam; as de 30/11 estão em <see cref="UserAdminRules"/>).</summary>
public static class UsuarioRules
{
    /// <summary>Valores do ENUM <c>users.status</c>.</summary>
    public static readonly string[] Statuses = [UserStatus.Pendente, UserStatus.Ativo, UserStatus.Bloqueado, UserStatus.Inativo];

    /// <summary>Valores do ENUM <c>users.auth_type</c>.</summary>
    public static readonly string[] AuthTypes = [UserAuthType.Local, UserAuthType.ActiveDirectory];

    /// <summary><c>sanitizeText</c> do UserService: <c>String(valor).trim()</c>; vazio, <c>null</c> ou ausente = nulo.</summary>
    public static string? SanitizeText(string? value)
    {
        if (value is null) return null;
        var normalized = NodeCompat.JsTrim(value);
        return normalized.Length > 0 ? normalized : null;
    }

    /// <summary>Texto do <c>Date.toISOString()</c> do horário local gravado.</summary>
    public static string Iso(DateTime local, TimeSpan utcOffset) => NodeCompat.ToIsoUtc(local, utcOffset);

    /// <summary>Número ou nulo como o JavaScript ecoa (−0 = 0; NaN = <c>null</c> no JSON).</summary>
    public static double? JsonNumber(double value) => double.IsNaN(value) ? null : value + 0.0;
}
