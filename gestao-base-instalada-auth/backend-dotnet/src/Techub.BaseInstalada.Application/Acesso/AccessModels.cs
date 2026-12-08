using System.Text.Json.Serialization;
using Techub.BaseInstalada.Application.Auth;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>
/// Vínculo do usuário com uma BU (UserBusinessUnitAssignment do Node). <see cref="BusinessUnitStatus"/> (situação da Empresa, B01) não vai ao
/// JSON: serve para a conferência "empresa disponível para o usuário" (EMP-03).
/// </summary>
public sealed record UserBusinessUnitDto(
    int BusinessUnitId,
    string BusinessUnitName,
    string BusinessUnitCode,
    long RoleId,
    string RoleName,
    [property: JsonIgnore] string? BusinessUnitStatus = null)
{
    /// <summary>Perfil mostrado na empresa em que o administrador global não tem vínculo (id 0: não é um perfil cadastrado).</summary>
    public const string GlobalAdminRoleName = "Administrador global";
}

/// <summary>Empresa (business_units não excluída) com a situação, para a lista de empresas disponíveis do administrador global.</summary>
public sealed record BusinessUnitRefDto(int Id, string Name, string Code, string Status);

/// <summary>Permissão efetiva de um módulo (EffectivePermission do Node).</summary>
public sealed record EffectivePermissionDto(
    string ModuleName,
    string? Description,
    bool CanCreate,
    bool CanRead,
    bool CanUpdate,
    bool CanDelete)
{
    public bool Allows(PermissionAction action) => action switch
    {
        PermissionAction.Create => CanCreate,
        PermissionAction.Read => CanRead,
        PermissionAction.Update => CanUpdate,
        PermissionAction.Delete => CanDelete,
        _ => false,
    };
}

/// <summary>Modo de acesso operacional na BU.</summary>
public static class AccessModes
{
    public const string GlobalBu = "GLOBAL_BU";
    public const string ProjectRestricted = "PROJECT_RESTRICTED";
}

/// <summary>
/// Escopo operacional do usuário na BU ativa (OperationalScope do Node): perfil, permissões e, no modo
/// <see cref="AccessModes.ProjectRestricted"/>, os projetos permitidos.
/// </summary>
public sealed record OperationalScope(
    int UserId,
    int BusinessUnitId,
    long RoleId,
    bool IsGlobalBuAccess,
    IReadOnlyList<int> AllowedProjectIds,
    IReadOnlyList<EffectivePermissionDto> Permissions,
    string AccessMode)
{
    public bool IsProjectRestricted => AccessMode == AccessModes.ProjectRestricted;

    /// <summary>Administrador global (AJ-USR-01): todas as permissões, sem vínculo.</summary>
    public bool IsGlobalAdmin { get; init; }

    /// <summary>Empresa Inativa ou Encerrada no contexto do administrador global: só consulta (EMP-03; Anexo A, item 1).</summary>
    public bool SomenteConsulta { get; init; }

    /// <summary>Situação da empresa (business_units.status).</summary>
    public string? BusinessUnitStatus { get; init; }

    /// <summary>Projeto ativo da sessão (CTX-03); nulo = "Todos os Projetos" (os da abrangência).</summary>
    public int? ActiveProjectId { get; init; }
}

/// <summary>Como a verificação "Projeto no contexto" (CTX-03) confere o Projeto de um registro.</summary>
public enum ProjetoContextoModo
{
    /// <summary>Telas que seguem o Projeto ativo (AJ-CTR-02, AJ-BI-02, AJ-API-02, AJ-CLI-01): com Projeto ativo, só ele; sem, a abrangência.</summary>
    ProjetoAtivo,

    /// <summary>Telas que seguem a abrangência e não o Projeto ativo (Projetos; integração com o OE — ABI-02 a ABI-06, ABI-09, ABI-10, ABI-16).</summary>
    Abrangencia,
}

/// <summary>Escopo operacional validado nesta requisição (preenchido pela autorização).</summary>
public interface ICurrentOperationalScope
{
    OperationalScope? Scope { get; }
}

