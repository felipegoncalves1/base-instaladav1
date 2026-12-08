using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.SolicitacoesOe;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Solicitações de Conciliação do OE (bloco B13 — ABI-01/ABI-02). As consultas usam os filtros globais (empresa ativa e exclusão lógica) — no
/// recebimento, a empresa é a do Tenant, ativada pelo serviço. Os indicadores calculados ("Bloqueada por dependência", "Cadastro ausente", "Alterada na
/// Base Instalada depois da abertura") são um filtro só (<see cref="Bloqueadas"/>, <see cref="ComCadastroAusente"/>, <see cref="AlteradasNaBaseInstalada"/>),
/// usado no filtro "indicador" e na marcação das linhas da página — a mesma regra nos dois lugares.
/// </summary>
public sealed class SolicitacaoOeRepository(BaseInstaladaDbContext context) : ISolicitacaoOeRepository
{
    private static readonly string[] NaoDecididas = [.. SolicitacaoOeSituacao.NaoDecididas];

    public Task<EmpresaDoTenant?> FindEmpresaPorCodigoAsync(string codigo, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.AsNoTracking().Where(b => b.Code == codigo).OrderBy(b => b.Id)
            .Select(b => new EmpresaDoTenant(b.Id, b.Code, b.Status)).FirstOrDefaultAsync(cancellationToken);

    public Task<SolicitacaoOe?> FindPorNumeroAsync(string numero, CancellationToken cancellationToken = default) =>
        context.SolicitacoesOe.FirstOrDefaultAsync(s => s.NumeroSolicitacao == numero, cancellationToken);

    public Task<SolicitacaoOeVersao?> FindVersaoAsync(int solicitacaoId, int versao, CancellationToken cancellationToken = default) =>
        context.SolicitacaoOeVersoes.FirstOrDefaultAsync(v => v.SolicitacaoId == solicitacaoId && v.Versao == versao, cancellationToken);

    public async Task<IReadOnlyList<SolicitacaoOeReferencia>> ListPorNumerosAsync(IReadOnlyCollection<string> numeros,
        CancellationToken cancellationToken = default)
    {
        var lista = numeros.ToList();
        return await context.SolicitacoesOe.AsNoTracking().Where(s => lista.Contains(s.NumeroSolicitacao))
            .Select(s => new SolicitacaoOeReferencia(s.Id, s.NumeroSolicitacao, s.Situacao, s.VersaoDecidida, s.MotivoDecisao, s.TipoOperacao))
            .ToListAsync(cancellationToken);
    }

    public Task<bool> ExisteDesistenciaParaAsync(string numeroTrocaEndereco, CancellationToken cancellationToken = default) =>
        context.SolicitacoesOe.AnyAsync(s => s.TipoOperacao == SolicitacaoOeTipo.DesistenciaTrocaEndereco
                                             && s.SolicitacaoRelacionada == numeroTrocaEndereco, cancellationToken);

    public Task<string?> FindProjetoCodigoDoCicloAsync(int cicloId, CancellationToken cancellationToken = default) =>
        (from c in context.BaseInstaladaCiclos.AsNoTracking()
         join p in context.Projetos on c.ProjetoId equals p.Id
         where c.Id == cicloId
         select p.CodigoProjeto).FirstOrDefaultAsync(cancellationToken);

    public Task<string?> FindProjetoCodigoAsync(int projetoId, CancellationToken cancellationToken = default) =>
        context.Projetos.AsNoTracking().Where(p => p.Id == projetoId).Select(p => p.CodigoProjeto).FirstOrDefaultAsync(cancellationToken);

    public void Add(SolicitacaoOe solicitacao) => context.SolicitacoesOe.Add(solicitacao);

    public void Add(SolicitacaoOeVersao versao) => context.SolicitacaoOeVersoes.Add(versao);

    public void Add(SolicitacaoOeItem item) => context.SolicitacaoOeItens.Add(item);

    public void Add(SolicitacaoOeDependencia dependencia) => context.SolicitacaoOeDependencias.Add(dependencia);

    public void AddLog(IntegrationLog log) => context.IntegrationLogs.Add(log);

    public void DiscardChanges() => context.ChangeTracker.Clear();

    // ── Fila (ABI-02) ───────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<SolicitacaoOeLinha> Linhas, int Total)> ListAsync(SolicitacaoOeFiltro filtro, int skip, int take,
        CancellationToken cancellationToken = default)
    {
        var query = Filtrar(filtro, rapidos: true);
        var total = await query.CountAsync(cancellationToken);
        var limite = Limite(filtro);
        var pagina = await Linhas(query
                .OrderByDescending(s => s.Situacao != SolicitacaoOeSituacao.Confirmada && s.Situacao != SolicitacaoOeSituacao.Recusada && s.AbertaEm < limite)
                .ThenBy(s => s.AbertaEm)
                .ThenBy(s => s.Id)
                .Skip(skip)
                .Take(take))
            .ToListAsync(cancellationToken);
        return (await MarcarAsync(pagina, cancellationToken), total);
    }

