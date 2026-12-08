// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Tabela <c>refresh_tokens</c>.</summary>
public partial class RefreshToken : Entity<int>
{
    public int UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public DateTime? CreatedAt { get; set; }

    /// <summary>Sessão do servidor a que o token pertence (bloco B04, CTX-02); nula nos tokens anteriores ao B04 (a renovação cria a sessão).</summary>
    public int? SessionId { get; set; }
}
