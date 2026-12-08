// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Clientes;

/// <summary>
/// Tabela <c>clientes</c>: cada registro é uma loja (Cliente (loja), bloco B06 — CLI-01). Os nomes técnicos de antes continuam: <c>endereco</c> é o
/// Endereço (logradouro) — o cliente anterior à CLI-01 tem ali o endereço numa linha só, que a CLI-07 completa.
/// </summary>
public partial class Cliente : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete, IVersioned
{
    public int BusinessUnitId { get; set; }

    public string RazaoSocial { get; set; } = string.Empty;

    public string? NomeFantasia { get; set; }

    public string Cnpj { get; set; } = string.Empty;

    /// <summary>Endereço (logradouro).</summary>
    public string Endereco { get; set; } = string.Empty;

    public string? Numero { get; set; }

    public string? Complemento { get; set; }

    public string? Bairro { get; set; }

    public string? Cidade { get; set; }

    public string? Uf { get; set; }

    public string? Cep { get; set; }

    public string? CodigoTerceiros { get; set; }

    /// <summary>
    /// O Código de Terceiros foi gravado pelas regras da CLI-01 (formato <c>CCCCCC/LL</c> e unicidade conferidos): só esses entram no índice único
    /// <c>ux_clientes_bu_codigo_terceiros</c>. O código anterior à CLI-01 fica fora até ser alterado (ou convertido pela CLI-07).
    /// </summary>
    public bool CodigoTerceirosConferido { get; set; }

    public string? Tipo { get; set; }

    public string? ResponsavelNome { get; set; }

    public string? ResponsavelEmail { get; set; }

    public string? ResponsavelTelefone { get; set; }

    public string Status { get; set; } = "ATIVO";

    /// <summary>Origem (CLI-08): Interno ou Integração, definida na inclusão e que não muda.</summary>
    public string Origem { get; set; } = "INTERNO";

    /// <summary>
    /// "Código da loja na planilha" [proposta] (bloco B08 — CLI-07): o <c>codigo_localidade</c> da Localidade convertida, somente leitura, para
    /// rastreabilidade.
    /// </summary>
    public string? CodigoLojaPlanilha { get; set; }

    /// <summary>A Localidade de origem do Cliente (loja) criado pela conversão (CLI-07): o identificador do registro de origem.</summary>
    public int? LocalidadeOrigemId { get; set; }

    /// <summary>Observação gravada pela conversão (CLI-07), somente leitura — "Convertido em lojas" no cliente pai inativado.</summary>
    public string? Observacao { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public int Version { get; set; } = 0;
}