    public async Task<SolicitacaoOeContadoresDto> ContarAsync(SolicitacaoOeFiltro filtro, CancellationToken cancellationToken = default)
    {
        var query = Filtrar(filtro, rapidos: false);
        var limite = Limite(filtro);
        return new SolicitacaoOeContadoresDto(
            await query.CountAsync(s => s.Situacao == SolicitacaoOeSituacao.AguardandoAnalise, cancellationToken),
            await query.CountAsync(s => s.Situacao == SolicitacaoOeSituacao.EmReanalise, cancellationToken),
            await query.CountAsync(s => s.Situacao == SolicitacaoOeSituacao.AguardandoCorrecaoOe, cancellationToken),
            await query.CountAsync(s => s.Situacao == SolicitacaoOeSituacao.ConflitoVersao, cancellationToken),
            await query.CountAsync(s => s.Situacao != SolicitacaoOeSituacao.Confirmada && s.Situacao != SolicitacaoOeSituacao.Recusada
                                        && s.AbertaEm < limite, cancellationToken),
            await query.CountAsync(s => s.RespostaSituacao == SolicitacaoOeResposta.FalhaEntrega, cancellationToken));
    }

    public async Task<IReadOnlyList<SolicitacaoOeLinha>> ListNaoDecididasDoCicloAsync(int cicloId, CancellationToken cancellationToken = default)
    {
        var ciclo = await context.BaseInstaladaCiclos.AsNoTracking().Where(c => c.Id == cicloId).Select(c => new { c.AtivoId }).FirstOrDefaultAsync(cancellationToken);
        if (ciclo is null) return [];
        var ativoId = ciclo.AtivoId;
        var serie = await context.Ativos.AsNoTracking().Where(a => a.Id == ativoId).Select(a => a.NumeroSerie).FirstOrDefaultAsync(cancellationToken);
        var query = context.SolicitacoesOe.AsNoTracking()
            .Where(s => NaoDecididas.Contains(s.Situacao)
                        && (s.CicloId == cicloId
                            || (serie != null && (s.NumeroSerie == serie || s.NumeroSerieProposto == serie))
                            || context.SolicitacaoOeItens.Any(i => i.SolicitacaoId == s.Id && i.Versao == s.VersaoVigente
                                                                   && (i.CicloId == cicloId || i.AtivoId == ativoId
                                                                       || (serie != null && i.NumeroSerie == serie)))))
            .OrderBy(s => s.AbertaEm).ThenBy(s => s.Id);
        return await Linhas(query).ToListAsync(cancellationToken);
    }

    /// <summary>Limite da contagem de 3 dias: abertas antes dele (e não decididas) estão atrasadas.</summary>
    private static DateTime Limite(SolicitacaoOeFiltro filtro) => filtro.Agora - SolicitacaoOeIndicador.PrazoAnalise;

