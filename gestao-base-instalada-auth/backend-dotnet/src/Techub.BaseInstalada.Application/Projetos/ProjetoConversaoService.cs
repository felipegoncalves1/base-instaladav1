using System.Globalization;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Projetos;

// ── Relatórios (as mesmas regras do SQL da migration B03_Projetos) ─────────────────────────────────────────────────────

/// <summary>Item do relatório: o projeto e os motivos (códigos e descrições).</summary>
public sealed record ProjetoConversaoItemDto(int Id, int BusinessUnitId, string? EmpresaCodigo, string CodigoProjeto, string NomeProjeto, string? Segmento,
    string Status, bool Excluido, IReadOnlyList<string> Motivos, IReadOnlyList<string> DescricaoMotivos);

/// <summary>Relatório da conversão do Segmento (PRJ-01): situação, quantos valores vão para a forma da lista e as pendências.</summary>
public sealed record ProjetoSegmentoRelatorioDto(bool ConversaoExecutada, string? ConversaoExecutadaEm, int AConverter,
    IReadOnlyList<ProjetoConversaoItemDto> Pendencias);

/// <summary>Relatório da conversão das situações (PRJ-03): situação, os projetos de cada caso e as pendências (a conversão só roda sem elas).</summary>
public sealed record ProjetoSituacoesRelatorioDto(bool ConversaoExecutada, string? ConversaoExecutadaEm, IReadOnlyList<ProjetoConversaoItemDto> Casos,
    IReadOnlyList<ProjetoConversaoItemDto> Pendencias);

/// <summary>Resultado de uma conversão acionada pela Api.</summary>
public sealed record ProjetoConversaoResultadoDto(int ProjetosConvertidos, int PermaneceramExcluidos, string ExecutadaEm);

/// <summary>Motivos e casos dos relatórios das conversões.</summary>
public static class ProjetoConversaoMotivo
{
    // PRJ-01 (Segmento) — pendência
    public const string SegmentoForaDaLista = "SEGMENTO_FORA_DA_LISTA";

    // PRJ-03 — pendências (sobre os não excluídos)
    public const string NomeRepetido = "NOME_REPETIDO";
    public const string CodigoTamanho = "CODIGO_TAMANHO";
    public const string CodigoRepetido = "CODIGO_REPETIDO";
    public const string SemDataInicio = "SEM_DATA_INICIO";

    // PRJ-03 — casos
    public const string ConcluidoEncerrado = "CONCLUIDO_ENCERRADO";
    public const string PausadoBloqueado = "PAUSADO_BLOQUEADO";
    public const string ExcluidoInativo = "EXCLUIDO_INATIVO";
    public const string CodigoMaiusculas = "CODIGO_MAIUSCULAS";
    public const string PermaneceExcluido = "PERMANECE_EXCLUIDO";

    // PRJ-03 — por que o excluído continua excluído
    public const string RepeteCodigo = "REPETE_CODIGO";
    public const string RepeteNome = "REPETE_NOME";

    public static string Descricao(string motivo) => motivo switch
    {
        SegmentoForaDaLista => "Segmento diferente de Corporativo e de Governo",
        NomeRepetido => "Nome repetido na empresa, sem diferenciar maiúsculas",
        CodigoTamanho => $"Código com mais de {Projeto.CodigoMaxLength} caracteres",
        CodigoRepetido => "Código repetido na empresa, sem diferenciar maiúsculas",
        SemDataInicio => "Projeto sem Data de Início",
        ConcluidoEncerrado => "Concluído passa a Encerrado",
        PausadoBloqueado => "Pausado passa a Bloqueado",
        ExcluidoInativo => "Cancelado e excluído pela inativação antiga: passa a Inativo e volta às consultas",
        CodigoMaiusculas => "Código gravado em maiúsculas",
        PermaneceExcluido => "Excluído pela inativação antiga: continua excluído",
        RepeteCodigo => "repete o código de outro Projeto da empresa",
        RepeteNome => "repete o nome de outro Projeto da empresa",
        _ => motivo,
    };
}