/// <summary>
/// As três regras de escopo por projeto que os services do Node repetem (<c>scope.accessMode === 'PROJECT_RESTRICTED'</c>):
/// listagem vazia sem projeto permitido, filtro <c>whereIn(projeto_id, allowedProjectIds)</c> e 403 no registro de projeto
/// não permitido. Sem escopo (processo de sistema) ou GLOBAL_BU = sem restrição.
/// </summary>
public static class OperationalScopeExtensions
{
    /// <summary>Projetos permitidos para filtrar a consulta; nulo = sem restrição (GLOBAL_BU).</summary>
    public static IReadOnlyCollection<int>? ProjectRestriction(this ICurrentOperationalScope current) =>
        current.Scope is { IsProjectRestricted: true } scope ? scope.AllowedProjectIds : null;

    /// <summary>PROJECT_RESTRICTED sem nenhum projeto permitido: a listagem responde vazia sem consultar.</summary>
    public static bool HasNoProjectAccess(this ICurrentOperationalScope current) =>
        current.Scope is { IsProjectRestricted: true, AllowedProjectIds.Count: 0 };

    /// <summary>O projeto está ao alcance do usuário (GLOBAL_BU, ou na lista do PROJECT_RESTRICTED)?</summary>
    public static bool CanAccessProject(this ICurrentOperationalScope current, int projetoId) =>
        current.Scope is not { IsProjectRestricted: true } scope || scope.AllowedProjectIds.Contains(projetoId);

    /// <summary>
    /// Verificação "Projeto no contexto" (CTX-03, dona do componente): no modo <see cref="ProjetoContextoModo.ProjetoAtivo"/> e com Projeto ativo,
    /// só ele está no contexto; com "Todos os Projetos" (ou no modo <see cref="ProjetoContextoModo.Abrangencia"/>), os da abrangência. Sem escopo
    /// (processo de sistema) = sem restrição. Fora do contexto, quem chama responde 403 <c>projeto-fora-do-contexto</c> (<see cref="ProjetoContextoGuard"/>).
    /// </summary>
    public static bool ProjetoNoContexto(this ICurrentOperationalScope current, int projetoId, ProjetoContextoModo modo) =>
        current.Scope is not { } scope
        || (modo == ProjetoContextoModo.ProjetoAtivo && scope.ActiveProjectId is { } ativo
            ? ativo == projetoId
            : current.CanAccessProject(projetoId));

    /// <summary>Projeto ativo da sessão (CTX-03); nulo = "Todos os Projetos" (ou processo de sistema, sem escopo).</summary>
    public static int? ProjetoAtivo(this ICurrentOperationalScope current) => current.Scope?.ActiveProjectId;

    /// <summary>
    /// Projetos do contexto para filtrar as listas das telas que seguem o Projeto ativo (bloco B09 — AJ-CTR-02, AJ-BI-02, AJ-API-02, AJ-CLI-01): com
    /// Projeto ativo, só ele; com "Todos os Projetos", a abrangência (<see cref="ProjectRestriction"/>; nulo = sem restrição). É a lista da verificação
    /// <see cref="ProjetoNoContexto"/> no modo <see cref="ProjetoContextoModo.ProjetoAtivo"/>.
    /// </summary>
    public static IReadOnlyCollection<int>? ProjetosDoContexto(this ICurrentOperationalScope current) =>
        current.Scope?.ActiveProjectId is { } ativo ? [ativo] : current.ProjectRestriction();

    /// <summary>
    /// O usuário tem a ação no módulo (bloco B07: os vínculos no detalhe do Cliente aparecem só com <c>vinculos_clientes</c> consultar — CLI-03)?
    /// Sem escopo (processo de sistema) ou administrador global = sim.
    /// </summary>
    public static bool Pode(this ICurrentOperationalScope current, string module, PermissionAction action) =>
        current.Scope is not { } scope || scope.IsGlobalAdmin
        || scope.Permissions.FirstOrDefault(p => p.ModuleName == module)?.Allows(action) == true;
}

public sealed class OperationalScopeContext : ICurrentOperationalScope
{
    public OperationalScope? Scope { get; private set; }

    public void Set(OperationalScope scope) => Scope = scope;
}

