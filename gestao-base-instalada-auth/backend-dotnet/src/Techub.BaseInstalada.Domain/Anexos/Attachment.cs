// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Anexos;

/// <summary>Tabela <c>attachments</c>.</summary>
public partial class Attachment : Entity<int>, IBusinessUnitScoped, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    public string EntityType { get; set; } = string.Empty;

    public int EntityId { get; set; }

    public string Category { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string OriginalFileName { get; set; } = string.Empty;

    public string MimeType { get; set; } = string.Empty;

    public int SizeBytes { get; set; }

    public string StoragePath { get; set; } = string.Empty;

    public string? FileUrl { get; set; }

    public string? Checksum { get; set; }

    public int UploadedBy { get; set; }

    public DateTime UploadedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
