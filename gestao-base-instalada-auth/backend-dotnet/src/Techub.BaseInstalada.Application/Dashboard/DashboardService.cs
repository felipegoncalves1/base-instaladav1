using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Comum;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Dashboard;

/// <summary>Query string do dashboard, como veio (o controller do Node lê cada parâmetro com <c>x || undefined</c> / <c>x ? Number(x) : undefined</c>).</summary>
public sealed record DashboardQuery(
    string? DataInicio = null,
    string? DataFim = null,
    string? ClienteId = null,
    string? ProjetoId = null,
    string? ContratoId = null,
    string? AtivoId = null,
    string? StatusCiclo = null,
    string? Situacao = null,
    string? StatusOperacional = null,
    string? TipoAtivoId = null,
    string? FabricanteId = null,
    string? ModeloId = null);

/// <summary>
/// Filtros resolvidos do dashboard. Ciclos: BU, não excluídos, escopo (<see cref="RestrictToProjetoIds"/> não nulo = só esses
/// projetos ou sem projeto; vazio = nenhum ciclo), <see cref="SemCiclos"/> (projeto filtrado fora do escopo) e os filtros do ciclo
/// (<see cref="DataFim"/> compara a data de INÍCIO, como o Node). Ativos: BU, não excluídos, tipo/fabricante/modelo/id.
/// </summary>
public sealed record DashboardFilter(
    int BusinessUnitId,
    IReadOnlyCollection<int>? RestrictToProjetoIds,
    bool SemCiclos,
    DateTime? DataInicio,
    DateTime? DataFim,
    int? ClienteId,
    int? ProjetoId,
    int? ContratoId,
    int? AtivoId,
    string? Status,
    string? Situacao,
    string? StatusOperacional,
    int? TipoAtivoId,
    int? FabricanteId,
    int? ModeloId)
{
    /// <summary>
    /// Projeto ativo da sessão (bloco B09, AJ-BI-02): os números são só dele — os ciclos do Projeto (sem os ciclos sem Projeto), o próprio Projeto, os
    /// Contratos Ativos dele, os Clientes Ativos com Vínculo de Cliente Ativo nele e os Ativos com ciclo nele. Nulo = "Todos os Projetos" (como antes).
    /// </summary>
    public int? ProjetoAtivoId { get; init; }
}

/// <summary>Dados brutos das consultas do dashboard (o service calcula os indicadores derivados).</summary>
public sealed record DashboardRaw(
    int TotalAtivos,
    int ProjetosAtivos,
    int ContratosAtivos,
    int ClientesAtivos,
    int CiclosAtivos,
    int CiclosEncerrados,
    int CiclosEmDevolucao,
    int AtivosEmCicloAtivo,
    int AtivosEncerrados,
    IReadOnlyList<int> DuracoesEncerradosDias,
    decimal ValorAmortizacaoTotal,
    decimal SaldoResidualTotal,
    IReadOnlyList<(string? Chave, int Total)> AtivosPorStatus,
    IReadOnlyList<(string? Chave, int Total)> CiclosPorStatus,
    IReadOnlyList<(string? Chave, int Total)> CiclosPorStatusOperacional,
    IReadOnlyList<(string? Chave, int Total)> AtivosPorTipo,
    IReadOnlyList<(string? Chave, int Total)> AtivosPorFabricante,
    IReadOnlyList<(string? Chave, int Total)> CiclosPorProjeto,
    IReadOnlyList<AtivoEmDevolucaoDto> AtivosEmDevolucao,
    IReadOnlyList<CicloSemVinculoDto> CiclosSemVinculoCompleto,
    IReadOnlyList<AtivoComInconsistenciaDto> AtivosComInconsistencia,
    IReadOnlyList<CicloRecenteDto> CiclosRecentes,
    IReadOnlyList<AtivoRecenteDto> AtivosRecentes);

