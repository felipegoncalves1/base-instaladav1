// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Ciclos;

/// <summary>Tabela <c>ciclo_status_history</c>.</summary>
public partial class CicloStatusHistory : Entity<int>, IBusinessUnitScoped, IAudited
{
    public int CicloId { get; set; }

    public int BusinessUnitId { get; set; }

    public string? StatusAnterior { get; set; }

    public string StatusNovo { get; set; } = string.Empty;

    public string? Motivo { get; set; }

    public string? Justificativa { get; set; }

    public int? ChangedBy { get; set; }

    public DateTime ChangedAt { get; set; }

    public string? MetadataJson { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
