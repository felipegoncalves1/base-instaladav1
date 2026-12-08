// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Integracoes;

/// <summary>Tabela <c>integration_logs</c>.</summary>
public partial class IntegrationLog : Entity<int>, IAudited
{
    public int? BusinessUnitId { get; set; }

    public string FlowType { get; set; } = string.Empty;

    public string? SourceSystem { get; set; }

    public string Endpoint { get; set; } = string.Empty;

    public string Method { get; set; } = string.Empty;

    public string? RequestId { get; set; }

    public string? CorrelationId { get; set; }

    public string? IdempotencyKey { get; set; }

    public int? HttpStatus { get; set; }

    public string Status { get; set; } = "OK";

    public string? RequestSummary { get; set; }

    public string? ResponseSummary { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? FinishedAt { get; set; }

    public int? DurationMs { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
