namespace Techub.Core.Application.Abstractions;

/// <summary>Usuário da operação atual. Em processos sem usuário (Worker, jobs), <see cref="IsAuthenticated"/> é false.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    int? Id { get; }

    string? Login { get; }

    string? Name { get; }

    string? Email { get; }
}

/// <summary>
/// Business Unit ativa da operação atual (vem sempre do cabeçalho <c>x-business-unit-id</c> validado contra os vínculos
/// do usuário, nunca do corpo da requisição). Base do filtro global e da conferência de gravação por BU.
/// </summary>
public interface ICurrentBusinessUnit
{
    /// <summary>BU ativa validada; nula se a requisição não validou nenhuma (filtro: nada de dados por BU).</summary>
    int? Id { get; }

    /// <summary>Processo de sistema (Worker, inicialização, carga): sem filtro de BU; usa a BU de cada registro.</summary>
    bool IsSystemProcess { get; }

    /// <summary>
    /// A gravação de registros de <paramref name="businessUnitId"/> (outra BU que não a ativa) está liberada nesta operação? Só uma operação que
    /// conferiu a BU de destino libera, e só enquanto dura (<see cref="BusinessUnitContext.GrantWrite"/>); o padrão é não.
    /// </summary>
    bool IsWriteGranted(int businessUnitId) => false;
}

/// <summary>
/// Implementação mutável por escopo de <see cref="ICurrentBusinessUnit"/>: a Api ativa a BU depois de validar o vínculo;
/// o Worker marca o escopo como processo de sistema.
/// </summary>
public sealed class BusinessUnitContext : ICurrentBusinessUnit
{
    public int? Id { get; private set; }

    public bool IsSystemProcess { get; private set; }

    /// <summary>BU validada para a requisição (chamado só pela autorização).</summary>
    public void Activate(int businessUnitId)
    {
        if (businessUnitId <= 0) throw new ArgumentOutOfRangeException(nameof(businessUnitId));
        Id = businessUnitId;
    }

    /// <summary>Escopo de processo de sistema (sem filtro de BU).</summary>
    public void RunAsSystemProcess() => IsSystemProcess = true;

    private readonly Dictionary<int, int> _writeGrants = [];

    public bool IsWriteGranted(int businessUnitId) => _writeGrants.ContainsKey(businessUnitId);

    /// <summary>
    /// Libera, até o descarte do objeto devolvido, a gravação de registros de outra BU (já conferida pela operação que chama — ex.: a réplica do
    /// catálogo para as empresas de destino). Não muda a BU ativa nem o filtro das consultas.
    /// </summary>
    public IDisposable GrantWrite(int businessUnitId)
    {
        if (businessUnitId <= 0) throw new ArgumentOutOfRangeException(nameof(businessUnitId));
        _writeGrants[businessUnitId] = _writeGrants.GetValueOrDefault(businessUnitId) + 1;
        return new WriteGrant(this, businessUnitId);
    }

    private void Revoke(int businessUnitId)
    {
        if (!_writeGrants.TryGetValue(businessUnitId, out var count)) return;
        if (count <= 1) _writeGrants.Remove(businessUnitId);
        else _writeGrants[businessUnitId] = count - 1;
    }

    private sealed class WriteGrant(BusinessUnitContext owner, int businessUnitId) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner.Revoke(businessUnitId);
        }
    }
}

/// <summary>Identificação da requisição (cabeçalhos <c>x-request-id</c>/<c>x-correlation-id</c>) e origem.</summary>
public interface IRequestContext
{
    string? RequestId { get; }

    string? CorrelationId { get; }

    string? IpAddress { get; }

    string? UserAgent { get; }

    string? Method { get; }

    string? Path { get; }
}

/// <summary>
/// Relógio da aplicação. <see cref="Now"/> é o horário de parede de São Paulo (America/Sao_Paulo), que é o horário gravado nas
/// colunas de data (o pool MySQL do Node usa <c>timezone: '-03:00'</c>) e o "hoje"/"agora" das regras (o <c>saoPauloTime.ts</c>
/// do Node). Injetável: os testes trocam o <see cref="TimeProvider"/> do <see cref="SystemClock"/>.
/// </summary>
public interface IClock
{
    DateTime UtcNow { get; }