    /// <summary>
    /// A consulta filtrada: abrangência (os Projetos da solicitação — o dela e o do ciclo de cada item — precisam estar nela; o Projeto que não existe
    /// na aplicação só aparece para quem vê todos os Projetos da empresa) e os filtros da tela. <paramref name="rapidos"/> = falso deixa de fora
    /// situação, indicador e "somente atrasadas" (os contadores do topo, que são os filtros rápidos).
    /// </summary>
    private IQueryable<SolicitacaoOe> Filtrar(SolicitacaoOeFiltro filtro, bool rapidos)
    {
        IQueryable<SolicitacaoOe> query = context.SolicitacoesOe.AsNoTracking();
        if (filtro.Abrangencia is { } abrangencia) query = NaAbrangencia(context, query, abrangencia);

        if (filtro.Tipos is { Count: > 0 } tipos)
        {
            var lista = tipos.ToList();
            query = query.Where(s => lista.Contains(s.TipoOperacao));
        }
        if (filtro.ProjetoCodigo is { } projeto) query = query.Where(s => s.ProjetoCodigo == projeto);
        if (filtro.Contrato is { } contrato)
        {
            var pattern = $"%{EscapeLike(contrato)}%";
            query = query.Where(s => s.NumeroContrato != null && EF.Functions.Like(s.NumeroContrato, pattern));
        }
        if (filtro.Loja is { } loja)
        {
            var pattern = $"%{EscapeLike(loja)}%";
            query = query.Where(s => (s.LojaCodigoTerceiros != null && EF.Functions.Like(s.LojaCodigoTerceiros, pattern))
                                     || (s.LojaNome != null && EF.Functions.Like(s.LojaNome, pattern))
                                     || context.Clientes.Any(c => s.LojaCodigoTerceiros != null && c.CodigoTerceiros == s.LojaCodigoTerceiros
                                                                  && ((c.NomeFantasia != null && EF.Functions.Like(c.NomeFantasia, pattern))
                                                                      || EF.Functions.Like(c.RazaoSocial, pattern))));
        }
        if (filtro.Ciclo is { } ciclo)
            query = query.Where(s => s.IdCicloOe == ciclo
                                     || context.BaseInstaladaCiclos.Any(c => c.Id == s.CicloId && c.CicloCodigo == ciclo)
                                     || context.SolicitacaoOeItens.Any(i => i.SolicitacaoId == s.Id && i.Versao == s.VersaoVigente
                                                                            && (i.IdCicloOe == ciclo
                                                                                || context.BaseInstaladaCiclos.Any(c => c.Id == i.CicloId && c.CicloCodigo == ciclo))));
        if (filtro.NumeroSerie is { } serie)
            query = query.Where(s => s.NumeroSerie == serie || s.NumeroSerieProposto == serie
                                     || context.SolicitacaoOeItens.Any(i => i.SolicitacaoId == s.Id && i.Versao == s.VersaoVigente && i.NumeroSerie == serie));
        if (filtro.Numero is { } numero) query = query.Where(s => s.NumeroSolicitacao == numero);
        if (filtro.Busca is { } busca)
        {
            // Busca única do cabeçalho (contém): as colunas da solicitação, a loja pelo Código de Terceiros (a regra do filtro "loja"), o nome do
            // Projeto pelo código, o ciclo do cabeçalho e os itens da versão vigente — cada parte é um EXISTS simples, traduzível no SQL Server.
            var pattern = $"%{EscapeLike(busca)}%";
            query = query.Where(s => EF.Functions.Like(s.NumeroSolicitacao, pattern)
                                     || (s.NumeroContrato != null && EF.Functions.Like(s.NumeroContrato, pattern))
                                     || (s.LojaCodigoTerceiros != null && EF.Functions.Like(s.LojaCodigoTerceiros, pattern))
                                     || (s.LojaNome != null && EF.Functions.Like(s.LojaNome, pattern))
                                     || (s.ProjetoCodigo != null && EF.Functions.Like(s.ProjetoCodigo, pattern))
                                     || (s.IdCicloOe != null && EF.Functions.Like(s.IdCicloOe, pattern))
                                     || (s.NumeroSerie != null && EF.Functions.Like(s.NumeroSerie, pattern))
                                     || (s.NumeroSerieProposto != null && EF.Functions.Like(s.NumeroSerieProposto, pattern))
                                     || context.Clientes.Any(c => s.LojaCodigoTerceiros != null && c.CodigoTerceiros == s.LojaCodigoTerceiros
                                                                  && ((c.NomeFantasia != null && EF.Functions.Like(c.NomeFantasia, pattern))
                                                                      || EF.Functions.Like(c.RazaoSocial, pattern)))
                                     || context.Projetos.Any(p => s.ProjetoCodigo != null && p.CodigoProjeto == s.ProjetoCodigo
                                                                  && EF.Functions.Like(p.NomeProjeto, pattern))
                                     || context.BaseInstaladaCiclos.Any(c => c.Id == s.CicloId && EF.Functions.Like(c.CicloCodigo, pattern))
                                     || context.SolicitacaoOeItens.Any(i => i.SolicitacaoId == s.Id && i.Versao == s.VersaoVigente
                                                                            && (EF.Functions.Like(i.IdCicloOe, pattern)
                                                                                || EF.Functions.Like(i.NumeroSerie, pattern)
                                                                                || context.BaseInstaladaCiclos.Any(c => c.Id == i.CicloId
                                                                                    && EF.Functions.Like(c.CicloCodigo, pattern)))));
        }
        if (filtro.AbertaDe is { } de) query = query.Where(s => s.AbertaEm >= de);
        if (filtro.AbertaAteExclusivo is { } ate) query = query.Where(s => s.AbertaEm < ate);

        if (!rapidos) return query;

        if (filtro.Situacoes is { Count: > 0 } situacoes)
        {
            var lista = situacoes.ToList();
            query = query.Where(s => lista.Contains(s.Situacao));
        }
        var limite = Limite(filtro);
        if (filtro.SomenteAtrasadas || filtro.Indicador == SolicitacaoOeIndicador.Atrasada)
            query = query.Where(s => s.Situacao != SolicitacaoOeSituacao.Confirmada && s.Situacao != SolicitacaoOeSituacao.Recusada && s.AbertaEm < limite);
        query = filtro.Indicador switch
        {
            SolicitacaoOeIndicador.BloqueadaDependencia => Bloqueadas(query),
            SolicitacaoOeIndicador.Obsoleta => query.Where(s => s.Obsoleta),
            SolicitacaoOeIndicador.CadastroAusente => ComCadastroAusente(query),
            SolicitacaoOeIndicador.AlteradaNaBaseInstalada => AlteradasNaBaseInstalada(query),
            SolicitacaoOeIndicador.FalhaEntrega => query.Where(s => s.RespostaSituacao == SolicitacaoOeResposta.FalhaEntrega),
            SolicitacaoOeIndicador.EmConciliacao => query.Where(s => s.ConflitoSituacao == SolicitacaoOeConflito.EmConciliacao),
            SolicitacaoOeIndicador.PendenteRegularizacao => query.Where(s => s.ConflitoSituacao == SolicitacaoOeConflito.PendenteRegularizacao),
            SolicitacaoOeIndicador.NovaVersaoAposCorrecao => query.Where(s => s.NovaVersaoAposCorrecao),
            _ => query,
        };
        return query;
    }