/// <summary>Consultas do dashboard (DashboardService do Node).</summary>
public interface IDashboardRepository
{
    Task<DashboardRaw> GetAsync(DashboardFilter filter, CancellationToken cancellationToken = default);
}

/// <summary><c>{ kpis, distribuicoes, alertas, recentes, filtrosAplicados }</c>.</summary>
public sealed record DashboardDto(
    [property: JsonPropertyName("kpis")] DashboardKpisDto Kpis,
    [property: JsonPropertyName("distribuicoes")] DashboardDistribuicoesDto Distribuicoes,
    [property: JsonPropertyName("alertas")] DashboardAlertasDto Alertas,
    [property: JsonPropertyName("recentes")] DashboardRecentesDto Recentes,
    [property: JsonPropertyName("filtrosAplicados")] JsonObject FiltrosAplicados);

public sealed record DashboardKpisDto(
    [property: JsonPropertyName("totalAtivos")] int TotalAtivos,
    [property: JsonPropertyName("ativosEmCicloAtivo")] int AtivosEmCicloAtivo,
    [property: JsonPropertyName("ativosEncerrados")] int AtivosEncerrados,
    [property: JsonPropertyName("projetosAtivos")] int ProjetosAtivos,
    [property: JsonPropertyName("contratosAtivos")] int ContratosAtivos,
    [property: JsonPropertyName("clientesAtivos")] int ClientesAtivos,
    [property: JsonPropertyName("ciclosAtivos")] int CiclosAtivos,
    [property: JsonPropertyName("ciclosEncerrados")] int CiclosEncerrados,
    [property: JsonPropertyName("ciclosEmDevolucao")] int CiclosEmDevolucao,
    [property: JsonPropertyName("tempoMedioCicloDias")] double TempoMedioCicloDias,
    [property: JsonPropertyName("valorAmortizacaoTotal")] double ValorAmortizacaoTotal,
    [property: JsonPropertyName("saldoResidualTotal")] double SaldoResidualTotal);

public sealed record DashboardDistribuicoesDto(
    [property: JsonPropertyName("ativosPorStatus")] IReadOnlyList<StatusTotalDto> AtivosPorStatus,
    [property: JsonPropertyName("ciclosPorStatus")] IReadOnlyList<StatusTotalDto> CiclosPorStatus,
    [property: JsonPropertyName("ciclosPorStatusOperacional")] IReadOnlyList<StatusOperacionalTotalDto> CiclosPorStatusOperacional,
    [property: JsonPropertyName("ativosPorTipo")] IReadOnlyList<TipoTotalDto> AtivosPorTipo,
    [property: JsonPropertyName("ativosPorFabricante")] IReadOnlyList<FabricanteTotalDto> AtivosPorFabricante,
    [property: JsonPropertyName("ciclosPorProjeto")] IReadOnlyList<ProjetoTotalDto> CiclosPorProjeto);

public sealed record StatusTotalDto(string? Status, int Total);

public sealed record StatusOperacionalTotalDto(string StatusOperacional, int Total);

public sealed record TipoTotalDto(string Tipo, int Total);

public sealed record FabricanteTotalDto(string Fabricante, int Total);

public sealed record ProjetoTotalDto(string Projeto, int Total);

public sealed record DashboardAlertasDto(
    [property: JsonPropertyName("ativosEmDevolucao")] IReadOnlyList<AtivoEmDevolucaoDto> AtivosEmDevolucao,
    [property: JsonPropertyName("ciclosSemVinculoCompleto")] IReadOnlyList<CicloSemVinculoDto> CiclosSemVinculoCompleto,
    [property: JsonPropertyName("ativosComInconsistencia")] IReadOnlyList<AtivoComInconsistenciaDto> AtivosComInconsistencia);

/// <summary>Ciclo aberto com NF de devolução: <c>{ id, ciclo_codigo, situacao, nf_devolucao, ativo_descricao, cliente_nome }</c>.</summary>
public sealed record AtivoEmDevolucaoDto(int Id, string CicloCodigo, string Situacao, string? NfDevolucao, string? AtivoDescricao, string? ClienteNome);