/// <summary>
/// Relatório da conversão do Segmento (PRJ-01): os Projetos não excluídos com Segmento diferente de "Corporativo" e de "Governo", sem diferenciar
/// maiúsculas e acentos (são corrigidos na tela antes da conversão, sem valor inventado). A conversão grava na forma da lista o valor igual a um da
/// lista (em todos os projetos, inclusive os excluídos) e só roda sem pendência.
/// </summary>
public static class ProjetoSegmentoRelatorio
{
    public sealed record Resultado(IReadOnlyList<int> AConverter, IReadOnlyList<ProjetoConversaoItemDto> Pendencias);

    public static Resultado Gerar(IEnumerable<ProjetoConversaoRow> projetos)
    {
        var lista = projetos.OrderBy(p => p.BusinessUnitId).ThenBy(p => p.Id).ToList();
        var pendencias = lista
            .Where(p => !p.Excluido && Projeto.TextoOuNulo(p.Segmento) is not null && ProjetoSegmento.NaLista(p.Segmento) is null)
            .Select(p => Item(p, [ProjetoConversaoMotivo.SegmentoForaDaLista]))
            .ToList();
        var aConverter = lista
            .Where(p => p.Segmento is not null && (Projeto.TextoOuNulo(p.Segmento) is null
                                                    || (ProjetoSegmento.NaLista(p.Segmento) is { } naLista && naLista != p.Segmento)))
            .Select(p => p.Id)
            .ToList();
        return new Resultado(aConverter, pendencias);
    }

    internal static ProjetoConversaoItemDto Item(ProjetoConversaoRow p, IReadOnlyList<string> motivos) =>
        new(p.Id, p.BusinessUnitId, p.EmpresaCodigo, p.CodigoProjeto, p.NomeProjeto, p.Segmento, p.Status, p.Excluido, motivos,
            motivos.Select(ProjetoConversaoMotivo.Descricao).ToList());
}

/// <summary>
/// Relatório da conversão das situações (PRJ-03), sem cortar nem inventar valor:
/// <list type="number">
/// <item>Casos: CONCLUIDO vira Encerrado; PAUSADO vira Bloqueado; o Projeto com <c>CANCELADO</c> e <c>deleted_at</c> (a "inativação" antiga) vira
/// Inativo, sem <c>deleted_at</c>; os códigos dos não excluídos vão para maiúsculas.</item>
/// <item>O excluído com <c>CANCELADO</c> continua excluído (e vai ao relatório) quando repete o código ou o nome de um Projeto não excluído da
/// empresa — ou de outro excluído que voltaria junto —, sem diferenciar maiúsculas, ou quando voltaria fora das regras que a conversão aplica no banco
/// (código acima de 10 ou sem Data de Início).</item>
/// <item>Pendências, entre os não excluídos: nome repetido na empresa, código acima de 10, código repetido na empresa (sem diferenciar maiúsculas)
/// e sem Data de Início — corrigidos na tela antes da conversão (o código pela exceção da trava da PRJ-02).</item>
/// </list>
/// A comparação segue <see cref="Projeto.Chave"/> (a do índice único do SQL Server, collation <c>_CI_AI</c>).
/// </summary>
public static class ProjetoSituacoesRelatorio
{
    public sealed record Resultado(
        IReadOnlyList<int> ARestaurar,
        IReadOnlyList<int> PermanecemExcluidos,
        IReadOnlyList<int> AConverter,
        IReadOnlyList<ProjetoConversaoItemDto> Casos,
        IReadOnlyList<ProjetoConversaoItemDto> Pendencias);

