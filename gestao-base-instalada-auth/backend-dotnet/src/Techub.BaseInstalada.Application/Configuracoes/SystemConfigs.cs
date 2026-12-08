using System.Text.Json;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Configuracoes;

/// <summary>Uma linha de <c>system_configs</c> (<c>config_key</c>, <c>config_value</c>).</summary>
public sealed record SystemConfigEntry(string Key, string Value);

/// <summary>
/// Configurações do sistema (<c>system_configs</c>). Como no Node, os segredos (senhas de SMTP e de LDAP) ficam em texto puro na coluna
/// <c>config_value</c> — o Node não cifra; o .NET lê e grava no mesmo formato para os dois backends conviverem (risco registrado no ADR-023).
/// </summary>
public interface ISystemConfigRepository
{
    /// <summary>
    /// <c>whereIn('config_key', chaves)</c>: as linhas existentes, na ordem do índice único de <c>config_key</c> (o MySQL devolve sem
    /// <c>ORDER BY</c>; a ordem só muda a ordem das chaves no JSON).
    /// </summary>
    Task<IReadOnlyList<SystemConfigEntry>> ListAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default);

    /// <summary>Valor de uma chave (<c>where({ config_key }).first()</c>); nulo se não existir.</summary>
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// O laço do Node dentro da transação: para cada chave, se existe atualiza o valor; senão inclui. Só prepara as alterações — quem chama
    /// grava (<c>SaveChangesAsync</c>) dentro da transação.
    /// </summary>
    Task StageUpsertAsync(IReadOnlyList<SystemConfigEntry> values, CancellationToken cancellationToken = default);
}

/// <summary>Leituras de valores do corpo e da configuração com a semântica do JavaScript, comuns às telas de configuração.</summary>
public static class JsValues
{
    /// <summary>
    /// <c>String(valor)</c> para os campos de texto das configurações: texto como veio, número no formato do JavaScript (<c>587</c>),
    /// booleano "true"/"false" e <c>null</c> "null". Objeto ou lista = nulo (a rota responde 400 INVALID_JSON, convenção do ADR-012).
    /// </summary>
    public static string? ToJsString(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => NodeCompat.NumberToString(value.GetDouble()),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "null",
        _ => null,
    };

    /// <summary><c>parseBoolean</c> do <c>env.ts</c> do Node: vazio = padrão; "true", "1", "yes", "y", "on" (aparado, sem caixa) = verdadeiro.</summary>
    public static bool EnvBoolean(string? value, bool defaultValue = false) =>
        string.IsNullOrEmpty(value) ? defaultValue : NodeCompat.JsTrim(value).ToLowerInvariant() is "true" or "1" or "yes" or "y" or "on";

    /// <summary><c>Number.parseInt(valor, 10)</c> com o padrão do <c>env.ts</c> quando dá NaN.</summary>
    public static int EnvInt(string? value, int defaultValue) => NodeCompat.ParseInt(value) ?? defaultValue;

    /// <summary>
    /// <c>ToInt32</c> do JavaScript (operadores de bits, ex.: <c>valor &amp; 2</c>): NaN/infinito = 0; a parte inteira, módulo 2³², com sinal.
    /// </summary>
    public static int ToInt32(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
        var m = Math.Truncate(value) % 4294967296d;
        if (m < 0) m += 4294967296d;
        if (m >= 2147483648d) m -= 4294967296d;
        return (int)m;
    }
}
