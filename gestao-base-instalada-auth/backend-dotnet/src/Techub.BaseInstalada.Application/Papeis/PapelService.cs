using System.Globalization;
using System.Text.Json;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Papeis;

/// <summary>Mensagens do RoleController do Node (sem acento onde o Node não tem).</summary>
public static class PapelMessages
{
    public const string Listados = "Perfis carregados.";
    public const string Criado = "Perfil funcional criado com sucesso.";
    public const string PermissoesListadas = "Permissoes do sistema carregadas.";
    public const string MatrizAtualizada = "Matriz de permissoes atualizada com sucesso.";
    public const string Excluido = "Perfil funcional excluído com sucesso.";
    public const string UsuariosListados = "Usuários do perfil carregados.";

    public const string ListarErro = "Erro ao carregar perfis.";
    public const string CriarErro = "Erro ao criar perfil.";
    public const string PermissoesErro = "Erro ao carregar permissoes.";
    public const string MatrizErro = "Erro ao atualizar permissoes.";
    public const string ExcluirErro = "Erro ao excluir perfil.";
    public const string UsuariosErro = "Erro ao carregar usuários do perfil.";

    public const string NomeObrigatorio = "Nome do perfil e obrigatorio.";
    public const string ListaNaoEArray = "Lista de permissoes deve ser um array.";
    public const string AdministradorPadrao = "O perfil Administrador padrão é blindado e não pode ser excluído.";
    public const string NaoEncontrado = UserAdminMessages.RoleNotFound;
    public const string Administrador = "O perfil Administrador é blindado e não pode ser excluído.";
    public const string ComUsuarios = "Não é possível excluir o perfil porque existem usuários associados a ele.";
}

/// <summary>Perfil: <c>{ id, name, description }</c>.</summary>
public sealed record RoleDto(long Id, string Name, string? Description);

/// <summary>Resposta do POST /api/roles: <c>{ id }</c> (<c>roles.id</c> é bigint).</summary>
public sealed record RoleCreatedDto(long Id);

/// <summary>
/// Linha da matriz de GET /api/permissions: as colunas do <c>select</c> (<c>p.id</c>, <c>p.module_name</c>, <c>p.description</c>, flags
/// do <c>role_permissions</c>) e, depois, o agrupamento do <c>PERMISSION_CATALOG</c> — a ordem das chaves do <c>{ ...permission, ...meta }</c>.
/// </summary>
public sealed record PermissionMatrixItemDto(
    int Id,
    string ModuleName,
    string? Description,
    bool CanCreate,
    bool CanRead,
    bool CanUpdate,
    bool CanDelete,
    string ParentKey,
    string ParentLabel,
    string DisplayName,
    int SortOrder);

/// <summary>
/// Linha do catálogo de GET /api/permissions sem <c>role_id</c> (Node de 30/11: sem junção): <c>{ id, module_name, description }</c>, o
/// agrupamento do <c>PERMISSION_CATALOG</c> e, por último, as marcações falsas — a ordem das chaves do <c>{ ...permission, ...meta, can_* }</c>
/// quando a linha não tem as colunas <c>can_*</c>.
/// </summary>
public sealed record PermissionCatalogItemDto(
    int Id,
    string ModuleName,
    string? Description,
    string ParentKey,
    string ParentLabel,
    string DisplayName,
    int SortOrder,
    bool CanCreate,
    bool CanRead,
    bool CanUpdate,
    bool CanDelete);

/// <summary>Linha do LEFT JOIN <c>permissions</c> × <c>role_permissions</c> (flags nulas = sem linha do perfil).</summary>
public sealed record PermissionMatrixRow(int Id, string ModuleName, string? Description, bool? CanCreate, bool? CanRead, bool? CanUpdate, bool? CanDelete);

/// <summary>Usuário vinculado ao perfil: <c>{ user_id, user_name, user_email, user_login, bu_id, bu_name, bu_code }</c>.</summary>
public sealed record RoleUserDto(int UserId, string UserName, string UserEmail, string UserLogin, int BuId, string BuName, string BuCode);

/// <summary>Uma permissão do corpo do PUT /api/roles/:id/permissions, já convertida.</summary>
public sealed record RolePermissionInput(int PermissionId, bool CanCreate, bool CanRead, bool CanUpdate, bool CanDelete);

