// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>user_table_preferences</c>.</summary>
public partial class UserTablePreference : IAudited
{
    public int UserId { get; set; }

    public string TableKey { get; set; } = string.Empty;

    public string HiddenColumns { get; set; } = string.Empty;

    public string Density { get; set; } = "comfortable";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
