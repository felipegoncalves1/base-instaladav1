using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.Contratos;
using Techub.BaseInstalada.Application.Projetos;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>
/// O que a confirmação vai gravar (ABI-04): os cadastros que já existem (pelo id) e os que serão criados (com a entrada da inclusão pela tela), na
/// ordem da história — Projeto; Contrato e Aditivo; Cliente (loja), com o Vínculo de Cliente; Modelo; Ativo.
/// </summary>
public sealed class SolicitacaoOePlano
{
    public int? ProjetoId { get; set; }
    public CreateProjetoInput? ProjetoACriar { get; set; }

    /// <summary>A vigência do Vínculo de Cliente da loja nova: a do Projeto (o existente ou o que será criado).</summary>
    public DateTime? ProjetoInicio { get; set; }
    public DateTime? ProjetoFim { get; set; }

    public int? ContratoId { get; set; }
    public CreateContratoInput? ContratoACriar { get; set; }
    public int? AditivoId { get; set; }
    public CreateContratoInput? AditivoACriar { get; set; }
    public int? LojaId { get; set; }
    public CreateClienteInput? LojaACriar { get; set; }
    public int? ModeloId { get; set; }
    public ModeloAtivoCreateInput? ModeloACriar { get; set; }
    public int? AtivoId { get; set; }
    public CreateAtivoInput? AtivoACriar { get; set; }
}

/// <summary>Um ciclo envolvido na solicitação: o papel, o ciclo da aplicação (nulo quando não existe ou será criado) e o item do OE.</summary>
public sealed record SolicitacaoOeCicloEnvolvido(string Papel, CicloDaAnalise? Ciclo, SolicitacaoOeItem? Item, int? IdInformado);

/// <summary>A avaliação de uma versão da solicitação: a mesma na análise (ABI-03) e na confirmação (ABI-04).</summary>
public sealed class SolicitacaoOeAvaliacao
{
    public required SolicitacaoOe Solicitacao { get; init; }
    public required SolicitacaoOeVersao Versao { get; init; }
    public required IReadOnlyList<SolicitacaoOeVersao> Versoes { get; init; }
    public required IReadOnlyList<SolicitacaoOeItem> Itens { get; init; }
    public required JsonObject Dados { get; init; }
    public JsonObject? Anteriores { get; init; }
    public required JsonObject CadastrosRecebidos { get; init; }
    public JsonArray? Documentos { get; init; }
    public required string CodigoTenant { get; init; }

    public List<SolicitacaoOeVerificacaoDto> Verificacoes { get; } = [];
    public List<SolicitacaoOeBlocoComparacaoDto> Comparacao { get; } = [];
    public List<SolicitacaoOeCadastroPreviaDto> Previa { get; } = [];
    public List<SolicitacaoOeCicloEnvolvido> Ciclos { get; } = [];
    public List<SolicitacaoOeDependenciaDto> DependeDe { get; } = [];
    public List<SolicitacaoOeDependenciaDto> Dependentes { get; } = [];
    public List<EventoDaAnalise> Eventos { get; } = [];
    public SolicitacaoOePlano Plano { get; } = new();
    public IReadOnlyList<SolicitacaoOeOpcaoDto> TiposAtivo { get; set; } = [];
    public int? TipoAtivoId { get; set; }

    /// <summary>A data efetiva da operação (a do vínculo da loja na Inclusão de ciclo).</summary>
    public DateTime? DataDaOperacao { get; set; }

    /// <summary>
    /// Bloco B15 (ABI-06): a operação que a confirmação executa (<see cref="SolicitacaoOeOperacao"/>) — a mesma do tipo, salvo nas movimentações, em que
    /// o caso decide (a saída de Em movimentação, a mudança de vínculo a partir de Ativo, os casos da desistência).
    /// </summary>
    public string? Operacao { get; set; }

    /// <summary>Bloco B15 (ABI-06): na desistência, a Troca de Endereço relacionada (nula quando ainda não recebida).</summary>
    public SolicitacaoOe? TrocaRelacionada { get; set; }

    /// <summary>Bloco B15 (ABI-06): o efeito da confirmação quando depende do caso (o diálogo de confirmação o mostra no lugar do texto do tipo).</summary>
    public string? EfeitoDaConfirmacao { get; set; }

    public bool Impede => Verificacoes.Any(v => v.Resultado == SolicitacaoOeResultadoVerificacao.Impede);
    public bool TemAlertas => Verificacoes.Any(v => v.Resultado == SolicitacaoOeResultadoVerificacao.Alerta);
    public bool CancelamentoComNf => Verificacoes.Any(v => v.Codigo == SolicitacaoOeVerificacaoCodigo.CancelamentoComNf);

    /// <summary>O ciclo existente do papel.</summary>
    public CicloDaAnalise? CicloDo(string papel) => Ciclos.FirstOrDefault(c => c.Papel == papel)?.Ciclo;

    public string? Texto(string campo) => SolicitacaoOeLeitor.Texto(Dados[campo]);

    public DateTime? Data(string campo) => SolicitacaoOeLeitor.Data(Dados[campo]);

    /// <summary>Um grupo dos dados cadastrais recebidos (<c>cadastros.projeto</c>, <c>cadastros.loja</c>…), vazio quando não veio.</summary>
    public JsonObject Cadastro(string grupo) => CadastrosRecebidos[grupo] as JsonObject ?? [];

    /// <summary>O XML do documento recebido (<c>NF_ENVIO_XML</c> ou <c>NF_DEVOLUCAO_XML</c>); nulo quando não veio.</summary>
    public string? Documento(string tipo) => Documentos?.OfType<JsonObject>()
        .FirstOrDefault(d => string.Equals(SolicitacaoOeLeitor.Texto(d["tipo"]), tipo, StringComparison.OrdinalIgnoreCase))?["conteudo"] is JsonValue v
        && v.TryGetValue<string>(out var xml) ? xml : null;
}