/// <summary>Consultas e gravações de perfis e permissões (o RoleController do Node acessa o banco direto).</summary>
public interface IPapelRepository
{
    /// <summary>Perfis não excluídos (por id).</summary>
    Task<IReadOnlyList<RoleDto>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>O perfil — inclusive excluído — que já usa este nome (o índice único <c>roles_name_unique</c> vale para a tabela inteira).</summary>
    Task<UniqueKeyHolder?> FindByNameAsync(string name, CancellationToken cancellationToken = default);

    void Add(Role role);

    /// <summary>
    /// Permissões não excluídas pelo nome do módulo e pelo id: sem <paramref name="roleId"/>, só o catálogo (flags nulas, sem junção); com, o
    /// LEFT JOIN nas linhas não excluídas de <c>role_permissions</c> daquele perfil.
    /// </summary>
    Task<IReadOnlyList<PermissionMatrixRow>> ListMatrixAsync(long? roleId, CancellationToken cancellationToken = default);

    /// <summary>A permissão existe (mesmo excluída): a chave estrangeira de <c>role_permissions</c>.</summary>
    Task<bool> PermissionRowExistsAsync(int permissionId, CancellationToken cancellationToken = default);

    /// <summary>Marca para apagar (de verdade) todas as linhas de <c>role_permissions</c> do perfil, inclusive as excluídas logicamente.</summary>
    Task RemoveRolePermissionsAsync(long roleId, CancellationToken cancellationToken = default);

    void AddRolePermission(RolePermission rolePermission);

    /// <summary>Perfil não excluído, rastreado.</summary>
    Task<Role?> FindForUpdateAsync(long roleId, CancellationToken cancellationToken = default);

    /// <summary>Há vínculo não excluído com o perfil?</summary>
    Task<bool> HasAssignmentsAsync(long roleId, CancellationToken cancellationToken = default);

    /// <summary>Vínculos não excluídos de usuários não excluídos com o perfil (a BU pode estar excluída), pelo nome do usuário e pelo id do vínculo.</summary>
    Task<IReadOnlyList<RoleUserDto>> ListUsersAsync(long roleId, CancellationToken cancellationToken = default);
}

/// <summary>Agrupamento das permissões na tela (PERMISSION_CATALOG do RoleController do Node).</summary>
public static class PermissionCatalog
{
    public sealed record Meta(string ParentKey, string ParentLabel, string DisplayName, int SortOrder);

    private static readonly Dictionary<string, Meta> Known = new(StringComparer.Ordinal)
    {
        ["usuarios"] = new("administracao", "Administracao", "Usuarios", 10),
        // "business_units" saiu do catálogo no bloco B01 (EMP-04): a tela "Empresas" é só do administrador global.
        ["papeis_permissoes"] = new("administracao", "Administracao", "Papeis e Permissoes", 30),
        ["smtp"] = new("configuracoes", "Configuracoes", "SMTP", 40),
        ["seguranca"] = new("configuracoes", "Configuracoes", "Seguranca e Sessao", 50),
        ["configuracoes_ldap"] = new("configuracoes", "Configuracoes", "Autenticacao LDAP/AD", 60),
        ["auditoria"] = new("governanca", "Governanca", "Auditoria", 70),
    };

    /// <summary>Módulo do catálogo, ou "Outros" com o próprio nome do módulo e ordem 999.</summary>
    public static Meta For(string moduleName) =>
        Known.TryGetValue(moduleName, out var meta) ? meta : new Meta("outros", "Outros", moduleName, 999);

    /// <summary>
    /// <c>sort((a, b) =&gt; a.sort_order - b.sort_order || a.display_name.localeCompare(b.display_name))</c>: ordem estável, nome pela
    /// comparação cultural (o <c>localeCompare</c> do ICU do Node).
    /// </summary>
    public static IReadOnlyList<PermissionMatrixItemDto> Sort(IEnumerable<PermissionMatrixItemDto> items) =>
        Sort(items, i => i.SortOrder, i => i.DisplayName);

    /// <summary>A mesma ordenação para qualquer linha (catálogo sem perfil ou matriz do perfil).</summary>
    public static IReadOnlyList<T> Sort<T>(IEnumerable<T> items, Func<T, int> sortOrder, Func<T, string> displayName) =>
        items.OrderBy(sortOrder).ThenBy(displayName, StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.None)).ToList();
}

