// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>user_business_units</c>.</summary>
public partial class UserBusinessUnit : Entity<int>, IAudited, ISoftDelete
{
    public int UserId { get; set; }

    public int BusinessUnitId { get; set; }

    public long RoleId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
