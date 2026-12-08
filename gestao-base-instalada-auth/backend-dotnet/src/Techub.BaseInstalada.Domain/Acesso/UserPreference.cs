// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>user_preferences</c>.</summary>
public partial class UserPreference : IAudited
{
    public int UserId { get; set; }

    public string MenuLayout { get; set; } = "side";

    public string Theme { get; set; } = "light";

    public string MenuColor { get; set; } = "verde";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
