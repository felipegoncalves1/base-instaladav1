// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Webhooks;

/// <summary>Tabela <c>webhook_deliveries</c>.</summary>
public partial class WebhookDelivery : Entity<int>, IBusinessUnitScoped, IAudited
{
    public int SubscriptionId { get; set; }

    public int BusinessUnitId { get; set; }

    public int DomainEventId { get; set; }

    public string EventId { get; set; } = string.Empty;

    public string EventType { get; set; } = string.Empty;

    public string PayloadJson { get; set; } = string.Empty;

    public string PayloadSchemaVersion { get; set; } = "1.0";

    public string Status { get; set; } = "PENDING";

    public int AttemptsCount { get; set; } = 0;

    public DateTime? NextRetryAt { get; set; }

    public string? LastError { get; set; }

    public string? CorrelationId { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public DateTime? DispatchedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
