// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Cadastros;

/// <summary>Tabela <c>fabricantes</c>.</summary>
public partial class Fabricante : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    public string Nome { get; set; } = string.Empty;

    public string? CodigoTerceiros { get; set; }

    public string Status { get; set; } = "ATIVO";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
