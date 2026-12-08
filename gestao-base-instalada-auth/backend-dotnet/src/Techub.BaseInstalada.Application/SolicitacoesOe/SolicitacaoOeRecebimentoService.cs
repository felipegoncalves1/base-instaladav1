using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>
/// Recebimento das Solicitações de Conciliação do Novo OE (bloco B13 — ABI-01), pela rota de entrada autenticada por credencial técnica (não depende de
/// usuário logado nem da empresa ativa da sessão — CTX-02: a empresa vem do código do Tenant). Na ordem:
/// <list type="number">
/// <item>Integração desabilitada = 503 <c>INTEGRACAO_OE_DESABILITADA</c> com a mensagem da história.</item>
/// <item>Credencial (chave, carimbo de tempo de até 5 minutos e assinatura do corpo — <see cref="IntegracaoOeCredencial"/>): recusa = 401
/// <c>CREDENCIAL_INTEGRACAO_INVALIDA</c>, nada gravado e a tentativa na trilha (<c>acesso_negado_integracao_oe</c>, com o motivo).</item>
/// <item>Estrutura (<see cref="SolicitacaoOeLeitor"/>): recusa = 400 <c>ESTRUTURA_INVALIDA</c> com a lista dos erros, sem gravar a versão para fins de
/// idempotência (o reenvio corrigido com a mesma versão é primeiro recebimento).</item>
/// <item>Empresa do Tenant: sem empresa = 422 <c>EMPRESA_NAO_ENCONTRADA</c> ("Empresa não encontrada para o Tenant {código}"); Bloqueada, Inativa ou
/// Encerrada = 422 <c>EMPRESA_NAO_ATIVA</c> ("Empresa {situação} na Base Instalada"), nada gravado (o reenvio depois da reativação é primeiro
/// recebimento — D-008, Q-033).</item>
/// <item>Gravação numa só transação: a solicitação, a versão (com os JSONs e a resposta), os itens e as dependências. A mesma versão de novo = a mesma
/// resposta, sem segundo registro (Tenant + Nº + versão); a versão nova de solicitação não decidida fica vigente e a anterior Substituída (a data de
/// abertura não muda); a menor que a vigente é gravada Substituída; a nova de solicitação já Confirmada ou Recusada fica em Conflito de versão (Em
/// conciliação), sem mudar a decisão, com 409 <c>SOLICITACAO_JA_DECIDIDA</c> e a versão decidida; a que depende de outra Recusada entra Em reanálise,
/// com o motivo e o link da recusada, e o aviso de reanálise (<c>conciliacao.reanalise</c>) vai para o outbox na mesma transação; a desistência deixa a
/// Troca de Endereço relacionada "Obsoleta — desistência recebida" (e a Troca de Endereço que chega depois da desistência já entra obsoleta).</item>
/// </list>
/// Todo recebimento (gravado, repetido, em conflito ou recusado por estrutura ou empresa) vai para a trilha (<c>recebimento_solicitacao_oe</c>, com o Nº,
/// a versão, o tipo, a empresa, a data e hora e o resultado) e para <c>integration_logs</c> (o padrão da integração do escopo contratado; a ABI-16 lista
/// as recusas no recebimento por ele).
/// </summary>
public sealed class SolicitacaoOeRecebimentoService(
    IntegracaoOeConfiguracaoService configuracao,
    ISolicitacaoOeRepository repository,
    IUnitOfWork unitOfWork,
    BusinessUnitContext businessUnit,
    DomainEventService eventos,
    IAuditTrail trail,
    IRequestContext request,
    IClock clock,
    ILogger<SolicitacaoOeRecebimentoService> logger)
{
    public const string EventoReanalise = "conciliacao.reanalise";

    private const int Status201 = 201;
    private const int Status400 = 400;
    private const int Status409 = 409;
    private const int Status422 = 422;

    private sealed record Gravacao(SolicitacaoOeRespostaRecebimento Resposta, string Resultado, int SolicitacaoId, string Situacao);

    public async Task<SolicitacaoOeRespostaRecebimento> ReceberAsync(SolicitacaoOeChamada chamada, CancellationToken cancellationToken = default)
    {
        var inicio = clock.Now;
        var config = await configuracao.CarregarAsync(cancellationToken);
        if (!config.Habilitada)
        {
            await TrilhaCredencialAsync("integração com o OE desabilitada", cancellationToken);
            return Falha(new Error(ErrorType.Unavailable, SolicitacaoOeMessages.Desabilitada, SolicitacaoOeMessages.DesabilitadaCodigo));
        }

        string? motivo;
        try
        {
            motivo = IntegracaoOeCredencial.Conferir(config, chamada, clock.UtcNow, configuracao.DecifrarSegredo);
        }
        catch (WebhookException)
        {
            motivo = "segredo de assinatura ilegível (chave de criptografia da aplicação ausente ou diferente)";
        }
        if (motivo is not null)
        {
            await TrilhaCredencialAsync(motivo, cancellationToken);
            return Falha(new Error(ErrorType.Unauthorized, SolicitacaoOeMessages.CredencialInvalida, SolicitacaoOeMessages.CredencialInvalidaCodigo));
        }

        var leitura = SolicitacaoOeLeitor.Ler(chamada.Corpo);
        if (leitura.Entrada is not { } entrada)
        {
            var empresaDoLog = leitura.CodigoTenant is { } codigo ? await repository.FindEmpresaPorCodigoAsync(codigo, cancellationToken) : null;
            var erro = new Error(ErrorType.Validation, SolicitacaoOeMessages.EstruturaInvalida, SolicitacaoOeMessages.EstruturaInvalidaCodigo, leitura.Erros);
            var texto = string.Join(" ", leitura.Erros.Select(e => e["message"] as string));
            await RegistrarAsync(empresaDoLog, leitura.Numero, leitura.Versao, leitura.Tipo, leitura.CodigoTenant, null, Status400,
                SolicitacaoOeRecebimento.Recusada, null, texto, chamada, inicio, cancellationToken);
            return Falha(erro);
        }

        var empresa = await repository.FindEmpresaPorCodigoAsync(entrada.CodigoTenant, cancellationToken);
        if (empresa is null)
        {
            var mensagem = SolicitacaoOeMessages.EmpresaNaoEncontrada(entrada.CodigoTenant);
            await RegistrarAsync(null, entrada.NumeroSolicitacao, entrada.Versao, entrada.TipoOperacao, entrada.CodigoTenant, null,
                Status422, SolicitacaoOeRecebimento.Recusada, null, mensagem, chamada, inicio, cancellationToken);
            return Falha(new Error((ErrorType)Status422, mensagem, SolicitacaoOeMessages.EmpresaNaoEncontradaCodigo,
                [ErrorDetail.Field("codigoTenant", mensagem)]));
        }
        if (empresa.Status != EmpresaStatus.Ativa)
        {
            var mensagem = SolicitacaoOeMessages.EmpresaNaoAtiva(EmpresaStatus.Label(empresa.Status));
            await RegistrarAsync(empresa, entrada.NumeroSolicitacao, entrada.Versao, entrada.TipoOperacao, entrada.CodigoTenant, null,
                Status422, SolicitacaoOeRecebimento.Recusada, null, mensagem, chamada, inicio, cancellationToken);
            return Falha(new Error((ErrorType)Status422, mensagem, SolicitacaoOeMessages.EmpresaNaoAtivaCodigo,
                [ErrorDetail.Of(("code", SolicitacaoOeMessages.EmpresaNaoAtivaCodigo), ("situacao", empresa.Status))]));
        }

        // A empresa da chamada técnica é a do Tenant (CTX-02): filtro e gravação nela, como a autorização faz nas rotas de usuário.
        businessUnit.Activate(empresa.Id);
        Gravacao gravacao;
        try
        {
            gravacao = await GravarAsync(entrada, empresa, chamada, cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // Outra chamada gravou a mesma solicitação ou versão ao mesmo tempo: refaz a leitura (vira repetição ou versão de uma solicitação existente).
            repository.DiscardChanges();
            gravacao = await GravarAsync(entrada, empresa, chamada, cancellationToken);
        }

        await RegistrarAsync(empresa, entrada.NumeroSolicitacao, entrada.Versao, entrada.TipoOperacao, entrada.CodigoTenant, gravacao.SolicitacaoId,
            gravacao.Resposta.Status, gravacao.Resultado, gravacao.Situacao, gravacao.Resposta.Erro?.Message, chamada, inicio, cancellationToken);
        return gravacao.Resposta;
    }

    private async Task<Gravacao> GravarAsync(SolicitacaoOeEntrada entrada, EmpresaDoTenant empresa, SolicitacaoOeChamada chamada,
        CancellationToken cancellationToken)
    {
        var resultado = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var agora = clock.Now;
            var existente = await repository.FindPorNumeroAsync(entrada.NumeroSolicitacao, ct);
            if (existente is not null && await repository.FindVersaoAsync(existente.Id, entrada.Versao, ct) is { } repetida)
            {
                var anterior = Repetir(repetida);
                return Result.Success(new Gravacao(anterior, SolicitacaoOeRecebimento.Repetida, existente.Id, existente.Situacao));
            }

            var numeros = entrada.DependeDe.Concat(entrada.SolicitacaoRelacionada is { } rel ? [rel] : []).Distinct(StringComparer.Ordinal).ToList();
            var referencias = numeros.Count == 0 ? [] : await repository.ListPorNumerosAsync(numeros, ct);
            SolicitacaoOeReferencia? Ref(string numero) => referencias.FirstOrDefault(r => r.NumeroSolicitacao == numero);

            var solicitacao = existente ?? new SolicitacaoOe
            {
                BusinessUnitId = empresa.Id,
                NumeroSolicitacao = entrada.NumeroSolicitacao,
                AbertaEm = entrada.AbertaEm,
                VersaoVigente = entrada.Versao,
                Situacao = SolicitacaoOeSituacao.AguardandoAnalise,
            };
            SolicitacaoOeVersao? vigenteAnterior = existente is null ? null : await repository.FindVersaoAsync(existente.Id, existente.VersaoVigente, ct);
            var decidida = existente is not null && (existente.VersaoDecidida is not null || SolicitacaoOeSituacao.Decidida(existente.Situacao));

            string situacaoVersao;
            string resultadoRecebimento;
            var voltouDaCorrecao = false;
            if (existente is null)
            {
                situacaoVersao = SolicitacaoOeVersaoSituacao.Vigente;
                resultadoRecebimento = SolicitacaoOeRecebimento.Gravada;
                await AplicarVersaoAsync(solicitacao, entrada, ct);
                repository.Add(solicitacao);
            }
            else if (entrada.Versao < existente.VersaoVigente)
            {
                // Fora de ordem: gravada já Substituída; a vigente continua.
                situacaoVersao = SolicitacaoOeVersaoSituacao.Substituida;
                resultadoRecebimento = SolicitacaoOeRecebimento.GravadaSubstituida;
            }
            else if (decidida)
            {
                // D-005 (Q-022): versão nova de solicitação já decidida = Conflito de versão, Em conciliação; a decisão gravada não muda.
                situacaoVersao = SolicitacaoOeVersaoSituacao.ConflitoVersao;
                resultadoRecebimento = SolicitacaoOeRecebimento.GravadaConflito;
                if (vigenteAnterior is not null) vigenteAnterior.SituacaoVersao = SolicitacaoOeVersaoSituacao.Substituida;
                existente.VersaoVigente = entrada.Versao;
                existente.Situacao = SolicitacaoOeSituacao.ConflitoVersao;
                existente.ConflitoSituacao = SolicitacaoOeConflito.EmConciliacao;
                await AplicarVersaoAsync(existente, entrada, ct);
            }
            else
            {
                // Versão nova de solicitação não decidida: passa a vigente; a anterior fica Substituída; a abertura e a contagem de 3 dias não mudam.
                situacaoVersao = SolicitacaoOeVersaoSituacao.Vigente;
                resultadoRecebimento = SolicitacaoOeRecebimento.Gravada;
                if (vigenteAnterior is not null) vigenteAnterior.SituacaoVersao = SolicitacaoOeVersaoSituacao.Substituida;
                existente.VersaoVigente = entrada.Versao;
                // Bloco B15 (ABI-05): a versão corrigida volta a Aguardando análise com o indicador "Nova versão após correção" (o pedido e a reanálise
                // ficam no histórico; a contagem de 3 dias não reinicia).
                if (existente.Situacao == SolicitacaoOeSituacao.AguardandoCorrecaoOe)
                {
                    existente.Situacao = SolicitacaoOeSituacao.AguardandoAnalise;
                    existente.NovaVersaoAposCorrecao = true;
                    voltouDaCorrecao = true;
                }
                await AplicarVersaoAsync(existente, entrada, ct);
            }

            var vigente = situacaoVersao == SolicitacaoOeVersaoSituacao.Vigente;
            SolicitacaoOeReferencia? recusada = null;
            // A versão corrigida (ABI-05) volta a Aguardando análise mesmo dependendo da recusada: a reanálise dela já foi feita (o pedido de correção).
            if (vigente && solicitacao.Situacao == SolicitacaoOeSituacao.AguardandoAnalise && !voltouDaCorrecao)
            {
                recusada = entrada.DependeDe.Select(Ref).FirstOrDefault(r => r?.Situacao == SolicitacaoOeSituacao.Recusada);
                if (recusada is not null)
                {
                    solicitacao.Situacao = SolicitacaoOeSituacao.EmReanalise;
                    solicitacao.MotivoReanalise = recusada.MotivoDecisao;
                    solicitacao.SolicitacaoRecusadaId = recusada.Id;
                }
            }

            // Desistência da Troca de Endereço (Q-060 f).
            if (vigente && solicitacao.TipoOperacao == SolicitacaoOeTipo.TrocaEndereco && !solicitacao.Obsoleta
                && await repository.ExisteDesistenciaParaAsync(solicitacao.NumeroSolicitacao, ct))
                solicitacao.Obsoleta = true;
            if (vigente && entrada.TipoOperacao == SolicitacaoOeTipo.DesistenciaTrocaEndereco && entrada.SolicitacaoRelacionada is { } relacionada
                && await repository.FindPorNumeroAsync(relacionada, ct) is { TipoOperacao: SolicitacaoOeTipo.TrocaEndereco, Obsoleta: false } troca)
                troca.Obsoleta = true;

            var bloqueada = vigente && (entrada.DependeDe.Any(n => Ref(n) is not { } r || (r.VersaoDecidida is null && !SolicitacaoOeSituacao.Decidida(r.Situacao)))
                                        || (entrada.TipoOperacao == SolicitacaoOeTipo.DesistenciaTrocaEndereco && entrada.SolicitacaoRelacionada is { } rel2
                                            && Ref(rel2) is null));

            await unitOfWork.SaveChangesAsync(ct);

            // A resposta (gravada com a versão, para a repetição devolver a mesma).
            SolicitacaoOeRespostaRecebimento resposta;
            if (resultadoRecebimento == SolicitacaoOeRecebimento.GravadaConflito)
            {
                var versaoDecidida = solicitacao.VersaoDecidida ?? solicitacao.VersaoVigente;
                resposta = new SolicitacaoOeRespostaRecebimento(Status409, new JsonObject
                {
                    ["versaoDecidida"] = versaoDecidida,
                    ["situacao"] = solicitacao.Situacao,
                    ["conflito"] = solicitacao.ConflitoSituacao,
                }, Conflito(versaoDecidida));
            }
            else
            {
                var indicadores = new JsonArray();
                if (bloqueada) indicadores.Add(SolicitacaoOeIndicador.BloqueadaDependencia);
                if (vigente && solicitacao.Obsoleta) indicadores.Add(SolicitacaoOeIndicador.Obsoleta);
                resposta = new SolicitacaoOeRespostaRecebimento(Status201, new JsonObject
                {
                    ["numeroSolicitacao"] = entrada.NumeroSolicitacao,
                    ["versao"] = entrada.Versao,
                    ["codigoTenant"] = empresa.Codigo,
                    ["resultado"] = resultadoRecebimento,
                    ["situacao"] = solicitacao.Situacao,
                    ["situacaoVersao"] = situacaoVersao,
                    ["versaoVigente"] = solicitacao.VersaoVigente,
                    ["recebidaEm"] = NodeCompat.ToIsoUtc(agora, clock.UtcOffset),
                    ["indicadores"] = indicadores,
                }, null);
            }

            var versao = new SolicitacaoOeVersao
            {
                BusinessUnitId = empresa.Id,
                SolicitacaoId = solicitacao.Id,
                NumeroSolicitacao = entrada.NumeroSolicitacao,
                Versao = entrada.Versao,
                SituacaoVersao = situacaoVersao,
                TipoOperacao = entrada.TipoOperacao,
                ResponsavelOeNome = entrada.ResponsavelNome,
                ResponsavelOeLogin = entrada.ResponsavelLogin,
                VersaoRegistradaEm = entrada.VersaoRegistradaEm,
                RecebidaEm = agora,
                Justificativa = entrada.Justificativa,
                SolicitacaoRelacionada = entrada.SolicitacaoRelacionada,
                DadosPropostosJson = entrada.DadosPropostos.ToJsonString(),
                ValoresAnterioresJson = entrada.ValoresAnteriores?.ToJsonString(),
                CadastrosJson = entrada.Cadastros.ToJsonString(),
                DocumentosJson = entrada.Documentos?.ToJsonString(),
                RespostaStatus = resposta.Status,
                RespostaJson = resposta.Data?.ToJsonString() ?? "{}",
            };
            repository.Add(versao);
            await unitOfWork.SaveChangesAsync(ct);

            foreach (var item in entrada.Itens)
                repository.Add(new SolicitacaoOeItem
                {
                    BusinessUnitId = empresa.Id, SolicitacaoId = solicitacao.Id, VersaoId = versao.Id, Versao = entrada.Versao, Ordem = item.Ordem,
                    Papel = item.Papel, IdCicloOe = item.IdCicloOe, CicloId = item.CicloId, NumeroSerie = item.NumeroSerie, AtivoId = item.AtivoId,
                });
            foreach (var numero in entrada.DependeDe)
                repository.Add(new SolicitacaoOeDependencia
                {
                    BusinessUnitId = empresa.Id, SolicitacaoId = solicitacao.Id, VersaoId = versao.Id, Versao = entrada.Versao,
                    Tipo = SolicitacaoOeDependenciaTipo.Dependencia, NumeroSolicitacao = numero,
                });
            if (entrada.TipoOperacao == SolicitacaoOeTipo.DesistenciaTrocaEndereco && entrada.SolicitacaoRelacionada is { } trocaDesistida)
                repository.Add(new SolicitacaoOeDependencia
                {
                    BusinessUnitId = empresa.Id, SolicitacaoId = solicitacao.Id, VersaoId = versao.Id, Versao = entrada.Versao,
                    Tipo = SolicitacaoOeDependenciaTipo.Relacionada, NumeroSolicitacao = trocaDesistida,
                });

            // Aviso de reanálise ao OE (ABI-04: conciliacao.reanalise), no outbox, na mesma transação: falha = nada gravado (503).
            if (recusada is not null)
            {
                solicitacao.RespostaEventoId = await eventos.AddAsync(Reanalise(solicitacao, entrada, empresa, recusada, chamada.CorrelationId), ct);
                solicitacao.RespostaSituacao = SolicitacaoOeResposta.AguardandoEntrega;
            }
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success(new Gravacao(resposta, resultadoRecebimento, solicitacao.Id, solicitacao.Situacao));
        }, cancellationToken);
        return resultado.Value;
    }

    /// <summary>Os dados da versão vigente copiados para a solicitação (o que a fila filtra, agrupa e mostra).</summary>
    private async Task AplicarVersaoAsync(SolicitacaoOe s, SolicitacaoOeEntrada entrada, CancellationToken cancellationToken)
    {
        var principal = entrada.ItemPrincipal;
        s.TipoOperacao = entrada.TipoOperacao;
        s.ResponsavelOeNome = entrada.ResponsavelNome;
        s.ResponsavelOeLogin = entrada.ResponsavelLogin;
        s.SolicitacaoRelacionada = entrada.SolicitacaoRelacionada;
        s.NumeroContrato = Limite(entrada.NumeroContrato, 120);
        s.LojaCodigoTerceiros = Limite(entrada.LojaCodigoTerceiros, 30);
        s.LojaNome = Limite(entrada.LojaNome, 200);
        s.ModeloPartNumber = Limite(entrada.ModeloPartNumber, 120);
        s.NumeroSerieProposto = Limite(entrada.NumeroSerieProposto, 120);
        s.NumeroSerie = principal.NumeroSerie;
        s.CicloId = principal.CicloId;
        s.IdCicloOe = principal.IdCicloOe;
        s.ProjetoCodigo = Limite(entrada.ProjetoCodigo, 30)
                          ?? (principal.CicloId is { } cicloId ? await repository.FindProjetoCodigoDoCicloAsync(cicloId, cancellationToken) : null);
    }

    private static string? Limite(string? valor, int maximo) => valor is null ? null : valor.Length <= maximo ? valor : valor[..maximo];

    private static DomainEventRequest Reanalise(SolicitacaoOe s, SolicitacaoOeEntrada entrada, EmpresaDoTenant empresa, SolicitacaoOeReferencia recusada,
        string? correlationId)
    {
        var payload = new JsonObject
        {
            ["operacao"] = "REANALISE",
            ["numeroSolicitacao"] = s.NumeroSolicitacao,
            ["versao"] = entrada.Versao,
            ["tipoOperacao"] = s.TipoOperacao,
            ["codigoTenant"] = empresa.Codigo,
            ["situacao"] = SolicitacaoOeSituacao.EmReanalise,
            ["motivo"] = recusada.MotivoDecisao,
            ["solicitacaoRecusada"] = new JsonObject
            {
                ["numeroSolicitacao"] = recusada.NumeroSolicitacao,
                ["versaoDecidida"] = recusada.VersaoDecidida,
                ["tipoOperacao"] = recusada.TipoOperacao,
            },
        };
        return new DomainEventRequest(EventoReanalise, "solicitacao_oe", s.Id)
        {
            BusinessUnitId = empresa.Id,
            ActorType = "SYSTEM",
            Source = "INTEGRATION",
            CorrelationId = correlationId,
            Payload = payload,
            // Contrato com o OE: o Nº e os códigos chegam inteiros (a máscara trataria um Nº de 11 dígitos como CPF).
            SemMascara = [.. payload.Select(p => p.Key)],
        };
    }

    private static Error Conflito(int versaoDecidida) =>
        new(ErrorType.Conflict, SolicitacaoOeMessages.JaDecidida, SolicitacaoOeMessages.JaDecididaCodigo,
            [ErrorDetail.Of(("code", SolicitacaoOeMessages.JaDecididaCodigo), ("versaoDecidida", versaoDecidida))]);

    /// <summary>A mesma resposta do primeiro recebimento (status e conteúdo gravados com a versão).</summary>
    private static SolicitacaoOeRespostaRecebimento Repetir(SolicitacaoOeVersao versao)
    {
        var data = JsonNode.Parse(string.IsNullOrEmpty(versao.RespostaJson) ? "{}" : versao.RespostaJson) as JsonObject ?? [];
        if (versao.RespostaStatus == Status409)
            return new SolicitacaoOeRespostaRecebimento(versao.RespostaStatus, data,
                Conflito(data["versaoDecidida"] is JsonValue v && v.TryGetValue<int>(out var decidida) ? decidida : versao.Versao));
        return new SolicitacaoOeRespostaRecebimento(versao.RespostaStatus, data, null);
    }

    private static SolicitacaoOeRespostaRecebimento Falha(Error erro) => new(erro.Status, null, erro);

    /// <summary>A chamada recusada antes de ler o corpo (integração desabilitada ou credencial): só a trilha, sem gravar nada.</summary>
    private Task TrilhaCredencialAsync(string motivo, CancellationToken cancellationToken) =>
        trail.LogAsync(new AuditEntry(SolicitacaoOeRecebimento.AcaoCredencialRecusada, SolicitacaoOeConfigTabela, AuditResult.Error)
        {
            OldValues = new Dictionary<string, object?>
            {
                ["endpoint"] = request.Path,
                ["method"] = request.Method,
                ["reason"] = motivo,
            },
        }, cancellationToken);

    private const string SolicitacaoOeConfigTabela = "oe_solicitacoes";

    /// <summary>A trilha do recebimento e a linha de <c>integration_logs</c> (depois da transação; falha ao registrar não derruba a resposta).</summary>
    private async Task RegistrarAsync(EmpresaDoTenant? empresa, string? numero, int? versao, string? tipo, string? tenant, int? solicitacaoId, int status,
        string resultado, string? situacao, string? erro, SolicitacaoOeChamada chamada, DateTime inicio, CancellationToken cancellationToken)
    {
        var agora = clock.Now;
        var valores = new Dictionary<string, object?>
        {
            ["numero_solicitacao"] = numero,
            ["versao"] = versao,
            ["tipo_operacao"] = tipo,
            ["empresa"] = empresa?.Codigo ?? tenant,
            ["recebida_em"] = NodeCompat.ToIsoUtc(agora, clock.UtcOffset),
            ["resultado"] = SolicitacaoOeRecebimento.ResultadoTrilha(resultado),
        };
        if (situacao is not null) valores["situacao"] = situacao;
        if (erro is not null) valores["motivo"] = erro;
        await trail.LogAsync(new AuditEntry(SolicitacaoOeRecebimento.AcaoTrilha, SolicitacaoOeConfigTabela,
            resultado == SolicitacaoOeRecebimento.Recusada ? AuditResult.Error : AuditResult.Success)
        {
            BusinessUnitId = empresa?.Id,
            RecordId = solicitacaoId,
            NewValues = valores,
        }, cancellationToken);

        try
        {
            repository.AddLog(new IntegrationLog
            {
                BusinessUnitId = empresa?.Id,
                FlowType = SolicitacaoOeRecebimento.FlowType,
                SourceSystem = SolicitacaoOeRecebimento.SourceSystem,
                Endpoint = SolicitacaoOeRecebimento.Endpoint,
                Method = "POST",
                RequestId = request.RequestId,
                CorrelationId = chamada.CorrelationId ?? request.CorrelationId,
                IdempotencyKey = numero is null ? null : Limite($"{tenant}:{numero}:{versao}", 500),
                HttpStatus = status,
                Status = resultado,
                RequestSummary = $"numero={numero ?? "-"} versao={versao?.ToString(CultureInfo.InvariantCulture) ?? "-"} tipo={tipo ?? "-"} tenant={tenant ?? "-"}",
                ResponseSummary = situacao is null ? null : $"situacao={situacao}",
                ErrorMessage = erro,
                StartedAt = inicio,
                FinishedAt = agora,
                DurationMs = (int)Math.Round((agora - inicio).TotalMilliseconds),
            });
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            repository.DiscardChanges();
            logger.LogWarning(ex, "Falha ao gravar o registro do recebimento da Solicitação de Conciliação.");
        }
    }
}
