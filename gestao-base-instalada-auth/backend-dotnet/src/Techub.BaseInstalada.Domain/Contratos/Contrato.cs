// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Contratos;

/// <summary>Tabela <c>contratos</c>.</summary>
public partial class Contrato : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete, IVersioned
{
    public int BusinessUnitId { get; set; }

    public int ProjetoId { get; set; }

    public string NumeroContrato { get; set; } = string.Empty;

    public string Tipo { get; set; } = "CONTRATO";

    /// <summary>Contrato pai do Aditivo (bloco B11, ABI-13): obrigatório no Aditivo (o antigo pode estar sem); vazio no Contrato.</summary>
    public int? ContratoPaiId { get; set; }

    public string? Descricao { get; set; }

    public DateTime? DataInicio { get; set; }

    public DateTime? DataFim { get; set; }

    public string Status { get; set; } = "ATIVO";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public int Version { get; set; } = 0;
}