/// <summary>
/// As verificações, a comparação e a prévia dos cadastros de uma Solicitação de Conciliação (bloco B14 — ABI-03; a mesma função roda na análise, no
/// "Verificar de novo" e na confirmação — ABI-04). As regras são as da aplicação: a máquina de estados da passagem manual
/// (<see cref="CicloStateMachine"/>), os obrigatórios do status e as datas (ABI-10), o ciclo vigente único (ABI-07), a verificação "Projeto aceita
/// inclusão" (PRJ-03), o Vínculo de Cliente vigente na data efetiva (AJ-BI-01 — só nas operações que o conferem) e as validações de cada cadastro
/// (as mensagens das telas). A Base Instalada é a dona dos cadastros: o que falta é criado na confirmação; o que existe nunca é alterado — a diferença
/// em relação ao recebido aparece só como informação.
/// </summary>
public sealed class SolicitacaoOeAvaliador(
    ISolicitacaoOeAnaliseRepository repository,
    ICicloRepository cicloRepository,
    ProjetoService projetos,
    ContratoService contratos,
    ClienteService clientes,
    CadastrosAuxService catalogo,
    IClock clock)
{
    /// <summary>A ordem das verificações na tela (a da tabela da ABI-03).</summary>
    private static readonly string[] Ordem =
    [
        SolicitacaoOeVerificacaoCodigo.VersaoVigente, SolicitacaoOeVerificacaoCodigo.DependenciaNaoDecidida,
        SolicitacaoOeVerificacaoCodigo.DependenciaRecusada, SolicitacaoOeVerificacaoCodigo.MovimentacaoObsoleta, SolicitacaoOeVerificacaoCodigo.CadastroACriar,
        SolicitacaoOeVerificacaoCodigo.CadastroInsuficiente, SolicitacaoOeVerificacaoCodigo.CicloNaoEncontrado,
        SolicitacaoOeVerificacaoCodigo.TransicaoForaDaTabela, SolicitacaoOeVerificacaoCodigo.CampoObrigatorio, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas,
        SolicitacaoOeVerificacaoCodigo.ValorInvalido, SolicitacaoOeVerificacaoCodigo.CicloVigente, SolicitacaoOeVerificacaoCodigo.SerieEmUso,
        SolicitacaoOeVerificacaoCodigo.CicloEncerrado, SolicitacaoOeVerificacaoCodigo.LojaVinculo, SolicitacaoOeVerificacaoCodigo.ProjetoNaoAtivo,
        SolicitacaoOeVerificacaoCodigo.ContratoNaoAtivo, SolicitacaoOeVerificacaoCodigo.ContratoVencido, SolicitacaoOeVerificacaoCodigo.AtivoStatus,
        SolicitacaoOeVerificacaoCodigo.CancelamentoComNf, SolicitacaoOeVerificacaoCodigo.AlteradaNaBaseInstalada, SolicitacaoOeVerificacaoCodigo.Atrasada,
    ];

    private DateTime Hoje => clock.Now.Date;

    /// <summary>
    /// Avalia a versão <paramref name="versaoPedida"/> (nula = a vigente) da solicitação: carrega os dados, resolve os cadastros pelos códigos e roda
    /// as verificações, a comparação e a prévia. <paramref name="tipoAtivoId"/>: o Tipo de Ativo escolhido para o Modelo a criar.
    /// </summary>
    public async Task<SolicitacaoOeAvaliacao?> AvaliarAsync(SolicitacaoOe s, int? versaoPedida, int? tipoAtivoId, CancellationToken cancellationToken)
    {
        var versoes = await repository.ListVersoesAsync(s.Id, cancellationToken);
        var versao = versoes.FirstOrDefault(v => v.Versao == (versaoPedida ?? s.VersaoVigente));
        if (versao is null) return null;
        var a = new SolicitacaoOeAvaliacao
        {
            Solicitacao = s,
            Versao = versao,
            Versoes = versoes,
            Itens = await repository.ListItensAsync(s.Id, versao.Versao, cancellationToken),
            Dados = Objeto(versao.DadosPropostosJson) ?? [],
            Anteriores = Objeto(versao.ValoresAnterioresJson),
            CadastrosRecebidos = Objeto(versao.CadastrosJson) ?? [],
            Documentos = string.IsNullOrEmpty(versao.DocumentosJson) ? null : JsonNode.Parse(versao.DocumentosJson) as JsonArray,
            CodigoTenant = await repository.FindCodigoEmpresaAsync(s.BusinessUnitId, cancellationToken) ?? string.Empty,
            TipoAtivoId = tipoAtivoId is > 0 ? tipoAtivoId : null,
        };

        await CarregarCiclosAsync(a, cancellationToken);
        await DependenciasAsync(a, cancellationToken);
        Comuns(a);
        await PorTipoAsync(a, cancellationToken);
        await AlteracoesAsync(a, cancellationToken);
        var ordenadas = a.Verificacoes.Select((v, i) => (v, i)).OrderBy(x => Array.IndexOf(Ordem, x.v.Codigo) is var o and >= 0 ? o : Ordem.Length)
            .ThenBy(x => x.i).Select(x => x.v).ToList();
        a.Verificacoes.Clear();
        a.Verificacoes.AddRange(ordenadas);
        return a;
    }

    // ── Carga ──────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task CarregarCiclosAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        var itens = a.Itens;
        var principal = itens.FirstOrDefault(i => SolicitacaoOeItemPapel.EhOrigem(i.Papel)) ?? itens.FirstOrDefault();
        async Task<SolicitacaoOeCicloEnvolvido> Envolvido(string papel, SolicitacaoOeItem? item) =>
            new(papel, item?.CicloId is { } id ? await repository.FindCicloAsync(id, cancellationToken) : null, item, item?.CicloId);

        switch (a.Versao.TipoOperacao)
        {
            case SolicitacaoOeTipo.InclusaoCiclo:
                a.Ciclos.Add(new SolicitacaoOeCicloEnvolvido(SolicitacaoOePapelCiclo.Ciclo, null, principal, null));
                break;
            case SolicitacaoOeTipo.TrocaTecnica:
            {
                var substituido = itens.FirstOrDefault(i => i.Papel == SolicitacaoOeItemPapel.Substituido) ?? itens.FirstOrDefault(i => i.CicloId is not null)
                                  ?? principal;
                a.Ciclos.Add(await Envolvido(SolicitacaoOePapelCiclo.Substituido, substituido));
                a.Ciclos.Add(new SolicitacaoOeCicloEnvolvido(SolicitacaoOePapelCiclo.Novo, null,
                    itens.FirstOrDefault(i => i.Papel == SolicitacaoOeItemPapel.Novo), null));
                break;
            }
            case SolicitacaoOeTipo.TrocaEndereco:
                a.Ciclos.Add(await Envolvido(SolicitacaoOePapelCiclo.Origem, principal));
                a.Ciclos.Add(new SolicitacaoOeCicloEnvolvido(SolicitacaoOePapelCiclo.Destino, null,
                    itens.FirstOrDefault(i => i.Papel == SolicitacaoOeItemPapel.Destino), null));
                break;
            case SolicitacaoOeTipo.DesistenciaTrocaEndereco:
                // Bloco B15 (ABI-06): os ciclos da Troca de Endereço relacionada (a origem e o destino) — carregados na avaliação da desistência.
                break;
            default:
                a.Ciclos.Add(await Envolvido(SolicitacaoOePapelCiclo.Ciclo, principal));
                break;
        }
    }

    private async Task DependenciasAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        var s = a.Solicitacao;
        var dependencias = await repository.ListDependenciasAsync(s.Id, a.Versao.Versao, cancellationToken);
        var numeros = dependencias.Select(d => d.NumeroSolicitacao).Distinct(StringComparer.Ordinal).ToList();
        var referencias = numeros.Count == 0 ? [] : await repository.ListPorNumerosAsync(numeros, cancellationToken);
        // Bloco B15 (ABI-06): a desistência e a Troca de Endereço relacionada são resolvidas na mesma ação — a regra geral de dependência não impede.
        var relacionada = a.Versao.TipoOperacao == SolicitacaoOeTipo.DesistenciaTrocaEndereco ? a.Versao.SolicitacaoRelacionada : null;
        foreach (var d in dependencias)
        {
            var r = referencias.FirstOrDefault(x => x.NumeroSolicitacao == d.NumeroSolicitacao);
            if (!a.DependeDe.Any(x => x.NumeroSolicitacao == d.NumeroSolicitacao)) a.DependeDe.Add(Dependencia(d.NumeroSolicitacao, r));
            if (d.Tipo != SolicitacaoOeDependenciaTipo.Dependencia || d.NumeroSolicitacao == relacionada) continue;
            if (r is null)
                Impede(a, SolicitacaoOeVerificacaoCodigo.DependenciaNaoDecidida, $"Depende da solicitação nº {d.NumeroSolicitacao}, ainda não recebida.");
            else if (r.Decisao == SolicitacaoOeDecisao.Recusada || r.Situacao == SolicitacaoOeSituacao.Recusada)
            {
                // Bloco B15 (ABI-05): na reanálise (ou na versão corrigida depois dela), o analista decide se a operação continua válida sem a recusada —
                // a dependência recusada passa a alerta (exige a ciência); fora dela, impede ("Ver reanálise").
                var mensagem = $"Depende da solicitação nº {d.NumeroSolicitacao}, recusada. Ver reanálise.";
                if (s.Situacao == SolicitacaoOeSituacao.EmReanalise || s.SolicitacaoRecusadaId == r.Id)
                    Alerta(a, SolicitacaoOeVerificacaoCodigo.DependenciaRecusada, mensagem, $"/solicitacoes-oe/{r.Id}");
                else Impede(a, SolicitacaoOeVerificacaoCodigo.DependenciaRecusada, mensagem, $"/solicitacoes-oe/{r.Id}");
            }
            else if (r.Decisao is null && r.VersaoDecidida is null && !SolicitacaoOeSituacao.Decidida(r.Situacao))
                Impede(a, SolicitacaoOeVerificacaoCodigo.DependenciaNaoDecidida,
                    $"Depende da solicitação nº {d.NumeroSolicitacao}, ainda {SolicitacaoOeSituacao.Label(r.Situacao)}.", $"/solicitacoes-oe/{r.Id}");
        }
        foreach (var dependente in await repository.ListDependentesAsync(s.NumeroSolicitacao, cancellationToken))
            a.Dependentes.Add(Dependencia(dependente.NumeroSolicitacao, dependente));
    }

    private static SolicitacaoOeDependenciaDto Dependencia(string numero, SolicitacaoOe? r) => r is null
        ? new SolicitacaoOeDependenciaDto(null, numero, null, null, null, null, null, false)
        : new SolicitacaoOeDependenciaDto(r.Id, r.NumeroSolicitacao, r.TipoOperacao, SolicitacaoOeTipo.Label(r.TipoOperacao), r.Situacao,
            SolicitacaoOeSituacao.Label(r.Situacao), r.DecididaEm, true);

    /// <summary>As verificações de qualquer tipo: versão vigente e atrasada.</summary>
    private void Comuns(SolicitacaoOeAvaliacao a)
    {
        var s = a.Solicitacao;
        if (a.Versao.Versao != s.VersaoVigente)
            Impede(a, SolicitacaoOeVerificacaoCodigo.VersaoVigente, $"Esta versão foi substituída pela versão {s.VersaoVigente}.");
        if (SolicitacaoOeIndicador.EstaAtrasada(s.Situacao, s.AbertaEm, clock.Now))
            Alerta(a, SolicitacaoOeVerificacaoCodigo.Atrasada, $"Aberta há {SolicitacaoOeIndicador.IdadeEmDias(s.AbertaEm, clock.Now)} dias.");
    }

    private async Task AlteracoesAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        var existentes = a.Ciclos.Where(c => c.Ciclo is not null).Select(c => c.Ciclo!).ToList();
        var cicloIds = existentes.Select(c => c.Ciclo.Id).Distinct().ToList();
        var ativoIds = existentes.Select(c => c.Ciclo.AtivoId).Concat(a.Plano.AtivoId is { } id && a.Plano.AtivoACriar is null ? [id] : [])
            .Distinct().ToList();
        if (cicloIds.Count == 0 && ativoIds.Count == 0) return;
        a.Eventos.AddRange(await repository.ListEventosAsync(cicloIds, ativoIds, a.Solicitacao.AbertaEm, cancellationToken));
        var ultimo = a.Eventos.LastOrDefault();
        var alteradoEm = ultimo?.OccurredAt;
        var usuario = ultimo?.Usuario;
        if (alteradoEm is null)
        {
            var depois = existentes.Select(c => c.Ciclo.UpdatedAt).Concat(existentes.Where(c => c.Ativo is not null).Select(c => c.Ativo!.UpdatedAt))
                .Where(d => d > a.Solicitacao.AbertaEm).DefaultIfEmpty().Max();
            if (depois != default) alteradoEm = depois;
        }
        if (alteradoEm is { } em)
            Alerta(a, SolicitacaoOeVerificacaoCodigo.AlteradaNaBaseInstalada,
                $"O ciclo foi alterado na Base Instalada em {em.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}, por {usuario ?? "outro usuário"}. Confira a comparação.");
    }

    // ── Por tipo ───────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task PorTipoAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        switch (a.Versao.TipoOperacao)
        {
            case SolicitacaoOeTipo.InclusaoCiclo:
                await InclusaoAsync(a, cancellationToken);
                break;
            case SolicitacaoOeTipo.MudancaStatus:
                await MudancaStatusAsync(a, cancellationToken);
                break;
            case SolicitacaoOeTipo.Devolucao:
                await PassagemAsync(a, a.Texto("statusNovo")?.ToUpperInvariant() ?? CicloStatus.EmProcessoDevolucao, a.Texto("motivoDevolucao"),
                    a.Texto("statusNovo")?.ToUpperInvariant() == CicloStatus.Devolvido ? a.Data("dataDevolucao") : a.Data("dataSolicitacaoDevolucao"),
                    cancellationToken);
                break;
            case SolicitacaoOeTipo.Encerramento:
                await PassagemAsync(a, CicloStatus.Encerrado, a.Texto("motivo"), a.Data("dataEncerramento"), cancellationToken);
                break;
            case SolicitacaoOeTipo.Cancelamento:
                await PassagemAsync(a, CicloStatus.Cancelado, a.Texto("motivo"), a.Data("dataCancelamento"), cancellationToken);
                break;
            case SolicitacaoOeTipo.TrocaTecnica:
                await TrocaTecnicaAsync(a, cancellationToken);
                break;
            case SolicitacaoOeTipo.RetiradaCobranca:
                await RetiradaAsync(a, cancellationToken);
                break;
            case SolicitacaoOeTipo.CorrecaoDados:
                await CorrecaoAsync(a, cancellationToken);
                break;
            case SolicitacaoOeTipo.MudancaVinculo:
                await MudancaVinculoAsync(a, cancellationToken);
                break;
            case SolicitacaoOeTipo.TrocaEndereco:
                await TrocaEnderecoAsync(a, cancellationToken);
                break;
            case SolicitacaoOeTipo.DesistenciaTrocaEndereco:
                await DesistenciaAsync(a, cancellationToken);
                break;
        }
    }

    /// <summary>O ciclo do papel, conferido: existe na empresa (senão Impede) e não está Encerrado nem Cancelado (salvo <paramref name="aceitaEncerrado"/>).</summary>
    private CicloDaAnalise? CicloExistente(SolicitacaoOeAvaliacao a, string papel, bool aceitaEncerrado = false)
    {
        var envolvido = a.Ciclos.FirstOrDefault(c => c.Papel == papel);
        if (envolvido?.Ciclo is { } ciclo)
        {
            if (!aceitaEncerrado && CicloStatus.Final(ciclo.Ciclo.Status))
                Impede(a, SolicitacaoOeVerificacaoCodigo.CicloEncerrado, CicloService.CicloEncerradoMensagem(ciclo.Ciclo.CicloCodigo, ciclo.Ciclo.Status),
                    LinkCiclo(ciclo.Ciclo.CicloCodigo));
            return ciclo;
        }
        Impede(a, SolicitacaoOeVerificacaoCodigo.CicloNaoEncontrado, envolvido?.IdInformado is { } id
            ? $"O ciclo {id} informado pelo OE não existe na Base Instalada."
            : "O OE não informou o ciclo da Base Instalada desta solicitação.");
        return null;
    }

    private void AlertaDoAtivo(SolicitacaoOeAvaliacao a, CicloDaAnalise ciclo)
    {
        if (ciclo.Ativo is { } ativo && ativo.Status != AtivoStatus.Ativo)
            Alerta(a, SolicitacaoOeVerificacaoCodigo.AtivoStatus, $"O Ativo está {AtivoRotulo(ativo.Status)}.", $"/ativos/{ativo.Id}/dossie");
    }

    // ── Inclusão de ciclo ──────────────────────────────────────────────────────────────────────────────────────────

    private async Task InclusaoAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        var status = a.Texto("status")?.ToUpperInvariant() ?? CicloStatus.Pendente;
        var serie = Ativo.NormalizarNumeroSerie(a.Texto("numeroSerie"));
        var partNumber = a.Texto("partNumber");
        var codigoProjeto = a.Texto("codigoProjeto")?.ToUpperInvariant();
        var numeroContrato = a.Texto("numeroContrato");
        var numeroAditivo = a.Texto("numeroAditivo");
        var codigoLoja = CodigoLoja(a.Texto("codigoTerceiros"));
        var dataEnvio = a.Data("dataEnvio") ?? NfData(a.Dados["nfEnvio"]);
        var dataImplantacao = a.Data("dataImplantacao");
        a.DataDaOperacao = (dataImplantacao ?? dataEnvio ?? a.Solicitacao.AbertaEm).Date;

        // Comparação: na Inclusão de ciclo, nada existe na aplicação ("—") e todas as linhas mudam.
        a.Comparacao.Add(Bloco(a, "ciclo", "Ciclo novo", null,
        [
            Linha(a, "numeroSerie", "Número de série", null, serie, inclusao: true),
            Linha(a, "partNumber", "Part Number do Modelo", null, partNumber, inclusao: true),
            Linha(a, "codigoProjeto", "Projeto", null, codigoProjeto, inclusao: true),
            Linha(a, "numeroContrato", "Contrato", null, numeroContrato, inclusao: true),
            Linha(a, "codigoTerceiros", "Loja (Código de Terceiros)", null, codigoLoja, inclusao: true),
            Linha(a, "status", "Status inicial", null, StatusRotulo(status), inclusao: true),
            Linha(a, "dataEnvio", "Data de Envio", null, Dia(a.Data("dataEnvio")), inclusao: true),
            Linha(a, "nfEnvio", "NF de Envio", null, Nf(a.Dados["nfEnvio"]), inclusao: true),
            Linha(a, "dataImplantacao", "Data de Implantação", null, Dia(dataImplantacao), inclusao: true),
        ]));

        var projeto = codigoProjeto is null ? null : await PreviaProjetoAsync(a, codigoProjeto, cancellationToken);
        if (projeto is { } p && ProjetoInclusao.Recusa(p.Codigo, p.Status, ProjetoInclusaoTipo.Ciclo) is { } recusa)
            Impede(a, SolicitacaoOeVerificacaoCodigo.ProjetoNaoAtivo, recusa, $"/projetos/{p.Id}");
        ContratoDaAnalise? contrato = null;
        if (numeroContrato is not null && codigoProjeto is not null)
            contrato = await PreviaContratoAsync(a, numeroContrato, projeto, ContratoTipo.Contrato, cancellationToken);
        if (numeroAditivo is not null && numeroContrato is not null && codigoProjeto is not null)
            await PreviaContratoAsync(a, numeroAditivo, projeto, ContratoTipo.Aditivo, cancellationToken, contrato);
        LojaDaAnalise? loja = null;
        if (codigoLoja is not null) loja = await PreviaLojaAsync(a, codigoLoja, projeto, cancellationToken);
        var modelo = partNumber is null ? null : await PreviaModeloAsync(a, partNumber, cancellationToken);
        var ativo = serie is null ? null : await PreviaAtivoAsync(a, serie, modelo, partNumber, cancellationToken);

        if (ativo is { } existente)
        {
            if (existente.Status != AtivoStatus.Ativo)
                Impede(a, SolicitacaoOeVerificacaoCodigo.AtivoStatus, $"O Ativo está {AtivoRotulo(existente.Status)}.", $"/ativos/{existente.Id}/dossie");
            if (existente.CicloVigenteId is not null)
                Impede(a, SolicitacaoOeVerificacaoCodigo.CicloVigente, CicloMessages.CicloVigente(existente.NumeroSerie ?? existente.Descricao,
                    existente.CicloVigenteCodigo ?? "em aberto"), LinkCiclo(existente.CicloVigenteCodigo));
        }

        // Datas e chave de acesso da NF (as regras da inclusão pela tela).
        if (dataEnvio is { } envio)
            foreach (var m in CicloDatas.Envio(envio, Hoje)) Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, m);
        if (dataImplantacao is { } implantacao)
            foreach (var m in CicloDatas.Implantacao(implantacao, dataEnvio, Hoje)) Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, m);
        ChaveDaNf(a, a.Dados["nfEnvio"]);

        // Vínculo da loja na data da operação (Inclusão com loja), inclusive o vínculo que será criado com a loja nova.
        if (codigoLoja is not null && (projeto is not null || a.Plano.ProjetoACriar is not null))
            await ConferirLojaAsync(a, loja, codigoLoja, projeto?.Id, contrato?.Id, a.DataDaOperacao.Value, status == CicloStatus.Ativo, cancellationToken);
    }

    // ── Mudança de status e as passagens (Devolução, Encerramento, Cancelamento) ─────────────────────────────────

    private async Task MudancaStatusAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        var destino = a.Texto("statusNovo")?.ToUpperInvariant() ?? string.Empty;
        var data = destino == CicloStatus.Ativo ? a.Data("dataImplantacao") : a.Data("dataEfetiva");
        await PassagemAsync(a, destino, a.Texto("motivo"), data, cancellationToken);
    }

    private async Task PassagemAsync(SolicitacaoOeAvaliacao a, string destino, string? motivo, DateTime? data, CancellationToken cancellationToken)
    {
        var tipo = a.Versao.TipoOperacao;
        var ciclo = CicloExistente(a, SolicitacaoOePapelCiclo.Ciclo);
        var c = ciclo?.Ciclo;
        var linhas = new List<SolicitacaoOeLinhaComparacaoDto>
        {
            Linha(a, tipo == SolicitacaoOeTipo.MudancaStatus || tipo == SolicitacaoOeTipo.Devolucao ? "statusNovo" : "status", "Status",
                StatusRotulo(c?.Status), StatusRotulo(destino)),
        };
        switch (tipo)
        {
            case SolicitacaoOeTipo.MudancaStatus:
                linhas.Add(Linha(a, "dataEfetiva", "Data efetiva", null, Dia(a.Data("dataEfetiva"))));
                if (a.Dados["dataImplantacao"] is not null) linhas.Add(Linha(a, "dataImplantacao", "Data de Implantação", Dia(c?.DataAtivacao), Dia(a.Data("dataImplantacao"))));
                if (motivo is not null) linhas.Add(Linha(a, "motivo", "Motivo", null, motivo));
                break;
            case SolicitacaoOeTipo.Devolucao:
                if (a.Dados["dataSolicitacaoDevolucao"] is not null)
                    linhas.Add(Linha(a, "dataSolicitacaoDevolucao", "Data da Solicitação de Devolução", Dia(c?.DataSolicitacaoDevolucao), Dia(a.Data("dataSolicitacaoDevolucao"))));
                if (a.Dados["dataDevolucao"] is not null)
                    linhas.Add(Linha(a, "dataDevolucao", "Data de Devolução", Dia(c?.DataDevolucao), Dia(a.Data("dataDevolucao"))));
                linhas.Add(Linha(a, "motivoDevolucao", "Motivo da devolução", c?.MotivoDevolucao, motivo));
                if (a.Dados["nfDevolucao"] is not null)
                    linhas.Add(Linha(a, "nfDevolucao", "NF de devolução", c is null ? null : FormatarNf(c.NfDevolucaoNumero ?? c.NfDevolucao, c.NfDevolucaoSerie,
                        c.NfDevolucaoDataEmissao, c.NfDevolucaoChaveAcesso), Nf(a.Dados["nfDevolucao"])));
                break;
            case SolicitacaoOeTipo.Encerramento:
                linhas.Add(Linha(a, "dataEncerramento", "Data do encerramento", Dia(c?.DataEncerramento), Dia(data)));
                linhas.Add(Linha(a, "motivo", "Motivo do encerramento", c?.MotivoEncerramento, motivo));
                break;
            case SolicitacaoOeTipo.Cancelamento:
                linhas.Add(Linha(a, "dataCancelamento", "Data do cancelamento", Dia(c?.DataCancelamento), Dia(data)));
                linhas.Add(Linha(a, "motivo", "Motivo do cancelamento", c?.MotivoCancelamento, motivo));
                break;
        }
        a.Comparacao.Add(Bloco(a, "ciclo", "Ciclo", ciclo, linhas));
        if (ciclo is null || c is null) return;
        var final = CicloStatus.Final(c.Status);
        if (!final) AlertaDoAtivo(a, ciclo);

        // Bloco B15 (ABI-06): as saídas de Em movimentação são as da Troca de Endereço (a entrada em Em movimentação, pela passagem comum, a máquina
        // recusa com "Use a Troca de Endereço").
        if (c.Status == CicloStatus.EmMovimentacao)
        {
            await SaidaDeEmMovimentacaoAsync(a, ciclo, destino, motivo, data, cancellationToken);
            return;
        }
        if (!CicloStatus.Todos.Contains(destino))
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.TransicaoForaDaTabela, CicloStateMachine.NaoPermitida(c.Status, destino));
            return;
        }

        // A máquina de estados da passagem manual: a tabela, os campos obrigatórios do destino e a coerência das datas.
        var nfNumero = SolicitacaoOeLeitor.Texto((a.Dados["nfDevolucao"] as JsonObject)?["numero"]);
        var xml = a.Documento(SolicitacaoOeLeitor.DocumentoNfDevolucao);
        var dataEvento = destino == CicloStatus.Ativo ? data : data ?? Hoje;
        var validacao = CicloStateMachine.Validate(c.Status, destino, c, new TransitionPayload(motivo, nfNumero, xml, dataEvento),
            new PassagemContexto(destino == CicloStatus.Ativo ? ciclo.Ativo?.NumeroSerie : null, Hoje));
        if (!Valida(a, validacao, c.Status, destino)) return;
        if (final) return;

        // O destino de uma Troca de Endereço ainda não efetivada só passa a Em implantação e a Ativo (ABI-08).
        if (!CicloMovimentacao.PassagemDoDestinoPermitida(destino) && await DestinoNaoEfetivadoAsync(c, cancellationToken))
            Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.DestinoNaoEfetivado, LinkCiclo(c.CicloCodigo));

        // AJ-BI-01: Em implantação com loja e Ativo conferem a loja e o Vínculo de Cliente na data efetiva (as saídas não conferem — D-005, Q-018 a).
        if (CicloStatus.ConfereVinculoNaPassagem(destino) && c.ClienteId is not null && c.ProjetoId is { } projetoId)
            await ConferirLojaAsync(a, ciclo.Loja, ciclo.Loja?.CodigoTerceiros, projetoId, c.ContratoId, (dataEvento ?? Hoje).Date,
                destino == CicloStatus.Ativo, cancellationToken);

        // Cancelamento: o alerta da NF de Envio (US-BI-01-RF4, regra 3) e, no ciclo novo de uma troca técnica, as condições da desistência (ABI-17).
        if (destino == CicloStatus.Cancelado)
        {
            if (!string.IsNullOrWhiteSpace(c.NfSaida) || !string.IsNullOrWhiteSpace(c.ChaveAcessoNfSaida) || !string.IsNullOrWhiteSpace(c.XmlNf))
                Alerta(a, SolicitacaoOeVerificacaoCodigo.CancelamentoComNf, "O ciclo tem NF de Envio. Confirme o cancelamento só depois da regularização fiscal.");
            if (c.TrocaTecnica && c.CicloSubstitutoId is { } substituidoId && await repository.FindCicloAsync(substituidoId, cancellationToken) is { } sub
                && sub.Ciclo.Status != CicloStatus.Ativo)
            {
                var temNf = !string.IsNullOrWhiteSpace(sub.Ciclo.NfDevolucaoNumero) || !string.IsNullOrWhiteSpace(sub.Ciclo.NfDevolucao)
                            || !string.IsNullOrWhiteSpace(sub.Ciclo.NfDevolucaoXml);
                if (sub.Ciclo.Status != CicloStatus.EmProcessoDevolucao || temNf || sub.Ativo?.Status == AtivoStatus.Baixado)
                    Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.TrocaTecnicaNaoDesfaz, LinkCiclo(sub.Ciclo.CicloCodigo));
                else if (await repository.FindAtivoAsync(sub.Ciclo.AtivoId, cancellationToken) is { CicloVigenteId: { } vigente } ativoDoSub
                         && vigente != sub.Ciclo.Id)
                    Impede(a, SolicitacaoOeVerificacaoCodigo.CicloVigente, CicloMessages.CicloVigente(ativoDoSub.NumeroSerie ?? ativoDoSub.Descricao,
                        ativoDoSub.CicloVigenteCodigo ?? "em aberto"), LinkCiclo(ativoDoSub.CicloVigenteCodigo));
                else a.Ciclos.Add(new SolicitacaoOeCicloEnvolvido(SolicitacaoOePapelCiclo.Substituido, sub, null, sub.Ciclo.Id));
            }
        }
    }

    /// <summary>O resultado da máquina de estados nas verificações: os campos (obrigatórios ou datas) ou a passagem fora da tabela. Falso = impede.</summary>
    private static bool Valida(SolicitacaoOeAvaliacao a, TransitionValidation validacao, string de, string para)
    {
        if (validacao.Valid) return true;
        if (validacao.Erros is { Count: > 0 } erros)
            foreach (var e in erros)
                Impede(a, e.Campo == "data_evento" && !e.Mensagem.Contains("obrigatóri", StringComparison.Ordinal)
                    ? SolicitacaoOeVerificacaoCodigo.CoerenciaDatas
                    : SolicitacaoOeVerificacaoCodigo.CampoObrigatorio, e.Mensagem);
        else Impede(a, SolicitacaoOeVerificacaoCodigo.TransicaoForaDaTabela, validacao.Reason ?? CicloStateMachine.NaoPermitida(de, para));
        return false;
    }

    /// <summary>
    /// Bloco B15 (ABI-06, "Saídas de Em movimentação"): da origem de uma Troca de Endereço — o Encerramento é a conclusão (exige o destino Ativo; o motivo
    /// é o da abertura, "Troca de Endereço"); a passagem a Em processo de devolução é a conversão em devolução (exige o motivo da devolução); a volta a
    /// Ativo não é mudança de status (só pela desistência). As mesmas operações da ABI-08, no modo da Troca de Endereço da máquina de estados.
    /// </summary>
    private async Task SaidaDeEmMovimentacaoAsync(SolicitacaoOeAvaliacao a, CicloDaAnalise ciclo, string destino, string? motivo, DateTime? data,
        CancellationToken cancellationToken)
    {
        var c = ciclo.Ciclo;
        if (destino == CicloStatus.Ativo)
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.TransicaoForaDaTabela, SolicitacaoOeMessages.VoltaAtivoSoPelaDesistencia);
            return;
        }
        if (destino is not (CicloStatus.Encerrado or CicloStatus.EmProcessoDevolucao))
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.TransicaoForaDaTabela, CicloStateMachine.NaoPermitida(c.Status, destino));
            return;
        }
        var destinoDaTroca = await cicloRepository.FindDestinoDaTrocaAsync(c.Id, cancellationToken);
        if (destinoDaTroca is not null && await repository.FindCicloAsync(destinoDaTroca.Id, cancellationToken) is { } doDestino)
            a.Ciclos.Add(new SolicitacaoOeCicloEnvolvido(SolicitacaoOePapelCiclo.Destino, doDestino, null, doDestino.Ciclo.Id));
        if (destino == CicloStatus.Encerrado)
        {
            a.Operacao = SolicitacaoOeOperacao.ConclusaoTrocaEndereco;
            a.EfeitoDaConfirmacao = "Conclui a Troca de Endereço: o ciclo de origem passa a Encerrado, com o motivo “Troca de Endereço” (o destino já está Ativo).";
            if (destinoDaTroca is null) Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.SemTrocaEmAndamento, LinkCiclo(c.CicloCodigo));
            else if (destinoDaTroca.Status != CicloStatus.Ativo)
                Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.ConclusaoExigeDestinoAtivo(destinoDaTroca.CicloCodigo),
                    LinkCiclo(destinoDaTroca.CicloCodigo));
            Valida(a, CicloStateMachine.Validate(c.Status, destino, c, new TransitionPayload(CicloMovimentacao.MotivoConclusao, null, null, data ?? Hoje),
                new PassagemContexto(null, Hoje), PassagemModo.TrocaDeEndereco), c.Status, destino);
            return;
        }
        a.Operacao = SolicitacaoOeOperacao.ConversaoDevolucao;
        a.EfeitoDaConfirmacao = "Converte a Troca de Endereço em devolução: o ciclo de origem passa a Em processo de devolução, com o motivo da devolução (o destino não muda).";
        Valida(a, CicloStateMachine.Validate(c.Status, destino, c, new TransitionPayload(motivo, null, null, data ?? Hoje), new PassagemContexto(null, Hoje),
            PassagemModo.TrocaDeEndereco), c.Status, destino);
    }

    /// <summary>O ciclo é o destino de uma Troca de Endereço ainda não efetivada (a origem continua Em movimentação)?</summary>
    private async Task<bool> DestinoNaoEfetivadoAsync(BaseInstaladaCiclo c, CancellationToken cancellationToken) =>
        c.MotivoMovimentacao == CicloMotivoMovimentacao.TrocaEndereco && c.CicloOrigemId is { } origem
        && c.Status is CicloStatus.Pendente or CicloStatus.EmImplantacao
        && await repository.FindCicloAsync(origem, cancellationToken) is { Ciclo.Status: CicloStatus.EmMovimentacao };

    // ── Troca técnica ──────────────────────────────────────────────────────────────────────────────────────────────

    private async Task TrocaTecnicaAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        var substituido = CicloExistente(a, SolicitacaoOePapelCiclo.Substituido);
        var sub = substituido?.Ciclo;
        var serieNova = Ativo.NormalizarNumeroSerie(a.Texto("numeroSerieNovo"));
        var partNumber = a.Texto("partNumberNovo");
        var statusNovo = a.Texto("statusCicloNovo")?.ToUpperInvariant() ?? CicloStatus.Pendente;
        var dataImplantacao = a.Data("dataImplantacao");
        var dataTroca = a.Data("dataDevolucaoSubstituida");
        a.DataDaOperacao = dataTroca?.Date;

        a.Comparacao.Add(Bloco(a, "substituido", "Ciclo substituído", substituido,
        [
            Linha(a, "statusSubstituido", "Status", StatusRotulo(sub?.Status), StatusRotulo(CicloStatus.EmProcessoDevolucao)),
            Linha(a, "dataDevolucaoSubstituida", "Data da Solicitação de Devolução", Dia(sub?.DataSolicitacaoDevolucao), Dia(dataTroca)),
            Linha(a, "motivoDevolucaoSubstituida", "Motivo da devolução (justificativa da passagem)", sub?.JustificativaTransicao, a.Texto("motivoDevolucaoSubstituida")),
        ]));
        a.Comparacao.Add(Bloco(a, "novo", "Ciclo novo", null,
        [
            Linha(a, "numeroSerieNovo", "Número de série da máquina nova", null, serieNova, inclusao: true),
            Linha(a, "partNumberNovo", "Part Number da máquina nova", null, partNumber, inclusao: true),
            Linha(a, "statusCicloNovo", "Status do ciclo novo", null, StatusRotulo(statusNovo), inclusao: true),
            Linha(a, "dataImplantacao", "Data de Implantação", null, Dia(dataImplantacao), inclusao: true),
            Linha(a, "codigoTerceiros", "Loja (Código de Terceiros)", substituido?.Loja?.CodigoTerceiros, CodigoLoja(a.Texto("codigoTerceiros"))),
            Linha(a, "codigoProjeto", "Projeto", substituido?.Projeto?.Codigo, a.Texto("codigoProjeto")?.ToUpperInvariant()),
            Linha(a, "numeroContrato", "Contrato", substituido?.Contrato?.Numero, a.Texto("numeroContrato")),
        ]));

        var modelo = partNumber is null ? null : await PreviaModeloAsync(a, partNumber, cancellationToken);
        var ativoNovo = serieNova is null ? null : await PreviaAtivoAsync(a, serieNova, modelo, partNumber, cancellationToken);
        if (ativoNovo is { } existente)
        {
            if (existente.Status != AtivoStatus.Ativo)
                Impede(a, SolicitacaoOeVerificacaoCodigo.AtivoStatus, $"O Ativo está {AtivoRotulo(existente.Status)}.", $"/ativos/{existente.Id}/dossie");
            if (sub is not null && existente.Id == sub.AtivoId)
                Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.AtivoNovoIgualSubstituido);
            else if (existente.CicloVigenteId is not null)
                Impede(a, SolicitacaoOeVerificacaoCodigo.CicloVigente, CicloMessages.CicloVigente(existente.NumeroSerie ?? existente.Descricao,
                    existente.CicloVigenteCodigo ?? "em aberto"), LinkCiclo(existente.CicloVigenteCodigo));
        }
        if (substituido is null || sub is null || CicloStatus.Final(sub.Status)) return;

        if (sub.Status != CicloStatus.Ativo)
            Impede(a, SolicitacaoOeVerificacaoCodigo.TransicaoForaDaTabela, CicloMessages.SubstituidoSoAtivo, LinkCiclo(sub.CicloCodigo));
        if (substituido.Contrato is { } contrato && contrato.Status != ContratoStatus.Ativo)
            Impede(a, SolicitacaoOeVerificacaoCodigo.ContratoNaoAtivo, ContratoNaoAceita(contrato), $"/contratos/{contrato.Id}");
        if (dataTroca is { } troca)
            foreach (var m in CicloDatas.Movimentacao(troca, CicloMessages.DataTrocaRotulo, sub.DataAtivacao, Hoje))
                Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, m);
        if (statusNovo == CicloStatus.Ativo && dataImplantacao is { } implantacao)
            foreach (var m in CicloDatas.Implantacao(implantacao, null, Hoje)) Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, m);
        // O ciclo novo herda a loja, o Projeto e o Contrato do substituído (ABI-17): o vínculo da loja é conferido na data da troca.
        if (sub.ClienteId is not null && sub.ProjetoId is { } projetoId)
            await ConferirLojaAsync(a, substituido.Loja, substituido.Loja?.CodigoTerceiros, projetoId, sub.ContratoId, (dataTroca ?? Hoje).Date,
                statusNovo == CicloStatus.Ativo, cancellationToken);
    }

    // ── Retirada da cobrança, Correção de dados, Mudança de vínculo ───────────────────────────────────────────────

    private Task RetiradaAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        var ciclo = CicloExistente(a, SolicitacaoOePapelCiclo.Ciclo);
        a.Comparacao.Add(Bloco(a, "ciclo", "Ciclo", ciclo,
            [Linha(a, "dataRetirada", "Data da Retirada da cobrança (a Base Instalada não guarda cobrança)", null, Dia(a.Data("dataRetirada")))]));
        if (ciclo is not null && !CicloStatus.Final(ciclo.Ciclo.Status)) AlertaDoAtivo(a, ciclo);
        return Task.CompletedTask;
    }

    private async Task CorrecaoAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        var presentes = new[] { "numeroSerie", "dataEnvio", "nfEnvio", "dataImplantacao", "dataSolicitacaoDevolucao", "dataDevolucao", "nfDevolucao" }
            .Where(c => Presente(a.Dados[c])).ToHashSet(StringComparer.Ordinal);
        var soDevolucao = presentes.All(c => c is "dataDevolucao" or "nfDevolucao");
        var ciclo = CicloExistente(a, SolicitacaoOePapelCiclo.Ciclo, aceitaEncerrado: soDevolucao);
        var c = ciclo?.Ciclo;
        var linhas = new List<SolicitacaoOeLinhaComparacaoDto>();
        var serie = Ativo.NormalizarNumeroSerie(a.Texto("numeroSerie"));
        if (presentes.Contains("numeroSerie")) linhas.Add(Linha(a, "numeroSerie", "Número de série", ciclo?.Ativo?.NumeroSerie, serie));
        if (presentes.Contains("dataEnvio")) linhas.Add(Linha(a, "dataEnvio", "Data de Envio", Dia(c?.DataNfSaida), Dia(a.Data("dataEnvio"))));
        if (presentes.Contains("nfEnvio"))
            linhas.Add(Linha(a, "nfEnvio", "NF de Envio", c is null ? null : FormatarNf(c.NfSaida, c.NfSaidaSerie, c.DataNfSaida, c.ChaveAcessoNfSaida),
                Nf(a.Dados["nfEnvio"])));
        if (presentes.Contains("dataImplantacao"))
            linhas.Add(Linha(a, "dataImplantacao", "Data de Implantação", Dia(c?.DataAtivacao), Dia(a.Data("dataImplantacao"))));
        if (presentes.Contains("dataSolicitacaoDevolucao"))
            linhas.Add(Linha(a, "dataSolicitacaoDevolucao", "Data da Solicitação de Devolução", Dia(c?.DataSolicitacaoDevolucao),
                Dia(a.Data("dataSolicitacaoDevolucao"))));
        if (presentes.Contains("dataDevolucao")) linhas.Add(Linha(a, "dataDevolucao", "Data de Devolução", Dia(c?.DataDevolucao), Dia(a.Data("dataDevolucao"))));
        if (presentes.Contains("nfDevolucao"))
            linhas.Add(Linha(a, "nfDevolucao", "NF de devolução", c is null ? null : FormatarNf(c.NfDevolucaoNumero ?? c.NfDevolucao, c.NfDevolucaoSerie,
                c.NfDevolucaoDataEmissao, c.NfDevolucaoChaveAcesso), Nf(a.Dados["nfDevolucao"])));
        a.Comparacao.Add(Bloco(a, "ciclo", "Ciclo", ciclo, linhas));
        if (ciclo is null || c is null || (CicloStatus.Final(c.Status) && !soDevolucao)) return;
        AlertaDoAtivo(a, ciclo);

        if (serie is not null)
        {
            if (serie.Length > Ativo.NumeroSerieMaxLength) Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, AtivoMessages.NumeroSerieMaximo);
            else if (await repository.FindAtivoPorSerieAsync(serie, cancellationToken) is { } dono && dono.Id != c.AtivoId)
                Impede(a, SolicitacaoOeVerificacaoCodigo.SerieEmUso, $"O número de série {serie} já pertence ao Ativo {dono.Id}.", $"/ativos/{dono.Id}/dossie");
        }
        ChaveDaNf(a, a.Dados["nfEnvio"]);
        // ABI-10: a coerência das datas corrigidas com as gravadas (as mesmas regras da edição).
        var envio = a.Data("dataEnvio") ?? NfData(a.Dados["nfEnvio"]) ?? c.DataNfSaida;
        var implantacao = a.Data("dataImplantacao") ?? c.DataAtivacao;
        if (presentes.Contains("dataImplantacao") && !CicloStatus.DeAtivoEmDiante.Contains(c.Status))
            Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, CicloMessages.DataImplantacaoAntesDoAtivo);
        if ((presentes.Contains("dataEnvio") || presentes.Contains("nfEnvio")) && envio is { } e)
            foreach (var m in CicloDatas.Envio(e, Hoje)) Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, m);
        if ((presentes.Contains("dataImplantacao") || presentes.Contains("dataEnvio") || presentes.Contains("nfEnvio")) && implantacao is { } i)
        {
            if (presentes.Contains("dataImplantacao") && i.Date > Hoje)
                Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, CicloDatas.Futura(CicloDatas.DataImplantacao));
            if (envio is { } e2 && i.Date < e2.Date) Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, CicloDatas.ImplantacaoAntesDoEnvio);
            if (presentes.Contains("dataImplantacao") && ((c.DataDevolucao is { } d && d.Date < i.Date) || (c.DataEncerramento is { } f && f.Date < i.Date)))
                Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, CicloDatas.SaidaAntesDaImplantacao);
        }
        if (a.Data("dataDevolucao") is { } devolucao)
            foreach (var m in CicloDatas.Saida(devolucao, CicloDatas.DataDevolucao, implantacao, Hoje)) Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, m);
        if (a.Data("dataSolicitacaoDevolucao") is { } solicitacao && solicitacao.Date > Hoje)
            Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, CicloDatas.Futura(CicloService.DataSolicitacaoDevolucaoRotulo));
    }

    private async Task MudancaVinculoAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        var ciclo = CicloExistente(a, SolicitacaoOePapelCiclo.Ciclo);
        var c = ciclo?.Ciclo;
        var codigoLoja = CodigoLoja(a.Texto("codigoTerceiros"));
        var codigoProjeto = a.Texto("codigoProjeto")?.ToUpperInvariant();
        var numeroContrato = a.Texto("numeroContrato");
        var dataEfetiva = a.Data("dataEfetiva");
        a.DataDaOperacao = dataEfetiva?.Date;
        var linhas = new List<SolicitacaoOeLinhaComparacaoDto>();
        if (codigoLoja is not null) linhas.Add(Linha(a, "codigoTerceiros", "Loja (Código de Terceiros)", ciclo?.Loja?.CodigoTerceiros, codigoLoja));
        if (codigoProjeto is not null) linhas.Add(Linha(a, "codigoProjeto", "Projeto", ciclo?.Projeto?.Codigo, codigoProjeto));
        if (numeroContrato is not null) linhas.Add(Linha(a, "numeroContrato", "Contrato", ciclo?.Contrato?.Numero, numeroContrato));
        linhas.Add(Linha(a, "dataEfetiva", "Data efetiva", null, Dia(dataEfetiva)));
        a.Comparacao.Add(Bloco(a, "ciclo", "Ciclo", ciclo, linhas));
        if (ciclo is null || c is null || CicloStatus.Final(c.Status)) return;
        AlertaDoAtivo(a, ciclo);
        if (c.Status == CicloStatus.Ativo)
        {
            await MudancaVinculoComCicloNovoAsync(a, ciclo, codigoLoja, codigoProjeto, numeroContrato, dataEfetiva, cancellationToken);
            return;
        }
        // A partir de Ativo (Em movimentação, Em processo de devolução, Devolvido), o vínculo não muda (ABI-09).
        if (c.Status is not (CicloStatus.Pendente or CicloStatus.EmImplantacao))
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.TransicaoForaDaTabela, CicloMessages.MudancaSoDoAtivo, LinkCiclo(c.CicloCodigo));
            return;
        }
        a.Operacao = SolicitacaoOeOperacao.MudancaVinculoNoCiclo;

        // O Projeto, o Contrato e a loja que o ciclo terá: os recebidos (criados na confirmação quando faltam) ou os atuais.
        var projeto = codigoProjeto is null ? ciclo.Projeto : await PreviaProjetoAsync(a, codigoProjeto, cancellationToken);
        if (codigoProjeto is null && ciclo.Projeto is { } atual) (a.Plano.ProjetoId, a.Plano.ProjetoInicio, a.Plano.ProjetoFim) = (atual.Id, atual.DataInicio, atual.DataFim);
        if (codigoProjeto is not null && projeto is { } p && p.Id != c.ProjetoId && ProjetoInclusao.Recusa(p.Codigo, p.Status, ProjetoInclusaoTipo.Ciclo) is { } recusa)
            Impede(a, SolicitacaoOeVerificacaoCodigo.ProjetoNaoAtivo, recusa, $"/projetos/{p.Id}");
        ContratoDaAnalise? contrato = ciclo.Contrato;
        if (numeroContrato is not null) contrato = await PreviaContratoAsync(a, numeroContrato, projeto, ContratoTipo.Contrato, cancellationToken);
        else if (codigoProjeto is not null && projeto?.Id != c.ProjetoId && contrato is not null)
            Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.ContratoOutroProjeto);
        LojaDaAnalise? loja = ciclo.Loja;
        if (codigoLoja is not null) loja = await PreviaLojaAsync(a, codigoLoja, projeto, cancellationToken);
        else a.Plano.LojaId = c.ClienteId;
        if (numeroContrato is null) a.Plano.ContratoId = c.ContratoId;
        if (dataEfetiva is null) return;
        if ((loja is not null || a.Plano.LojaACriar is not null) && (projeto is not null || a.Plano.ProjetoACriar is not null))
            await ConferirLojaAsync(a, loja, codigoLoja ?? loja?.CodigoTerceiros, projeto?.Id, contrato?.Id, dataEfetiva.Value.Date, false, cancellationToken);
    }

    /// <summary>
    /// Bloco B15 (ABI-06, "Mudança de Contrato ou de Projeto a partir de Ativo"): a operação da ABI-09 — o ciclo passa a Encerrado e nasce o ciclo Ativo no
    /// vínculo novo, com a Data de Implantação igual à data efetiva. A loja não muda (a loja nova é a Troca de Endereço); o Projeto novo pela verificação
    /// "Projeto aceita inclusão" (sem exceção) e o Contrato novo do tipo Contrato e Ativo — os que faltam são criados na confirmação, como na ABI-04; a
    /// loja Ativa, com Código de Terceiros e Vínculo de Cliente vigente com o Projeto e o Contrato novos na data efetiva. Os dois Projetos precisam estar
    /// na abrangência (conferido no acesso à solicitação e de novo pela operação).
    /// </summary>
    private async Task MudancaVinculoComCicloNovoAsync(SolicitacaoOeAvaliacao a, CicloDaAnalise ciclo, string? codigoLoja, string? codigoProjeto,
        string? numeroContrato, DateTime? dataEfetiva, CancellationToken cancellationToken)
    {
        var c = ciclo.Ciclo;
        a.Operacao = SolicitacaoOeOperacao.MudancaVinculoComCicloNovo;
        a.EfeitoDaConfirmacao = "Muda o Contrato ou o Projeto por ciclo novo: o ciclo atual passa a Encerrado (motivo “Mudança de Contrato” ou “Mudança de Projeto”, na data efetiva) e nasce o ciclo Ativo no vínculo novo, com a Data de Implantação igual à data efetiva.";
        if (codigoLoja is not null && !string.Equals(codigoLoja, ciclo.Loja?.CodigoTerceiros, StringComparison.OrdinalIgnoreCase))
            Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.LojaPelaTrocaDeEndereco);
        var projeto = codigoProjeto is null ? ciclo.Projeto : await PreviaProjetoAsync(a, codigoProjeto, cancellationToken);
        if (codigoProjeto is null && ciclo.Projeto is { } atual) (a.Plano.ProjetoId, a.Plano.ProjetoInicio, a.Plano.ProjetoFim) = (atual.Id, atual.DataInicio, atual.DataFim);
        var outroProjeto = codigoProjeto is not null && (projeto is null || projeto.Id != c.ProjetoId);
        if (projeto is { } p && outroProjeto && ProjetoInclusao.Recusa(p.Codigo, p.Status, ProjetoInclusaoTipo.Ciclo) is { } recusa)
            Impede(a, SolicitacaoOeVerificacaoCodigo.ProjetoNaoAtivo, recusa, $"/projetos/{p.Id}");
        ContratoDaAnalise? contrato = null;
        if (numeroContrato is not null) contrato = await PreviaContratoAsync(a, numeroContrato, projeto, ContratoTipo.Contrato, cancellationToken);
        else if (outroProjeto) Impede(a, SolicitacaoOeVerificacaoCodigo.CampoObrigatorio, CicloMessages.MudancaContratoObrigatorio);
        var outroContrato = numeroContrato is not null && (contrato is null || contrato.Id != c.ContratoId);
        if (!outroProjeto && !outroContrato && (numeroContrato is not null || codigoProjeto is not null))
            Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.MudancaSemDiferenca);
        a.Plano.LojaId = c.ClienteId;
        if (dataEfetiva is { } data)
            foreach (var m in CicloDatas.Movimentacao(data, CicloMessages.DataEfetivaRotulo, c.DataAtivacao, Hoje))
                Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, m);
        if (dataEfetiva is null || (projeto is null && a.Plano.ProjetoACriar is null)) return;
        if (ciclo.Loja is null)
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.CampoObrigatorio, CicloStateMachine.Obrigatorio("Cliente (loja)", CicloStatus.Ativo));
            return;
        }
        await ConferirLojaAsync(a, ciclo.Loja, ciclo.Loja.CodigoTerceiros, projeto?.Id, contrato?.Id ?? (outroContrato ? null : c.ContratoId),
            dataEfetiva.Value.Date, true, cancellationToken);
    }

    // ── Troca de Endereço e desistência (bloco B15 — ABI-06) ─────────────────────────────────────────────────────────

    /// <summary>
    /// A Troca de Endereço (ABI-06): a operação da ABI-08 — a origem Ativa passa a Em movimentação, com a Data de Saída da Localidade de Origem, e nasce o
    /// destino na loja do Código de Terceiros recebido (Pendente, o padrão, ou Ativo com a Data de Implantação), ligado à origem. A loja de destino precisa
    /// existir (a Troca de Endereço não cria a loja: sem ela, "cadastro ausente" impede), estar Ativa, ser outra e ter Vínculo de Cliente vigente com o
    /// Projeto e o Contrato na Data de Saída (no Projeto Bloqueado ou Inativo também — a exceção da D-005, Q-021 a). A desistência recebida impede
    /// ("Movimentação obsoleta").
    /// </summary>
    private async Task TrocaEnderecoAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        a.Operacao = SolicitacaoOeOperacao.TrocaEndereco;
        var origem = a.Ciclos.FirstOrDefault(c => c.Papel == SolicitacaoOePapelCiclo.Origem)?.Ciclo;
        var lojaDestino = CodigoLoja(a.Texto("codigoTerceirosDestino"));
        a.Comparacao.Add(Bloco(a, "origem", "Ciclo de origem", origem,
        [
            Linha(a, "statusOrigem", "Status", StatusRotulo(origem?.Ciclo.Status), StatusRotulo(CicloStatus.EmMovimentacao)),
            Linha(a, "dataSaidaLocalidadeOrigem", "Data de Saída da Localidade de Origem", Dia(origem?.Ciclo.DataSaidaLocalidadeOrigem),
                Dia(a.Data("dataSaidaLocalidadeOrigem"))),
        ]));
        a.Comparacao.Add(Bloco(a, "destino", "Ciclo de destino", null,
        [
            Linha(a, "codigoTerceirosDestino", "Loja de destino (Código de Terceiros)", origem?.Loja?.CodigoTerceiros, lojaDestino),
            Linha(a, "statusDestino", "Status do ciclo de destino", null, StatusRotulo(a.Texto("statusDestino")?.ToUpperInvariant()), inclusao: true),
            Linha(a, "dataImplantacao", "Data de Implantação", null, Dia(a.Data("dataImplantacao")), inclusao: true),
            Linha(a, "idCicloOeDestino", "ID do Ciclo no OE do destino", null, a.Texto("idCicloOeDestino"), inclusao: true),
        ]));
        if (a.Solicitacao.Obsoleta)
        {
            var desistencia = await repository.FindDesistenciaDeAsync(a.Solicitacao.NumeroSolicitacao, cancellationToken);
            Impede(a, SolicitacaoOeVerificacaoCodigo.MovimentacaoObsoleta,
                $"Desistência recebida na solicitação nº {desistencia ?? "—"}. A Troca de Endereço não pode ser confirmada.");
        }

        var ciclo = CicloExistente(a, SolicitacaoOePapelCiclo.Origem);
        var c = ciclo?.Ciclo;
        var dataSaida = a.Data("dataSaidaLocalidadeOrigem");
        a.DataDaOperacao = dataSaida?.Date;
        if (ciclo is null || c is null || CicloStatus.Final(c.Status)) return;
        AlertaDoAtivo(a, ciclo);
        if (c.Status != CicloStatus.Ativo)
            Impede(a, SolicitacaoOeVerificacaoCodigo.TransicaoForaDaTabela, CicloMessages.TrocaEnderecoSoDoAtivo, LinkCiclo(c.CicloCodigo));
        if (dataSaida is { } saida)
            foreach (var m in CicloDatas.Movimentacao(saida, CicloMessages.DataSaidaRotulo, c.DataAtivacao, Hoje))
                Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, m);
        var statusDestino = a.Texto("statusDestino")?.ToUpperInvariant() ?? CicloStatus.Pendente;
        if (!CicloMovimentacao.StatusDoDestino.Contains(statusDestino))
            Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.StatusDoDestinoInvalido);
        if (statusDestino == CicloStatus.Ativo)
        {
            if (a.Data("dataImplantacao") is { } implantacao)
                foreach (var m in CicloDatas.Implantacao(implantacao, null, Hoje)) Impede(a, SolicitacaoOeVerificacaoCodigo.CoerenciaDatas, m);
            else Impede(a, SolicitacaoOeVerificacaoCodigo.CampoObrigatorio, CicloStateMachine.Obrigatorio("Data de Implantação", CicloStatus.Ativo, feminino: true));
            if (string.IsNullOrWhiteSpace(ciclo.Ativo?.NumeroSerie))
                Impede(a, SolicitacaoOeVerificacaoCodigo.CampoObrigatorio, CicloStateMachine.Obrigatorio("Número de série do Ativo", CicloStatus.Ativo));
        }
        if (lojaDestino is null) return;

        // A loja de destino: a Troca de Endereço não cria a loja (ABI-06: "cadastro ausente" impede) nem o vínculo (D-005, Q-021 a).
        var loja = await repository.FindLojaPorCodigoAsync(lojaDestino, cancellationToken);
        if (loja is null)
        {
            var dados = a.Cadastro("loja");
            var link = "/clientes?action=new" + Param("codigo_terceiros", lojaDestino) + Param("razao_social", SolicitacaoOeLeitor.Texto(dados["razaoSocial"]))
                       + Param("nome_fantasia", SolicitacaoOeLeitor.Texto(dados["nomeFantasia"])) + Param("cnpj", SolicitacaoOeLeitor.Texto(dados["cnpj"]));
            var mensagem = SolicitacaoOeMessages.LojaDestinoAusente(lojaDestino);
            Impede(a, SolicitacaoOeVerificacaoCodigo.CadastroInsuficiente, mensagem, link);
            a.Previa.Add(new SolicitacaoOeCadastroPreviaDto(SolicitacaoOeCadastro.Loja, SolicitacaoOeCadastro.Rotulo(SolicitacaoOeCadastro.Loja), lojaDestino,
                SolicitacaoOeCadastro.Insuficiente, null, [new("Código de Terceiros", lojaDestino)], [mensagem], [], link));
            return;
        }
        a.Plano.LojaId = loja.Id;
        a.Previa.Add(Existente(SolicitacaoOeCadastro.Loja, lojaDestino, loja.Id, $"/clientes/{loja.Id}"));
        if (loja.Id == c.ClienteId)
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.LojaDestinoIgualOrigem);
            return;
        }
        if (c.ProjetoId is not { } projetoId)
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.CampoObrigatorio, CicloStateMachine.Obrigatorio("Projeto", CicloStatus.Ativo));
            return;
        }
        await ConferirLojaAsync(a, loja, lojaDestino, projetoId, c.ContratoId, (dataSaida ?? Hoje).Date, statusDestino == CicloStatus.Ativo, cancellationToken);
    }

    /// <summary>
    /// A desistência da Troca de Endereço (ABI-06): o efeito depende da Troca de Endereço relacionada — ainda não recebida (bloqueada por dependência);
    /// não decidida (a desistência é confirmada sem alterar dados e, na mesma ação, a Troca de Endereço fica Recusada com "Movimentação desistida no OE");
    /// confirmada com o destino ainda não Ativo e sem operação posterior (a desistência da ABI-08: a origem volta a Ativo e o destino passa a Cancelado);
    /// confirmada com o destino Ativo ou com operação posterior (impede: "A movimentação já foi efetivada na Base Instalada" — o analista recusa); recusada
    /// (confirmada sem alterar dados).
    /// </summary>
    private async Task DesistenciaAsync(SolicitacaoOeAvaliacao a, CancellationToken cancellationToken)
    {
        ComparacaoDaDesistencia(a);
        var numero = a.Versao.SolicitacaoRelacionada;
        var troca = numero is null ? null : (await repository.ListPorNumerosAsync([numero], cancellationToken)).FirstOrDefault();
        a.TrocaRelacionada = troca;
        if (troca is null || troca.TipoOperacao != SolicitacaoOeTipo.TrocaEndereco)
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.DependenciaNaoDecidida, SolicitacaoOeMessages.TrocaNaoRecebida(numero ?? "—"));
            return;
        }

        // Os ciclos da Troca de Endereço: os gravados na decisão (origem e destino) ou, ainda sem decisão, a origem dos itens dela.
        var ciclos = troca.Decisao == SolicitacaoOeDecisao.Confirmada ? SolicitacaoOeDecisaoService.CiclosDaDecisao(troca) : [];
        if (ciclos.Count == 0)
        {
            var itens = await repository.ListItensAsync(troca.Id, troca.VersaoVigente, cancellationToken);
            var item = itens.FirstOrDefault(i => SolicitacaoOeItemPapel.EhOrigem(i.Papel) && i.CicloId is not null) ?? itens.FirstOrDefault(i => i.CicloId is not null);
            if (item?.CicloId is { } origemId) ciclos = [(SolicitacaoOePapelCiclo.Origem, origemId)];
        }
        foreach (var (papel, cicloId) in ciclos)
            if (await repository.FindCicloAsync(cicloId, cancellationToken) is { } ciclo && a.Ciclos.All(x => x.Papel != papel))
                a.Ciclos.Add(new SolicitacaoOeCicloEnvolvido(papel, ciclo, null, cicloId));

        var link = $"/solicitacoes-oe/{troca.Id}";
        if (troca.Decisao is null && !SolicitacaoOeSituacao.Decidida(troca.Situacao))
        {
            a.Operacao = SolicitacaoOeOperacao.DesistenciaRecusaTroca;
            a.EfeitoDaConfirmacao = $"A desistência é confirmada sem alterar dados (a Troca de Endereço nunca foi aplicada). Na mesma ação, a Troca de Endereço nº {troca.NumeroSolicitacao} fica Recusada, com o motivo “{SolicitacaoOeMessages.MotivoMovimentacaoDesistida}”, e as duas respostas vão ao OE.";
            Alerta(a, SolicitacaoOeVerificacaoCodigo.MovimentacaoObsoleta,
                $"A confirmação recusa a Troca de Endereço nº {troca.NumeroSolicitacao}, ainda não decidida, com o motivo “{SolicitacaoOeMessages.MotivoMovimentacaoDesistida}”.",
                link);
            return;
        }
        if (troca.Decisao == SolicitacaoOeDecisao.Recusada)
        {
            a.Operacao = SolicitacaoOeOperacao.DesistenciaSemAlteracao;
            a.EfeitoDaConfirmacao = $"A Troca de Endereço nº {troca.NumeroSolicitacao} foi recusada: a desistência é confirmada sem alterar dados.";
            return;
        }

        // Confirmada: a desistência da ABI-08, só antes da efetivação.
        a.Operacao = SolicitacaoOeOperacao.DesistenciaDesfazTroca;
        a.EfeitoDaConfirmacao = "Executa a desistência da Troca de Endereço: o ciclo de origem volta a Ativo e o destino passa a Cancelado, com o motivo “Movimentação desistida”.";
        var origem = a.CicloDo(SolicitacaoOePapelCiclo.Origem);
        var destino = a.CicloDo(SolicitacaoOePapelCiclo.Destino);
        if (origem is null || destino is null)
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.CicloNaoEncontrado, CicloMessages.SemTrocaEmAndamento, link);
            return;
        }
        if (destino.Ciclo.Status is not (CicloStatus.Pendente or CicloStatus.EmImplantacao)
            || await cicloRepository.TemOperacaoPosteriorAsync(destino.Ciclo.Id, cancellationToken))
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, SolicitacaoOeMessages.MovimentacaoJaEfetivada, LinkCiclo(destino.Ciclo.CicloCodigo));
            return;
        }
        if (origem.Ciclo.Status != CicloStatus.EmMovimentacao)
            Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.SemTrocaEmAndamento, LinkCiclo(origem.Ciclo.CicloCodigo));
    }

    private static void ComparacaoDaDesistencia(SolicitacaoOeAvaliacao a) =>
        a.Comparacao.Add(Bloco(a, "desistencia", "Desistência da Troca de Endereço", null,
        [
            new SolicitacaoOeLinhaComparacaoDto("solicitacaoRelacionada", "Solicitação relacionada", null, null, a.Versao.SolicitacaoRelacionada,
                SolicitacaoOeSituacaoCampo.Muda, SolicitacaoOeSituacaoCampo.Label(SolicitacaoOeSituacaoCampo.Muda)),
            new SolicitacaoOeLinhaComparacaoDto("justificativa", "Justificativa", null, null, a.Versao.Justificativa, SolicitacaoOeSituacaoCampo.Muda,
                SolicitacaoOeSituacaoCampo.Label(SolicitacaoOeSituacaoCampo.Muda)),
        ]));

    // ── Prévia dos cadastros (D-010) ───────────────────────────────────────────────────────────────────────────────

    private async Task<ProjetoDaAnalise?> PreviaProjetoAsync(SolicitacaoOeAvaliacao a, string codigo, CancellationToken cancellationToken)
    {
        var dados = a.Cadastro("projeto");
        var nome = SolicitacaoOeLeitor.Texto(dados["nome"]);
        var inicio = SolicitacaoOeLeitor.Data(dados["dataInicio"]);
        var fim = SolicitacaoOeLeitor.Data(dados["dataFim"]);
        if (await repository.FindProjetoPorCodigoAsync(codigo, cancellationToken) is { } existente)
        {
            (a.Plano.ProjetoId, a.Plano.ProjetoInicio, a.Plano.ProjetoFim) = (existente.Id, existente.DataInicio, existente.DataFim);
            a.Previa.Add(Existente(SolicitacaoOeCadastro.Projeto, codigo, existente.Id, $"/projetos/{existente.Id}",
                Diferenca("Nome", existente.Nome, nome), Diferenca("Data de Início", Dia(existente.DataInicio), Dia(inicio)),
                Diferenca("Data de Fim", Dia(existente.DataFim), Dia(fim))));
            return existente;
        }
        var input = new CreateProjetoInput
        {
            CodigoProjeto = codigo,
            NomeProjeto = nome,
            Descricao = SolicitacaoOeLeitor.Texto(dados["descricao"]),
            DataInicio = inicio?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? SolicitacaoOeLeitor.Texto(dados["dataInicio"]),
            DataFim = fim?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? SolicitacaoOeLeitor.Texto(dados["dataFim"]),
        };
        var erros = await projetos.ValidarInclusaoAsync(input, cancellationToken);
        var link = $"/projetos?action=new&codigo_projeto={Uri.EscapeDataString(codigo)}" + Param("nome_projeto", nome) + Param("data_inicio", input.DataInicio)
                   + Param("data_fim", input.DataFim);
        Novo(a, SolicitacaoOeCadastro.Projeto, codigo, erros.Select(e => e["message"] as string ?? string.Empty).ToList(), link,
            [new("Código", codigo), new("Nome", nome), new("Data de Início", Dia(inicio)), new("Data de Fim", Dia(fim) ?? "sem fim"), new("Origem", "Integração")]);
        if (erros.Count == 0) (a.Plano.ProjetoACriar, a.Plano.ProjetoInicio, a.Plano.ProjetoFim) = (input, inicio, fim);
        return null;
    }

    private async Task<ContratoDaAnalise?> PreviaContratoAsync(SolicitacaoOeAvaliacao a, string numero, ProjetoDaAnalise? projeto, string tipo,
        CancellationToken cancellationToken, ContratoDaAnalise? pai = null)
    {
        var aditivo = tipo == ContratoTipo.Aditivo;
        var cadastro = aditivo ? SolicitacaoOeCadastro.Aditivo : SolicitacaoOeCadastro.Contrato;
        var dados = a.Cadastro(aditivo ? "aditivo" : "contrato");
        if (projeto is not null && await repository.FindContratoPorNumeroAsync(projeto.Id, numero, cancellationToken) is { } existente)
        {
            if (aditivo) a.Plano.AditivoId = existente.Id;
            else a.Plano.ContratoId = existente.Id;
            a.Previa.Add(Existente(cadastro, numero, existente.Id, $"/contratos/{existente.Id}",
                Diferenca("Tipo", TipoContratoRotulo(existente.Tipo), SolicitacaoOeLeitor.Texto(dados["tipo"]) is { } t ? TipoContratoRotulo(t.ToUpperInvariant()) : null)));
            if (aditivo)
            {
                if (existente.Tipo != ContratoTipo.Aditivo || (pai is not null && existente.ContratoPaiId != pai.Id))
                    Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.AditivoDeOutroContrato, $"/contratos/{existente.Id}");
                return existente;
            }
            if (existente.Tipo != ContratoTipo.Contrato)
                Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.ContratoDoCicloAditivo, $"/contratos/{existente.Id}");
            if (existente.Status != ContratoStatus.Ativo)
                Impede(a, SolicitacaoOeVerificacaoCodigo.ContratoNaoAtivo, ContratoNaoAceita(existente), $"/contratos/{existente.Id}");
            else if (existente.DataFim is { } fim && fim.Date < Hoje)
                Alerta(a, SolicitacaoOeVerificacaoCodigo.ContratoVencido, $"O Contrato {existente.Numero} está com a data de fim vencida.", $"/contratos/{existente.Id}");
            return existente;
        }
        var input = new CreateContratoInput
        {
            ProjetoId = projeto is null ? null : JsonSerializer.SerializeToElement(projeto.Id),
            NumeroContrato = numero,
            Tipo = tipo,
            Descricao = SolicitacaoOeLeitor.Texto(dados["descricao"]),
            DataInicio = SolicitacaoOeLeitor.Data(dados["dataInicio"])?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DataFim = SolicitacaoOeLeitor.Data(dados["dataFim"])?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ContratoPaiId = aditivo && pai is not null ? JsonSerializer.SerializeToElement(pai.Id) : null,
        };
        var erros = (await contratos.ValidarInclusaoAsync(input, projeto?.Id, cancellationToken))
            .Where(e => !(aditivo && pai is null && a.Plano.ContratoACriar is not null && (e["field"] as string) == "contrato_pai_id")) // o pai será criado junto
            .Select(e => e["message"] as string ?? string.Empty).ToList();
        // O link abre a inclusão do Contrato preenchida com os dados recebidos ([proposta] da ABI-03).
        var link = "/contratos?action=new" + Param("numero_contrato", numero) + Param("tipo", tipo) + Param("projeto_id", projeto?.Id.ToString(CultureInfo.InvariantCulture))
                   + Param("contrato_pai_id", aditivo ? pai?.Id.ToString(CultureInfo.InvariantCulture) : null) + Param("descricao", input.Descricao)
                   + Param("data_inicio", input.DataInicio) + Param("data_fim", input.DataFim);
        Novo(a, cadastro, numero, erros, link,
            [new("Número", numero), new("Tipo", TipoContratoRotulo(tipo)), new("Projeto", projeto?.Codigo ?? a.Plano.ProjetoACriar?.CodigoProjeto)]);
        if (erros.Count == 0)
        {
            if (aditivo) a.Plano.AditivoACriar = input;
            else a.Plano.ContratoACriar = input;
        }
        return null;
    }

    private async Task<LojaDaAnalise?> PreviaLojaAsync(SolicitacaoOeAvaliacao a, string codigo, ProjetoDaAnalise? projeto, CancellationToken cancellationToken)
    {
        var dados = a.Cadastro("loja");
        var endereco = dados["endereco"] as JsonObject ?? [];
        string? T(JsonObject o, string campo) => SolicitacaoOeLeitor.Texto(o[campo]);
        if (await repository.FindLojaPorCodigoAsync(codigo, cancellationToken) is { } existente)
        {
            a.Plano.LojaId = existente.Id;
            a.Previa.Add(Existente(SolicitacaoOeCadastro.Loja, codigo, existente.Id, $"/clientes/{existente.Id}",
                Diferenca("Razão Social", existente.RazaoSocial, T(dados, "razaoSocial")), Diferenca("Nome Fantasia", existente.NomeFantasia, T(dados, "nomeFantasia")),
                Diferenca("CNPJ", existente.Cnpj, T(dados, "cnpj"))));
            return existente;
        }
        var input = new CreateClienteInput
        {
            CodigoTerceiros = codigo,
            RazaoSocial = T(dados, "razaoSocial"),
            NomeFantasia = T(dados, "nomeFantasia"),
            Cnpj = T(dados, "cnpj"),
            Endereco = T(endereco, "logradouro") ?? T(dados, "endereco"),
            Numero = T(endereco, "numero"),
            Complemento = T(endereco, "complemento"),
            Bairro = T(endereco, "bairro"),
            Cidade = T(endereco, "cidade"),
            Uf = T(endereco, "uf"),
            Cep = T(endereco, "cep"),
            Tipo = T(dados, "tipo"),
        };
        var erros = (await clientes.ValidarInclusaoAsync(input, cancellationToken)).Select(e => e["message"] as string ?? string.Empty).ToList();
        var link = "/clientes?action=new" + Param("codigo_terceiros", codigo) + Param("razao_social", input.RazaoSocial) + Param("nome_fantasia", input.NomeFantasia)
                   + Param("cnpj", input.Cnpj) + Param("endereco", input.Endereco) + Param("numero", input.Numero) + Param("complemento", input.Complemento)
                   + Param("bairro", input.Bairro) + Param("cidade", input.Cidade) + Param("uf", input.Uf) + Param("cep", input.Cep);
        Novo(a, SolicitacaoOeCadastro.Loja, codigo, erros, link,
        [
            new("Código de Terceiros", codigo), new("Razão Social", input.RazaoSocial), new("Nome Fantasia", input.NomeFantasia), new("CNPJ", input.Cnpj),
            new("Endereço", string.Join(", ", new[] { input.Endereco, input.Numero, input.Complemento, input.Bairro, input.Cidade, input.Uf, input.Cep }
                .Where(x => !string.IsNullOrWhiteSpace(x)))),
            new("Origem", "Integração"),
        ]);
        if (erros.Count > 0) return null;
        a.Plano.LojaACriar = input;
        // O Vínculo de Cliente da loja nova: com o Projeto da solicitação, sem Contrato, com a vigência do Projeto (CLI-04).
        var projetoCodigo = projeto?.Codigo ?? a.Plano.ProjetoACriar?.CodigoProjeto;
        a.Previa.Add(new SolicitacaoOeCadastroPreviaDto(SolicitacaoOeCadastro.VinculoCliente, SolicitacaoOeCadastro.Rotulo(SolicitacaoOeCadastro.VinculoCliente),
            $"{codigo} — {projetoCodigo}", SolicitacaoOeCadastro.Criar, null,
            [
                new("Loja", codigo), new("Projeto", projetoCodigo), new("Contrato", "sem Contrato"),
                new("Vigência Inicial", Dia(a.Plano.ProjetoInicio)), new("Vigência Final", Dia(a.Plano.ProjetoFim) ?? "sem fim"),
            ], [], [], null));
        return null;
    }

    private async Task<ModeloDaAnalise?> PreviaModeloAsync(SolicitacaoOeAvaliacao a, string partNumber, CancellationToken cancellationToken)
    {
        var dados = a.Cadastro("modelo");
        if (await repository.FindModeloPorPartNumberAsync(partNumber, cancellationToken) is { } existente)
        {
            a.Plano.ModeloId = existente.Id;
            a.Previa.Add(Existente(SolicitacaoOeCadastro.Modelo, partNumber, existente.Id, "/cadastros/modelos-ativo",
                Diferenca("Nome", existente.Nome, SolicitacaoOeLeitor.Texto(dados["nome"])),
                Diferenca("Código do Produto", existente.CodigoProduto, SolicitacaoOeLeitor.Texto(dados["codigoProduto"]))));
            return existente;
        }
        a.TiposAtivo = await repository.ListTiposAtivoAsync(cancellationToken);
        var fabricanteNome = SolicitacaoOeLeitor.Texto(dados["fabricante"]);
        var tecnologiaNome = SolicitacaoOeLeitor.Texto(dados["tecnologia"]);
        var motivos = new List<string>();
        int? fabricanteId = null, tecnologiaId = null;
        if (fabricanteNome is not null)
        {
            fabricanteId = (await repository.ListFabricantesAsync(cancellationToken)).FirstOrDefault(f => CatalogoRegras.ChaveNome(f.Nome) == CatalogoRegras.ChaveNome(fabricanteNome))?.Id;
            if (fabricanteId is null) motivos.Add($"Fabricante {fabricanteNome} não existe na Base Instalada.");
        }
        if (tecnologiaNome is not null)
        {
            tecnologiaId = (await repository.ListTecnologiasAsync(cancellationToken)).FirstOrDefault(t => CatalogoRegras.ChaveNome(t.Nome) == CatalogoRegras.ChaveNome(tecnologiaNome))?.Id;
            if (tecnologiaId is null) motivos.Add($"Tecnologia de Equipamento {tecnologiaNome} não existe na Base Instalada.");
        }
        var tipoAtivo = a.TipoAtivoId is { } escolhido ? a.TiposAtivo.FirstOrDefault(t => t.Id == escolhido) : null;
        var input = new ModeloAtivoCreateInput
        {
            FabricanteId = fabricanteId is { } f ? JsonSerializer.SerializeToElement(f) : null,
            TecnologiaId = tecnologiaId is { } t ? JsonSerializer.SerializeToElement(t) : null,
            TipoAtivoId = tipoAtivo is not null ? JsonSerializer.SerializeToElement(tipoAtivo.Id) : null,
            Nome = SolicitacaoOeLeitor.Texto(dados["nome"]),
            PartNumber = partNumber,
            CodigoProduto = SolicitacaoOeLeitor.Texto(dados["codigoProduto"]),
            Descricao = SolicitacaoOeLeitor.Texto(dados["descricao"]),
        };
        // As validações do próprio cadastro (CAT-02), sem as que já têm o motivo acima (Fabricante e Tecnologia pelo nome) e sem a do Tipo de Ativo (a escolha).
        var validacoes = await catalogo.ValidarModeloAsync(input, cancellationToken);
        motivos.AddRange(validacoes
            .Where(e => (e["field"] as string) is not (CadastroCampos.TipoAtivoId)
                        && !((e["field"] as string) == CadastroCampos.FabricanteId && fabricanteNome is not null && fabricanteId is null)
                        && !((e["field"] as string) == CadastroCampos.TecnologiaId && tecnologiaNome is not null && tecnologiaId is null))
            .Select(e => e["message"] as string ?? string.Empty));
        var dadosPrevia = new List<SolicitacaoOeDadoDto>
        {
            new("Part Number", partNumber), new("Código do Produto", input.CodigoProduto), new("Nome", input.Nome), new("Fabricante", fabricanteNome),
            new("Tecnologia de Equipamento", tecnologiaNome), new("Tipo de Ativo", tipoAtivo?.Nome),
        };
        if (motivos.Count > 0)
        {
            Novo(a, SolicitacaoOeCadastro.Modelo, partNumber, motivos, "/cadastros/modelos-ativo", dadosPrevia);
            return null;
        }
        if (tipoAtivo is null)
        {
            // [proposta] O OE não envia o Tipo de Ativo: o analista escolhe; sem a escolha, a linha impede.
            Impede(a, SolicitacaoOeVerificacaoCodigo.CadastroInsuficiente, $"Informe o Tipo de Ativo do Modelo {partNumber}.");
            a.Previa.Add(new SolicitacaoOeCadastroPreviaDto(SolicitacaoOeCadastro.Modelo, SolicitacaoOeCadastro.Rotulo(SolicitacaoOeCadastro.Modelo), partNumber,
                SolicitacaoOeCadastro.Insuficiente, null, dadosPrevia, [$"Informe o Tipo de Ativo do Modelo {partNumber}."], [], null));
            return null;
        }
        Novo(a, SolicitacaoOeCadastro.Modelo, partNumber, [], null, dadosPrevia);
        a.Plano.ModeloACriar = input;
        return null;
    }

    private async Task<AtivoPorSerie?> PreviaAtivoAsync(SolicitacaoOeAvaliacao a, string serie, ModeloDaAnalise? modelo, string? partNumber,
        CancellationToken cancellationToken)
    {
        if (await repository.FindAtivoPorSerieAsync(serie, cancellationToken) is { } existente)
        {
            a.Plano.AtivoId = existente.Id;
            a.Previa.Add(new SolicitacaoOeCadastroPreviaDto(SolicitacaoOeCadastro.Ativo, SolicitacaoOeCadastro.Rotulo(SolicitacaoOeCadastro.Ativo), serie,
                SolicitacaoOeCadastro.Existe, existente.Id, [], [], [], $"/ativos/{existente.Id}/dossie"));
            return existente;
        }
        var descricao = SolicitacaoOeLeitor.Texto(a.Cadastro("ativo")["descricao"]) ?? modelo?.Nome ?? SolicitacaoOeLeitor.Texto(a.Cadastro("modelo")["nome"]);
        a.Plano.AtivoACriar = new CreateAtivoInput { Descricao = descricao, NumeroSerie = serie, Status = AtivoStatus.Ativo };
        a.Previa.Add(new SolicitacaoOeCadastroPreviaDto(SolicitacaoOeCadastro.Ativo, SolicitacaoOeCadastro.Rotulo(SolicitacaoOeCadastro.Ativo), serie,
            SolicitacaoOeCadastro.Criar, null, [new("Número de série", serie), new("Modelo (Part Number)", partNumber), new("Descrição", descricao)], [], [], null));
        return null;
    }

    /// <summary>
    /// A loja na data da operação (AJ-BI-01): Ativa, com Código de Terceiros no Ativo e com Vínculo de Cliente vigente com o Projeto e o Contrato — a
    /// loja nova conta com o vínculo que a confirmação vai criar (o Projeto, sem Contrato, com a vigência do Projeto); a loja existente não ganha vínculo
    /// automático [proposta].
    /// </summary>
    private async Task ConferirLojaAsync(SolicitacaoOeAvaliacao a, LojaDaAnalise? loja, string? codigo, int? projetoId, int? contratoId, DateTime data,
        bool ativo, CancellationToken cancellationToken)
    {
        var projetoCodigo = projetoId is { } pid ? (await repository.FindProjetoPorIdAsync(pid, cancellationToken))?.Codigo
                            : a.Plano.ProjetoACriar?.CodigoProjeto;
        if (loja is null)
        {
            if (a.Plano.LojaACriar is null) return; // a loja não existe e não pode ser criada: a prévia já impede
            var nome = a.Plano.LojaACriar.NomeFantasia ?? a.Plano.LojaACriar.RazaoSocial ?? codigo;
            var vigencia = a.Plano.ProjetoInicio is { } inicio ? new VinculoVigencia(projetoId ?? 0, null, inicio.Date, a.Plano.ProjetoFim?.Date) : null;
            if (vigencia is null || !vigencia.VigenteEm(data))
                Impede(a, SolicitacaoOeVerificacaoCodigo.LojaVinculo, SemVinculo(nome, projetoCodigo));
            return;
        }
        if (loja.Status != ClienteStatus.Ativo)
        {
            Impede(a, SolicitacaoOeVerificacaoCodigo.LojaVinculo, $"A loja {loja.Nome} está inativa.", $"/clientes/{loja.Id}");
            return;
        }
        if (ativo && string.IsNullOrWhiteSpace(loja.CodigoTerceiros))
            Impede(a, SolicitacaoOeVerificacaoCodigo.LojaVinculo, CicloMessages.LojaSemCodigo(loja.Nome), $"/clientes/{loja.Id}");
        var vinculos = projetoId is { } projeto ? await repository.ListVinculosAsync(loja.Id, projeto, cancellationToken) : [];
        if (projetoId is null || !CoberturaDosCiclos.VigenteNumaData(vinculos, projetoId.Value, contratoId, data))
            Impede(a, SolicitacaoOeVerificacaoCodigo.LojaVinculo, SemVinculo(loja.Nome, projetoCodigo), "/vinculos-clientes");
    }

    private static string SemVinculo(string? loja, string? projeto) =>
        $"A loja {loja} não tem Vínculo de Cliente vigente com o Projeto {projeto} na data da operação.";

    private static string ContratoNaoAceita(ContratoDaAnalise c) => $"O Contrato {c.Numero} está {ContratoStatus.Label(c.Status)} e não aceita ciclo novo.";

    private static void ChaveDaNf(SolicitacaoOeAvaliacao a, JsonNode? nf)
    {
        if (nf is JsonObject o && SolicitacaoOeLeitor.Texto(o["chaveAcesso"]) is { } chave && CicloValues.Digits(chave) != 44)
            Impede(a, SolicitacaoOeVerificacaoCodigo.ValorInvalido, CicloMessages.ChaveAcessoInvalida);
    }

    // ── Apoio ──────────────────────────────────────────────────────────────────────────────────────────────────────

    private static SolicitacaoOeCadastroPreviaDto Existente(string cadastro, string valor, int id, string? link, params SolicitacaoOeDiferencaDto?[] diferencas) =>
        new(cadastro, SolicitacaoOeCadastro.Rotulo(cadastro), valor, SolicitacaoOeCadastro.Existe, id, [], [],
            diferencas.Where(d => d is not null).Select(d => d!).ToList(), link);

    /// <summary>O cadastro que falta: "será criado" (Alerta) ou "dados insuficientes" (Impede, com os motivos e o link da tela do cadastro).</summary>
    private static void Novo(SolicitacaoOeAvaliacao a, string cadastro, string valor, IReadOnlyList<string> motivos, string? link,
        IReadOnlyList<SolicitacaoOeDadoDto> dados)
    {
        var rotulo = SolicitacaoOeCadastro.Rotulo(cadastro);
        if (motivos.Count == 0)
        {
            Alerta(a, SolicitacaoOeVerificacaoCodigo.CadastroACriar,
                $"{rotulo} {valor} não existe na Base Instalada e será criado na confirmação, com os dados recebidos do OE.");
            a.Previa.Add(new SolicitacaoOeCadastroPreviaDto(cadastro, rotulo, valor, SolicitacaoOeCadastro.Criar, null, dados, [], [], null));
            return;
        }
        var texto = string.Join(" ", motivos.Select(m => m.Trim()).Where(m => m.Length > 0).Distinct());
        if (!texto.EndsWith('.')) texto += ".";
        Impede(a, SolicitacaoOeVerificacaoCodigo.CadastroInsuficiente,
            $"{rotulo} {valor} não existe na Base Instalada, e os dados recebidos do OE não bastam para criá-lo: {texto} Complete o cadastro antes de confirmar.",
            link);
        a.Previa.Add(new SolicitacaoOeCadastroPreviaDto(cadastro, rotulo, valor, SolicitacaoOeCadastro.Insuficiente, null, dados, motivos, [], link));
    }

    private static SolicitacaoOeDiferencaDto? Diferenca(string rotulo, string? naBaseInstalada, string? recebido) =>
        recebido is null || Iguais(naBaseInstalada, recebido) ? null : new SolicitacaoOeDiferencaDto(rotulo, naBaseInstalada, recebido);

    private static void Impede(SolicitacaoOeAvaliacao a, string codigo, string mensagem, string? link = null)
    {
        if (!a.Verificacoes.Any(v => v.Codigo == codigo && v.Mensagem == mensagem))
            a.Verificacoes.Add(new SolicitacaoOeVerificacaoDto(codigo, SolicitacaoOeResultadoVerificacao.Impede, mensagem, link));
    }

    private static void Alerta(SolicitacaoOeAvaliacao a, string codigo, string mensagem, string? link = null)
    {
        if (!a.Verificacoes.Any(v => v.Codigo == codigo && v.Mensagem == mensagem))
            a.Verificacoes.Add(new SolicitacaoOeVerificacaoDto(codigo, SolicitacaoOeResultadoVerificacao.Alerta, mensagem, link));
    }

    private static SolicitacaoOeBlocoComparacaoDto Bloco(SolicitacaoOeAvaliacao a, string chave, string titulo, CicloDaAnalise? ciclo,
        IReadOnlyList<SolicitacaoOeLinhaComparacaoDto> linhas) =>
        new(chave, titulo, ciclo?.Ciclo.Id, ciclo?.Ciclo.CicloCodigo, linhas);

    /// <summary>
    /// Uma linha da comparação: "Divergente" quando o valor anterior no OE (quando vem) difere do atual na aplicação; senão "Muda" quando o proposto
    /// difere do atual, ou "Igual". Na Inclusão de ciclo, o atual é "—" e tudo muda.
    /// </summary>
    private static SolicitacaoOeLinhaComparacaoDto Linha(SolicitacaoOeAvaliacao a, string campo, string rotulo, string? atual, string? proposto,
        bool inclusao = false)
    {
        var antes = a.Anteriores is { } anteriores && anteriores[campo] is { } valor ? Valor(valor) : null;
        string situacao;
        if (inclusao) situacao = SolicitacaoOeSituacaoCampo.Muda;
        else if (antes is not null && !Iguais(antes, atual)) situacao = SolicitacaoOeSituacaoCampo.Divergente;
        else situacao = Iguais(proposto, atual) ? SolicitacaoOeSituacaoCampo.Igual : SolicitacaoOeSituacaoCampo.Muda;
        return new SolicitacaoOeLinhaComparacaoDto(campo, rotulo, antes, inclusao ? null : atual, proposto, situacao, SolicitacaoOeSituacaoCampo.Label(situacao));
    }

    /// <summary>O valor anterior no OE na forma da tela (datas em dd/MM/aaaa, a NF por extenso, status pelo rótulo).</summary>
    private static string? Valor(JsonNode valor)
    {
        if (valor is JsonObject) return Nf(valor);
        var texto = SolicitacaoOeLeitor.Texto(valor);
        if (texto is null) return null;
        if (texto.Length >= 10 && char.IsAsciiDigit(texto[0]) && SolicitacaoOeLeitor.Data(valor) is { } dia) return Dia(dia);
        return CicloStatus.LabelOf(texto.ToUpperInvariant()) ?? texto;
    }

    private static bool Iguais(string? a, string? b) =>
        string.Equals(Normalizar(a), Normalizar(b), StringComparison.OrdinalIgnoreCase);

    private static string Normalizar(string? valor) => valor is null or "—" ? string.Empty : string.Join(' ', valor.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public static string? Dia(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string? StatusRotulo(string? status) => string.IsNullOrEmpty(status) ? null : CicloStatus.LabelOrSelf(status);

    private static string? Nf(JsonNode? nf) => nf is JsonObject o
        ? FormatarNf(SolicitacaoOeLeitor.Texto(o["numero"]), SolicitacaoOeLeitor.Texto(o["serie"]), SolicitacaoOeLeitor.Data(o["dataEmissao"]),
            SolicitacaoOeLeitor.Texto(o["chaveAcesso"]))
        : SolicitacaoOeLeitor.Texto(nf);

    private static DateTime? NfData(JsonNode? nf) => nf is JsonObject o ? SolicitacaoOeLeitor.Data(o["dataEmissao"]) : null;

    public static string? FormatarNf(string? numero, string? serie, DateTime? emissao, string? chave)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(numero)) partes.Add($"nº {numero}");
        if (!string.IsNullOrWhiteSpace(serie)) partes.Add($"série {serie}");
        if (emissao is { } e) partes.Add($"emissão {Dia(e)}");
        if (!string.IsNullOrWhiteSpace(chave)) partes.Add($"chave {chave}");
        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }

    private static string? CodigoLoja(string? codigo) => codigo is null ? null : Cliente.CompletarCodigoTerceiros(codigo) ?? codigo;

    /// <summary>Rótulo da situação do Ativo nas mensagens ("O Ativo está Baixado.").</summary>
    public static string AtivoRotulo(string? status) => status switch
    {
        AtivoStatus.Ativo => "Ativo",
        AtivoStatus.Baixado => "Baixado",
        null or "" => string.Empty,
        _ => CultureInfo.GetCultureInfo("pt-BR").TextInfo.ToTitleCase(status.ToLowerInvariant().Replace('_', ' ')),
    };

    private static string? TipoContratoRotulo(string? tipo) => tipo switch
    {
        ContratoTipo.Contrato => "Contrato",
        ContratoTipo.Aditivo => "Aditivo",
        _ => tipo,
    };

    private static bool Presente(JsonNode? valor) => valor switch
    {
        null => false,
        JsonObject o => o.Count > 0,
        JsonValue v when v.GetValueKind() == JsonValueKind.Null => false,
        JsonValue v when v.GetValueKind() == JsonValueKind.String => !string.IsNullOrWhiteSpace(v.GetValue<string>()),
        _ => true,
    };

    private static string? LinkCiclo(string? codigo) => codigo is null ? null : $"/base-instalada/geral?busca={Uri.EscapeDataString(codigo)}";

    private static string Param(string nome, string? valor) => string.IsNullOrWhiteSpace(valor) ? string.Empty : $"&{nome}={Uri.EscapeDataString(valor)}";

    private static JsonObject? Objeto(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
