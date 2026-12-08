// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Projetos;

/// <summary>Tabela <c>projetos</c>.</summary>
public partial class Projeto : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete, IVersioned
{
    public int BusinessUnitId { get; set; }

    public string CodigoProjeto { get; set; } = string.Empty;

    public string NomeProjeto { get; set; } = string.Empty;

    public string? Descricao { get; set; }

    public string? Segmento { get; set; }

    public DateTime? DataInicio { get; set; }

    public DateTime? DataFim { get; set; }

    public string Status { get; set; } = "ATIVO";

    /// <summary>Origem do Projeto (bloco B03, PRJ-01): INTERNO ou INTEGRACAO, definida pela aplicação.</summary>
    public string Origem { get; set; } = "INTERNO";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public int Version { get; set; } = 0;
}