/// <summary>Ciclo aberto sem cliente, projeto ou contrato.</summary>
public sealed record CicloSemVinculoDto(int Id, string CicloCodigo, string Situacao, int? ClienteId, int? ProjetoId, int? ContratoId, string? AtivoDescricao);

/// <summary>Ciclo aberto cujo ativo não está ATIVO.</summary>
public sealed record AtivoComInconsistenciaDto(int Id, string CicloCodigo, string Situacao, string? AtivoDescricao, string? AtivoStatus);

public sealed record DashboardRecentesDto(
    [property: JsonPropertyName("ciclosRecentes")] IReadOnlyList<CicloRecenteDto> CiclosRecentes,
    [property: JsonPropertyName("ativosRecentes")] IReadOnlyList<AtivoRecenteDto> AtivosRecentes);

public sealed record CicloRecenteDto(int Id, string CicloCodigo, string Situacao, string Status, DateTime UpdatedAt, DateTime CreatedAt, string? AtivoDescricao);

public sealed record AtivoRecenteDto(int Id, string Descricao, string Status, string? NumeroSerie, DateTime UpdatedAt, DateTime CreatedAt);

/// <summary>
/// Dashboard da Base Instalada (DashboardService/DashboardController do Node): indicadores (ciclos ativos pelo STATUS ATIVO; os
/// demais pela situação), distribuições, alertas (até 20) e recentes (até 10), com o escopo por projeto e os filtros da tela.
/// <c>filtrosAplicados</c> devolve os filtros como o Node os montou (só os informados; número inválido = <c>null</c>).
/// <para>
/// AJ-BI-02 (bloco B09): o Dashboard segue o Projeto ativo — com ele, os números são só do Projeto ativo (<see cref="DashboardFilter.ProjetoAtivoId"/>;
/// o filtro de outro Projeto zera os ciclos); com "Todos os Projetos", a abrangência, como antes.
/// </para>
/// </summary>
public sealed class DashboardService(IDashboardRepository repository, ICurrentBusinessUnit currentBusinessUnit, ICurrentOperationalScope currentScope)
{
    public const string Carregado = "Dashboard carregado com sucesso.";
    public const string Erro = "Erro ao carregar dashboard.";

    public async Task<DashboardDto> GetAsync(DashboardQuery query, CancellationToken cancellationToken = default)
    {
        var businessUnitId = currentBusinessUnit.Id
            ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");
        var restricted = currentScope.ProjetosDoContexto();
        var projetoAtivo = currentScope.ProjetoAtivo();

        var projetoId = IdFilter(query.ProjetoId);
        var filter = new DashboardFilter(
            businessUnitId,
            restricted,
            SemCiclos: projetoId is { } p && restricted is not null && !restricted.Contains(p),
            NodeDates.ParseFilter(Truthy(query.DataInicio)),
            NodeDates.ParseFilter(Truthy(query.DataFim)),
            IdFilter(query.ClienteId),
            projetoAtivo ?? projetoId,
            IdFilter(query.ContratoId),
            IdFilter(query.AtivoId),
            Truthy(query.StatusCiclo),
            Truthy(query.Situacao),
            Truthy(query.StatusOperacional),
            IdFilter(query.TipoAtivoId),
            IdFilter(query.FabricanteId),
            IdFilter(query.ModeloId))
        {
            ProjetoAtivoId = projetoAtivo,
        };

        var raw = await repository.GetAsync(filter, cancellationToken);
        return new DashboardDto(
            new DashboardKpisDto(raw.TotalAtivos, raw.AtivosEmCicloAtivo, raw.AtivosEncerrados, raw.ProjetosAtivos, raw.ContratosAtivos,
                raw.ClientesAtivos, raw.CiclosAtivos, raw.CiclosEncerrados, raw.CiclosEmDevolucao, TempoMedio(raw.DuracoesEncerradosDias),
                (double)raw.ValorAmortizacaoTotal, (double)raw.SaldoResidualTotal),
            new DashboardDistribuicoesDto(
                raw.AtivosPorStatus.Select(r => new StatusTotalDto(r.Chave, r.Total)).ToList(),
                raw.CiclosPorStatus.Select(r => new StatusTotalDto(r.Chave, r.Total)).ToList(),
                raw.CiclosPorStatusOperacional.Select(r => new StatusOperacionalTotalDto(r.Chave ?? "Sem status", r.Total)).ToList(),
                raw.AtivosPorTipo.Select(r => new TipoTotalDto(r.Chave ?? "Sem tipo", r.Total)).ToList(),
                raw.AtivosPorFabricante.Select(r => new FabricanteTotalDto(r.Chave ?? "Sem fabricante", r.Total)).ToList(),
                raw.CiclosPorProjeto.Select(r => new ProjetoTotalDto(r.Chave ?? "Sem projeto", r.Total)).ToList()),
            new DashboardAlertasDto(raw.AtivosEmDevolucao, raw.CiclosSemVinculoCompleto, raw.AtivosComInconsistencia),
            new DashboardRecentesDto(raw.CiclosRecentes, raw.AtivosRecentes),
            FiltrosAplicados(query));
    }

