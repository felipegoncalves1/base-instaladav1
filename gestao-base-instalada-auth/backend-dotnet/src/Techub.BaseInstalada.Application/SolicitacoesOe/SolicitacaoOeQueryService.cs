using System.Globalization;
using System.Text;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Export;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>
/// Fila de Solicitações do OE (bloco B13 — ABI-02): a lista com os filtros, os contadores do topo (filtros rápidos), os três modos (Por Projeto —
/// padrão —, Por ciclo e Todas), a exportação CSV, o resumo do menu e do cartão da página Início e o aviso na tela do ciclo. Segue a
/// <b>abrangência</b> do usuário, e não o Projeto ativo (exceção da CTX-03 — <see cref="ProjetoContextoModo.Abrangencia"/>): o filtro de Projeto começa
/// no Projeto ativo na tela e pode ser trocado ou limpo. A solicitação com dois Projetos (o proposto e o do ciclo) aparece só se os dois estão na
/// abrangência; a de Projeto que não existe na aplicação, só para quem vê todos os Projetos da empresa (inclusive o administrador global).
/// </summary>
public sealed class SolicitacaoOeQueryService(
    ISolicitacaoOeRepository repository,
    ICurrentOperationalScope scope,
    CicloQueryService ciclos,
    IClock clock)
{
    /// <summary>Linhas no modo Todas (página).</summary>
    public const int PageSizePadrao = 20;

    /// <summary>Linhas nos modos agrupados (a fila inteira até este limite; acima, a tela pede para filtrar).</summary>
    public const int LimiteAgrupado = 500;

    /// <summary>Linhas da exportação CSV.</summary>
    public const int LimiteExportacao = 10_000;

    public async Task<SolicitacaoOeFilaDto> ListAsync(SolicitacaoOeFilaQuery query, CancellationToken cancellationToken = default)
    {
        var modo = SolicitacaoOeModoFila.Resolver(query.Modo);
        var page = Paging.ResolvePage(NodeCompat.ParseInt(query.Page));
        var pageSize = Paging.ResolvePageSize(NodeCompat.ParseInt(query.PageSize), PageSizePadrao);
        var vazio = new SolicitacaoOeContadoresDto(0, 0, 0, 0, 0, 0);
        if (scope.HasNoProjectAccess()) return new SolicitacaoOeFilaDto(modo, vazio, 0, page, pageSize, false, [], []);
        var filtro = await FiltroAsync(query, cancellationToken);
        if (filtro is null) return new SolicitacaoOeFilaDto(modo, vazio, 0, page, pageSize, false, [], []);

        var contadores = await repository.ContarAsync(filtro, cancellationToken);
        var agora = filtro.Agora;
        if (modo == SolicitacaoOeModoFila.Todas)
        {
            var (linhas, total) = await repository.ListAsync(filtro, Paging.Offset(page, pageSize), pageSize, cancellationToken);
            return new SolicitacaoOeFilaDto(modo, contadores, total, page, pageSize, false, [], [.. linhas.Select(l => Item(l, agora))]);
        }

        var (todas, totalAgrupado) = await repository.ListAsync(filtro, 0, LimiteAgrupado, cancellationToken);
        var itens = todas.Select(l => (Linha: l, Item: Item(l, agora))).ToList();
        var grupos = (modo == SolicitacaoOeModoFila.Projeto ? itens.GroupBy(x => ChaveProjeto(x.Linha)) : itens.GroupBy(x => ChaveCiclo(x.Linha)))
            .Select(g => Grupo(modo, g.Key, g.Select(x => x.Linha).ToList(), g.Select(x => x.Item).ToList()))
            .OrderByDescending(g => g.Contadores.Atrasadas > 0)
            .ThenBy(g => g.Itens.Min(i => i.AbertaEm))
            .ThenBy(g => g.Titulo, StringComparer.CurrentCulture)
            .ToList();
        return new SolicitacaoOeFilaDto(modo, contadores, totalAgrupado, 1, LimiteAgrupado, totalAgrupado > LimiteAgrupado, grupos, []);
    }

    /// <summary>Resumo para o menu (Aguardando análise e Em reanálise) e o cartão da página Início (Aguardando análise e Atrasadas), na abrangência.</summary>
    public async Task<SolicitacaoOeResumoDto> ResumoAsync(CancellationToken cancellationToken = default)
    {
        if (scope.HasNoProjectAccess()) return new SolicitacaoOeResumoDto(0, 0, 0);
        var filtro = new SolicitacaoOeFiltro { Abrangencia = scope.ProjectRestriction(), Agora = clock.Now };
        var contadores = await repository.ContarAsync(filtro, cancellationToken);
        // Bloco B14: as próximas a analisar (o cartão da página Início leva direto à análise — ABI-03).
        var (proximas, _) = await repository.ListAsync(filtro with
        {
            Situacoes = [SolicitacaoOeSituacao.AguardandoAnalise, SolicitacaoOeSituacao.EmReanalise],
        }, 0, 3, cancellationToken);
        return new SolicitacaoOeResumoDto(contadores.AguardandoAnalise, contadores.EmReanalise, contadores.Atrasadas)
        {
            Proximas = proximas.Select(l => new SolicitacaoOeProximaDto(l.Id, l.NumeroSolicitacao, SolicitacaoOeTipo.Label(l.TipoOperacao),
                SolicitacaoOeSituacao.Label(l.Situacao), SolicitacaoOeIndicador.IdadeEmDias(l.AbertaEm, filtro.Agora),
                SolicitacaoOeIndicador.EstaAtrasada(l.Situacao, l.AbertaEm, filtro.Agora))).ToList(),
        };
    }

    /// <summary>A lista filtrada em CSV (UTF-8 com BOM, separador ";"), com as colunas da fila; até 10.000 linhas.</summary>
    public async Task<Result<ExportFile>> ExportCsvAsync(SolicitacaoOeFilaQuery query, CancellationToken cancellationToken = default)
    {
        var linhas = new List<SolicitacaoOeItemDto>();
        if (!scope.HasNoProjectAccess() && await FiltroAsync(query, cancellationToken) is { } filtro)
        {
            var (encontradas, total) = await repository.ListAsync(filtro, 0, LimiteExportacao, cancellationToken);
            if (total > LimiteExportacao)
                return new Error(ErrorType.Validation, $"A exportação tem {total} linhas, acima do limite de {LimiteExportacao}. Refine os filtros.",
                    "EXPORT_TOO_LARGE");
            linhas.AddRange(encontradas.Select(l => Item(l, filtro.Agora)));
        }

        var csv = new StringBuilder();
        string[] cabecalho = ["Nº / versão", "Tipo", "Ativo", "Ciclo", "Projeto / Contrato", "Loja", "Aberta em", "Idade (dias)", "Responsável no OE",
            "Situação", "Decidida por / em"];
        csv.AppendLine(string.Join(';', cabecalho.Select(Celula)));
        foreach (var i in linhas)
        {
            var situacao = string.Join(" | ", new[] { i.SituacaoRotulo }.Concat(i.Indicadores.Select(x => x.Rotulo))
                .Concat(i.RespostaSituacao is { } r ? [$"Resposta ao OE: {SolicitacaoOeResposta.Label(r)}"] : []));
            string[] valores =
            [
                $"{i.NumeroSolicitacao} / v{i.Versao}",
                i.TipoRotulo,
                i.NumeroSerie ?? string.Empty,
                string.Join(" · ", new[] { i.CicloCodigo, i.IdCicloOe is { } oe ? $"OE {oe}" : null }.Where(x => x is not null)),
                string.Join(" / ", new[] { i.ProjetoCodigo, i.NumeroContrato }.Where(x => x is not null)),
                string.Join(" — ", new[] { i.LojaCodigoTerceiros, i.LojaNome }.Where(x => x is not null)),
                i.AbertaEm.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                i.IdadeDias.ToString(CultureInfo.InvariantCulture),
                i.ResponsavelOeNome,
                situacao,
                i.DecididaEm is { } em ? $"{i.DecididaPorNome ?? "—"} em {em.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}" : string.Empty,
            ];
            csv.AppendLine(string.Join(';', valores.Select(Celula)));
        }
        var conteudo = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        var nome = $"solicitacoes-oe-{clock.Now.ToString("yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture)}.csv";
        return new ExportFile(nome, "text/csv; charset=utf-8", conteudo);
    }

    /// <summary>
    /// O aviso na tela do ciclo (ABI-02): as solicitações não decididas do ciclo ou do Ativo dele, com o texto "Há Solicitação do OE em análise para este
    /// ciclo: nº {Nº} ({tipo})". Segue as regras do próprio ciclo (Projeto ativo, como o detalhe): o ciclo fora do contexto = 403; inexistente = 404.
    /// O aviso não bloqueia nada.
    /// </summary>
    public async Task<Result<IReadOnlyList<SolicitacaoOeDoCicloDto>>> DoCicloAsync(int cicloId, CancellationToken cancellationToken = default)
    {
        var verificado = await ciclos.VerificarCicloAsync(cicloId, cancellationToken);
        if (verificado.IsFailure) return verificado.Error!;
        var linhas = await repository.ListNaoDecididasDoCicloAsync(cicloId, cancellationToken);
        return linhas.Select(l => new SolicitacaoOeDoCicloDto(l.Id, l.NumeroSolicitacao, l.VersaoVigente, l.TipoOperacao,
            SolicitacaoOeTipo.Label(l.TipoOperacao), l.Situacao, SolicitacaoOeSituacao.Label(l.Situacao),
            SolicitacaoOeMessages.AvisoNoCiclo(l.NumeroSolicitacao, SolicitacaoOeTipo.Label(l.TipoOperacao)))).ToList();
    }

    /// <summary>Os filtros da tela resolvidos; nulo = nada a mostrar (o Projeto filtrado não existe na empresa).</summary>
    private async Task<SolicitacaoOeFiltro?> FiltroAsync(SolicitacaoOeFilaQuery query, CancellationToken cancellationToken)
    {
        string? projetoCodigo = Texto(query.ProjetoCodigo)?.ToUpperInvariant();
        if (NodeCompat.ParseInt(query.ProjetoId) is > 0 and var projetoId)
        {
            projetoCodigo = await repository.FindProjetoCodigoAsync(projetoId, cancellationToken);
            if (projetoCodigo is null) return null;
        }
        return new SolicitacaoOeFiltro
        {
            Situacoes = Situacoes(query.Situacao),
            Tipos = Lista(query.Tipo)?.Select(t => t.ToUpperInvariant()).Where(SolicitacaoOeTipo.IsValid).ToList(),
            Indicador = Texto(query.Indicador)?.ToUpperInvariant() is { } indicador && SolicitacaoOeIndicador.IsValid(indicador) ? indicador : null,
            ProjetoCodigo = projetoCodigo,
            Contrato = Texto(query.Contrato),
            Loja = Texto(query.Loja),
            Ciclo = Texto(query.Ciclo),
            NumeroSerie = Ativo.NormalizarNumeroSerie(Texto(query.NumeroSerie)),
            Numero = Texto(query.Numero),
            Busca = Texto(query.Busca),
            AbertaDe = Dia(query.AbertaDe),
            AbertaAteExclusivo = Dia(query.AbertaAte)?.AddDays(1),
            SomenteAtrasadas = Texto(query.SomenteAtrasadas) is "1" or "true" or "sim",
            Abrangencia = scope.ProjectRestriction(),
            Agora = clock.Now,
        };
    }

    /// <summary>Ausente = o padrão da fila (Aguardando análise, Em reanálise, Aguardando correção no OE e Conflito de versão); <c>todas</c> = sem filtro.</summary>
    private static IReadOnlyList<string>? Situacoes(string? valor)
    {
        var texto = Texto(valor);
        if (texto is null) return SolicitacaoOeSituacao.PadraoDaFila;
        if (texto.Equals("todas", StringComparison.OrdinalIgnoreCase)) return null;
        var lista = Lista(texto)!.Select(s => s.ToUpperInvariant()).Where(SolicitacaoOeSituacao.IsValid).ToList();
        return lista.Count == 0 ? SolicitacaoOeSituacao.PadraoDaFila : lista;
    }

    private static SolicitacaoOeItemDto Item(SolicitacaoOeLinha l, DateTime agora)
    {
        var atrasada = SolicitacaoOeIndicador.EstaAtrasada(l.Situacao, l.AbertaEm, agora);
        var indicadores = new List<SolicitacaoOeIndicadorDto>();
        void Indicador(bool presente, string codigo)
        {
            if (presente) indicadores.Add(new SolicitacaoOeIndicadorDto(codigo, SolicitacaoOeIndicador.Label(codigo)));
        }
        Indicador(atrasada, SolicitacaoOeIndicador.Atrasada);
        Indicador(l.Bloqueada, SolicitacaoOeIndicador.BloqueadaDependencia);
        Indicador(l.Obsoleta, SolicitacaoOeIndicador.Obsoleta);
        Indicador(l.CadastroAusente, SolicitacaoOeIndicador.CadastroAusente);
        Indicador(l.AlteradaNaBaseInstalada, SolicitacaoOeIndicador.AlteradaNaBaseInstalada);
        Indicador(l.RespostaSituacao == SolicitacaoOeResposta.FalhaEntrega, SolicitacaoOeIndicador.FalhaEntrega);
        Indicador(l.ConflitoSituacao == SolicitacaoOeConflito.EmConciliacao, SolicitacaoOeIndicador.EmConciliacao);
        Indicador(l.ConflitoSituacao == SolicitacaoOeConflito.PendenteRegularizacao, SolicitacaoOeIndicador.PendenteRegularizacao);
        Indicador(l.NovaVersaoAposCorrecao, SolicitacaoOeIndicador.NovaVersaoAposCorrecao);

        // Na Inclusão de ciclo, só o ID do Ciclo no OE (o ciclo ainda não existe na aplicação).
        var inclusao = l.TipoOperacao == SolicitacaoOeTipo.InclusaoCiclo;
        return new SolicitacaoOeItemDto(l.Id, l.NumeroSolicitacao, l.VersaoVigente, l.VersaoDecidida, l.TipoOperacao, SolicitacaoOeTipo.Label(l.TipoOperacao),
            l.Situacao, SolicitacaoOeSituacao.Label(l.Situacao), l.CicloAtivoId ?? l.AtivoIdPorSerie, l.NumeroSerie,
            inclusao ? null : l.CicloId, inclusao ? null : l.CicloCodigo, l.IdCicloOe, l.ProjetoId, l.ProjetoCodigo, l.ProjetoNome, l.NumeroContrato,
            l.LojaCodigoTerceiros, l.ClienteNomeFantasia ?? l.LojaNome, l.AbertaEm, SolicitacaoOeIndicador.IdadeEmDias(l.AbertaEm, agora), atrasada,
            l.ResponsavelOeNome, indicadores, l.RespostaSituacao, l.ConflitoSituacao, l.DecididaPorNome, l.DecididaEm, l.MotivoReanalise,
            l.SolicitacaoRelacionada);
    }

    private static string ChaveProjeto(SolicitacaoOeLinha l) => l.ProjetoCodigo is { } codigo ? $"projeto:{codigo}" : "projeto:";

    /// <summary>O ciclo da aplicação; sem ele (Inclusão de ciclo, ou ciclo não encontrado), o ID do Ciclo no OE do item principal.</summary>
    private static string ChaveCiclo(SolicitacaoOeLinha l) =>
        l.TipoOperacao != SolicitacaoOeTipo.InclusaoCiclo && l.CicloId is { } id ? $"ciclo:{id}" : $"oe:{l.IdCicloOe}";

    private static SolicitacaoOeGrupoDto Grupo(string modo, string chave, IReadOnlyList<SolicitacaoOeLinha> linhas, IReadOnlyList<SolicitacaoOeItemDto> itens)
    {
        var primeira = linhas[0];
        var contadores = new SolicitacaoOeContadoresGrupoDto(
            itens.Count(i => i.Situacao == SolicitacaoOeSituacao.AguardandoAnalise),
            itens.Count(i => i.Situacao == SolicitacaoOeSituacao.EmReanalise),
            itens.Count(i => i.Atrasada));
        if (modo == SolicitacaoOeModoFila.Projeto)
        {
            if (primeira.ProjetoCodigo is null) return new SolicitacaoOeGrupoDto(chave, "Sem Projeto informado", null, true, itens.Count, contadores, itens);
            var naoCadastrado = primeira.ProjetoId is null;
            var titulo = naoCadastrado
                ? $"{primeira.ProjetoCodigo} — não cadastrado na Base Instalada"
                : $"{primeira.ProjetoCodigo} — {primeira.ProjetoNome}";
            return new SolicitacaoOeGrupoDto(chave, titulo, null, naoCadastrado, itens.Count, contadores, itens);
        }
        var doOe = chave.StartsWith("oe:", StringComparison.Ordinal);
        var tituloCiclo = doOe ? $"ID do Ciclo no OE {primeira.IdCicloOe}" : primeira.CicloCodigo ?? $"Ciclo {primeira.CicloId}";
        var subtitulo = primeira.NumeroSerie is { } serie ? $"Número de série {serie}" : null;
        return new SolicitacaoOeGrupoDto(chave, tituloCiclo, subtitulo, doOe, itens.Count, contadores, itens);
    }

    private static string? Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static List<string>? Lista(string? valor) =>
        Texto(valor)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static DateTime? Dia(string? valor) =>
        Texto(valor) is { } texto && DateTime.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ? dia : null;

    /// <summary>Célula CSV: entre aspas quando tem separador, aspas ou quebra de linha; fórmula (=, +, -, @) neutralizada com apóstrofo.</summary>
    private static string Celula(string valor)
    {
        var texto = valor.Length > 0 && valor[0] is '=' or '+' or '-' or '@' ? "'" + valor : valor;
        return texto.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{texto.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : texto;
    }
}