/// <summary>Preferências de interface da conta (menu, tema e cor); sem registro gravado = padrão.</summary>
public sealed record InterfacePreferencesDto(
    [property: JsonPropertyName("menuLayout")] string MenuLayout,
    [property: JsonPropertyName("theme")] string Theme,
    [property: JsonPropertyName("menuColor")] string MenuColor)
{
    public static readonly string[] MenuLayouts = ["side", "top"];
    public static readonly string[] Themes = ["light", "dark", "system"];
    public static readonly string[] MenuColors = ["verde", "grafite", "azul", "petroleo"];

    public static InterfacePreferencesDto Default { get; } = new("side", "light", "verde");

    /// <summary>Linha do banco → preferências; valor desconhecido (ex.: cor removida) volta ao padrão (toPreferences do Node).</summary>
    public static InterfacePreferencesDto From(string? menuLayout, string? theme, string? menuColor) => new(
        menuLayout is not null && MenuLayouts.Contains(menuLayout) ? menuLayout : Default.MenuLayout,
        theme is not null && Themes.Contains(theme) ? theme : Default.Theme,
        menuColor is not null && MenuColors.Contains(menuColor) ? menuColor : Default.MenuColor);
}

/// <summary>Foto do perfil: só a versão (a imagem vem de GET /auth/me/photo).</summary>
public sealed record PhotoMetaDto([property: JsonPropertyName("version")] string Version);

/// <summary>Perfil escolhido na BU ativa.</summary>
public sealed record RoleRefDto(long Id, string Name);

/// <summary>
/// Contexto completo do usuário (UserDetailsContext do Node), resposta de GET /auth/me e da seleção de BU. Os nomes JSON
/// seguem exatamente o Node: colunas em snake_case e campos de contexto em camelCase.
/// </summary>
public sealed record UserDetailsDto(
    int Id,
    string Name,
    string Email,
    string Login,
    string AuthType,
    string Status,
    string? Department,
    string? Position,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    [property: JsonPropertyName("businessUnits")] IReadOnlyList<UserBusinessUnitDto> BusinessUnits,
    [property: JsonPropertyName("activeBusinessUnit")] UserBusinessUnitDto? ActiveBusinessUnit,
    [property: JsonPropertyName("activeBusinessUnitId")] int? ActiveBusinessUnitId,
    [property: JsonPropertyName("role")] RoleRefDto? Role,
    [property: JsonPropertyName("permissions")] IReadOnlyList<EffectivePermissionDto> Permissions,
    [property: JsonPropertyName("projects")] IReadOnlyList<object> Projects,
    [property: JsonPropertyName("accessMode")] string? AccessMode,
    [property: JsonPropertyName("allowedProjectIds")] IReadOnlyList<int> AllowedProjectIds,
    [property: JsonPropertyName("requiresBusinessUnitSelection")] bool RequiresBusinessUnitSelection,
    [property: JsonPropertyName("selectionMode")] string? SelectionMode,
    [property: JsonPropertyName("preferences")] InterfacePreferencesDto Preferences,
    [property: JsonPropertyName("photo")] PhotoMetaDto? Photo,
    [property: JsonPropertyName("isLocalAccount")] bool IsLocalAccount,
    [property: JsonPropertyName("mustChangePassword")] bool MustChangePassword,
    [property: JsonPropertyName("isGlobalAdmin")] bool IsGlobalAdmin = false)
{
    /// <summary>Só no GET /auth/me (o Node acrescenta ao contexto); omitido na seleção de BU.</summary>
    [JsonPropertyName("sessionInactivityMinutes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SessionInactivityMinutes { get; init; }

    /// <summary>
    /// Só no GET /auth/me: regras da janela "Alterar senha" — a política para conta local, <c>null</c> para conta de rede
    /// (o Node escreve <c>passwordPolicy: null</c>). Omitido na seleção de BU (não informado = valor padrão do struct).
    /// </summary>
    [JsonPropertyName("passwordPolicy")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Optional<PasswordPolicyDto?> PasswordPolicy { get; init; }

    /// <summary>Só no contexto da sessão (B04, CTX-03): o Projeto ativo; <c>null</c> = "Todos os Projetos". Omitido na consulta administrativa.</summary>
    [JsonPropertyName("activeProject")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Optional<ProjetoContextoDto?> ActiveProject { get; init; }

    /// <summary>Só no contexto da sessão (B04, CTX-02): empresa Inativa/Encerrada no contexto do administrador global — o cabeçalho mostra "Somente consulta".</summary>
    [JsonPropertyName("somenteConsulta")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Optional<bool> SomenteConsulta { get; init; }

    /// <summary>Só no contexto da sessão (B04, CTX-02): o aviso desta requisição (contexto retirado ou passagem para somente consulta), ou <c>null</c>.</summary>
    [JsonPropertyName("contextNotice")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Optional<ContextNoticeDto?> ContextNotice { get; init; }
}
