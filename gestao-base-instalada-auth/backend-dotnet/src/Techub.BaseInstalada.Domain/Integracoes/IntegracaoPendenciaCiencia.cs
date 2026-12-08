using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Integracoes;

/// <summary>
/// Tabela <c>integracao_pendencias_ciencia</c> (bloco B15 — ABI-16): o registro de ciência de uma pendência de integração — a entrega de webhook com
/// falha, o evento de domínio com erro ou ignorado, ou a Solicitação do OE recusada no recebimento —, com a observação (obrigatória), o usuário, a data e a
/// hora. Uma ciência por item (índice único). A ciência não reenvia nem apaga nada: o item só sai da lista padrão.
/// </summary>
public class IntegracaoPendenciaCiencia : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    /// <summary><see cref="IntegracaoPendenciaOrigem"/>: a aba de onde vem o item.</summary>
    public string Origem { get; set; } = IntegracaoPendenciaOrigem.Entrega;

    /// <summary>O id do item na tabela de origem (<c>webhook_deliveries</c>, <c>domain_events</c> ou <c>integration_logs</c>).</summary>
    public int ReferenciaId { get; set; }

    public string Observacao { get; set; } = string.Empty;

    public int RegistradaPor { get; set; }

    public DateTime RegistradaEm { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>As abas das pendências de integração com registro de ciência (ABI-16; a aba das importações abre a importação para reparar).</summary>
public static class IntegracaoPendenciaOrigem
{
    /// <summary>Entregas de webhook em falha ou esgotadas (<c>webhook_deliveries</c>).</summary>
    public const string Entrega = "ENTREGA";

    /// <summary>Eventos de domínio com erro ou ignorados (<c>domain_events</c>).</summary>
    public const string Evento = "EVENTO";

    /// <summary>Solicitações do OE recusadas no recebimento (<c>integration_logs</c>, fluxo <c>OE_SOLICITACAO_CONCILIACAO</c>).</summary>
    public const string RecebimentoOe = "RECEBIMENTO_OE";

    public static readonly IReadOnlyList<string> Todas = [Entrega, Evento, RecebimentoOe];
}
