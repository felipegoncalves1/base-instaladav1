using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>
/// Verificação "Projeto no contexto" (CTX-03) com a resposta e a trilha: o registro de Projeto fora do contexto é recusado com 403
/// <c>projeto-fora-do-contexto</c> e a negação vai para a trilha (<c>acesso_negado_operacional</c>, como a autorização). As telas que seguem o
/// Projeto ativo usam <see cref="ProjetoContextoModo.ProjetoAtivo"/> (AJ-CTR-02, AJ-BI-02, AJ-API-02, AJ-CLI-01); as que seguem a abrangência,
/// <see cref="ProjetoContextoModo.Abrangencia"/> (Projetos, PRJ-05; integração com o OE).
/// </summary>
public sealed class ProjetoContextoGuard(ICurrentOperationalScope scope, IRequestContext request, AuditService audit)
{
    /// <summary>Nulo = no contexto; senão o 403 (já registrado na trilha). <paramref name="mensagem"/> troca a mensagem padrão.</summary>
    public async Task<Error?> VerificarAsync(int projetoId, ProjetoContextoModo modo, string entidade, string? mensagem = null,
        CancellationToken cancellationToken = default)
    {
        if (scope.ProjetoNoContexto(projetoId, modo)) return null;
        return await NegarAsync(projetoId, modo, entidade, mensagem, cancellationToken);
    }

    /// <summary>
    /// Modo <see cref="ProjetoContextoModo.ProjetoAtivo"/> para um registro que pode não ter Projeto (o ciclo Pendente sem Projeto, por exemplo):
    /// sem Projeto não há o que conferir (nulo).
    /// </summary>
    public Task<Error?> VerificarProjetoAtivoAsync(int? projetoId, string entidade, CancellationToken cancellationToken = default) =>
        projetoId is { } id ? VerificarAsync(id, ProjetoContextoModo.ProjetoAtivo, entidade, cancellationToken: cancellationToken) : Task.FromResult<Error?>(null);

    /// <summary>
    /// A recusa (403 <c>projeto-fora-do-contexto</c>) com a negação na trilha, para quem já sabe que o Projeto está fora do contexto — inclusive o
    /// Projeto que ainda não existe (<paramref name="projetoId"/> nulo; ex.: o Projeto novo da importação do escopo com Projeto ativo, AJ-API-02).
    /// </summary>
    public async Task<Error> NegarAsync(int? projetoId, ProjetoContextoModo modo, string entidade, string? mensagem = null,
        CancellationToken cancellationToken = default)
    {
        var message = mensagem ?? ContextoMessages.ProjetoForaDoContexto;
        await audit.LogAsync("acesso_negado_operacional", entidade, AuditResult.Error, projetoId, new AuditValues
        {
            ["endpoint"] = request.Path,
            ["method"] = request.Method,
            ["reason"] = message,
            ["code"] = ContextoMessages.ProjetoForaDoContextoCode,
            ["modo"] = modo == ProjetoContextoModo.ProjetoAtivo ? "projeto_ativo" : "abrangencia",
            ["projeto_ativo_id"] = scope.Scope?.ActiveProjectId,
        }, cancellationToken: cancellationToken);
        return new Error(ErrorType.Forbidden, message, ContextoMessages.ProjetoForaDoContextoCode);
    }
}
