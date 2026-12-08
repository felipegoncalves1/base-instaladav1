// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>user_project_access</c>.</summary>
public partial class UserProjectAccess : Entity<int>, IAudited, ISoftDelete
{
    public int UserId { get; set; }

    public int BusinessUnitId { get; set; }

    public int? ProjetoId { get; set; }

    public string AccessType { get; set; } = string.Empty;

    public bool Ativo { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