/// <summary>
/// Perfis e permissões (RoleController do Node): lista, cadastro, matriz de permissões (agrupada pelo catálogo), troca da matriz do
/// perfil (apaga e grava numa transação), exclusão lógica (o Administrador é protegido) e usuários do perfil.
/// </summary>
public sealed class PapelService(IPapelRepository repository, IUnitOfWork unitOfWork, AuditService audit, IClock clock)
{
    private static Error BadRequest(string message) => new(ErrorType.Validation, message, "BAD_REQUEST");

    /// <summary>404 "Perfil funcional não encontrado." com o código NOT_FOUND (<c>sendError(..., 404, 'NOT_FOUND')</c> do Node de 30/11).</summary>
    public static Error RoleNotFound => Error.NotFound(PapelMessages.NaoEncontrado);

    /// <summary>GET /api/roles.</summary>
    public Task<IReadOnlyList<RoleDto>> ListAsync(CancellationToken cancellationToken = default) => repository.ListAsync(cancellationToken);

    /// <summary>
    /// POST /api/roles: <c>name</c> obrigatório (gravado como veio, sem aparar). Nome em uso = 400 no campo <c>name</c>; de perfil excluído = 409
    /// CONFLICT no campo (Node de 30/11; o índice <c>roles_name_unique</c> vale para a tabela inteira); corrida com o índice = 409 no campo.
    /// Trilha <c>alteracao_papel_permissao</c> (pelo <c>AuditService.log</c>).
    /// </summary>
    public async Task<Result<RoleCreatedDto>> CreateAsync(string? name, Optional<string?> description, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(name)) return BadRequest(PapelMessages.NomeObrigatorio);
        if (UserAdminRules.RoleNameConflictError(await repository.FindByNameAsync(name, cancellationToken)) is { } conflict) return conflict;

