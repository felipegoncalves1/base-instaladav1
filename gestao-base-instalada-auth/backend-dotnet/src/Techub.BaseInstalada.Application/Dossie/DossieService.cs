using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Dossie;

/// <summary>
/// Dossiê do ativo e do contrato (DossieService do Node; só leitura). Escopo por projeto do <c>applyScopeFilter</c> do Node nos ciclos
/// listados: GLOBAL_BU = todos; PROJECT_RESTRICTED sem projeto = nenhum; com projetos = os deles e os ciclos sem projeto (Node de 30/11,
/// como a listagem). As contagens do contrato, a última movimentação do ativo, os eventos e a trilha não olham o escopo, como lá.
/// <para>
/// Bloco B09 (AJ-CTR-02): o dossiê do contrato é uma leitura de Contrato e segue o Projeto ativo (com "Todos os Projetos", a abrangência) — fora do
/// contexto, 403 com a negação na trilha (a resposta continua <c>{ error }</c>, como a rota sempre respondeu); os ciclos listados ficam no contexto. O
/// dossiê do ativo continua pela abrangência: o Ativo é da empresa, sem o filtro do Projeto ativo (AJ-BI-02).
/// </para>
/// </summary>
public sealed class DossieService(IDossieRepository repository, ICurrentBusinessUnit currentBusinessUnit, ICurrentOperationalScope currentScope,
    IClock clock, ProjetoContextoGuard projetoContexto)
{
    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");

    private OperationalScope Scope => currentScope.Scope
        ?? throw new InvalidOperationException("Escopo operacional não definido: a rota precisa de [RequirePermission].");

    /// <summary><c>applyScopeFilter</c>: nulo = sem restrição; senão os projetos permitidos (vazio = nada).</summary>
    private IReadOnlyCollection<int>? Projetos => Scope.IsGlobalBuAccess ? null : Scope.AllowedProjectIds;

    /// <summary>GET /api/v1/ativos/:id/dossie. <paramref name="ativoId"/> nulo = id que nunca casa (não inteiro).</summary>
    public async Task<Result<DossieAtivoResponse>> GetAtivoAsync(int? ativoId, CancellationToken cancellationToken = default)
    {
        var bu = BusinessUnitId;
        var ativo = ativoId is { } id ? await repository.GetAtivoAsync(bu, id, cancellationToken) : null;
        if (ativo is null) return Error.NotFound(DossieMessages.AtivoNaoEncontrado);

        var ciclos = await repository.ListCiclosDoAtivoAsync(bu, ativo.Id, Projetos, cancellationToken);
        var ultimaMovimentacao = await repository.UltimaMovimentacaoAsync(bu, ativo.Id, cancellationToken);
        var anexos = await repository.CountAnexosAsync(bu, ciclos.Select(c => c.Id).ToList(), cancellationToken);
        var historico = ciclos.Select(c => c with { TotalAnexos = anexos.GetValueOrDefault(c.Id) }).ToList();

        // "Ciclo atual" = o primeiro não encerrado (situação ATIVO); "ciclos ativos" = status ATIVO (D-15).
        var cicloAtual = historico.FirstOrDefault(c => c.Situacao == CicloSituacao.Ativo);
        var summary = new DossieAtivoSummaryDto(historico.Count, historico.Count(c => c.Status == CicloStatus.Ativo), cicloAtual is not null,
            cicloAtual?.ClienteNome, cicloAtual?.NomeProjeto, cicloAtual?.NumeroContrato,
            cicloAtual is null ? null : NomeDaLoja(cicloAtual.ClienteCodigoTerceiros, cicloAtual.ClienteNomeFantasia), ultimaMovimentacao,
            cicloAtual?.Status);

        var relacionamentos = new DossieRelacionamentosDto(
            UniqueBy(historico, c => c.ClienteId, c => new DossieClienteRefDto(c.ClienteId!.Value, c.ClienteNome)),
            UniqueBy(historico, c => c.ProjetoId, c => new DossieProjetoRefDto(c.ProjetoId!.Value, c.CodigoProjeto, c.NomeProjeto)),
            UniqueBy(historico, c => c.ContratoId, c => new DossieContratoRefDto(c.ContratoId!.Value, c.NumeroContrato)),
            UniqueBy(historico, c => c.ClienteId,
                c => new DossieLojaRefDto(c.ClienteId!.Value, c.ClienteCodigoTerceiros, c.ClienteNomeFantasia, c.ClienteCidade, c.ClienteUf)));

        var eventos = await repository.ListEventosAsync(bu, ativo.Id, null, cancellationToken);
        var auditoria = await repository.ListAuditoriaAsync("ativos", ativo.Id, cancellationToken);
        return new DossieAtivoResponse(ativo, summary, cicloAtual, historico, relacionamentos, eventos, auditoria);
    }

    /// <summary>GET /api/v1/contratos/:id/dossie. <paramref name="contratoId"/> nulo = id que nunca casa (não inteiro).</summary>
    public async Task<Result<DossieContratoResponse>> GetContratoAsync(int? contratoId, CancellationToken cancellationToken = default)
    {
        var bu = BusinessUnitId;
        var contrato = contratoId is { } id ? await repository.GetContratoAsync(bu, id, cancellationToken) : null;
        if (contrato is null) return Error.NotFound(DossieMessages.ContratoNaoEncontrado);

        // O projeto do contrato precisa estar no contexto (AJ-CTR-02): o Projeto ativo ou, com "Todos os Projetos", os permitidos (sem nenhum = 403).
        if (await projetoContexto.VerificarAsync(contrato.ProjetoId, ProjetoContextoModo.ProjetoAtivo, "contratos", DossieMessages.ContratoAcessoNegado,
                cancellationToken) is { } negado)
            return negado;

        var ciclos = await repository.ListCiclosDoContratoAsync(bu, contrato.Id, currentScope.ProjetosDoContexto(), cancellationToken);
        var anexos = await repository.CountAnexosAsync(bu, ciclos.Select(c => c.Id).ToList(), cancellationToken);
        var baseInstalada = ciclos.Select(c => c with { TotalAnexos = anexos.GetValueOrDefault(c.Id) }).ToList();
        var stats = await repository.ContratoStatsAsync(bu, contrato.Id, cancellationToken);

        // Math.ceil((data_fim − agora) / 1 dia): data_fim é a meia-noite (horário de São Paulo) do dia gravado.
        long? diasParaVencimento = contrato.DataFim is { } fim
            ? (long)Math.Ceiling((DateTime.SpecifyKind(fim - clock.UtcOffset, DateTimeKind.Utc) - clock.UtcNow).TotalMilliseconds / 86_400_000d)
            : null;
        var summary = new DossieContratoSummaryDto(stats.TotalCiclos, stats.CiclosAtivos, stats.EmImplantacao, stats.EmDevolucao, stats.Devolvidos,
            stats.Clientes, stats.Lojas, diasParaVencimento);

        var clientes = UniqueByWithCount(baseInstalada, c => c.ClienteId, c => c.ClienteNome);
        var lojas = UniqueByWithCount(baseInstalada, c => c.ClienteId, c => NomeDaLoja(c.ClienteCodigoTerceiros, c.ClienteNomeFantasia) ?? c.ClienteNome);
        var eventos = await repository.ListEventosAsync(bu, null, contrato.Id, cancellationToken);
        var auditoria = await repository.ListAuditoriaAsync("contratos", contrato.Id, cancellationToken);
        // Bloco B11 (ABI-13): o Dossiê do Contrato mostra os Aditivos ligados a ele.
        var aditivos = await repository.ListAditivosAsync(bu, contrato.Id, cancellationToken);
        return new DossieContratoResponse(contrato, summary, baseInstalada, clientes, lojas, aditivos, eventos, auditoria);
    }

    /// <summary>A loja como aparece nos dossiês (AJ-BI-01): "Código de Terceiros — Nome Fantasia" (o que houver); nada = nulo.</summary>
    private static string? NomeDaLoja(string? codigo, string? nomeFantasia) =>
        string.Join(" — ", new[] { codigo, nomeFantasia }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } texto ? texto : null;

    /// <summary><c>uniqueBy</c>: primeira ocorrência de cada chave preenchida, na ordem dos ciclos.</summary>
    private static List<TOut> UniqueBy<TIn, TOut>(IEnumerable<TIn> rows, Func<TIn, int?> key, Func<TIn, TOut> map)
    {
        var seen = new HashSet<int>();
        var result = new List<TOut>();
        foreach (var row in rows)
            if (key(row) is { } k && k != 0 && seen.Add(k)) result.Add(map(row));
        return result;
    }

    /// <summary><c>uniqueByWithCount</c>: como o <see cref="UniqueBy{TIn,TOut}"/>, com a quantidade de ciclos de cada chave.</summary>
    private static List<DossieRefComContagemDto> UniqueByWithCount(IReadOnlyList<DossieContratoCicloDto> rows, Func<DossieContratoCicloDto, int?> key,
        Func<DossieContratoCicloDto, string?> nome)
    {
        var counts = rows.Select(key).Where(k => k is not null and not 0).GroupBy(k => k!.Value).ToDictionary(g => g.Key, g => g.Count());
        return UniqueBy(rows, key, r => new DossieRefComContagemDto(key(r)!.Value, nome(r), counts[key(r)!.Value]));
    }
}
