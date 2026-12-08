using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.EstadoDiario;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Export;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.EstadoDiario;

/// <summary>
/// Estado diário dos ciclos e carga inicial para o Novo OE (bloco B15 — ABI-15). Uma só rotina (<see cref="ExecutarAsync"/>), usada pela execução
/// diária (o Worker, no horário da configuração da integração — ABI-01 —, só com a integração habilitada e só nas empresas Ativas — D-008, Q-033), pelo
/// "Executar agora" e pela carga inicial (as duas na empresa ativa da sessão, <c>integracoes</c> alterar):
/// <list type="bullet">
/// <item><b>Ciclos da rotina diária e da manual:</b> todos os que não estão Encerrados nem Cancelados; os alterados desde o início da última execução
/// Concluída sem falhas (em qualquer status); os dos lotes com falha de entrega das execuções seguintes a ela (em qualquer status).</item>
/// <item><b>Ciclos da carga inicial:</b> os não finais e os Encerrados e Cancelados com a data do encerramento, do cancelamento ou da devolução igual ou
/// posterior a "Ciclos encerrados desde".</item>
/// <item><b>Envio:</b> o estado operacional de cada ciclo (a estrutura da ABI-14, <see cref="CicloEstadoOperacional"/>) em lotes de até 500, um evento por
/// lote (<c>base_instalada.estado_ciclos</c> ou <c>base_instalada.carga_inicial</c>) pelo outbox, cada lote numa transação com o seu registro; o evento
/// leva o identificador da execução, o número do lote e o total, a data e a hora de referência e a chave de idempotência (execução + lote). O reenvio
/// de um lote com falha é o reenvio da entrega do mesmo evento (a mesma chave — nenhum evento novo).</item>
/// <item><b>Uma execução por vez</b> em cada empresa ("Já há execução em andamento"; índice único filtrado no banco).</item>
/// </list>
/// A situação final é Concluída (ou Concluída com falhas, quando o despachante de webhooks registra a falha de entrega de algum lote) ou Falhou (erro
/// no meio — os lotes já gravados continuam no outbox).
/// </summary>
public sealed class EstadoDiarioService(
    IEstadoDiarioRepository repository,
    ICicloEstadoRepository estados,
    ICicloRepository ciclos,
    IntegracaoOeConfiguracaoService configuracao,
    DomainEventService eventos,
    IAuditTrail trail,
    IUnitOfWork unitOfWork,
    ICurrentBusinessUnit empresaAtual,
    ICurrentUser currentUser,
    IClock clock,
    ILogger<EstadoDiarioService> logger)
{
    // ── Histórico ──────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/integracoes/oe/estado-diario — o histórico das execuções da empresa ativa (mais recente primeiro).</summary>
    public async Task<EstadoDiarioHistoricoDto> HistoricoAsync(int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var empresa = empresaAtual.Id ?? 0;
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var (itens, total) = await repository.ListExecucoesAsync(empresa, (page - 1) * pageSize, pageSize, cancellationToken);
        var config = await configuracao.CarregarAsync(cancellationToken);
        var status = await repository.FindEmpresaStatusAsync(empresa, cancellationToken);
        return new EstadoDiarioHistoricoDto(itens.Select(Dto).ToList(), total, page, pageSize, config.Habilitada, config.HorarioEstadoDiario,
            status == EmpresaStatus.Ativa);
    }

    public static EstadoDiarioExecucaoDto Dto(EstadoDiarioExecucaoLinha l) =>
        new(l.Execucao.Id, l.Execucao.Tipo, EstadoDiarioTipo.Label(l.Execucao.Tipo), l.Execucao.Situacao, EstadoDiarioSituacao.Label(l.Execucao.Situacao),
            l.Execucao.IniciadaEm, l.Execucao.ConcluidaEm, l.Execucao.BaseEm, l.Execucao.EncerradosDesde, l.Execucao.CiclosEnviados, l.Execucao.TotalLotes,
            l.Execucao.LotesComFalha, l.Usuario, l.Execucao.Mensagem);

    // ── Execução manual e carga inicial (a empresa ativa) ──────────────────────────────────────────────────────────

    /// <summary>POST /api/v1/integracoes/oe/estado-diario/executar — "Executar agora": a rotina fora do horário, na empresa ativa.</summary>
    public async Task<Result<EstadoDiarioExecucaoDto>> ExecutarAgoraAsync(CancellationToken cancellationToken = default)
    {
        if (await HabilitadaAsync(cancellationToken) is { } desabilitada) return desabilitada;
        var r = await ExecutarAsync(empresaAtual.Id ?? 0, EstadoDiarioTipo.Manual, null, cancellationToken);
        return r.IsFailure ? r.Error! : await DtoAsync(r.Value, cancellationToken);
    }

    /// <summary>
    /// GET /api/v1/integracoes/oe/estado-diario/carga-inicial/verificacao?encerrados_desde= — antes do envio: os ciclos e os lotes que a carga enviaria e,
    /// para cada verificação do painel "Conferência para o OE" (ABI-10 e ABI-13), o número de ciclos (só os não finais têm pendência).
    /// </summary>
    public async Task<Result<EstadoDiarioVerificacaoDto>> VerificacaoCargaAsync(EstadoDiarioCargaInput input, CancellationToken cancellationToken = default)
    {
        if (Desde(input.EncerradosDesde) is not { } desde) return ErroDaData(input.EncerradosDesde);
        var empresa = empresaAtual.Id ?? 0;
        var ids = await CiclosAsync(empresa, EstadoDiarioTipo.CargaInicial, null, desde, cancellationToken);
        var pendencias = await PendenciasAsync(empresa, cancellationToken);
        var verificacoes = pendencias.SelectMany(p => p.Pontos).GroupBy(p => (p.Codigo, p.Verificacao))
            .Select(g => new EstadoDiarioVerificacaoItemDto(g.Key.Codigo, g.Key.Verificacao, g.Count())).ToList();
        return new EstadoDiarioVerificacaoDto(desde, ids.Count, Lotes(ids.Count), pendencias.Count(p => p.Pontos.Count > 0), verificacoes);
    }

    /// <summary>GET .../carga-inicial/verificacao/export?encerrados_desde= — a lista das pendências em CSV (uma linha por ciclo e verificação).</summary>
    public async Task<Result<ExportFile>> VerificacaoCsvAsync(EstadoDiarioCargaInput input, CancellationToken cancellationToken = default)
    {
        if (Desde(input.EncerradosDesde) is null) return ErroDaData(input.EncerradosDesde);
        var csv = new StringBuilder();
        string[] cabecalho = ["Ciclo", "Status", "Projeto", "Contrato", "Loja", "Número de série", "Verificação", "Mensagem"];
        csv.AppendLine(string.Join(';', cabecalho.Select(Celula)));
        foreach (var (dados, pontos) in await PendenciasAsync(empresaAtual.Id ?? 0, cancellationToken))
            foreach (var p in pontos)
            {
                string[] valores =
                [
                    dados.CicloCodigo, Domain.Ciclos.CicloStatus.LabelOrSelf(dados.Status), dados.ProjetoCodigo ?? string.Empty, dados.ContratoNumero ?? string.Empty,
                    string.Join(" — ", new[] { dados.LojaCodigoTerceiros, dados.LojaNome }.Where(x => !string.IsNullOrWhiteSpace(x))),
                    dados.AtivoNumeroSerie ?? string.Empty, p.Verificacao, p.Mensagem,
                ];
                csv.AppendLine(string.Join(';', valores.Select(Celula)));
            }
        var conteudo = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return new ExportFile($"carga-inicial-verificacao-{clock.Now.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture)}.csv", "text/csv; charset=utf-8",
            conteudo);
    }

    /// <summary>
    /// POST /api/v1/integracoes/oe/estado-diario/carga-inicial <c>{ encerrados_desde }</c> — a carga inicial na empresa ativa (Ativa), pela mesma rotina,
    /// com os mesmos lotes e a mesma idempotência; pode ser repetida. Não gera Solicitação de Conciliação nem muda a origem das alterações no OE.
    /// </summary>
    public async Task<Result<EstadoDiarioExecucaoDto>> CargaInicialAsync(EstadoDiarioCargaInput input, CancellationToken cancellationToken = default)
    {
        if (Desde(input.EncerradosDesde) is not { } desde) return ErroDaData(input.EncerradosDesde);
        if (await HabilitadaAsync(cancellationToken) is { } desabilitada) return desabilitada;
        var r = await ExecutarAsync(empresaAtual.Id ?? 0, EstadoDiarioTipo.CargaInicial, desde, cancellationToken);
        return r.IsFailure ? r.Error! : await DtoAsync(r.Value, cancellationToken);
    }

    // ── Rotina diária (Worker) ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A rotina diária (chamada pelo Worker a cada minuto, no ciclo do despachante): com a integração habilitada e depois do horário configurado, roda
    /// uma vez por dia em cada empresa Ativa que ainda não teve a execução diária do dia (a Bloqueada, Inativa ou Encerrada fica fora). Devolve
    /// quantas execuções concluiu.
    /// </summary>
    public async Task<int> RotinaDiariaAsync(CancellationToken cancellationToken = default)
    {
        var config = await configuracao.CarregarAsync(cancellationToken);
        if (!config.Habilitada) return 0;
        var agora = clock.Now;
        var horario = TimeSpan.TryParseExact(config.HorarioEstadoDiario, @"hh\:mm", CultureInfo.InvariantCulture, out var h)
            ? h
            : TimeSpan.ParseExact(IntegracaoOeConfiguracao.HorarioPadrao, @"hh\:mm", CultureInfo.InvariantCulture);
        if (agora.TimeOfDay < horario) return 0;
        var concluidas = 0;
        foreach (var empresa in await repository.ListEmpresasAtivasAsync(cancellationToken))
        {
            if (await repository.ExisteDiariaNoDiaAsync(empresa, agora.Date, cancellationToken)) continue;
            var r = await ExecutarAsync(empresa, EstadoDiarioTipo.Diaria, null, cancellationToken);
            if (r.IsSuccess) concluidas++;
            else logger.LogWarning("[EstadoDiario] Empresa {Empresa}: a execução diária não rodou ({Motivo}).", empresa, r.Error!.Message);
        }
        return concluidas;
    }

    // ── A rotina ───────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Uma execução na empresa (Diária, Manual ou Carga inicial): a empresa Ativa, uma execução por vez, os lotes e a situação final.</summary>
    public async Task<Result<EstadoDiarioExecucao>> ExecutarAsync(int empresaId, string tipo, DateTime? encerradosDesde, CancellationToken cancellationToken)
    {
        var status = await repository.FindEmpresaStatusAsync(empresaId, cancellationToken);
        if (status != EmpresaStatus.Ativa)
            return new Error((ErrorType)422, SolicitacaoOeMessages.EmpresaNaoAtiva(status is null ? "não encontrada" : EmpresaStatus.Label(status)),
                SolicitacaoOeMessages.EmpresaNaoAtivaCodigo);
        var agora = clock.Now;
        if (await repository.FindEmAndamentoAsync(empresaId, cancellationToken) is { } andamento)
        {
            if (agora - andamento.IniciadaEm <= EstadoDiarioMessages.ExecucaoInterrompida)
                return new Error(ErrorType.Conflict, EstadoDiarioMessages.EmAndamento, EstadoDiarioMessages.EmAndamentoCodigo);
            andamento.Situacao = EstadoDiarioSituacao.Falhou;
            andamento.ConcluidaEm = agora;
            andamento.Mensagem = EstadoDiarioMessages.Interrompida;
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var baseEm = tipo == EstadoDiarioTipo.CargaInicial ? null : await repository.FindBaseAsync(empresaId, cancellationToken);
        var execucao = new EstadoDiarioExecucao
        {
            BusinessUnitId = empresaId,
            Tipo = tipo,
            Situacao = EstadoDiarioSituacao.EmAndamento,
            IniciadaEm = agora,
            BaseEm = baseEm,
            EncerradosDesde = encerradosDesde,
            UsuarioId = tipo == EstadoDiarioTipo.Diaria ? null : currentUser.Id,
        };
        repository.Add(execucao);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // Outra execução da mesma empresa começou ao mesmo tempo (o índice único filtrado da execução Em andamento).
            repository.DiscardChanges();
            return new Error(ErrorType.Conflict, EstadoDiarioMessages.EmAndamento, EstadoDiarioMessages.EmAndamentoCodigo);
        }
        var execucaoId = execucao.Id;

        try
        {
            var ids = await CiclosAsync(empresaId, tipo, baseEm, encerradosDesde, cancellationToken);
            var lotes = ids.Chunk(EstadoDiarioMessages.TamanhoDoLote).ToList();
            execucao.TotalLotes = lotes.Count;
            await unitOfWork.SaveChangesAsync(cancellationToken);
            var codigoTenant = await repository.FindCodigoEmpresaAsync(empresaId, cancellationToken);
            for (var i = 0; i < lotes.Count; i++)
            {
                await EnviarLoteAsync(execucao, i + 1, lotes.Count, lotes[i], codigoTenant, cancellationToken);
                // Libera o contexto a cada lote (o evento do lote leva o estado de até 500 ciclos) e relê a execução.
                repository.DiscardChanges();
                execucao = await repository.GetAsync(execucaoId, cancellationToken) ?? execucao;
            }
            execucao.LotesComFalha = await repository.ContarLotesComFalhaAsync(execucaoId, cancellationToken);
            execucao.Situacao = execucao.LotesComFalha > 0 ? EstadoDiarioSituacao.ConcluidaComFalhas : EstadoDiarioSituacao.Concluida;
            execucao.ConcluidaEm = clock.Now;
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[EstadoDiario] Falha na execução {Execucao} da empresa {Empresa}.", execucaoId, empresaId);
            repository.DiscardChanges();
            execucao = await repository.GetAsync(execucaoId, CancellationToken.None) ?? execucao;
            execucao.Situacao = EstadoDiarioSituacao.Falhou;
            execucao.ConcluidaEm = clock.Now;
            execucao.Mensagem = ex is OperationNotRecordedException ? DomainEventMessages.OperacaoNaoRegistrada : "Falha ao montar ou gravar os lotes.";
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
        }

        await trail.LogAsync(new AuditEntry(EstadoDiarioMessages.AcaoTrilha, "oe_estado_execucoes",
            execucao.Situacao == EstadoDiarioSituacao.Falhou ? AuditResult.Error : AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = empresaId,
            RecordId = execucaoId,
            NewValues = new Dictionary<string, object?>
            {
                ["tipo"] = execucao.Tipo,
                ["situacao"] = execucao.Situacao,
                ["base_em"] = execucao.BaseEm is { } b ? NodeCompat.ToIsoUtc(b, clock.UtcOffset) : null,
                ["encerrados_desde"] = execucao.EncerradosDesde?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["ciclos_enviados"] = execucao.CiclosEnviados,
                ["total_lotes"] = execucao.TotalLotes,
                ["mensagem"] = execucao.Mensagem,
            },
        }, CancellationToken.None);
        return execucao;
    }

    /// <summary>Os ciclos da execução, sem repetição e na ordem do id (a mesma ordem dos lotes).</summary>
    private async Task<IReadOnlyList<int>> CiclosAsync(int empresaId, string tipo, DateTime? baseEm, DateTime? encerradosDesde, CancellationToken cancellationToken)
    {
        var ids = new HashSet<int>(await repository.ListCiclosNaoFinaisAsync(empresaId, cancellationToken));
        if (tipo == EstadoDiarioTipo.CargaInicial)
        {
            ids.UnionWith(await repository.ListCiclosFinaisDesdeAsync(empresaId, encerradosDesde!.Value, cancellationToken));
            return ids.Order().ToList();
        }
        if (baseEm is { } desde) ids.UnionWith(await repository.ListCiclosAlteradosDesdeAsync(empresaId, desde, cancellationToken));
        foreach (var json in await repository.ListCiclosDosLotesComFalhaAsync(empresaId, baseEm, cancellationToken))
            ids.UnionWith(LerIds(json));
        return ids.Order().ToList();
    }

    /// <summary>Um lote: o estado operacional dos ciclos, o evento pelo outbox e o registro do lote, numa transação.</summary>
    private async Task EnviarLoteAsync(EstadoDiarioExecucao execucao, int lote, int totalLotes, IReadOnlyList<int> ids, string? codigoTenant,
        CancellationToken cancellationToken)
    {
        var doLote = await repository.ListCiclosAsync(ids, cancellationToken);
        var relacionados = await estados.ListRelacionadosAsync(doLote, cancellationToken);
        var lista = new JsonArray(doLote.OrderBy(c => c.Id)
            .Select(c => (JsonNode?)CicloEstadoOperacional.Montar(c, relacionados[c.Id], clock.UtcOffset)).ToArray());
        var carga = execucao.Tipo == EstadoDiarioTipo.CargaInicial;
        var payload = new JsonObject
        {
            ["operacao"] = carga ? "CARGA_INICIAL" : "ESTADO_CICLOS",
            ["execucaoId"] = execucao.Id,
            ["tipoExecucao"] = execucao.Tipo,
            ["lote"] = lote,
            ["totalLotes"] = totalLotes,
            ["chaveIdempotencia"] = $"{execucao.Id.ToString(CultureInfo.InvariantCulture)}-{lote.ToString(CultureInfo.InvariantCulture)}",
            ["referenciaEm"] = NodeCompat.ToIsoUtc(execucao.IniciadaEm, clock.UtcOffset),
            ["dataReferencia"] = execucao.IniciadaEm.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["codigoTenant"] = codigoTenant,
            ["quantidadeCiclos"] = doLote.Count,
        };
        if (carga) payload["encerradosDesde"] = execucao.EncerradosDesde?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        payload["ciclos"] = lista;
        var diaria = execucao.Tipo == EstadoDiarioTipo.Diaria;
        var gravado = await unitOfWork.ExecuteInTransactionAsync(async tx =>
        {
            var eventId = await eventos.AddAsync(new DomainEventRequest(carga ? EstadoDiarioMessages.EventoCarga : EstadoDiarioMessages.EventoEstado,
                EstadoDiarioMessages.Agregado, execucao.Id)
            {
                BusinessUnitId = execucao.BusinessUnitId,
                ActorUserId = diaria ? null : currentUser.Id,
                ActorType = diaria ? "JOB" : "USER",
                Source = diaria ? "SYSTEM_JOB" : "WEB_APP",
                CorrelationId = $"estado-ciclos-{execucao.Id.ToString(CultureInfo.InvariantCulture)}",
                Payload = payload,
                SemMascara = [.. payload.Select(p => p.Key)],
            }, tx);
            repository.Add(new EstadoDiarioLote
            {
                BusinessUnitId = execucao.BusinessUnitId,
                ExecucaoId = execucao.Id,
                Lote = lote,
                TotalLotes = totalLotes,
                EventId = eventId,
                QuantidadeCiclos = doLote.Count,
                CicloIdsJson = JsonSerializer.Serialize(doLote.Select(c => c.Id).Order()),
                SituacaoEntrega = EstadoDiarioEntrega.AguardandoEntrega,
            });
            execucao.CiclosEnviados += doLote.Count;
            await unitOfWork.SaveChangesAsync(tx);
            return Result.Success();
        }, cancellationToken);
        if (gravado.IsFailure) throw new InvalidOperationException(gravado.Error!.Message);
    }

    /// <summary>As pendências do painel "Conferência para o OE" dos ciclos não finais da empresa (a mesma função do painel).</summary>
    private async Task<IReadOnlyList<(CicloConferenciaDados Dados, IReadOnlyList<CicloPendenciaOeDto> Pontos)>> PendenciasAsync(int empresaId,
        CancellationToken cancellationToken)
    {
        var hoje = clock.Now.Date;
        return (await ciclos.ListConferenciaNaoFinaisAsync(empresaId, hoje, cancellationToken))
            .Select(d => (d, CicloConferenciaOe.Avaliar(d, hoje))).ToList();
    }

    // ── Apoio ──────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<Error?> HabilitadaAsync(CancellationToken cancellationToken) =>
        (await configuracao.CarregarAsync(cancellationToken)).Habilitada
            ? null
            : new Error(ErrorType.Conflict, SolicitacaoOeMessages.Desabilitada, SolicitacaoOeMessages.DesabilitadaCodigo);

    private async Task<Result<EstadoDiarioExecucaoDto>> DtoAsync(EstadoDiarioExecucao execucao, CancellationToken cancellationToken)
    {
        var linha = (await repository.ListExecucoesAsync(execucao.BusinessUnitId, 0, 1, cancellationToken)).Itens.FirstOrDefault(l => l.Execucao.Id == execucao.Id);
        return Dto(linha ?? new EstadoDiarioExecucaoLinha(execucao, null));
    }

    private DateTime? Desde(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)
            || !DateTime.TryParseExact(texto.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
            || data.Date > clock.Now.Date)
            return null;
        return data.Date;
    }

    private Error ErroDaData(string? texto)
    {
        var mensagem = string.IsNullOrWhiteSpace(texto) ? EstadoDiarioMessages.EncerradosDesdeObrigatorio
            : DateTime.TryParseExact(texto.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? EstadoDiarioMessages.EncerradosDesdeFutura
            : EstadoDiarioMessages.EncerradosDesdeInvalido;
        return Error.Validation(mensagem, "encerrados_desde");
    }

    private static int Lotes(int ciclos) => (ciclos + EstadoDiarioMessages.TamanhoDoLote - 1) / EstadoDiarioMessages.TamanhoDoLote;

    private static IEnumerable<int> LerIds(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<int[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Celula(string valor)
    {
        var texto = valor.Length > 0 && valor[0] is '=' or '+' or '-' or '@' ? "'" + valor : valor;
        return texto.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{texto.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : texto;
    }
}