    /// <summary>Horário local da aplicação (Kind = Unspecified), o que vai para o banco.</summary>
    DateTime Now { get; }

    /// <summary>Deslocamento do horário local em relação ao UTC (no instante atual).</summary>
    TimeSpan UtcOffset { get; }
}

/// <summary>
/// Relógio sobre um <see cref="TimeProvider"/> (padrão: o do sistema) no fuso de São Paulo (padrão), independente do fuso do
/// servidor: às 22h de São Paulo (01h UTC do dia seguinte) <see cref="Now"/> ainda é o mesmo dia.
/// </summary>
public sealed class SystemClock : IClock
{
    /// <summary>Deslocamento de São Paulo (sem horário de verão desde 2019) e do pool MySQL do Node.</summary>
    public static readonly TimeSpan DefaultOffset = TimeSpan.FromHours(-3);

    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;

    /// <summary>Hora do sistema, no horário de São Paulo.</summary>
    public SystemClock() : this(TimeProvider.System) { }

    /// <summary>Hora do <paramref name="time"/> (ex.: fixa nos testes), no horário de São Paulo.</summary>
    public SystemClock(TimeProvider time) : this(time, SaoPauloTime.Zone) { }

    public SystemClock(TimeProvider time, TimeZoneInfo zone)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _zone = zone ?? throw new ArgumentNullException(nameof(zone));
    }

    /// <summary>Hora do sistema com deslocamento fixo.</summary>
    public SystemClock(TimeSpan utcOffset)
        : this(TimeProvider.System, TimeZoneInfo.CreateCustomTimeZone($"UTC{utcOffset}", utcOffset, $"UTC{utcOffset}", $"UTC{utcOffset}")) { }

    public DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    public DateTime Now => SaoPauloTime.ToWallClock(_time.GetUtcNow(), _zone);

    public TimeSpan UtcOffset => _zone.GetUtcOffset(_time.GetUtcNow());
}

/// <summary>
/// Data e hora de parede de São Paulo, independentes do fuso do servidor (porta do utilitário de horário do antigo backend Node —
/// <c>todaySaoPaulo</c> e <c>nowSaoPauloDateTime</c> —, desligado na B15 parte 2). O fuso é o IANA <c>America/Sao_Paulo</c> (ou o equivalente do Windows;
/// sem nenhum dos dois, −03:00 fixo).
/// </summary>
public static class SaoPauloTime
{
    public const string TimeZoneId = "America/Sao_Paulo";
    private const string WindowsTimeZoneId = "E. South America Standard Time";

    public static TimeZoneInfo Zone { get; } = ResolveZone();

    /// <summary>Horário de parede (Kind = Unspecified) do instante no fuso informado (padrão: São Paulo).</summary>
    public static DateTime ToWallClock(DateTimeOffset instant, TimeZoneInfo? zone = null) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(instant, zone ?? Zone).DateTime, DateTimeKind.Unspecified);

    /// <summary>"AAAA-MM-DD" do dia corrente em São Paulo (<c>todaySaoPaulo</c>).</summary>
    public static string Today(DateTimeOffset instant) =>
        ToWallClock(instant).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>"AAAA-MM-DD HH:mm:ss" no horário de São Paulo, para colunas DATETIME (<c>nowSaoPauloDateTime</c>).</summary>
    public static string NowDateTime(DateTimeOffset instant) =>
        ToWallClock(instant).ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    private static TimeZoneInfo ResolveZone()
    {
        foreach (var id in new[] { TimeZoneId, WindowsTimeZoneId })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // tenta o próximo identificador
            }
        }
        return TimeZoneInfo.CreateCustomTimeZone(TimeZoneId, SystemClock.DefaultOffset, TimeZoneId, TimeZoneId);
    }
}
