using Techub.BaseInstalada.Api.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Administração de usuários e acessos (UserController do Node): <c>/api/users...</c>, <c>/api/v1/admin/users/:userId/access</c> e
/// <c>/api/v1/admin/projects-by-bu/:buId</c>. Autorização legada <c>authorizePermission('usuarios', ...)</c> (sem cabeçalho de BU, só o
/// Administrador; com cabeçalho, o vínculo e a permissão do perfil — ADR-007/ADR-022). Ids da rota estritos (<c>parseStrictId</c> do Node de
/// 30/11): nas rotas <c>/api/users/:id</c> e <c>/projects-by-bu</c>, 400 "ID inválido."; no acesso, 404 "Usuário não encontrado.". Erros
/// inesperados com a mensagem e o status de cada rota (400 nas rotas <c>/api/users</c>, 500 nas <c>/admin</c>).
/// </summary>
[Route("api")]
[SemIsolamentoEmpresa("Usuários não pertencem a empresa (CTX-02); o vínculo com a empresa é conferido pela manutenção de usuários.")]
public sealed class UsersController(UsuarioService usuarios, UserAccessAdminService acessos, AdminGlobalService adminGlobal) : ApiControllerBase
{
    private const string Module = "usuarios";

    private IActionResult InvalidJson() => Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);

    private IActionResult BadRequestMessage(string message) => Failure(StatusCodes.Status400BadRequest, message, ApiErrorCodes.BadRequest);

    private IActionResult InvalidId() => Failure(UserAdminRules.InvalidId);

    /// <summary>GET /api/users?status&amp;query&amp;page&amp;limit — <c>{ data, total, page, limit }</c> (padrão 1 e 10, teto 100).</summary>
    [HttpGet("users")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.ListarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? query, [FromQuery] string? page,
        [FromQuery] string? limit, CancellationToken cancellationToken) =>
        FromResult(await usuarios.ListAsync(new UserListQuery(status, query, page, limit), cancellationToken), UsuarioMessages.Listados);

    /// <summary>POST /api/users — cadastro direto (ATIVO; conta local com senha provisória). 201 <c>{ userId, mustChangePassword }</c>.</summary>
    [HttpPost("users")]
    [RequirePermission(Module, PermissionAction.Create, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.CriarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var fields = new JsonBodyReader(body);
        var input = new CreateUserInput(fields.Text("name"), fields.Text("email"), fields.Text("login"), fields.Text("auth_type"),
            fields.StringOrEmpty("password"), fields.Text("position"), fields.Text("department"), fields.Raw("businessUnits"));
        if (fields.Invalid) return InvalidJson();
        if (string.IsNullOrEmpty(input.Name.Value) || string.IsNullOrEmpty(input.Email.Value) || string.IsNullOrEmpty(input.Login.Value)
            || string.IsNullOrEmpty(input.AuthType.Value))
            return BadRequestMessage(UsuarioMessages.CamposObrigatorios);
        return FromResult(await usuarios.CreateAsync(input, cancellationToken), UsuarioMessages.Criado, StatusCodes.Status201Created);
    }

    /// <summary>GET /api/users/:id — o contexto do usuário (o mesmo formato do /auth/me, sem os campos da sessão).</summary>
    [HttpGet("users/{id}")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.DetalhesErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        UserAdminRules.ParseStrictId(id) is { } userId
            ? FromResult(await usuarios.GetAsync(userId, cancellationToken), UsuarioMessages.Detalhes)
            : InvalidId();

    /// <summary>PATCH /api/users/:id — só os campos do perfil enviados (<c>name</c>, <c>email</c>, <c>login</c>, <c>department</c>, <c>position</c>).</summary>
    [HttpPatch("users/{id}")]
    [RequirePermission(Module, PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.PerfilErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateProfile(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        if (UserAdminRules.ParseStrictId(id) is not { } userId) return InvalidId();
        // pickProfileFields: corpo que não é objeto não traz campo nenhum.
        var fields = new JsonBodyReader(body is { ValueKind: JsonValueKind.Object } ? body : null);
        var input = new UpdateProfileInput(fields.Text("name"), fields.Text("email"), fields.Text("login"), fields.Text("department"),
            fields.Text("position"));
        if (fields.Invalid) return InvalidJson();
        return FromResult(await usuarios.UpdateProfileAsync(userId, input, cancellationToken), UsuarioMessages.PerfilAtualizado);
    }

    /// <summary>PATCH /api/users/:id/status — <c>{ status }</c> (vazio = 400 "Status é obrigatório."; fora da lista = 400 no campo).</summary>
    [HttpPatch("users/{id}/status")]
    [RequirePermission(Module, PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.StatusErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateStatus(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var status = NodeCompat.Property(body, "status");
        if (!NodeCompat.IsTruthy(status)) return BadRequestMessage(UsuarioMessages.StatusObrigatorio);
        if (UserAdminRules.ParseStrictId(id) is not { } userId) return InvalidId();
        return FromResult(await usuarios.UpdateStatusAsync(userId, status!.Value, cancellationToken), UsuarioMessages.StatusAtualizado);
    }

    /// <summary>POST /api/users/:id/business-units — <c>{ business_unit_id, role_id }</c> (ids estritos: inválido = 400 no campo).</summary>
    [HttpPost("users/{id}/business-units")]
    [RequirePermission(Module, PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.BusinessUnitErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> AssignBusinessUnit(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var businessUnitId = NodeCompat.Property(body, "business_unit_id");
        var roleId = NodeCompat.Property(body, "role_id");
        if (!NodeCompat.IsTruthy(businessUnitId) || !NodeCompat.IsTruthy(roleId))
            return BadRequestMessage(UsuarioMessages.BusinessUnitEPapelObrigatorios);
        if (UserAdminRules.ParseStrictId(id) is not { } userId) return InvalidId();
        if (UserAdminRules.ParseStrictId(businessUnitId) is not { } buId)
            return Failure(Error.Validation(UserAdminMessages.BusinessUnitInvalid, "business_unit_id"));
        if (UserAdminRules.ParseStrictId(roleId) is not { } role) return Failure(Error.Validation(UserAdminMessages.RoleInvalid, "role_id"));
        return FromResult(await usuarios.AssignBusinessUnitAsync(userId, buId, role, cancellationToken), UsuarioMessages.BusinessUnitAssociada);
    }

    /// <summary>DELETE /api/users/:id — exclusão lógica (nunca o <c>master</c> nem o próprio usuário).</summary>
    [HttpDelete("users/{id}")]
    [RequirePermission(Module, PermissionAction.Delete, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.ExcluirErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken) =>
        UserAdminRules.ParseStrictId(id) is { } userId
            ? FromResult(await usuarios.DeleteAsync(userId, cancellationToken), UsuarioMessages.Excluido)
            : InvalidId();

    /// <summary>
    /// PUT /api/users/:id/global-admin — <c>{ is_global_admin: true|false }</c>: concessão ou retirada do privilégio de administrador global
    /// (AJ-USR-01), só pelo administrador global; o último administrador global ativo não perde o privilégio.
    /// </summary>
    [HttpPut("users/{id}/global-admin")]
    [RequireGlobalAdmin]
    [ErrorFallback(AdminGlobalMessages.AlterarErro)]
    public async Task<IActionResult> SetGlobalAdmin(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        if (UserAdminRules.ParseStrictId(id) is not { } userId) return InvalidId();
        if (NodeCompat.Property(body, "is_global_admin") is not { ValueKind: JsonValueKind.True or JsonValueKind.False } value)
            return Failure(Error.Validation(AdminGlobalMessages.ValorObrigatorio, "is_global_admin"));
        var conceder = value.ValueKind == JsonValueKind.True;
        var result = await adminGlobal.DefinirAsync(userId, conceder, cancellationToken);
        return FromResult(result, conceder ? AdminGlobalMessages.Concedido : AdminGlobalMessages.Retirado);
    }

    /// <summary>
    /// GET /api/v1/admin-global/relatorio-administradores — usuários com o perfil Administrador em alguma empresa e sem o privilégio de
    /// administrador global (os que usavam a passagem sem empresa, AJ-USR-01), com as empresas e a situação; só do administrador global.
    /// </summary>
    [HttpGet("v1/admin-global/relatorio-administradores")]
    [RequireGlobalAdmin]
    [ErrorFallback(AdminGlobalMessages.RelatorioErro)]
    public async Task<IActionResult> RelatorioAdministradores(CancellationToken cancellationToken) =>
        Success(await adminGlobal.RelatorioAdministradoresAsync(cancellationToken), AdminGlobalMessages.RelatorioCarregado);

    /// <summary>GET /api/v1/admin/users/:userId/access (id inválido = 404 "Usuário não encontrado.").</summary>
    [HttpGet("v1/admin/users/{userId}/access")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.AcessoCarregarErro)]
    public async Task<IActionResult> GetAccess(string userId, CancellationToken cancellationToken) =>
        UserAdminRules.ParseStrictId(userId) is { } id
            ? FromResult(await acessos.GetAccessAsync(id, cancellationToken), UsuarioMessages.AcessoCarregado)
            : Failure(Error.NotFound(UsuarioMessages.NaoEncontrado));

    /// <summary>PUT /api/v1/admin/users/:userId/access — <c>{ businessUnits: [{ businessUnitId, roleId, accessMode, projectIds }] }</c>.</summary>
    [HttpPut("v1/admin/users/{userId}/access")]
    [RequirePermission(Module, PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.AcessoAtualizarErro)]
    public async Task<IActionResult> UpdateAccess(string userId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        if (NodeCompat.Property(body, "businessUnits") is not { ValueKind: JsonValueKind.Array } list)
            return BadRequestMessage(UsuarioMessages.BusinessUnitsNaoEArray);
        if (UserAdminRules.ParseStrictId(userId) is not { } id) return Failure(Error.NotFound(UsuarioMessages.NaoEncontrado));
        return FromResult(await acessos.UpdateAccessAsync(id, list, cancellationToken), UsuarioMessages.AcessoAtualizado);
    }

    /// <summary>GET /api/v1/admin/relatorios/vinculos-sem-abrangencia — AJ-USR-02 (permissão de consultar usuários; quem não é administrador global vê só a empresa ativa).</summary>
    [HttpGet("v1/admin/relatorios/vinculos-sem-abrangencia")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback("Não foi possível carregar o relatório dos vínculos sem abrangência.")]
    public async Task<IActionResult> RelatorioVinculosSemAbrangencia(CancellationToken cancellationToken) =>
        Success(await acessos.RelatorioVinculosSemAbrangenciaAsync(cancellationToken), "Relatório dos vínculos sem abrangência carregado.");

    /// <summary>GET /api/v1/admin/projects-by-bu/:buId?search — até 50 projetos ativos da BU (id inválido = 400 "ID inválido.").</summary>
    [HttpGet("v1/admin/projects-by-bu/{buId}")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(UsuarioMessages.ProjetosErro)]
    public async Task<IActionResult> ProjectsByBusinessUnit(string buId, [FromQuery] string? search, CancellationToken cancellationToken) =>
        UserAdminRules.ParseStrictId(buId) is { } id
            ? Success(await acessos.ProjectsByBusinessUnitAsync(id, search, cancellationToken), UsuarioMessages.ProjetosListados)
            : InvalidId();
}
