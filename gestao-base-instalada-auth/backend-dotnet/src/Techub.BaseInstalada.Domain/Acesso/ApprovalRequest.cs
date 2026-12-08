// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>approval_requests</c>.</summary>
public partial class ApprovalRequest : Entity<int>
{
    public int UserId { get; set; }

    public string Status { get; set; } = "PENDENTE";

    public DateTime? RequestedAt { get; set; }

    public int? ActionedBy { get; set; }

    public DateTime? ActionedAt { get; set; }

    public string? RejectionReason { get; set; }
}
