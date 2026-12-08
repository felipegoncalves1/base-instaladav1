using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>
/// As respostas ao OE (bloco B14 — ABI-04): eventos de domínio do agregado <c>solicitacao_oe</c>, entregues pelo mecanismo de webhooks (outbox,
/// assinatura e reenvio). Todo o <c>data</c> vai sem a máscara de dados sensíveis: é o contrato com o OE (o Nº e os códigos inteiros; o estado
/// operacional dos ciclos na estrutura da ABI-14).
/// </summary>
public static class SolicitacaoOeEventos
{
    public const string Confirmada = "conciliacao.confirmada";
    public const string Recusada = "conciliacao.recusada";
    public const string Reanalise = SolicitacaoOeRecebimentoService.EventoReanalise;
    public const string Regularizada = "conciliacao.regularizada";

    /// <summary>Bloco B15 (ABI-05): o pedido de correção ao OE.</summary>
    public const string CorrecaoSolicitada = "conciliacao.correcao_solicitada";
    public const string Agregado = "solicitacao_oe";

    /// <summary>Os tipos de resposta (o despachante atualiza a situação da entrega só destes).</summary>
    public static readonly IReadOnlyList<string> Todos = [Confirmada, Recusada, Reanalise, Regularizada, CorrecaoSolicitada];

    public static bool EhResposta(string? eventType) => eventType is not null && Todos.Contains(eventType);

    public static DomainEventRequest Pedido(string tipo, SolicitacaoOe s, JsonObject payload, int? actorUserId, string actorType = "USER",
        string source = "WEB_APP", string? correlationId = null) =>
        new(tipo, Agregado, s.Id)
        {
            BusinessUnitId = s.BusinessUnitId,
            ActorUserId = actorUserId,
            ActorType = actorType,
            Source = source,
            CorrelationId = correlationId,
            Payload = payload,
            SemMascara = [.. payload.Select(p => p.Key)],
        };

    /// <summary>O aviso de reanálise (o mesmo conteúdo do recebimento — ABI-01 — e da recusa — ABI-04).</summary>
    public static JsonObject ReanalisePayload(SolicitacaoOe s, int versao, string codigoTenant, string? motivo, string numeroRecusada, int? versaoRecusada,
        string tipoRecusada) => new()
    {
        ["operacao"] = "REANALISE",
        ["numeroSolicitacao"] = s.NumeroSolicitacao,
        ["versao"] = versao,
        ["tipoOperacao"] = s.TipoOperacao,
        ["codigoTenant"] = codigoTenant,
        ["situacao"] = SolicitacaoOeSituacao.EmReanalise,
        ["motivo"] = motivo,
        ["solicitacaoRecusada"] = new JsonObject
        {
            ["numeroSolicitacao"] = numeroRecusada,
            ["versaoDecidida"] = versaoRecusada,
            ["tipoOperacao"] = tipoRecusada,
        },
    };

    /// <summary>O usuário da decisão ou da regularização: <c>{ id, nome, login }</c>.</summary>
    public static JsonObject Usuario(int? id, string? nome, string? login) => new() { ["id"] = id, ["nome"] = nome, ["login"] = login };

    public static string Instante(DateTime valor, IClock clock) => NodeCompat.ToIsoUtc(valor, clock.UtcOffset);
}

/// <summary>
/// O acesso à análise e à decisão (bloco B14 — ABI-03/ABI-04): a solicitação da empresa ativa (404) no mesmo escopo da fila — a abrangência do
/// usuário, e não o Projeto ativo (exceção da CTX-03 [proposta]): o Projeto da solicitação e o do ciclo de cada item na abrangência; o Projeto que não
/// existe na aplicação só para quem vê todos os Projetos da empresa. Fora dela, 403 <c>projeto-fora-do-contexto</c> com a negação na trilha.
/// </summary>
public sealed class SolicitacaoOeAcesso(ISolicitacaoOeAnaliseRepository repository, ICurrentOperationalScope scope, ProjetoContextoGuard projetoContexto)
{
    public const string Entidade = "oe_solicitacoes";

    public async Task<Result<SolicitacaoOe>> CarregarAsync(int id, CancellationToken cancellationToken)
    {
        var s = await repository.GetAsync(id, cancellationToken);
        if (s is null) return Error.NotFound(SolicitacaoOeMessages.NaoEncontrada);
        if (!scope.HasNoProjectAccess() && await repository.NaAbrangenciaAsync(id, scope.ProjectRestriction(), cancellationToken)) return s;
        var projetoId = s.ProjetoCodigo is { } codigo ? (await repository.FindProjetoPorCodigoAsync(codigo, cancellationToken))?.Id : null;
        return await projetoContexto.NegarAsync(projetoId, ProjetoContextoModo.Abrangencia, Entidade, cancellationToken: cancellationToken);
    }

    /// <summary>Os ciclos envolvidos para a tela e para a resposta (o papel, o ciclo da aplicação e o ID do Ciclo no OE).</summary>
    public static IReadOnlyList<SolicitacaoOeCicloEnvolvidoDto> Ciclos(IEnumerable<SolicitacaoOeCicloEnvolvido> ciclos) =>
        ciclos.Select(c => new SolicitacaoOeCicloEnvolvidoDto(c.Papel, SolicitacaoOePapelCiclo.Label(c.Papel), c.Ciclo?.Ciclo.Id ?? c.IdInformado,
            c.Ciclo?.Ciclo.CicloCodigo, c.Ciclo?.Ciclo.Status, c.Ciclo is null ? null : Domain.Ciclos.CicloStatus.LabelOrSelf(c.Ciclo.Ciclo.Status),
            c.Item?.IdCicloOe, c.Ciclo is not null)).ToList();
}
