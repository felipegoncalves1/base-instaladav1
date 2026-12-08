// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>user_profile_photos</c>.</summary>
public partial class UserProfilePhoto : IAudited
{
    public int UserId { get; set; }

    public string MimeType { get; set; } = string.Empty;

    public byte[] Content { get; set; } = [];

    public int SizeBytes { get; set; }

    public string Version { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
