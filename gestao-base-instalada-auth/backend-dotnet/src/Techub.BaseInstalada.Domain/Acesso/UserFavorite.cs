// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>user_favorites</c>.</summary>
public partial class UserFavorite : Entity<int>, IAudited, ISoftDelete
{
    public int UserId { get; set; }

    public string Type { get; set; } = "MENU";

    public string Key { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public string Route { get; set; } = string.Empty;

    public string? Icon { get; set; }

    public string? ModuleName { get; set; }

    public int SortOrder { get; set; } = 0;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
