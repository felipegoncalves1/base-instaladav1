using System.Text.Json.Serialization;

namespace Techub.BaseInstalada.Application.Danfe;

/// <summary>Campos da NF-e lidos do XML (<c>NfeParsedData</c> do DanfeService do Node; chaves e ordem do JSON iguais).</summary>
public sealed record NfeParsedData(
    string? ChaveAcesso,
    string? Numero,
    string? Serie,
    string? DataEmissao,
    string? DataEmissaoFormatted,
    string? NaturezaOperacao,
    NfeEmitente Emitente,
    NfeDestinatario Destinatario,
    IReadOnlyList<NfeItem> Itens,
    NfeTotais Totais,
    string? Protocolo,
    string? DataAutorizacao,
    string? DataAutorizacaoFormatted,
    [property: JsonPropertyName("xMotivo")] string? XMotivo);

public sealed record NfeEmitente(
    string? Cnpj,
    string? Nome,
    string? Fantasia,
    string? Ie,
    string? Logradouro,
    string? Numero,
    string? Bairro,
    string? Municipio,
    string? Uf,
    string? Cep,
    string? Fone);

public sealed record NfeDestinatario(
    string? CnpjCpf,
    string? Nome,
    string? Ie,
    string? Logradouro,
    string? Numero,
    string? Bairro,
    string? Municipio,
    string? Uf,
    string? Cep);

/// <summary>Item da NF-e: textos ("" quando ausente) e valores no formato pt-BR com 2 casas ("1.234,50").</summary>
public sealed record NfeItem(
    string Numero,
    string Codigo,
    string Descricao,
    string Ncm,
    string Cfop,
    string Unidade,
    string Quantidade,
    string ValorUnitario,
    string ValorTotal);

/// <summary>Totais (ICMSTot) no formato pt-BR com 2 casas ("0,00" quando ausente ou inválido).</summary>
public sealed record NfeTotais(
    string BaseCalculoIcms,
    string ValorIcms,
    string ValorIpi,
    string ValorPis,
    string ValorCofins,
    string ValorProdutos,
    string ValorFrete,
    string ValorSeguro,
    string Desconto,
    string OutrasDespesas,
    string ValorTotalNf);