    public static Resultado Gerar(IEnumerable<ProjetoConversaoRow> projetos)
    {
        var lista = projetos.OrderBy(p => p.BusinessUnitId).ThenBy(p => p.Id).ToList();
        var naoExcluidos = lista.Where(p => !p.Excluido).ToList();
        var candidatos = lista.Where(p => p.Excluido && p.Status == ProjetoStatus.Cancelado).ToList();

        // Quem fica com cada código/nome depois da conversão: os não excluídos e os candidatos a voltar.
        var codigos = naoExcluidos.Concat(candidatos).GroupBy(p => (p.BusinessUnitId, Projeto.Chave(p.CodigoProjeto))).ToDictionary(g => g.Key, g => g.Count());
        var nomes = naoExcluidos.Concat(candidatos).GroupBy(p => (p.BusinessUnitId, Projeto.Chave(p.NomeProjeto))).ToDictionary(g => g.Key, g => g.Count());

        var restaurar = new List<int>();
        var permanecem = new Dictionary<int, List<string>>();
        foreach (var c in candidatos)
        {
            var motivos = new List<string>();
            if (codigos[(c.BusinessUnitId, Projeto.Chave(c.CodigoProjeto))] > 1) motivos.Add(ProjetoConversaoMotivo.RepeteCodigo);
            if (nomes[(c.BusinessUnitId, Projeto.Chave(c.NomeProjeto))] > 1) motivos.Add(ProjetoConversaoMotivo.RepeteNome);
            if (c.CodigoProjeto.Length > Projeto.CodigoMaxLength) motivos.Add(ProjetoConversaoMotivo.CodigoTamanho);
            if (!c.TemDataInicio) motivos.Add(ProjetoConversaoMotivo.SemDataInicio);
            if (motivos.Count == 0) restaurar.Add(c.Id);
            else permanecem[c.Id] = motivos;
        }

        var codigosAtivos = naoExcluidos.GroupBy(p => (p.BusinessUnitId, Projeto.Chave(p.CodigoProjeto))).ToDictionary(g => g.Key, g => g.Count());
        var nomesAtivos = naoExcluidos.GroupBy(p => (p.BusinessUnitId, Projeto.Chave(p.NomeProjeto))).ToDictionary(g => g.Key, g => g.Count());
        var pendencias = new List<ProjetoConversaoItemDto>();
        foreach (var p in naoExcluidos)
        {
            var motivos = new List<string>();
            if (nomesAtivos[(p.BusinessUnitId, Projeto.Chave(p.NomeProjeto))] > 1) motivos.Add(ProjetoConversaoMotivo.NomeRepetido);
            if (p.CodigoProjeto.Length > Projeto.CodigoMaxLength) motivos.Add(ProjetoConversaoMotivo.CodigoTamanho);
            if (codigosAtivos[(p.BusinessUnitId, Projeto.Chave(p.CodigoProjeto))] > 1) motivos.Add(ProjetoConversaoMotivo.CodigoRepetido);
            if (!p.TemDataInicio) motivos.Add(ProjetoConversaoMotivo.SemDataInicio);
            if (motivos.Count > 0) pendencias.Add(ProjetoSegmentoRelatorio.Item(p, motivos));
        }

        var casos = new List<ProjetoConversaoItemDto>();
        var aConverter = new List<int>();
        var restaurarSet = restaurar.ToHashSet();
        foreach (var p in lista)
        {
            var motivos = new List<string>();
            if (p.Status == ProjetoStatus.Concluido) motivos.Add(ProjetoConversaoMotivo.ConcluidoEncerrado);
            if (p.Status == ProjetoStatus.Pausado) motivos.Add(ProjetoConversaoMotivo.PausadoBloqueado);
            if (restaurarSet.Contains(p.Id)) motivos.Add(ProjetoConversaoMotivo.ExcluidoInativo);
            if ((!p.Excluido || restaurarSet.Contains(p.Id)) && !string.Equals(p.CodigoProjeto, p.CodigoProjeto.ToUpperInvariant(), StringComparison.Ordinal))
                motivos.Add(ProjetoConversaoMotivo.CodigoMaiusculas);
            if (motivos.Count > 0) aConverter.Add(p.Id);
            if (permanecem.TryGetValue(p.Id, out var porque)) motivos.AddRange([ProjetoConversaoMotivo.PermaneceExcluido, .. porque]);
            if (motivos.Count > 0) casos.Add(ProjetoSegmentoRelatorio.Item(p, motivos));
        }

        return new Resultado(restaurar, [.. permanecem.Keys.Order()], aConverter, casos, pendencias);
    }

