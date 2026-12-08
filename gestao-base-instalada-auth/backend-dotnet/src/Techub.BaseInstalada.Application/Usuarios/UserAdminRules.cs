using System.Globalization;
using System.Text.Json;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Usuarios;

/// <summary>Mensagens das regras puras da administração de acesso (<c>MESSAGES</c> do <c>UserAdminRules.ts</c> do Node, 30/11).</summary>
public static class UserAdminMessages
{
    public const string InvalidId = "ID inválido.";
    public const string UserNotFound = "Usuário não encontrado.";
    public const string RoleNotFound = "Perfil funcional não encontrado.";
    public const string StatusInvalid = "Status inválido. Use ATIVO, BLOQUEADO, INATIVO ou PENDENTE.";
    public const string AuthTypeInvalid = "Tipo de autenticação inválido. Use local ou ad.";
    public const string AccessModeInvalid = "Modo de acesso inválido. Use GLOBAL_BU ou PROJECT_RESTRICTED.";

    /// <summary>AJ-USR-02: a abrangência do vínculo é obrigatória.</summary>
    public const string AbrangenciaObrigatoria = "Escolha a abrangência: Todos os Projetos da empresa ou Projetos selecionados.";

    /// <summary>AJ-USR-02: "Projetos selecionados" sem nenhum Projeto.</summary>
    public const string AbrangenciaSemProjeto = "Selecione ao menos um Projeto ou escolha Todos os Projetos da empresa.";
    public const string MasterStatus = "A situação da conta master não pode ser alterada.";
    public const string SelfStatus = "Você não pode alterar a situação da sua própria conta.";
    public const string SelfAssignment =
        "Você não pode alterar o vínculo da sua própria conta: ela voltaria para PENDENTE e você perderia o acesso.";
    public const string MasterLoginImmutable = "O login da conta master não pode ser alterado.";
    public const string MasterLoginReserved = "O login \"master\" é reservado.";
    public const string AdImmutable = "Nome, e-mail e login de usuários AD vêm da rede e não podem ser alterados.";
    public const string EmailInUse = "E-mail já está em uso por outro usuário.";
    public const string LoginInUse = "Login já está em uso por outro usuário.";
    public const string EmailDeleted = "Este e-mail pertence a um usuário excluído e não pode ser reutilizado.";
    public const string LoginDeleted = "Este login pertence a um usuário excluído e não pode ser reutilizado.";
    public const string RoleNameInUse = "Já existe um perfil com este nome.";
    public const string RoleNameDeleted = "Este nome pertence a um perfil excluído e não pode ser reutilizado.";
    public const string RoleInvalid = "Perfil inválido.";
    public const string BusinessUnitRequired = "Business Unit é obrigatória.";
    public const string BusinessUnitInvalid = "Business Unit inválida.";
    public const string BusinessUnitNotFound = "Business Unit não encontrada ou inativa.";
    public const string RoleRequired = "Perfil é obrigatório.";
    public const string LinkInvalid = "Vínculo de Business Unit inválido.";
    public const string LinksNotArray = "businessUnits deve ser um array.";
    public const string DuplicateBusinessUnits = "Payload contém Business Units duplicadas.";
    public const string ProjectIdsInvalid = "Lista de projetos inválida.";
}

/// <summary>Nome do campo de cada erro dos vínculos (<c>AccessFieldNames</c> do Node).</summary>
public sealed record AccessFieldNames(string List, string BusinessUnit, string Role, string AccessMode, string Projects)
{
    /// <summary>PUT de acesso e aprovação completa: os nomes do corpo em camelCase (<c>ACCESS_FIELDS</c>).</summary>
    public static AccessFieldNames Access { get; } = new("businessUnits", "businessUnitId", "roleId", "accessMode", "projectIds");

    /// <summary>Cadastro pelo administrador: tudo no campo <c>businessUnits</c> (<c>CREATE_LINK_FIELDS</c>).</summary>
    public static AccessFieldNames CreateLinks { get; } = new("businessUnits", "businessUnits", "businessUnits", "businessUnits", "businessUnits");
}

/// <summary>Um item de vínculo como veio no corpo: objeto ou não, e os quatro campos (ausente = nulo; <c>null</c> do JSON = o elemento Null).</summary>
public sealed record BuAccessRaw(bool IsObject, JsonElement? BusinessUnitId, JsonElement? RoleId, JsonElement? AccessMode, JsonElement? ProjectIds)
{
    /// <summary>Item do PUT de acesso: <c>{ businessUnitId, roleId, accessMode, projectIds }</c>.</summary>
    public static BuAccessRaw FromAccessItem(JsonElement item) => item.ValueKind == JsonValueKind.Object
        ? new(true, NodeCompat.Property(item, "businessUnitId"), NodeCompat.Property(item, "roleId"), NodeCompat.Property(item, "accessMode"),
            NodeCompat.Property(item, "projectIds"))
        : new(false, null, null, null, null);