    /// <summary>
    /// A abrangência (ABI-02; a mesma regra na análise e na decisão — bloco B14): o Projeto da solicitação existe e está na lista, e o ciclo de cada item
    /// da versão vigente (quando existe e tem Projeto) também; o Projeto que não existe na aplicação fica de fora (só quem vê todos os Projetos da
    /// empresa, sem lista, vê a solicitação).
    /// </summary>
    internal static IQueryable<SolicitacaoOe> NaAbrangencia(BaseInstaladaDbContext context, IQueryable<SolicitacaoOe> query, IReadOnlyCollection<int> abrangencia)
    {
        var ids = abrangencia.ToList();
        return query.Where(s => s.ProjetoCodigo != null
                                && context.Projetos.Any(p => p.CodigoProjeto == s.ProjetoCodigo && ids.Contains(p.Id))
                                && !context.SolicitacaoOeItens.Any(i => i.SolicitacaoId == s.Id && i.Versao == s.VersaoVigente && i.CicloId != null
                                                                        && context.BaseInstaladaCiclos.Any(c => c.Id == i.CicloId && c.ProjetoId != null
                                                                            && !ids.Contains(c.ProjetoId.Value))));
    }

    /// <summary>
    /// "Bloqueada por dependência" (não decidida): depende de solicitação ainda não recebida ou ainda não decidida; na desistência, a Troca de Endereço
    /// relacionada ainda não recebida.
    /// </summary>
    private IQueryable<SolicitacaoOe> Bloqueadas(IQueryable<SolicitacaoOe> query) =>
        query.Where(s => NaoDecididas.Contains(s.Situacao)
                         && context.SolicitacaoOeDependencias.Any(d => d.SolicitacaoId == s.Id && d.Versao == s.VersaoVigente
                             && ((d.Tipo == SolicitacaoOeDependenciaTipo.Dependencia
                                  && !context.SolicitacoesOe.Any(o => o.NumeroSolicitacao == d.NumeroSolicitacao
                                                                      && (o.VersaoDecidida != null || o.Situacao == SolicitacaoOeSituacao.Confirmada
                                                                          || o.Situacao == SolicitacaoOeSituacao.Recusada)))
                                 || (d.Tipo == SolicitacaoOeDependenciaTipo.Relacionada
                                     && !context.SolicitacoesOe.Any(o => o.NumeroSolicitacao == d.NumeroSolicitacao)))));

