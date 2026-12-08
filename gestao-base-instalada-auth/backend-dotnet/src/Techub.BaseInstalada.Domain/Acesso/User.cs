// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>users</c>.</summary>
public partial class User : Entity<int>, IAudited, ISoftDelete
{
    public string Name { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string Login { get; set; } = string.Empty;

    public string? PasswordHash { get; set; }

    public string? PasswordSalt { get; set; }

    public string AuthType { get; set; } = "local";

    public string Status { get; set; } = "PENDENTE";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public string? Position { get; set; }

    public string? Department { get; set; }

    public bool MustChangePassword { get; set; } = false;

    /// <summary>
    /// Privilégio de administrador global (AJ-USR-01): todas as permissões de todos os módulos, em qualquer empresa, sem vínculo. Só autoriza:
    /// as regras de negócio valem como para qualquer usuário.
    /// </summary>
    public bool IsGlobalAdmin { get; set; } = false;
}
