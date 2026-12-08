// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>user_saved_filters</c>.</summary>
public partial class UserSavedFilter : Entity<int>, IAudited
{
    public int UserId { get; set; }

    public string ScreenKey { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string NameKey { get; set; } = string.Empty;

    public string Query { get; set; } = string.Empty;

    public bool IsDefault { get; set; } = false;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
