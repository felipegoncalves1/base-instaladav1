using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>A chamada do middleware às rotas do conflito de versão e da confirmação de entrega: o conteúdo assinado e os cabeçalhos.</summary>
public sealed record SolicitacaoOeChamadaMiddleware(string Metodo, string Caminho, string Corpo, string? ChaveAcesso, string? Assinatura, string? CarimboTempo,
    string? Tenant, string? CorrelationId);

/// <summary>Resultado de uma rota do middleware para o controller: o status e o <c>data</c>, ou o erro.</summary>
public sealed record SolicitacaoOeRespostaMiddleware(int Status, JsonObject? Data, string Mensagem, Error? Erro);

/// <summary>
/// As rotas do middleware (bloco B14 — ABI-04 [proposta]), autenticadas pela credencial técnica da rota de entrada (ABI-01 —
/// <see cref="IntegracaoOeCredencial.Conferir"/>): a consulta da solicitação e o resultado da conciliação do conflito de versão (com o cabeçalho
/// <c>X-Tenant-Id</c>: o Nº se repete entre Tenants e a solicitação é procurada só na empresa do código) e a confirmação da entrega da resposta ao OE.
/// Conteúdo assinado (proposta para o Épico 6): <c>"{carimbo}.{X-Tenant-Id}.{corpo}"</c> nas rotas do conflito (no GET, o corpo é
/// <c>"GET {caminho}"</c>) e <c>"{carimbo}.{corpo}"</c> na confirmação de entrega (o <c>eventId</c> é único). Recusa da credencial = 401 sem mudar nada,
/// com a tentativa na trilha.
/// </summary>
public sealed class SolicitacaoOeIntegracaoService(
    IntegracaoOeConfiguracaoService configuracao,
    ISolicitacaoOeRepository solicitacoes,
    ISolicitacaoOeAnaliseRepository repository,
    ICicloRepository cicloRepository,
    CicloEventos cicloEventos,
    IUnitOfWork unitOfWork,
    BusinessUnitContext businessUnit,
    IAuditTrail trail,
    IRequestContext request,
    IClock clock)
{
    private const string Entidade = SolicitacaoOeAcesso.Entidade;
    public const string Consistente = "CONSISTENTE";
    public const string NaoConsistente = "NAO_CONSISTENTE";
    public const string Entregue = "ENTREGUE";
    public const string NaoAceita = "NAO_ACEITA";

    /// <summary>GET /api/v1/integracoes/oe/solicitacoes/{numero} — a situação, a versão decidida, a decisão e o estado operacional dos ciclos envolvidos.</summary>
    public async Task<SolicitacaoOeRespostaMiddleware> ConsultarAsync(string numero, SolicitacaoOeChamadaMiddleware chamada, CancellationToken cancellationToken)
    {
        var acesso = await ConferirAsync(chamada, $"{chamada.Tenant}.GET {chamada.Caminho}", exigeTenant: true, cancellationToken);
        if (acesso.Erro is { } recusa) return recusa;
        var s = await solicitacoes.FindPorNumeroAsync(numero, cancellationToken);
        if (s is null) return NaoEncontrada(numero, acesso.Empresa!.Codigo);
        return new SolicitacaoOeRespostaMiddleware(200, await ConsultaAsync(s, acesso.Empresa!.Codigo, cancellationToken), SolicitacaoOeMessages.ConsultaRealizada, null);
    }

    /// <summary>
    /// POST /api/v1/integracoes/oe/conciliacoes <c>{ numeroSolicitacao, versaoDecidida, versaoVigenteOe, resultado, divergencias }</c> — consistente =
    /// o conflito Conciliado e a solicitação volta à situação da decisão (a decisão não muda); não consistente = Pendente de regularização, com os campos
    /// que divergem. A repetição do mesmo resultado (com o conflito já resolvido por ele) não muda nada.
    /// </summary>
    public async Task<SolicitacaoOeRespostaMiddleware> ConciliarAsync(SolicitacaoOeChamadaMiddleware chamada, CancellationToken cancellationToken)
    {
        var acesso = await ConferirAsync(chamada, $"{chamada.Tenant}.{chamada.Corpo}", exigeTenant: true, cancellationToken);
        if (acesso.Erro is { } recusa) return recusa;
        var empresa = acesso.Empresa!;

        JsonObject? corpo;
        try
        {
            corpo = JsonNode.Parse(chamada.Corpo) as JsonObject;
        }
        catch (JsonException)
        {
            corpo = null;
        }
        var erros = new List<ErrorDetail>();
        var numero = corpo is null ? null : SolicitacaoOeLeitor.Texto(corpo["numeroSolicitacao"]);
        var versaoDecidida = corpo is null ? null : SolicitacaoOeLeitor.Inteiro(corpo["versaoDecidida"]);
        var versaoOe = corpo is null ? null : SolicitacaoOeLeitor.Inteiro(corpo["versaoVigenteOe"]);
        var resultado = corpo is null ? null : SolicitacaoOeLeitor.Texto(corpo["resultado"])?.ToUpperInvariant();
        if (corpo is null) erros.Add(ErrorDetail.Field("corpo", "O corpo precisa ser um objeto JSON válido."));
        else
        {
            if (numero is null) erros.Add(ErrorDetail.Field("numeroSolicitacao", "Nº da solicitação é obrigatório."));
            if (versaoDecidida is not >= 1) erros.Add(ErrorDetail.Field("versaoDecidida", "Versão decidida é obrigatória (inteiro a partir de 1)."));
            if (versaoOe is not >= 1) erros.Add(ErrorDetail.Field("versaoVigenteOe", "Versão vigente no OE é obrigatória (inteiro a partir de 1)."));
            if (resultado is not (Consistente or NaoConsistente))
                erros.Add(ErrorDetail.Field("resultado", $"Resultado inválido. Use: {Consistente} ou {NaoConsistente}."));
            if (resultado == NaoConsistente && corpo["divergencias"] is not JsonArray { Count: > 0 })
                erros.Add(ErrorDetail.Field("divergencias", "Informe os campos que divergem no resultado não consistente."));
        }
        if (erros.Count > 0)
            return Falha(new Error(ErrorType.Validation, SolicitacaoOeMessages.EstruturaInvalida, SolicitacaoOeMessages.EstruturaInvalidaCodigo, erros));

        var s = await solicitacoes.FindPorNumeroAsync(numero!, cancellationToken);
        if (s is null) return NaoEncontrada(numero!, empresa.Codigo);
        if (s.ConflitoSituacao is null || s.Decisao is null)
            return Falha(new Error(ErrorType.Conflict, SolicitacaoOeMessages.SemConflito, SolicitacaoOeMessages.SemConflitoCodigo));
        if (s.VersaoDecidida != versaoDecidida)
            return Falha(new Error(ErrorType.Conflict, SolicitacaoOeMessages.VersaoDecididaDiferente(s.VersaoDecidida), SolicitacaoOeMessages.VersaoDecididaDiferenteCodigo,
                [ErrorDetail.Of(("code", SolicitacaoOeMessages.VersaoDecididaDiferenteCodigo), ("versaoDecidida", s.VersaoDecidida))]));

        var divergencias = resultado == NaoConsistente ? corpo!["divergencias"]!.DeepClone() as JsonArray : null;
        var assinatura = new JsonObject
        {
            ["versaoDecidida"] = versaoDecidida,
            ["versaoVigenteOe"] = versaoOe,
            ["resultado"] = resultado,
            ["divergencias"] = divergencias?.DeepClone(),
        }.ToJsonString();
        var repetida = s.ConflitoSituacao != SolicitacaoOeConflito.EmConciliacao && s.ConflitoResultadoJson == assinatura;
        if (!repetida)
        {
            var antes = s.ConflitoSituacao;
            s.ConflitoVersaoOe = versaoOe;
            s.ConflitoResultadoJson = assinatura;
            s.ConflitoAtualizadoEm = clock.Now;
            if (resultado == Consistente)
            {
                s.ConflitoSituacao = SolicitacaoOeConflito.Conciliado;
                s.ConflitoDivergenciasJson = null;
                s.Situacao = s.Decisao!; // volta à situação da decisão, concluída; a decisão da versão decidida não muda
            }
            else
            {
                s.ConflitoSituacao = SolicitacaoOeConflito.PendenteRegularizacao;
                s.ConflitoDivergenciasJson = divergencias!.ToJsonString();
                s.Situacao = SolicitacaoOeSituacao.ConflitoVersao;
            }
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await trail.LogAsync(new AuditEntry("conciliacao_solicitacao_oe", Entidade, AuditResult.Success)
            {
                BusinessUnitId = empresa.Id,
                RecordId = s.Id,
                OldValues = new Dictionary<string, object?> { ["conflito_situacao"] = antes },
                NewValues = new Dictionary<string, object?>
                {
                    ["numero_solicitacao"] = s.NumeroSolicitacao,
                    ["resultado"] = resultado,
                    ["resultado_rotulo"] = resultado == Consistente ? "consistente — conflito Conciliado" : "não consistente — Pendente de regularização",
                    ["versao_decidida"] = versaoDecidida,
                    ["versao_vigente_oe"] = versaoOe,
                    ["conflito_situacao"] = s.ConflitoSituacao,
                    ["situacao"] = s.Situacao,
                },
            }, cancellationToken);
        }
        var data = new JsonObject
        {
            ["numeroSolicitacao"] = s.NumeroSolicitacao,
            ["codigoTenant"] = empresa.Codigo,
            ["situacao"] = s.Situacao,
            ["conflito"] = s.ConflitoSituacao,
            ["versaoDecidida"] = s.VersaoDecidida,
            ["decisao"] = s.Decisao,
            ["repetida"] = repetida,
        };
        return new SolicitacaoOeRespostaMiddleware(200, data, repetida ? SolicitacaoOeMessages.ConciliacaoRepetida : SolicitacaoOeMessages.ConciliacaoGravada, null);
    }

    /// <summary>
    /// POST /api/v1/integracoes/oe/entregas <c>{ eventId, resultado, entregueEm }</c> — o middleware confirma a entrega da resposta ao OE: Entregue ao OE
    /// (com a data e a hora); "não aceita" (o OE já substituiu a versão decidida) = conflito de versão Em conciliação, e a resposta não chega a Entregue.
    /// O evento que não existe ou não é a resposta de uma solicitação é recusado, sem mudar nada.
    /// </summary>
    public async Task<SolicitacaoOeRespostaMiddleware> ConfirmarEntregaAsync(SolicitacaoOeChamadaMiddleware chamada, CancellationToken cancellationToken)
    {
        var acesso = await ConferirAsync(chamada, chamada.Corpo, exigeTenant: false, cancellationToken);
        if (acesso.Erro is { } recusa) return recusa;
        JsonObject? corpo;
        try
        {
            corpo = JsonNode.Parse(chamada.Corpo) as JsonObject;
        }
        catch (JsonException)
        {
            corpo = null;
        }
        var eventId = corpo is null ? null : SolicitacaoOeLeitor.Texto(corpo["eventId"]);
        var resultado = (corpo is null ? null : SolicitacaoOeLeitor.Texto(corpo["resultado"])?.ToUpperInvariant()) ?? Entregue;
        var entregueEm = corpo is null ? null : SolicitacaoOeLeitor.DataHora(corpo["entregueEm"]);
        var erros = new List<ErrorDetail>();
        if (corpo is null) erros.Add(ErrorDetail.Field("corpo", "O corpo precisa ser um objeto JSON válido."));
        else
        {
            if (eventId is null) erros.Add(ErrorDetail.Field("eventId", "Informe o identificador do evento (eventId)."));
            if (resultado is not (Entregue or NaoAceita)) erros.Add(ErrorDetail.Field("resultado", $"Resultado inválido. Use: {Entregue} ou {NaoAceita}."));
            if (resultado == Entregue && entregueEm is null) erros.Add(ErrorDetail.Field("entregueEm", "Informe a data e a hora da entrega ao OE (ISO 8601)."));
        }
        if (erros.Count > 0)
            return Falha(new Error(ErrorType.Validation, SolicitacaoOeMessages.EstruturaInvalida, SolicitacaoOeMessages.EstruturaInvalidaCodigo, erros));

        var s = await repository.FindPorRespostaEventoAsync(eventId!, cancellationToken);
        if (s is null)
            return Falha(new Error(ErrorType.NotFound, SolicitacaoOeMessages.EventoNaoEResposta(eventId!), SolicitacaoOeMessages.EventoNaoERespostaCodigo));
        businessUnit.Activate(s.BusinessUnitId);
        var antes = (s.RespostaSituacao, s.Situacao, s.ConflitoSituacao);
        if (resultado == Entregue)
        {
            s.RespostaSituacao = SolicitacaoOeResposta.EntregueOe;
            s.RespostaEntregueEm = entregueEm;
        }
        else if (s.Decisao is not null)
        {
            // O OE não aplica a resposta de uma versão que ele já substituiu (D-005, Q-022): o conflito de versão, até o resultado da conciliação.
            s.Situacao = SolicitacaoOeSituacao.ConflitoVersao;
            if (s.ConflitoSituacao is null or SolicitacaoOeConflito.Conciliado) s.ConflitoSituacao = SolicitacaoOeConflito.EmConciliacao;
            s.ConflitoAtualizadoEm = clock.Now;
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await trail.LogAsync(new AuditEntry("entrega_resposta_oe", Entidade, AuditResult.Success)
        {
            BusinessUnitId = s.BusinessUnitId,
            RecordId = s.Id,
            OldValues = new Dictionary<string, object?> { ["resposta_situacao"] = antes.RespostaSituacao, ["situacao"] = antes.Situacao },
            NewValues = new Dictionary<string, object?>
            {
                ["numero_solicitacao"] = s.NumeroSolicitacao,
                ["evento"] = eventId,
                ["resultado"] = resultado,
                ["entregue_em"] = entregueEm?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                ["resposta_situacao"] = s.RespostaSituacao,
                ["situacao"] = s.Situacao,
            },
        }, cancellationToken);
        return new SolicitacaoOeRespostaMiddleware(200, new JsonObject
        {
            ["eventId"] = eventId,
            ["numeroSolicitacao"] = s.NumeroSolicitacao,
            ["respostaSituacao"] = s.RespostaSituacao,
            ["situacao"] = s.Situacao,
            ["conflito"] = s.ConflitoSituacao,
        }, SolicitacaoOeMessages.EntregaGravada, null);
    }

    // ── Apoio ──────────────────────────────────────────────────────────────────────────────────────────────────────

    private sealed record Acesso(EmpresaDoTenant? Empresa, SolicitacaoOeRespostaMiddleware? Erro);

    /// <summary>Integração habilitada (503), credencial (401, com a trilha) e, nas rotas do conflito, o Tenant do cabeçalho (400/422) — ativado na sessão técnica.</summary>
    private async Task<Acesso> ConferirAsync(SolicitacaoOeChamadaMiddleware chamada, string conteudoAssinado, bool exigeTenant, CancellationToken cancellationToken)
    {
        var config = await configuracao.CarregarAsync(cancellationToken);
        if (!config.Habilitada)
        {
            await TrilhaRecusaAsync("integração com o OE desabilitada", cancellationToken);
            return new Acesso(null, Falha(new Error(ErrorType.Unavailable, SolicitacaoOeMessages.Desabilitada, SolicitacaoOeMessages.DesabilitadaCodigo)));
        }
        string? motivo;
        try
        {
            motivo = IntegracaoOeCredencial.Conferir(config, new SolicitacaoOeChamada(conteudoAssinado, chamada.ChaveAcesso, chamada.Assinatura, chamada.CarimboTempo,
                chamada.CorrelationId), clock.UtcNow, configuracao.DecifrarSegredo);
        }
        catch (WebhookException)
        {
            motivo = "segredo de assinatura ilegível (chave de criptografia da aplicação ausente ou diferente)";
        }
        if (motivo is not null)
        {
            await TrilhaRecusaAsync(motivo, cancellationToken);
            return new Acesso(null, Falha(new Error(ErrorType.Unauthorized, SolicitacaoOeMessages.CredencialInvalida, SolicitacaoOeMessages.CredencialInvalidaCodigo)));
        }
        if (!exigeTenant) return new Acesso(null, null);
        if (string.IsNullOrWhiteSpace(chamada.Tenant))
            return new Acesso(null, Falha(new Error(ErrorType.Validation, SolicitacaoOeMessages.TenantObrigatorio, SolicitacaoOeMessages.TenantObrigatorioCodigo,
                [ErrorDetail.Field("X-Tenant-Id", SolicitacaoOeMessages.TenantObrigatorio)])));
        var empresa = await solicitacoes.FindEmpresaPorCodigoAsync(chamada.Tenant.Trim().ToUpperInvariant(), cancellationToken);
        if (empresa is null)
        {
            var mensagem = SolicitacaoOeMessages.EmpresaNaoEncontrada(chamada.Tenant.Trim());
            return new Acesso(null, Falha(new Error((ErrorType)422, mensagem, SolicitacaoOeMessages.EmpresaNaoEncontradaCodigo,
                [ErrorDetail.Field("X-Tenant-Id", mensagem)])));
        }
        businessUnit.Activate(empresa.Id);
        return new Acesso(empresa, null);
    }

    /// <summary>A consulta (e o resultado das rotas): a situação, as versões, a decisão, o conflito e o estado operacional atual dos ciclos envolvidos.</summary>
    private async Task<JsonObject> ConsultaAsync(SolicitacaoOe s, string codigoTenant, CancellationToken cancellationToken)
    {
        var estados = new JsonObject();
        var envolvidos = SolicitacaoOeDecisaoService.CiclosDaDecisao(s);
        if (envolvidos.Count == 0 && s.CicloId is { } cicloId) envolvidos = [(SolicitacaoOePapelCiclo.Ciclo, cicloId)];
        foreach (var (papel, id) in envolvidos)
            if (await cicloRepository.GetAsync(id, cancellationToken) is { } ciclo) estados[papel] = await cicloEventos.EstadoAsync(ciclo, cancellationToken);
        return new JsonObject
        {
            ["numeroSolicitacao"] = s.NumeroSolicitacao,
            ["codigoTenant"] = codigoTenant,
            ["tipoOperacao"] = s.TipoOperacao,
            ["situacao"] = s.Situacao,
            ["versaoVigente"] = s.VersaoVigente,
            ["versaoDecidida"] = s.VersaoDecidida,
            ["decisao"] = s.Decisao,
            ["motivo"] = s.MotivoDecisao,
            ["decididaEm"] = s.DecididaEm is { } em ? SolicitacaoOeEventos.Instante(em, clock) : null,
            ["conflito"] = s.ConflitoSituacao,
            ["resposta"] = s.RespostaSituacao,
            ["estadosOperacionais"] = estados,
        };
    }

    private static SolicitacaoOeRespostaMiddleware NaoEncontrada(string numero, string tenant) =>
        Falha(new Error(ErrorType.NotFound, SolicitacaoOeMessages.SolicitacaoNaoEncontrada(numero, tenant), SolicitacaoOeMessages.SolicitacaoNaoEncontradaCodigo));

    private static SolicitacaoOeRespostaMiddleware Falha(Error erro) => new(erro.Status, null, erro.Message, erro);

    private Task TrilhaRecusaAsync(string motivo, CancellationToken cancellationToken) =>
        trail.LogAsync(new AuditEntry(SolicitacaoOeRecebimento.AcaoCredencialRecusada, Entidade, AuditResult.Error)
        {
            OldValues = new Dictionary<string, object?>
            {
                ["endpoint"] = request.Path,
                ["method"] = request.Method,
                ["reason"] = motivo,
            },
        }, cancellationToken);
}