    /// <summary>
    /// "Cadastro ausente" (não decidida): falta na aplicação o Projeto, o Contrato do Projeto, a loja (Código de Terceiros), o Modelo (Part Number) ou o
    /// Ativo proposto (número de série) de que a solicitação precisa — a confirmação o cria com os dados do OE ou o analista o completa (ABI-03/ABI-04).
    /// </summary>
    private IQueryable<SolicitacaoOe> ComCadastroAusente(IQueryable<SolicitacaoOe> query) =>
        query.Where(s => NaoDecididas.Contains(s.Situacao)
                         && ((s.ProjetoCodigo != null && !context.Projetos.Any(p => p.CodigoProjeto == s.ProjetoCodigo))
                             || (s.NumeroContrato != null && !context.Contratos.Any(c => c.NumeroContrato == s.NumeroContrato
                                     && context.Projetos.Any(p => p.Id == c.ProjetoId && p.CodigoProjeto == s.ProjetoCodigo)))
                             || (s.LojaCodigoTerceiros != null && !context.Clientes.Any(c => c.CodigoTerceiros == s.LojaCodigoTerceiros))
                             || (s.ModeloPartNumber != null && !context.ModelosAtivo.Any(m => m.PartNumber == s.ModeloPartNumber))
                             || (s.NumeroSerieProposto != null && !context.Ativos.Any(a => a.NumeroSerie == s.NumeroSerieProposto))));

    /// <summary>"Alterada na Base Instalada depois da abertura" (não decidida): o ciclo ou o Ativo de um item mudou na aplicação depois de "Aberta em".</summary>
    private IQueryable<SolicitacaoOe> AlteradasNaBaseInstalada(IQueryable<SolicitacaoOe> query) =>
        query.Where(s => NaoDecididas.Contains(s.Situacao)
                         && context.SolicitacaoOeItens.Any(i => i.SolicitacaoId == s.Id && i.Versao == s.VersaoVigente
                             && ((i.CicloId != null && context.BaseInstaladaCiclos.Any(c => c.Id == i.CicloId
                                     && (c.UpdatedAt > s.AbertaEm || context.Ativos.Any(a => a.Id == c.AtivoId && a.UpdatedAt > s.AbertaEm))))
                                 || (i.AtivoId != null && context.Ativos.Any(a => a.Id == i.AtivoId && a.UpdatedAt > s.AbertaEm)))));

