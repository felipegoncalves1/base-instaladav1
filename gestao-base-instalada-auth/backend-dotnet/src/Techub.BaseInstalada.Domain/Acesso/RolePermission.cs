// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>role_permissions</c>.</summary>
public partial class RolePermission : Entity<int>, IAudited, ISoftDelete
{
    public long RoleId { get; set; }

    public int PermissionId { get; set; }

    public bool CanCreate { get; set; } = false;

    public bool CanRead { get; set; } = false;

    public bool CanUpdate { get; set; } = false;

    public bool CanDelete { get; set; } = false;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
