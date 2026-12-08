using Techub.BaseInstalada.DataLoad;
using Techub.BaseInstalada.DataLoad.Report;
using Techub.BaseInstalada.DataLoad.Schema;
using Techub.BaseInstalada.DataLoad.Source;
using Techub.BaseInstalada.DataLoad.Target;

// Carga MySQL → SQL Server (ADR-026). As connection strings vêm só das variáveis de ambiente e nunca são escritas no console nem no relatório.
var (options, error, help) = DataLoadOptions.Parse(args);
if (help)
{
    Console.WriteLine(DataLoadOptions.Usage);
    return 0;
}
if (options is null)
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine("Use --help para ver as opções.");
    return 3;
}

var mysql = Environment.GetEnvironmentVariable(DataLoadOptions.MySqlVariable);
var sqlServer = Environment.GetEnvironmentVariable(DataLoadOptions.SqlServerVariable);
var missing = DataLoadOptions.VariaveisAusentes(Environment.GetEnvironmentVariable);
if (missing.Count > 0)
{
    Console.Error.WriteLine(DataLoadOptions.ConfiguracaoAusente(missing));
    return 3;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

Console.WriteLine($"Modo: {(options.Mode == DataLoadMode.DryRun ? "dry-run (só leitura)" : "execute (grava no destino)")}" +
                  (options.TruncateTarget ? " --truncate-target" : string.Empty) + (options.SkipOrphans ? " --skip-orphans" : string.Empty));
LoadReport report;
try
{
    var schema = EfSchemaReader.ReadBaseInstalada();
    var migrations = EfSchemaReader.ReadMigrations();
    await using var source = await MySqlSourceDatabase.OpenAsync(mysql!, options.CommandTimeoutSeconds, cancellation.Token);
    await using var target = await SqlServerTargetDatabase.OpenAsync(sqlServer!, options.CommandTimeoutSeconds, cancellation.Token);
    var runner = new DataLoadRunner(source, target, schema, migrations, log: Console.WriteLine);
    report = await runner.RunAsync(options, cancellation.Token);
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Cancelado. Com --execute, a tabela em cópia foi desfeita; as anteriores ficaram gravadas (rode de novo com --truncate-target).");
    return 4;
}
catch (Exception ex)
{
    // Falha ao abrir as conexões ou ler o modelo: só o tipo e a mensagem (a mensagem do driver não traz a senha).
    Console.Error.WriteLine($"Falha: {ex.GetType().Name}: {ex.Message}");
    return 4;
}

var (text, json) = report.Save(options.ReportDirectory);
Console.WriteLine();
Console.WriteLine(report.ToText());
Console.WriteLine($"Relatórios: {text} e {json}");
if (options.Mode == DataLoadMode.Execute && report.Outcome == Outcomes.Ok && EfSchemaReader.ReadLaterMigrations() is { Count: > 0 } later)
{
    // A carga é feita no esquema da migration de base; as posteriores (com as conversões de dados) vêm agora.
    Console.WriteLine();
    Console.WriteLine($"Próximo passo: aplique as migrations posteriores à de base ({string.Join(", ", later)}) com");
    Console.WriteLine("  dotnet ef database update --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data");
}
return Outcomes.ExitCode(report.Outcome);
