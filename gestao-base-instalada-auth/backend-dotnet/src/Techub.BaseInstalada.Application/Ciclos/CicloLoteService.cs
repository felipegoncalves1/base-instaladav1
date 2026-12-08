using System.Text.Json;
using Microsoft.Extensions.Logging;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>Mensagens do CicloLoteService do Node.</summary>
public static class CicloLoteMessages
{
    public const int Max = 200;
    public const string SelecioneAoMenosUm = "Selecione ao menos um ciclo.";
    public const string FalhaEncerrar = "Falha ao encerrar.";
    public const string JaEncerrado = "Já está encerrado.";
    public const string StatusNaoPermite = "O status atual não permite encerrar.";
    public const string SemAcesso = "Sem acesso ao projeto deste ciclo.";
    public const string NaoEncontrado = "Não encontrado nesta BU.";

    public static string SelecioneNoMaximo => $"Selecione no máximo {Max} ciclos por vez.";

    /// <summary>Bloco B11 (ABI-07): o lote só encerra (passagem para Encerrado).</summary>
    public static string InformeStatusFinal => $"Status final inválido. Use: {string.Join(", ", CicloStatus.FinaisEncerramento)}.";

    public static string StatusAtual(string status) => $"Status atual: {status}.";
}

/// <summary>
/// Encerramento de ciclos em lote (CicloLoteService/CicloLoteController do Node): a prévia classifica cada ciclo (será encerrado,
/// já encerrado, status não permite, sem acesso, não encontrado) sem gravar; a execução encerra um por um pelo MESMO
/// encerramento individual (<see cref="CicloService.EncerrarAsync"/>: regras, trilha e eventos) e devolve as falhas por ciclo.
/// Até 200 ciclos; erros de entrada = 400 VALIDATION_ERROR no campo (<c>ids</c>, <c>statusFinal</c>, <c>motivoEncerramento</c>,
/// <c>observacao</c>).
/// </summary>
public sealed class CicloLoteService(
    ICicloRepository repository,
    CicloService ciclos,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentOperationalScope currentScope,
    ILogger<CicloLoteService> logger)
{
    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");

    /// <summary>POST /api/v1/base-instalada/encerrar-lote/previa — <c>{ ids }</c>.</summary>
    public async Task<Result<PreviaLoteDto>> PreviaAsync(JsonElement? body, CancellationToken cancellationToken = default)
    {
        var ids = ParseIds(NodeCompat.Property(body, "ids"));
        if (ids.IsFailure) return ids.Error!;
        return await ClassificarAsync(ids.Value, cancellationToken);
    }

    /// <summary>POST /api/v1/base-instalada/encerrar-lote — <c>{ ids, motivoEncerramento, observacao?, statusFinal? }</c> (bloco B11: só ENCERRADO).</summary>
    public async Task<Result<ResultadoLoteDto>> ExecutarAsync(JsonElement? body, CancellationToken cancellationToken = default)
    {
        var ids = ParseIds(NodeCompat.Property(body, "ids"));
        if (ids.IsFailure) return ids.Error!;
        var dados = ValidarDados(body);
        if (dados.IsFailure) return dados.Error!;

        var previa = await ClassificarAsync(ids.Value, cancellationToken);
        int encerrados = 0, ignorados = 0;
        var falhas = new List<FalhaLoteDto>();
        foreach (var item in previa.Itens)
        {
            if (item.Resultado != ResultadoLote.SeraEncerrado)
            {
                ignorados++;
                continue;
            }
            try
            {
                var result = await ciclos.EncerrarAsync(item.Id, dados.Value, cancellationToken);
                if (result.IsSuccess) encerrados++;
                else falhas.Add(new FalhaLoteDto(item.Id, item.CicloCodigo, MotivoDaFalha(result.Error)));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Erro técnico: não vaza o texto do banco (motivoDaFalha do Node, 29/11).
                logger.LogError(ex, "Falha ao encerrar o ciclo {CicloId} no lote.", item.Id);
                repository.DiscardChanges();
                falhas.Add(new FalhaLoteDto(item.Id, item.CicloCodigo, MotivoDaFalha(ex)));
            }
        }
        return new ResultadoLoteDto(encerrados, falhas, ignorados);
    }

    /// <summary>
    /// <c>motivoDaFalha</c> do Node (29/11): erro de regra (status 4xx, com mensagem) mantém a mensagem; qualquer outro (5xx,
    /// sem erro) vira "Falha ao encerrar.".
    /// </summary>
    public static string MotivoDaFalha(Error? error) =>
        error is { Status: >= 400 and < 500 } && NodeCompat.JsTrim(error.Message).Length > 0 ? error.Message : CicloLoteMessages.FalhaEncerrar;

    /// <summary>
    /// Exceção ao encerrar um ciclo do lote: o conflito de edição (409, o mesmo erro de regra do Node) mantém a mensagem; erro
    /// técnico (banco, rede, isolamento) vira "Falha ao encerrar.".
    /// </summary>
    public static string MotivoDaFalha(Exception? exception) =>
        MotivoDaFalha(exception is ConcurrencyConflictException ? ConcurrencyConflictException.ToError() : null);

    private async Task<PreviaLoteDto> ClassificarAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        var rows = (await repository.ListForLoteAsync(ids, BusinessUnitId, cancellationToken)).ToDictionary(r => r.Id);
        int sera = 0, ja = 0, naoPermite = 0, semAcesso = 0, naoEncontrado = 0;
        var itens = ids.Select(id =>
        {
            var row = rows.GetValueOrDefault(id);
            var resultado = Classificar(row);
            switch (resultado)
            {
                case ResultadoLote.SeraEncerrado: sera++; break;
                case ResultadoLote.JaEncerrado: ja++; break;
                case ResultadoLote.StatusNaoPermite: naoPermite++; break;
                case ResultadoLote.SemAcesso: semAcesso++; break;
                default: naoEncontrado++; break;
            }
            var motivo = resultado switch
            {
                ResultadoLote.StatusNaoPermite when row is not null => CicloLoteMessages.StatusAtual(row.Status),
                ResultadoLote.JaEncerrado => CicloLoteMessages.JaEncerrado,
                ResultadoLote.StatusNaoPermite => CicloLoteMessages.StatusNaoPermite,
                ResultadoLote.SemAcesso => CicloLoteMessages.SemAcesso,
                ResultadoLote.NaoEncontrado => CicloLoteMessages.NaoEncontrado,
                _ => null,
            };
            return new ItemLoteDto(id, row?.CicloCodigo, row?.AtivoDescricao, resultado, motivo);
        }).ToList();
        return new PreviaLoteDto(ids.Count, new ContagemLoteDto(sera, ja, naoPermite, semAcesso, naoEncontrado), itens);
    }

    /// <summary>classificar do Node; "sem acesso" = o Projeto do ciclo fora do contexto da sessão (bloco B09, AJ-BI-02: o Projeto ativo ou a abrangência).</summary>
    private string Classificar(CicloLoteRow? row)
    {
        if (row is null) return ResultadoLote.NaoEncontrado;
        if (row.Situacao == CicloSituacao.Encerrado) return ResultadoLote.JaEncerrado;
        if (row.ProjetoId is { } projeto && !currentScope.ProjetoNoContexto(projeto, ProjetoContextoModo.ProjetoAtivo)) return ResultadoLote.SemAcesso;
        return CicloStatus.Encerraveis.Contains(row.Status) ? ResultadoLote.SeraEncerrado : ResultadoLote.StatusNaoPermite;
    }

    /// <summary>
    /// parseIds: precisa ser lista; <c>Number(x)</c> inteiro e positivo, sem repetição (ordem da primeira ocorrência); 1 a 200.
    /// </summary>
    public static Result<IReadOnlyList<int>> ParseIds(JsonElement? raw)
    {
        if (raw is not { ValueKind: JsonValueKind.Array } array) return Error.Validation(CicloLoteMessages.SelecioneAoMenosUm, "ids");
        var ids = new List<int>();
        foreach (var item in array.EnumerateArray())
            if (JsNumber(item) is { } id && !ids.Contains(id)) ids.Add(id);
        if (ids.Count == 0) return Error.Validation(CicloLoteMessages.SelecioneAoMenosUm, "ids");
        if (ids.Count > CicloLoteMessages.Max) return Error.Validation(CicloLoteMessages.SelecioneNoMaximo, "ids");
        return ids;
    }

    /// <summary>
    /// validarDadosEncerramento: motivo (aparado; obrigatório e com até 500 caracteres — o limite do encerramento individual, conferido antes de tentar
    /// os ciclos). Bloco B11 (ABI-07): o lote faz a passagem para Encerrado de cada ciclo; o status final, se vier, precisa ser ENCERRADO.
    /// </summary>
    public static Result<EncerrarCicloInput> ValidarDados(JsonElement? body)
    {
        var statusFinal = NodeCompat.Property(body, "statusFinal");
        var statusTexto = NodeCompat.IsTruthy(statusFinal) ? NodeCompat.ToJsString(statusFinal) : null;
        if (statusTexto is not null && !CicloStatus.FinaisEncerramento.Contains(statusTexto))
            return Error.Validation(CicloLoteMessages.InformeStatusFinal, "statusFinal");
        var motivo = NodeCompat.JsTrim(NodeCompat.ToJsString(NodeCompat.Property(body, "motivoEncerramento")));
        if (motivo.Length == 0) return Error.Validation(CicloMessages.MotivoEncerramentoObrigatorio, "motivoEncerramento");
        if (motivo.Length > CicloMessages.MotivoEncerramentoMax)
            return Error.Validation(CicloMessages.MotivoEncerramentoLongo, "motivoEncerramento");
        var observacao = NodeCompat.Property(body, "observacao");
        return new EncerrarCicloInput
        {
            StatusFinal = CicloStatus.Encerrado,
            MotivoEncerramento = motivo,
            // `payload.x ? String(payload.x) : undefined`
            Observacao = NodeCompat.IsTruthy(observacao) ? new Optional<string?>(NodeCompat.ToJsString(observacao)) : default,
        };
    }

    /// <summary><c>Number(x)</c> quando é inteiro positivo (que caiba num id); senão nulo.</summary>
    private static int? JsNumber(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetDouble(out var d) && d > 0 && d <= int.MaxValue && d == Math.Floor(d) => (int)d,
        JsonValueKind.String => NodeCompat.ToNumber(value.GetString()) is > 0 and var n ? n : null,
        JsonValueKind.True => 1,
        _ => null,
    };
}
