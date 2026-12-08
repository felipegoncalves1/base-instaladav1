using Techub.Core.Application.Results;

namespace Techub.Core.Application.Authorization;

/// <summary>Ação sobre um módulo: as colunas <c>can_read/can_create/can_update/can_delete</c> do perfil.</summary>
public enum PermissionAction
{
    Read,
    Create,
    Update,
    Delete,
}

/// <summary>Como a permissão é conferida.</summary>
public enum PermissionScope
{
    /// <summary>Com a Business Unit ativa (cabeçalho obrigatório, validado contra os vínculos do usuário).</summary>
    ActiveBusinessUnit,

    /// <summary>Rotas administrativas: a BU pode faltar para administradores globais (regra de cada aplicação).</summary>
    Administrative,

    /// <summary>Só o privilégio de administrador global, sem módulo e sem empresa ativa (manutenção das empresas, concessão do privilégio).</summary>
    GlobalAdministration,
}

/// <summary>Pedido de autorização: módulo (nulo = só a BU ativa), ação e escopo.</summary>
public sealed record PermissionRequest(string? Module, PermissionAction Action, PermissionScope Scope)
{
    public static PermissionRequest ActiveBusinessUnitOnly { get; } = new(null, PermissionAction.Read, PermissionScope.ActiveBusinessUnit);

    /// <summary>Só o privilégio de administrador global (<see cref="PermissionScope.GlobalAdministration"/>).</summary>
    public static PermissionRequest GlobalAdministratorOnly { get; } = new(null, PermissionAction.Read, PermissionScope.GlobalAdministration);

    /// <summary>"read", "create"...: o texto usado nas mensagens e na auditoria.</summary>
    public string ActionName => Action.ToString().ToLowerInvariant();
}

/// <summary>
/// Confere a permissão da requisição atual. Implementada por cada aplicação (tabelas de perfis e vínculos dela); a Api a
/// chama pelo atributo de autorização e escreve o <see cref="Error"/> devolvido no envelope de erro.
/// </summary>
public interface IPermissionService
{
    Task<Result> AuthorizeAsync(PermissionRequest request, CancellationToken cancellationToken = default);
}