    /// <summary>
    /// Item do cadastro (<c>createUser</c>): <c>business_unit_id ?? businessUnitId</c>, <c>role_id ?? roleId</c>, <c>accessMode ?? access_mode</c> e
    /// <c>projectIds ?? project_ids</c>.
    /// </summary>
    public static BuAccessRaw FromCreateItem(JsonElement item) => item.ValueKind == JsonValueKind.Object
        ? new(true, Coalesce(NodeCompat.Property(item, "business_unit_id"), NodeCompat.Property(item, "businessUnitId")),
            Coalesce(NodeCompat.Property(item, "role_id"), NodeCompat.Property(item, "roleId")),
            Coalesce(NodeCompat.Property(item, "accessMode"), NodeCompat.Property(item, "access_mode")),
            Coalesce(NodeCompat.Property(item, "projectIds"), NodeCompat.Property(item, "project_ids")))
        : new(false, null, null, null, null);

    /// <summary><c>a ?? b</c> do JavaScript: ausente ou <c>null</c> = o segundo.</summary>
    private static JsonElement? Coalesce(JsonElement? first, JsonElement? second) =>
        first is null or { ValueKind: JsonValueKind.Null } ? second : first;
}

/// <summary>Vínculo normalizado (<c>NormalizedBuAccess</c>): ids numéricos, modo da lista (nulo = não informado no cadastro) e projetos sem repetição.</summary>
public sealed record NormalizedBuAccess(long BusinessUnitId, long RoleId, string? AccessMode, IReadOnlyList<long> ProjectIds);

/// <summary>Linha que ocupa o índice único (e-mail, login ou nome de perfil), inclusive excluída.</summary>
public sealed record UniqueKeyHolder(long Id, bool Deleted);

/// <summary>
/// Regras puras da administração de acesso (<c>UserAdminRules.ts</c> do Node, correções de 30/11 aos defeitos da etapa 8a): ids estritos,
/// login reservado <c>master</c>, situação e tipo de autenticação normalizados, paginação com padrão e teto, conflitos com registro excluído
/// e os vínculos com BU/projeto conferidos antes de gravar.
/// </summary>
public static class UserAdminRules
{
    public const string MasterLogin = "master";

    /// <summary>Maior inteiro exato do JavaScript (<c>Number.MAX_SAFE_INTEGER</c>).</summary>
    private const double MaxSafeInteger = 9007199254740991d;

    public static readonly string[] UserStatuses = [UserStatus.Pendente, UserStatus.Ativo, UserStatus.Bloqueado, UserStatus.Inativo];

    public static readonly string[] AuthTypes = [UserAuthType.Local, UserAuthType.ActiveDirectory];

    public static readonly string[] AccessModeValues = [AccessModes.GlobalBu, AccessModes.ProjectRestricted];

    /// <summary>Listas administrativas: até 100 por página (<c>USER_LIST_PAGINATION</c> / <c>AUDIT_LIST_PAGINATION</c>).</summary>
    public const int UserListLimit = 10;
    public const int AuditListLimit = 20;
    public const int MaxListLimit = 100;

    /// <summary>400 "ID inválido." (VALIDATION_ERROR, sem campo).</summary>
    public static Error InvalidId => Error.Validation(UserAdminMessages.InvalidId);

    /// <summary>
    /// <c>parseStrictId</c>: só inteiro positivo; número inteiro ou texto só com dígitos ASCII. "5abc", "1.5", "-1", "0", "", " 5", fração,
    /// <c>null</c>, lista ou fora do inteiro exato do JavaScript = nulo.
    /// </summary>
    public static long? ParseStrictId(JsonElement? value) => value switch
    {
        { ValueKind: JsonValueKind.Number } number when number.TryGetDouble(out var d) => Positive(d),
        { ValueKind: JsonValueKind.String } text => ParseStrictId(text.GetString()),
        _ => null,
    };

