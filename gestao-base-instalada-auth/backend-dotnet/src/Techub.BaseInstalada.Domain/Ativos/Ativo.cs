// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Ativos;

/// <summary>Tabela <c>ativos</c>.</summary>
public partial class Ativo : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete, IVersioned
{
    public int BusinessUnitId { get; set; }

    public string? CodigoTerceiros { get; set; }

    public string Descricao { get; set; } = string.Empty;

    public string? NumeroSerie { get; set; }

    public string? NumeroSerieLogico { get; set; }

    public string? Patrimonio { get; set; }

    public int? FabricanteId { get; set; }

    public int? TecnologiaId { get; set; }

    public int? ModeloId { get; set; }

    public int? TipoAtivoId { get; set; }

    public string Status { get; set; } = "ATIVO";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public int? EscopoContratadoItemId { get; set; }

    public int? IntegrationImportId { get; set; }

    public string? OrigemIntegracao { get; set; }

    public int Version { get; set; } = 0;
}