    /// <summary>A situação depois da conversão (CONCLUIDO → Encerrado, PAUSADO → Bloqueado, o excluído que volta → Inativo).</summary>
    public static string NovaSituacao(string status, bool restaurar) =>
        restaurar ? ProjetoStatus.Inativo
        : status == ProjetoStatus.Concluido ? ProjetoStatus.Encerrado
        : status == ProjetoStatus.Pausado ? ProjetoStatus.Bloqueado
        : status;
}

// ── Execução ─────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Conversões dos projetos atuais (bloco B03). Rodam como migração (<c>B03_Projetos</c>) quando o relatório está sem pendência; com pendência, a
/// migração não converte e o administrador global, depois de corrigir na tela, aciona a conversão por aqui — que confere o relatório de novo e, com
/// pendência, não roda e indica o relatório (409, as pendências nos detalhes):
/// <list type="bullet">
/// <item><b>Segmento (PRJ-01):</b> o valor igual a Corporativo ou Governo (sem diferenciar maiúsculas e acentos) vai para a forma da lista (trilha
/// <c>conversao_segmento_projeto</c>); marca <c>PROJETOS_SEGMENTO_PRJ01</c>.</item>
/// <item><b>Situações (PRJ-03):</b> os casos do <see cref="ProjetoSituacoesRelatorio"/> (trilha <c>conversao_projeto</c> por projeto), as regras da
/// PRJ-01 aplicadas no banco (CHECK das cinco situações, código até 10 e Data de Início obrigatória para os não excluídos e o índice único do nome);
/// marca <c>PROJETOS_CONVERSAO_PRJ03</c>.</item>
/// </list>
/// </summary>
public sealed class ProjetoConversaoService(
    IProjetoConversaoRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Chave de <c>system_configs</c> gravada quando a conversão do Segmento roda (valor: data e hora).</summary>
    public const string SegmentoMarca = "PROJETOS_SEGMENTO_PRJ01";

    /// <summary>Chave de <c>system_configs</c> gravada quando a conversão das situações roda (valor: data e hora).</summary>
    public const string SituacoesMarca = "PROJETOS_CONVERSAO_PRJ03";

    // ── Segmento (PRJ-01) ──

    public async Task<ProjetoSegmentoRelatorioDto> RelatorioSegmentoAsync(CancellationToken cancellationToken = default)
    {
        var marca = await repository.FindMarcaAsync(SegmentoMarca, cancellationToken);
        var relatorio = ProjetoSegmentoRelatorio.Gerar(await repository.ListAsync(cancellationToken));
        return new ProjetoSegmentoRelatorioDto(marca is not null, marca, marca is null ? relatorio.AConverter.Count : 0, relatorio.Pendencias);
    }

    public async Task<Result<ProjetoConversaoResultadoDto>> ConverterSegmentoAsync(CancellationToken cancellationToken = default)
    {
        if (await repository.FindMarcaAsync(SegmentoMarca, cancellationToken) is not null)
            return new Error(ErrorType.Conflict, ProjetoMessages.SegmentoJaExecutado, "CONVERSION_ALREADY_EXECUTED");

        var relatorio = ProjetoSegmentoRelatorio.Gerar(await repository.ListAsync(cancellationToken));
        if (relatorio.Pendencias.Count > 0) return Bloqueada(ProjetoMessages.SegmentoBloqueado, relatorio.Pendencias);

        var executadaEm = clock.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var convertidos = 0;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var projeto in await repository.ListParaConverterAsync(relatorio.AConverter, ct))
            {
                var novo = ProjetoSegmento.NaLista(projeto.Segmento);
                repository.AddAuditLog(Audit("conversao_segmento_projeto", projeto, new AuditValues { ["segmento"] = projeto.Segmento },
                    new AuditValues { ["segmento"] = novo, ["justificativa"] = ProjetoMessages.JustificativaConversaoSegmento }));
                projeto.Segmento = novo;
                convertidos++;
            }
            repository.AddMarca(SegmentoMarca, executadaEm);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        return new ProjetoConversaoResultadoDto(convertidos, 0, executadaEm);
    }

    // ── Situações (PRJ-03) ──

    public async Task<ProjetoSituacoesRelatorioDto> RelatorioSituacoesAsync(CancellationToken cancellationToken = default)
    {
        var marca = await repository.FindMarcaAsync(SituacoesMarca, cancellationToken);
        var relatorio = ProjetoSituacoesRelatorio.Gerar(await repository.ListAsync(cancellationToken));
        return new ProjetoSituacoesRelatorioDto(marca is not null, marca, relatorio.Casos, relatorio.Pendencias);
    }

    public async Task<Result<ProjetoConversaoResultadoDto>> ConverterSituacoesAsync(CancellationToken cancellationToken = default)
    {
        if (await repository.FindMarcaAsync(SituacoesMarca, cancellationToken) is not null)
            return new Error(ErrorType.Conflict, ProjetoMessages.SituacoesJaExecutado, "CONVERSION_ALREADY_EXECUTED");

        var relatorio = ProjetoSituacoesRelatorio.Gerar(await repository.ListAsync(cancellationToken));
        if (relatorio.Pendencias.Count > 0) return Bloqueada(ProjetoMessages.SituacoesBloqueado, relatorio.Pendencias);

        var executadaEm = clock.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var restaurar = relatorio.ARestaurar.ToHashSet();
        var convertidos = 0;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var projeto in await repository.ListParaConverterAsync(relatorio.AConverter, ct))
            {
                var volta = restaurar.Contains(projeto.Id);
                var antes = new AuditValues
                {
                    ["status"] = projeto.Status,
                    ["codigo_projeto"] = projeto.CodigoProjeto,
                    ["deleted_at"] = projeto.DeletedAt?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                };
                var excluidoQueContinua = projeto.DeletedAt is not null && !volta;
                projeto.Status = ProjetoSituacoesRelatorio.NovaSituacao(projeto.Status, volta);
                if (!excluidoQueContinua) projeto.CodigoProjeto = projeto.CodigoProjeto.ToUpperInvariant();
                if (volta) projeto.DeletedAt = null;
                repository.AddAuditLog(Audit("conversao_projeto", projeto, antes, new AuditValues
                {
                    ["status"] = projeto.Status,
                    ["codigo_projeto"] = projeto.CodigoProjeto,
                    ["deleted_at"] = projeto.DeletedAt?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                    ["justificativa"] = ProjetoMessages.JustificativaConversaoSituacoes,
                }));
                convertidos++;
            }
            repository.AddMarca(SituacoesMarca, executadaEm);
            await unitOfWork.SaveChangesAsync(ct);
            await repository.AplicarRegrasNoBancoAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        return new ProjetoConversaoResultadoDto(convertidos, relatorio.PermanecemExcluidos.Count, executadaEm);
    }

    private static Error Bloqueada(string message, IReadOnlyList<ProjetoConversaoItemDto> pendencias) =>
        new(ErrorType.Conflict, message, "CONVERSION_BLOCKED_BY_REPORT",
            pendencias.Select(i => ErrorDetail.Of(("code", "PROJETO_COM_PENDENCIA"), ("id", i.Id), ("empresa", i.EmpresaCodigo),
                ("projeto", i.CodigoProjeto), ("motivos", string.Join("; ", i.DescricaoMotivos)))).ToList());

    private Domain.Auditoria.AuditLog Audit(string action, Projeto projeto, AuditValues oldValues, AuditValues newValues) =>
        direct.FromEntry(new AuditEntry(action, "projetos", AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = projeto.BusinessUnitId,
            RecordId = projeto.Id,
            OldValues = oldValues,
            NewValues = newValues,
        });
}
