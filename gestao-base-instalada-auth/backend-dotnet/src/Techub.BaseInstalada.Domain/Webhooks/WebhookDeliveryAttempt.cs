// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Webhooks;

/// <summary>Tabela <c>webhook_delivery_attempts</c>.</summary>
public partial class WebhookDeliveryAttempt : Entity<int>
{
    public int DeliveryId { get; set; }

    public int AttemptNumber { get; set; }

    public string RequestUrl { get; set; } = string.Empty;

    public string? RequestHeadersMasked { get; set; }

    public int? ResponseStatus { get; set; }

    public string? ResponseHeadersMasked { get; set; }

    public string? ResponseBodyTruncated { get; set; }

    public int? DurationMs { get; set; }

    public int? RetryAfterMs { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime CreatedAt { get; set; }
}
