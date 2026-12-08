using Techub.Core.Domain.ValueObjects;

namespace Techub.BaseInstalada.Application.Exportacao;

/// <summary>
/// Rótulos em português das situações nas planilhas exportadas (<c>LABELS</c>/<c>label()</c> do ExportService do Node) e o
/// CNPJ formatado. Código desconhecido vira texto legível ("EM_ANALISE" → "Em analise").
/// </summary>
public static class ExportLabels
{
    public const string Ciclo = "ciclo";
    public const string Situacao = "situacao";
    public const string StatusOperacional = "statusOperacional";
    public const string Ativo = "ativo";
    public const string Contrato = "contrato";
    public const string Projeto = "projeto";
    public const string ProjetoOrigem = "projetoOrigem";
    public const string Cadastro = "cadastro";
    public const string SimNao = "simNao";

    private static readonly Dictionary<string, Dictionary<string, string>> Labels = new()
    {
        [Ciclo] = new()
        {
            ["PENDENTE"] = "Pendente", ["EM_IMPLANTACAO"] = "Em implantação", ["ATIVO"] = "Ativo",
            ["EM_PROCESSO_DEVOLUCAO"] = "Em processo de devolução", ["DEVOLVIDO"] = "Devolvido", ["CANCELADO"] = "Cancelado",
            ["ENCERRADO"] = "Encerrado", ["INATIVO"] = "Inativo",
        },
        [Situacao] = new() { ["ATIVO"] = "Ativo", ["ENCERRADO"] = "Encerrado" },
        [StatusOperacional] = new() { ["ALOCADO"] = "Alocado", ["BACKUP"] = "Backup", ["EM_MANUTENCAO"] = "Em manutenção" },
        [Ativo] = new()
        {
            ["ATIVO"] = "Ativo", ["EM_MANUTENCAO"] = "Em manutenção", ["INATIVO"] = "Inativo", ["BAIXADO"] = "Baixado",
            ["DESCARTADO"] = "Descartado",
        },
        [Contrato] = new() { ["ATIVO"] = "Ativo", ["INATIVO"] = "Inativo", ["ENCERRADO"] = "Encerrado", ["CANCELADO"] = "Cancelado" },
        [Projeto] = new()
        {
            ["ATIVO"] = "Ativo", ["INATIVO"] = "Inativo", ["BLOQUEADO"] = "Bloqueado", ["ENCERRADO"] = "Encerrado", ["CANCELADO"] = "Cancelado",
            ["CONCLUIDO"] = "Concluído", ["PAUSADO"] = "Pausado",
        },
        [ProjetoOrigem] = new() { ["INTERNO"] = "Interno", ["INTEGRACAO"] = "Integração" },
        [Cadastro] = new() { ["ATIVO"] = "Ativo", ["INATIVO"] = "Inativo" },
        [SimNao] = new() { ["SIM"] = "Sim", ["NAO"] = "Não" },
    };

    /// <summary>Rótulo de um código do domínio; nulo/vazio = ""; desconhecido = minúsculas, "_" → espaço, 1ª letra maiúscula.</summary>
    public static string Label(string domain, object? value)
    {
        if (value is null) return string.Empty;
        var code = value switch
        {
            bool b => b ? "true" : "false",
            IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty,
        };
        if (code.Length == 0) return string.Empty;
        if (Labels.TryGetValue(domain, out var labels) && labels.TryGetValue(code, out var label)) return label;
        var text = code.ToLowerInvariant().Replace('_', ' ');
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>CNPJ formatado ("12.ABC.345/01DE-35"); fora do formato, como veio; vazio = "" (<c>cnpjText</c> do Node).</summary>
    public static string CnpjText(string? value) => string.IsNullOrEmpty(value) ? string.Empty : Cnpj.Format(value) ?? value;
}
