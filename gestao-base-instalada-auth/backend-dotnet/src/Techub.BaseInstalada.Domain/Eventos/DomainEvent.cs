// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Eventos;

/// <summary>Tabela <c>domain_events</c>.</summary>
public partial class DomainEvent : Entity<int>, IAudited
{
    public string EventId { get; set; } = string.Empty;

    public string EventType { get; set; } = string.Empty;

    public string SchemaVersion { get; set; } = "1.0";

    public string AggregateType { get; set; } = string.Empty;

    public int? AggregateId { get; set; }

    public int? BusinessUnitId { get; set; }

    public int? ClienteId { get; set; }

    public int? ProjetoId { get; set; }

    public int? ContratoId { get; set; }

    public int? AtivoId { get; set; }

    public int? CicloId { get; set; }

    public int? LocalidadeId { get; set; }

    public int? ActorUserId { get; set; }

    public string ActorType { get; set; } = "USER";

    public string Source { get; set; } = "WEB_APP";

    public string? CorrelationId { get; set; }

    public string? CausationId { get; set; }

    public string PayloadJson { get; set; } = string.Empty;

    public string MetadataJson { get; set; } = string.Empty;

    public DateTime OccurredAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? ProcessedAt { get; set; }

    public string Status { get; set; } = "RECORDED";

    public string? ErrorMessage { get; set; }
}
