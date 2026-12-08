using Techub.BaseInstalada.Application.Danfe;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>Campos da NF-e que a alteração do ciclo preenche a partir do XML.</summary>
public sealed record NfeChaves(string? Numero, string? Serie, string? DataEmissao, string? ChaveAcesso);

/// <summary>
/// Campos-chave do XML da NF-e que o <c>updateCiclo</c> do Node usa (<c>DanfeService.parseNfeXml</c>: número, série, emissão
/// "AAAA-MM-DD" e chave de acesso), lidos pelo mesmo <see cref="NfeXmlParser"/> do DANFE (etapa 7). XML recusado (com DTD) ou sem
/// <c>infNFe</c> = nulo: o Node ignora a falha (<c>catch {}</c>) e os campos fiscais ficam como estão.
/// </summary>
public static class NfeXmlKeys
{
    public static NfeChaves? TryRead(string xml) =>
        NfeXmlParser.Parse(xml) is { IsSuccess: true } result
            ? new NfeChaves(result.Value.Numero, result.Value.Serie, result.Value.DataEmissao, result.Value.ChaveAcesso)
            : null;
}
