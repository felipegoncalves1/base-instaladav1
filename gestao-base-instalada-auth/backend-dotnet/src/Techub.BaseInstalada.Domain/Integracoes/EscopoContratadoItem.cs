// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Integracoes;

/// <summary>Tabela <c>escopo_contratado_itens</c>.</summary>
public partial class EscopoContratadoItem : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    public int IntegrationImportId { get; set; }

    public string? ExternalItemId { get; set; }

    public int? ClienteId { get; set; }

    public int? ProjetoId { get; set; }

    public int? ContratoId { get; set; }

    public int? LocalidadeId { get; set; }

    public int? FabricanteId { get; set; }

    public int? TecnologiaId { get; set; }

    public int? TipoAtivoId { get; set; }

    public int? ModeloAtivoId { get; set; }

    public string? PartNumber { get; set; }

    public string? CodigoTerceirosModelo { get; set; }

    public int QuantidadeContratada { get; set; } = 0;

    public int QuantidadeImplantada { get; set; } = 0;

    public int QuantidadePendente { get; set; } = 0;

    public string Status { get; set; } = "RECEBIDO";

    public string? Observacao { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
