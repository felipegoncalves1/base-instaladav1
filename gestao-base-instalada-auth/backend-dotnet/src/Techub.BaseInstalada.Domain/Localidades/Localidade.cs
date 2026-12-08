// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Localidades;

/// <summary>Tabela <c>localidades</c>.</summary>
public partial class Localidade : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete, IVersioned
{
    public int BusinessUnitId { get; set; }

    public int ClienteId { get; set; }

    public string? CodigoLocalidade { get; set; }

    public string Nome { get; set; } = string.Empty;

    public string TipoLocalidade { get; set; } = "UNIDADE";

    public string? CnpjUnidade { get; set; }

    public string? Endereco { get; set; }

    public string? Numero { get; set; }

    public string? Complemento { get; set; }

    public string? Bairro { get; set; }

    public string? Cidade { get; set; }

    public string? Estado { get; set; }

    public string? Cep { get; set; }

    public string? ResponsavelNome { get; set; }

    public string? CodigoTerceiros { get; set; }

    public string? ResponsavelEmail { get; set; }

    public string? ResponsavelTelefone { get; set; }

    public string Status { get; set; } = "ATIVO";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public int Version { get; set; } = 0;
}