    /// <summary>As linhas da página com os indicadores calculados pela mesma regra do filtro.</summary>
    private async Task<IReadOnlyList<SolicitacaoOeLinha>> MarcarAsync(List<SolicitacaoOeLinha> linhas, CancellationToken cancellationToken)
    {
        if (linhas.Count == 0) return linhas;
        var ids = linhas.Select(l => l.Id).ToList();
        var daPagina = context.SolicitacoesOe.AsNoTracking().Where(s => ids.Contains(s.Id));
        var bloqueadas = (await Bloqueadas(daPagina).Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet();
        var ausentes = (await ComCadastroAusente(daPagina).Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet();
        var alteradas = (await AlteradasNaBaseInstalada(daPagina).Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet();
        return linhas.Select(l => new SolicitacaoOeLinha
        {
            Id = l.Id, NumeroSolicitacao = l.NumeroSolicitacao, VersaoVigente = l.VersaoVigente, VersaoDecidida = l.VersaoDecidida,
            TipoOperacao = l.TipoOperacao, Situacao = l.Situacao, AbertaEm = l.AbertaEm, ResponsavelOeNome = l.ResponsavelOeNome,
            ProjetoCodigo = l.ProjetoCodigo, ProjetoId = l.ProjetoId, ProjetoNome = l.ProjetoNome, NumeroContrato = l.NumeroContrato,
            LojaCodigoTerceiros = l.LojaCodigoTerceiros, LojaNome = l.LojaNome, ClienteNomeFantasia = l.ClienteNomeFantasia, NumeroSerie = l.NumeroSerie,
            CicloIdInformado = l.CicloIdInformado, CicloId = l.CicloId, CicloCodigo = l.CicloCodigo, CicloAtivoId = l.CicloAtivoId,
            AtivoIdPorSerie = l.AtivoIdPorSerie, IdCicloOe = l.IdCicloOe, Obsoleta = l.Obsoleta, NovaVersaoAposCorrecao = l.NovaVersaoAposCorrecao,
            ConflitoSituacao = l.ConflitoSituacao,
            RespostaSituacao = l.RespostaSituacao, DecididaPorNome = l.DecididaPorNome, DecididaEm = l.DecididaEm, MotivoReanalise = l.MotivoReanalise,
            SolicitacaoRelacionada = l.SolicitacaoRelacionada,
            Bloqueada = bloqueadas.Contains(l.Id), CadastroAusente = ausentes.Contains(l.Id), AlteradaNaBaseInstalada = alteradas.Contains(l.Id),
        }).ToList();
    }

    /// <summary>A projeção da linha: os cadastros da aplicação pelos códigos (Projeto, loja, ciclo, Ativo) e o autor da decisão.</summary>
    private IQueryable<SolicitacaoOeLinha> Linhas(IQueryable<SolicitacaoOe> query) =>
        query.Select(s => new SolicitacaoOeLinha
        {
            Id = s.Id,
            NumeroSolicitacao = s.NumeroSolicitacao,
            VersaoVigente = s.VersaoVigente,
            VersaoDecidida = s.VersaoDecidida,
            TipoOperacao = s.TipoOperacao,
            Situacao = s.Situacao,
            AbertaEm = s.AbertaEm,
            ResponsavelOeNome = s.ResponsavelOeNome,
            ProjetoCodigo = s.ProjetoCodigo,
            ProjetoId = context.Projetos.Where(p => s.ProjetoCodigo != null && p.CodigoProjeto == s.ProjetoCodigo).OrderBy(p => p.Id).Select(p => (int?)p.Id).FirstOrDefault(),
            ProjetoNome = context.Projetos.Where(p => s.ProjetoCodigo != null && p.CodigoProjeto == s.ProjetoCodigo).OrderBy(p => p.Id).Select(p => p.NomeProjeto).FirstOrDefault(),
            NumeroContrato = s.NumeroContrato,
            LojaCodigoTerceiros = s.LojaCodigoTerceiros,
            LojaNome = s.LojaNome,
            ClienteNomeFantasia = context.Clientes.Where(c => s.LojaCodigoTerceiros != null && c.CodigoTerceiros == s.LojaCodigoTerceiros).OrderBy(c => c.Id)
                .Select(c => c.NomeFantasia ?? c.RazaoSocial).FirstOrDefault(),
            NumeroSerie = s.NumeroSerie,
            CicloIdInformado = s.CicloId,
            CicloId = context.BaseInstaladaCiclos.Where(c => c.Id == s.CicloId).Select(c => (int?)c.Id).FirstOrDefault(),
            CicloCodigo = context.BaseInstaladaCiclos.Where(c => c.Id == s.CicloId).Select(c => c.CicloCodigo).FirstOrDefault(),
            CicloAtivoId = context.BaseInstaladaCiclos.Where(c => c.Id == s.CicloId).Select(c => (int?)c.AtivoId).FirstOrDefault(),
            AtivoIdPorSerie = context.Ativos.Where(a => s.NumeroSerie != null && a.NumeroSerie == s.NumeroSerie).OrderBy(a => a.Id)
                .Select(a => (int?)a.Id).FirstOrDefault(),
            IdCicloOe = s.IdCicloOe,
            Obsoleta = s.Obsoleta,
            NovaVersaoAposCorrecao = s.NovaVersaoAposCorrecao,
            ConflitoSituacao = s.ConflitoSituacao,
            RespostaSituacao = s.RespostaSituacao,
            DecididaPorNome = context.Users.Where(u => u.Id == s.DecididaPor).Select(u => u.Name).FirstOrDefault(),
            DecididaEm = s.DecididaEm,
            MotivoReanalise = s.MotivoReanalise,
            SolicitacaoRelacionada = s.SolicitacaoRelacionada,
        });

    private static string EscapeLike(string value) => value.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
}
