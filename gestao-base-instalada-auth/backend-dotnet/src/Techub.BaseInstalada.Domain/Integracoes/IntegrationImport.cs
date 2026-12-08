// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Integracoes;

/// <summary>Tabela <c>integration_imports</c>.</summary>
public partial class IntegrationImport : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    public string FlowType { get; set; } = string.Empty;

    public string SourceSystem { get; set; } = string.Empty;

    public string? ExternalId { get; set; }

    public string? CorrelationId { get; set; }

    public string? IdempotencyKey { get; set; }

    public string Status { get; set; } = "RECEBIDO";

    public string? Description { get; set; }

    public int TotalItems { get; set; } = 0;

    public int ProcessedItems { get; set; } = 0;

    public int FailedItems { get; set; } = 0;

    public int? RequestedBy { get; set; }

    public DateTime? ReceivedAt { get; set; }

    public DateTime? ProcessedAt { get; set; }

    public string? RawPayloadJson { get; set; }

    public string? ResultJson { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
