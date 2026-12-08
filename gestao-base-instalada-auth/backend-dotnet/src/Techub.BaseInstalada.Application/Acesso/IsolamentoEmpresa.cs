using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>
/// Leitura sem os filtros globais da empresa dona de um registro (CTX-06): só para saber se um identificador pedido pela rota é de outra empresa
/// e registrar a violação de isolamento — nunca devolve o registro.
/// </summary>
public interface IIsolamentoRepository
{
    /// <summary>Empresa do registro (<c>business_unit_id</c>) da entidade pelo id, em qualquer empresa e mesmo excluído; nulo = não existe.</summary>
    Task<int?> FindBusinessUnitIdAsync(Type entityType, int id, CancellationToken cancellationToken = default);
}

/// <summary>
/// Isolamento dos dados por empresa (CTX-06, dona do "filtro da empresa ativa e da conferência da empresa na gravação"): o filtro global
/// (<c>IBusinessUnitScoped</c>) faz o registro de outra empresa responder como inexistente (404) e o interceptor de gravação recusa gravar fora da
/// empresa ativa; aqui fica o registro da tentativa na trilha como violação de isolamento (CTX-05: usuário, empresa da sessão, recurso pedido e
/// resultado — retenção permanente, a trilha não tem expurgo).
/// </summary>
public sealed class IsolamentoEmpresaService(IIsolamentoRepository repository, ICurrentSessionContext session, IRequestContext request, IAuditTrail audit)
{
    /// <summary>
    /// Rota por identificador que respondeu 404: se o registro existe em outra empresa (e não na da sessão), registra a violação. Devolve se registrou.
    /// </summary>
    public async Task<bool> RegistrarSeDeOutraEmpresaAsync(Type entityType, string entity, int id, int status, CancellationToken cancellationToken = default)
    {
        var recordBusinessUnit = await repository.FindBusinessUnitIdAsync(entityType, id, cancellationToken);
        if (recordBusinessUnit is null || recordBusinessUnit == session.BusinessUnitId) return false;
        await RegistrarAsync(entity, id, status, "Registro de outra empresa pedido pelo identificador.", cancellationToken);
        return true;
    }

    /// <summary>Violação de isolamento com o recurso desta requisição (ex.: gravação recusada pelo interceptor da empresa).</summary>
    public Task RegistrarAsync(string entity, int? id, int status, string motivo, CancellationToken cancellationToken = default) =>
        audit.LogAsync(new AuditEntry(ContextoAuditActions.ViolacaoIsolamento, entity, AuditResult.Error)
        {
            ActorUserId = session.UserId,
            TargetUserId = session.UserId,
            BusinessUnitId = session.BusinessUnitId,
            RecordId = id,
            OldValues = new AuditValues
            {
                ["empresa_sessao"] = session.BusinessUnitId,
                ["recurso"] = $"{request.Method} {request.Path}",
                ["entidade"] = entity,
                ["registro"] = id,
                ["resultado"] = status,
                ["motivo"] = motivo,
            },
        }, cancellationToken);
}
