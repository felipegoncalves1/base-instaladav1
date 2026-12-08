using System.Globalization;

namespace Techub.BaseInstalada.DataLoad;

public enum DataLoadMode
{
    DryRun,
    Execute,
}

/// <summary>
/// Opções da linha de comando: <c>--dry-run</c> (só lê) ou <c>--execute</c> (grava), <c>--truncate-target</c> (apaga o destino antes — só com
/// <c>--execute</c> grava; com <c>--dry-run</c> só informa), <c>--skip-orphans</c> (linhas órfãs: FK obrigatória sem o pai = linha pulada, FK anulável =
/// coluna anulada; sem a opção, qualquer órfã é erro), <c>--batch-size N</c> (5000), <c>--timeout S</c> (segundos por comando, 600),
/// <c>--report-dir PASTA</c> (<c>./dataload-reports</c>). Connection strings só pelas variáveis de ambiente (<see cref="MySqlVariable"/>,
/// <see cref="SqlServerVariable"/>), nunca pela linha de comando (ficaria no histórico do shell).
/// </summary>
public sealed record DataLoadOptions(DataLoadMode Mode, bool TruncateTarget = false, int BatchSize = 5000, int CommandTimeoutSeconds = 600,
    string ReportDirectory = "dataload-reports", bool SkipOrphans = false)
{
    public const string MySqlVariable = "BI_DATALOAD_MYSQL";
    public const string SqlServerVariable = "ConnectionStrings__BaseInstalada";

    public const string Usage = """
        Carga dos dados do MySQL (Node) para o SQL Server já migrado — Base Instalada (ADR-026).

        Uso:
          dotnet run --project tools/Techub.BaseInstalada.DataLoad -- --dry-run  [--skip-orphans] [opções]
          dotnet run --project tools/Techub.BaseInstalada.DataLoad -- --execute  [--truncate-target] [--skip-orphans] [opções]

        Modos (um deles, obrigatório):
          --dry-run           só lê: contagens, colunas origem × destino, valores que não cabem/convertem, duplicidades prováveis, linhas órfãs
                              (FK cujo pai não existe ou foi pulado). Não grava nada.
          --execute           confere tudo de novo, recusa se houver erro, copia (ids preservados), ajusta identidades e a SEQUENCE e valida.

        Opções:
          --truncate-target   apaga as linhas do destino antes de copiar (sem ela, destino com linhas = recusa).
          --skip-orphans      linhas órfãs (em cascata): FK obrigatória sem o pai = linha pulada; FK anulável = coluna anulada (aviso); anulável que
                              um CHECK exige preenchida = linha pulada. Sem ela, qualquer órfã é erro (nada é gravado).
          --batch-size N      linhas por lote do SqlBulkCopy (padrão 5000).
          --timeout S         tempo limite de cada comando, em segundos (padrão 600).
          --report-dir PASTA  pasta dos relatórios .txt e .json (padrão ./dataload-reports).

        Variáveis de ambiente (obrigatórias; nunca passe connection string na linha de comando):
          BI_DATALOAD_MYSQL                  origem MySQL (MySqlConnector), login só com SELECT
          ConnectionStrings__BaseInstalada   destino SQL Server (o mesmo da Api), já migrado

        Saída: 0 = ok; 1 = bloqueado (erros nos dados); 2 = recusado (destino não pronto/com linhas); 3 = uso inválido; 4 = falha na cópia/validação.
        """;

    /// <summary>
    /// Bloco B15 (ABI-15, "Script de importação"): as variáveis de ambiente das conexões que faltam. A ferramenta não tem credencial escrita no código:
    /// sem as variáveis, para com a mensagem de configuração ausente (<see cref="ConfiguracaoAusente"/>, código de saída 3).
    /// </summary>
    public static IReadOnlyList<string> VariaveisAusentes(Func<string, string?> ambiente) =>
        new[] { MySqlVariable, SqlServerVariable }.Where(v => string.IsNullOrWhiteSpace(ambiente(v))).ToList();

    /// <summary>A mensagem da configuração ausente (sem nenhum valor de conexão).</summary>
    public static string ConfiguracaoAusente(IReadOnlyList<string> ausentes) =>
        $"Configuração ausente: defina a(s) variável(is) de ambiente {string.Join(", ", ausentes)} (connection string; não passe na linha de comando).";

    /// <summary>Lê os argumentos; erro = mensagem para o usuário (código de saída 3).</summary>
    public static (DataLoadOptions? Options, string? Error, bool Help) Parse(IReadOnlyList<string> args)
    {
        DataLoadMode? mode = null;
        var truncate = false;
        var skipOrphans = false;
        var batch = 5000;
        var timeout = 600;
        var reportDir = "dataload-reports";
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--help" or "-h" or "/?":
                    return (null, null, true);
                case "--dry-run" or "--execute":
                    var chosen = arg == "--dry-run" ? DataLoadMode.DryRun : DataLoadMode.Execute;
                    if (mode is not null && mode != chosen) return (null, "Use --dry-run OU --execute, não os dois.", false);
                    mode = chosen;
                    break;
                case "--truncate-target":
                    truncate = true;
                    break;
                case "--skip-orphans":
                    skipOrphans = true;
                    break;
                case "--batch-size" or "--timeout":
                    if (i + 1 >= args.Count || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
                        return (null, $"{arg} exige um número inteiro positivo.", false);
                    if (arg == "--batch-size") batch = number;
                    else timeout = number;
                    i++;
                    break;
                case "--report-dir":
                    if (i + 1 >= args.Count || string.IsNullOrWhiteSpace(args[i + 1])) return (null, "--report-dir exige o caminho da pasta.", false);
                    reportDir = args[++i];
                    break;
                default:
                    return (null, $"Argumento desconhecido: {arg}", false);
            }
        }
        if (mode is null) return (null, "Informe o modo: --dry-run (só lê) ou --execute (grava).", false);
        return (new DataLoadOptions(mode.Value, truncate, batch, timeout, reportDir, skipOrphans), null, false);
    }
}
