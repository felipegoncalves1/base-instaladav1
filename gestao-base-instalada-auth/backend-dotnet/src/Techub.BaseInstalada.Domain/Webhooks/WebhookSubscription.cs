// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Webhooks;

/// <summary>Tabela <c>webhook_subscriptions</c>.</summary>
public partial class WebhookSubscription : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string EventType { get; set; } = string.Empty;

    public string? StatusFilter { get; set; }

    public string? FilterJson { get; set; }

    public string TargetUrl { get; set; } = string.Empty;

    public string HttpMethod { get; set; } = "POST";

    public string? HeadersJson { get; set; }

    public string SecretEncrypted { get; set; } = string.Empty;

    public string SignatureAlgorithm { get; set; } = "HMAC-SHA256";

    public bool IsActive { get; set; } = true;

    public int TimeoutMs { get; set; } = 10000;

    public int MaxRetries { get; set; } = 5;

    public string? RetryStrategyJson { get; set; }

    public int? CreatedBy { get; set; }

    public int? UpdatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