    /// <summary><c>parseStrictId</c> de um texto (rota ou query).</summary>
    public static long? ParseStrictId(string? value)
    {
        if (string.IsNullOrEmpty(value) || !value.All(char.IsAsciiDigit)) return null;
        return Positive(double.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture));
    }

    private static long? Positive(double n) => n > 0 && n <= MaxSafeInteger && Math.Floor(n) == n ? (long)n : null;

    /// <summary>Id já validado no intervalo das chaves <c>int</c> (acima, nunca casa com um registro).</summary>
    public static int? IntKey(long id) => id <= int.MaxValue ? (int)id : null;

    /// <summary><c>isMasterLogin</c>: o login reservado, aparado e sem diferenciar maiúsculas.</summary>
    public static bool IsMasterLogin(string? login) =>
        login is not null && NodeCompat.JsTrim(login).ToLowerInvariant() == MasterLogin;

    /// <summary><c>normalizeUserStatus</c>: texto em qualquer caixa (aparado) → membro do ENUM; outro valor ou tipo = nulo.</summary>
    public static string? NormalizeUserStatus(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.String } text ? NormalizeUserStatus(text.GetString()) : null;

    public static string? NormalizeUserStatus(string? value)
    {
        if (value is null) return null;
        var upper = NodeCompat.JsTrim(value).ToUpperInvariant();
        return UserStatuses.Contains(upper, StringComparer.Ordinal) ? upper : null;
    }

    /// <summary><c>normalizeAuthType</c>: "LOCAL" → "local", "AD" → "ad"; outro valor ou tipo = nulo.</summary>
    public static string? NormalizeAuthType(string? value)
    {
        if (value is null) return null;
        var lower = NodeCompat.JsTrim(value).ToLowerInvariant();
        return AuthTypes.Contains(lower, StringComparer.Ordinal) ? lower : null;
    }

    /// <summary>
    /// <c>assertStatusChangeAllowed</c>: mesma situação passa; a conta master só pode voltar a ATIVO; ninguém muda a situação da própria
    /// conta (400 no campo <c>status</c>).
    /// </summary>
    public static Error? StatusChangeError(User target, int? actorId, string newStatus)
    {
        if (NormalizeUserStatus(target.Status) == newStatus) return null;
        if (IsMasterLogin(target.Login)) return newStatus == UserStatus.Ativo ? null : Error.Validation(UserAdminMessages.MasterStatus, "status");
        return target.Id == actorId ? Error.Validation(UserAdminMessages.SelfStatus, "status") : null;
    }

    /// <summary>
    /// <c>resolvePagination</c>: página e limite pelo <c>parseStrictId</c>; inválido ou ≤ 0 = página 1 / limite padrão; limite com teto.
    /// </summary>
    public static (long Page, int Limit, double Offset) ResolvePagination(string? rawPage, string? rawLimit, int defaultLimit, int maxLimit = MaxListLimit)
    {
        var page = ParseStrictId(rawPage) ?? 1;
        var limit = (int)Math.Min(ParseStrictId(rawLimit) ?? defaultLimit, maxLimit);
        return (page, limit, (page - 1d) * limit);
    }

    /// <summary>
    /// <c>identityConflictError</c>: e-mail/login de um usuário não excluído = 400 no campo ("… já está em uso…"); de um excluído = 409 CONFLICT
    /// no campo ("… pertence a um usuário excluído…").
    /// </summary>
    public static Error? IdentityConflictError(string field, UniqueKeyHolder? row)
    {
        if (row is null) return null;
        var email = field == "email";
        return row.Deleted
            ? Error.Conflict(email ? UserAdminMessages.EmailDeleted : UserAdminMessages.LoginDeleted, field)
            : Error.Validation(email ? UserAdminMessages.EmailInUse : UserAdminMessages.LoginInUse, field);
    }

    /// <summary><c>roleNameConflictError</c>: nome de perfil em uso = 400 no campo <c>name</c>; de perfil excluído = 409 CONFLICT no campo.</summary>
    public static Error? RoleNameConflictError(UniqueKeyHolder? row) =>
        row is null ? null
        : row.Deleted ? Error.Conflict(UserAdminMessages.RoleNameDeleted, "name")
        : Error.Validation(UserAdminMessages.RoleNameInUse, "name");

    /// <summary><c>USER_UNIQUE_INDEXES</c>/<c>ROLE_UNIQUE_INDEXES</c>: índice único → campo e mensagem.</summary>
    private static readonly Dictionary<string, (string Field, string Message)> UniqueIndexes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["users_email_unique"] = ("email", UserAdminMessages.EmailInUse),
        ["users_login_unique"] = ("login", UserAdminMessages.LoginInUse),
        ["roles_name_unique"] = ("name", UserAdminMessages.RoleNameInUse),
    };

    /// <summary><c>duplicateEntryError</c>: corrida com o índice único (SQL Server 2601/2627) = 409 CONFLICT no campo do índice; outro índice = nulo.</summary>
    public static Error? DuplicateEntryError(string? indexName) =>
        indexName is not null && UniqueIndexes.TryGetValue(indexName, out var info) ? Error.Conflict(info.Message, info.Field) : null;

    /// <summary>
    /// <c>normalizeBuAccessConfigs</c>: lista obrigatória; cada item objeto; <c>businessUnitId</c> e <c>roleId</c> obrigatórios (ausente, <c>null</c>
    /// ou "") e estritos; <c>accessMode</c> exatamente GLOBAL_BU ou PROJECT_RESTRICTED (obrigatório no PUT de acesso; no cadastro só se vier);
    /// <c>projectIds</c> só no acesso restrito, lista de ids estritos sem repetição; nenhuma BU repetida. Primeiro erro = 400 no campo.
    /// </summary>
    public static Result<IReadOnlyList<NormalizedBuAccess>> NormalizeBuAccessConfigs(JsonElement raw, Func<JsonElement, BuAccessRaw> read,
        bool requireAccessMode, AccessFieldNames fields)
    {
        if (raw.ValueKind != JsonValueKind.Array) return Error.Validation(UserAdminMessages.LinksNotArray, fields.List);

        var result = new List<NormalizedBuAccess>();
        foreach (var element in raw.EnumerateArray())
        {
            var entry = read(element);
            if (!entry.IsObject) return Error.Validation(UserAdminMessages.LinkInvalid, fields.List);

            if (IsBlank(entry.BusinessUnitId)) return Error.Validation(UserAdminMessages.BusinessUnitRequired, fields.BusinessUnit);
            if (ParseStrictId(entry.BusinessUnitId) is not { } businessUnitId)
                return Error.Validation(UserAdminMessages.BusinessUnitInvalid, fields.BusinessUnit);

            if (IsBlank(entry.RoleId)) return Error.Validation(UserAdminMessages.RoleRequired, fields.Role);
            if (ParseStrictId(entry.RoleId) is not { } roleId) return Error.Validation(UserAdminMessages.RoleInvalid, fields.Role);

            string? accessMode = null;
            if (requireAccessMode && IsBlank(entry.AccessMode))
                return Error.Validation(UserAdminMessages.AbrangenciaObrigatoria, fields.AccessMode);
            if (requireAccessMode || !IsBlank(entry.AccessMode))
            {
                if (entry.AccessMode is not { ValueKind: JsonValueKind.String } mode || !AccessModeValues.Contains(mode.GetString(), StringComparer.Ordinal))
                    return Error.Validation(UserAdminMessages.AccessModeInvalid, fields.AccessMode);
                accessMode = mode.GetString();
            }

            var projectIds = new List<long>();
            if (accessMode == AccessModes.ProjectRestricted && !IsBlank(entry.ProjectIds))
            {
                if (entry.ProjectIds is not { ValueKind: JsonValueKind.Array } list) return Error.Validation(UserAdminMessages.ProjectIdsInvalid, fields.Projects);
                foreach (var item in list.EnumerateArray())
                {
                    if (ParseStrictId(item) is not { } projectId) return Error.Validation(UserAdminMessages.ProjectIdsInvalid, fields.Projects);
                    if (!projectIds.Contains(projectId)) projectIds.Add(projectId);
                }
            }
            result.Add(new NormalizedBuAccess(businessUnitId, roleId, accessMode, projectIds));
        }

        if (result.Select(c => c.BusinessUnitId).Distinct().Count() != result.Count)
            return Error.Validation(UserAdminMessages.DuplicateBusinessUnits, fields.List);
        return result;
    }

    /// <summary>Linhas de <c>user_project_access</c> de cada vínculo (<c>projectAccessRows</c>): GLOBAL_BU uma; PROJECT_RESTRICTED uma por projeto; sem modo nenhuma.</summary>
    public static IReadOnlyList<UserProjectAccess> ProjectAccessRows(int userId, IEnumerable<NormalizedBuAccess> configs)
    {
        var rows = new List<UserProjectAccess>();
        foreach (var config in configs)
        {
            var businessUnitId = (int)config.BusinessUnitId; // já conferida no banco (assertAccessTargets)
            if (config.AccessMode == AccessModes.GlobalBu)
                rows.Add(new UserProjectAccess
                {
                    UserId = userId, BusinessUnitId = businessUnitId, ProjetoId = null, AccessType = AccessModes.GlobalBu, Ativo = true,
                });
            else if (config.AccessMode == AccessModes.ProjectRestricted)
                rows.AddRange(config.ProjectIds.Select(projectId => new UserProjectAccess
                {
                    UserId = userId, BusinessUnitId = businessUnitId, ProjetoId = (int)projectId, AccessType = AccessModes.ProjectRestricted, Ativo = true,
                }));
        }
        return rows;
    }

    /// <summary><c>isBlank</c>: ausente, <c>null</c> ou texto vazio.</summary>
    private static bool IsBlank(JsonElement? value) =>
        value is null or { ValueKind: JsonValueKind.Null } || value is { ValueKind: JsonValueKind.String } text && text.GetString() == string.Empty;
}