    /// <summary>
    /// <c>ROUND(AVG(DATEDIFF(data_fim, data_inicio)), 1)</c> do MySQL: a média com 4 casas (precisão da divisão DECIMAL) e o
    /// arredondamento "metade para longe do zero"; sem ciclo encerrado = 0.
    /// </summary>
    public static double TempoMedio(IReadOnlyList<int> duracoes)
    {
        if (duracoes.Count == 0) return 0;
        var media = Math.Round((decimal)duracoes.Sum(d => (long)d) / duracoes.Count, 4, MidpointRounding.AwayFromZero);
        return (double)Math.Round(media, 1, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// <c>filters</c> do Node no JSON: só as chaves informadas (o <c>JSON.stringify</c> omite <c>undefined</c>), na ordem do controller;
    /// números pelo <c>Number(x)</c> (NaN = <c>null</c>).
    /// </summary>
    public static JsonObject FiltrosAplicados(DashboardQuery q)
    {
        var result = new JsonObject();
        void Text(string key, string? value)
        {
            if (!string.IsNullOrEmpty(value)) result[key] = value;
        }
        void Number(string key, string? value)
        {
            if (string.IsNullOrEmpty(value)) return;
            var n = NodeCompat.JsNumber(value);
            result[key] = double.IsFinite(n) ? JsonNode.Parse(NodeCompat.NumberToString(n)) : null;
        }
        Text("data_inicio", q.DataInicio);
        Text("data_fim", q.DataFim);
        Number("cliente_id", q.ClienteId);
        Number("projeto_id", q.ProjetoId);
        Number("contrato_id", q.ContratoId);
        Number("ativo_id", q.AtivoId);
        Text("status_ciclo", q.StatusCiclo);
        Text("situacao", q.Situacao);
        Text("status_operacional", q.StatusOperacional);
        Number("tipo_ativo_id", q.TipoAtivoId);
        Number("fabricante_id", q.FabricanteId);
        Number("modelo_id", q.ModeloId);
        return result;
    }

    private static string? Truthy(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>
    /// <c>x ? Number(x) : undefined</c> e depois <c>if (filters.x)</c>: vazio, 0 e NaN = sem filtro; número não inteiro (ou fora do int)
    /// filtra sem casar com nenhum id (o valor −1).
    /// </summary>
    public static int? IdFilter(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var n = NodeCompat.JsNumber(value);
        if (double.IsNaN(n) || n == 0) return null;
        return double.IsFinite(n) && n == Math.Floor(n) && n is >= int.MinValue and <= int.MaxValue ? (int)n : -1;
    }
}
