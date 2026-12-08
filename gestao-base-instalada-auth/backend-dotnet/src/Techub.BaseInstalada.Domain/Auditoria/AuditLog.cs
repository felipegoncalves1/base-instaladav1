// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Auditoria;

/// <summary>Tabela <c>audit_logs</c>.</summary>
public partial class AuditLog : Entity<int>
{
    public int? ActorUserId { get; set; }

    public int? BusinessUnitId { get; set; }

    public int? TargetUserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string Entity { get; set; } = string.Empty;

    public int? RecordId { get; set; }

    public string Result { get; set; } = string.Empty;

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public string? RequestId { get; set; }

    public string? CorrelationId { get; set; }

    public string? OldValues { get; set; }

    public string? NewValues { get; set; }

    public DateTime? CreatedAt { get; set; }
}