        var role = new Role { Name = name, Description = description.Value };
        repository.Add(role);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException ex) when (UserAdminRules.DuplicateEntryError(ex.IndexName) is { } duplicate)
        {
            return duplicate;
        }

        var values = new AuditValues { ["name"] = name };
        if (description.HasValue) values["description"] = description.Value;
        await audit.SuccessAsync("alteracao_papel_permissao", "roles", ToRecordId(role.Id), newValues: values, cancellationToken: cancellationToken);
        return new RoleCreatedDto(role.Id);
    }

    /// <summary>
    /// GET /api/permissions: sem <c>role_id</c> (ou ""), o catálogo — uma linha por módulo, marcações falsas; com <c>role_id</c> estrito, a matriz
    /// daquele perfil (LEFT JOIN nas linhas não excluídas); <c>role_id</c> inválido = 400 no campo (Node de 30/11). Agrupado e ordenado pelo
    /// catálogo.
    /// </summary>
    public async Task<Result<IReadOnlyList<object>>> ListPermissionsAsync(string? roleIdRaw, CancellationToken cancellationToken = default)
    {
        long? roleId = null;
        if (!string.IsNullOrEmpty(roleIdRaw))
        {
            roleId = UserAdminRules.ParseStrictId(roleIdRaw);
            if (roleId is null) return Error.Validation(UserAdminMessages.RoleInvalid, "role_id");
        }

        var rows = await repository.ListMatrixAsync(roleId, cancellationToken);
        if (roleId is null)
            return PermissionCatalog.Sort(rows.Select(r =>
            {
                var meta = PermissionCatalog.For(r.ModuleName);
                return new PermissionCatalogItemDto(r.Id, r.ModuleName, r.Description, meta.ParentKey, meta.ParentLabel, meta.DisplayName,
                    meta.SortOrder, false, false, false, false);
            }), i => i.SortOrder, i => i.DisplayName).Cast<object>().ToList();
        return PermissionCatalog.Sort(rows.Select(r =>
        {
            var meta = PermissionCatalog.For(r.ModuleName);
            return new PermissionMatrixItemDto(r.Id, r.ModuleName, r.Description, r.CanCreate == true, r.CanRead == true, r.CanUpdate == true,
                r.CanDelete == true, meta.ParentKey, meta.ParentLabel, meta.DisplayName, meta.SortOrder);
        })).Cast<object>().ToList();
    }

    /// <summary>
    /// PUT /api/roles/:id/permissions (id já estrito e corpo já conferido como lista pelo controller): perfil inexistente ou excluído = 404
    /// NOT_FOUND, sem apagar nada (Node de 30/11); apaga as linhas do perfil e grava as do corpo numa transação. Item que não é objeto,
    /// <c>permission_id</c> inválido ou inexistente e permissão repetida = o erro do banco do Node (400 com a mensagem da rota), com nada gravado.
    /// Trilha <c>alteracao_papel_permissao</c> com a lista como veio.
    /// </summary>
    public async Task<Result> UpdatePermissionsAsync(long roleId, JsonElement list, CancellationToken cancellationToken = default)
    {
        var role = await repository.FindForUpdateAsync(roleId, cancellationToken);
        if (role is null) return RoleNotFound;

        var items = new List<RolePermissionInput>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || PermissionId(NodeCompat.Property(item, "permission_id")) is not { } permissionId)
                return Error.Validation(PapelMessages.MatrizErro);
            items.Add(new RolePermissionInput(permissionId,
                NodeCompat.IsTruthy(NodeCompat.Property(item, "can_create")), NodeCompat.IsTruthy(NodeCompat.Property(item, "can_read")),
                NodeCompat.IsTruthy(NodeCompat.Property(item, "can_update")), NodeCompat.IsTruthy(NodeCompat.Property(item, "can_delete"))));
        }
        if (items.Select(i => i.PermissionId).Distinct().Count() != items.Count) return Error.Validation(PapelMessages.MatrizErro);
        foreach (var item in items)
            if (!await repository.PermissionRowExistsAsync(item.PermissionId, cancellationToken)) return Error.Validation(PapelMessages.MatrizErro);

        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await repository.RemoveRolePermissionsAsync(role.Id, ct);
            await unitOfWork.SaveChangesAsync(ct); // antes das inclusões: o índice único (perfil, permissão) das linhas ativas
            foreach (var item in items)
                repository.AddRolePermission(new RolePermission
                {
                    RoleId = role.Id, PermissionId = item.PermissionId,
                    CanCreate = item.CanCreate, CanRead = item.CanRead, CanUpdate = item.CanUpdate, CanDelete = item.CanDelete,
                });
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (saved.IsFailure) return saved;

        await audit.SuccessAsync("alteracao_papel_permissao", "role_permissions", ToRecordId(role.Id),
            newValues: new AuditValues { ["permissionsList"] = list }, cancellationToken: cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// DELETE /api/roles/:id (id já estrito): o perfil 1 e qualquer "administrador" (sem caixa) são protegidos (400 BAD_REQUEST); perfil
    /// inexistente = 404 NOT_FOUND (Node de 30/11); perfil com vínculo ativo não sai; senão exclusão lógica.
    /// </summary>
    public async Task<Result> DeleteAsync(long roleId, CancellationToken cancellationToken = default)
    {
        if (roleId == 1) return BadRequest(PapelMessages.AdministradorPadrao);
        var role = await repository.FindForUpdateAsync(roleId, cancellationToken);
        if (role is null) return RoleNotFound;
        if (role.Name.ToLowerInvariant() == "administrador") return BadRequest(PapelMessages.Administrador);
        if (await repository.HasAssignmentsAsync(role.Id, cancellationToken)) return BadRequest(PapelMessages.ComUsuarios);

        role.DeletedAt = clock.Now;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.SuccessAsync("exclusao_papel_permissao", "roles", ToRecordId(role.Id),
            new AuditValues { ["id"] = roleId, ["name"] = role.Name }, cancellationToken: cancellationToken);
        return Result.Success();
    }

    /// <summary>GET /api/roles/:id/users (id já estrito; o perfil não é conferido, como no Node).</summary>
    public Task<IReadOnlyList<RoleUserDto>> ListUsersAsync(long roleId, CancellationToken cancellationToken = default) =>
        repository.ListUsersAsync(roleId, cancellationToken);

    /// <summary><c>permission_id</c> que o MySQL aceita no INSERT: número inteiro ou texto com um inteiro; o resto (null, ausente, fração...) = nulo.</summary>
    private static int? PermissionId(JsonElement? value) => value switch
    {
        { ValueKind: JsonValueKind.Number } n when n.TryGetInt32(out var number) => number,
        { ValueKind: JsonValueKind.Number } n when n.TryGetDouble(out var d) && Math.Floor(d) == d && d is >= int.MinValue and <= int.MaxValue => (int)d,
        { ValueKind: JsonValueKind.String } s => NodeCompat.ToNumber(s.GetString()),
        _ => null,
    };

    /// <summary><c>audit_logs.record_id</c> é int: perfil fora do intervalo (não acontece na prática) fica sem registro.</summary>
    private static int? ToRecordId(long id) => id is >= int.MinValue and <= int.MaxValue ? (int)id : null;
}
