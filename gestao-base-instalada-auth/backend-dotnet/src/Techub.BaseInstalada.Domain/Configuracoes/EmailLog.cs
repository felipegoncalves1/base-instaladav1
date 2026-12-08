// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Configuracoes;

/// <summary>Tabela <c>email_logs</c>.</summary>
public partial class EmailLog : Entity<int>
{
    public string Recipient { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string TemplateName { get; set; } = string.Empty;

    public string SentStatus { get; set; } = string.Empty;

    public string? ErrorMessage { get; set; }

    public DateTime? SentAt { get; set; }
}
