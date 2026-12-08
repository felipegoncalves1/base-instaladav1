using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Apoio dos testes das Solicitações de Conciliação do OE (bloco B13): a integração habilitada com uma chave e um segredo conhecidos (gravados como a
/// tela grava: a chave em SHA-256 e o segredo cifrado com a chave de teste dos webhooks), os corpos de cada tipo e a chamada assinada como o middleware.
/// </summary>
public static class SolicitacoesOeTestData
{
    public const string Chave = "oe_chave-de-teste-do-middleware";
    public const string Segredo = "segredo-de-assinatura-de-teste-0123456789";
    public const string Rota = "/api/v1/integracoes/oe/solicitacoes";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Grava a configuração da integração (habilitada ou não) com a chave e o segredo conhecidos.</summary>
    public static Task HabilitarAsync(ApiFactory factory, bool habilitada = true) =>
        factory.WithDbAsync(async db =>
        {
            var crypto = factory.Services.GetRequiredService<WebhookSecretCrypto>();
            async Task Set(string chave, string valor)
            {
                var linha = await db.SystemConfigs.SingleOrDefaultAsync(c => c.ConfigKey == chave, Ct);
                if (linha is null) db.SystemConfigs.Add(new SystemConfig { ConfigKey = chave, ConfigValue = valor });
                else linha.ConfigValue = valor;
            }
            await Set(IntegracaoOeConfiguracao.ChaveHabilitada, habilitada ? "true" : "false");
            await Set(IntegracaoOeConfiguracao.ChaveHash, IntegracaoOeCredencial.Hash(Chave));
            await Set(IntegracaoOeConfiguracao.ChaveSegredo, crypto.Encrypt(Segredo));
            return await db.SaveChangesAsync(Ct);
        });

    /// <summary>Carimbo de tempo (segundos Unix) do relógio da aplicação, deslocado em segundos.</summary>
    public static string Carimbo(ApiFactory factory, int deslocamentoSegundos = 0) =>
        new DateTimeOffset(factory.Services.GetRequiredService<IClock>().UtcNow, TimeSpan.Zero).AddSeconds(deslocamentoSegundos).ToUnixTimeSeconds()
            .ToString(CultureInfo.InvariantCulture);

    /// <summary>A chamada do middleware: o corpo com a chave, o carimbo e a assinatura (cada um pode faltar ou vir errado).</summary>
    public static async Task<HttpResponseMessage> EnviarAsync(ApiFactory factory, JsonNode corpo, string? chave = Chave, string? segredo = Segredo,
        string? carimbo = null, string? assinatura = null, bool semCarimbo = false, bool semAssinatura = false)
    {
        var texto = corpo.ToJsonString();
        var instante = carimbo ?? Carimbo(factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, Rota) { Content = Http.Body(texto) };
        if (chave is not null) request.Headers.Add(IntegracaoOeCabecalhos.ChaveAcesso, chave);
        if (!semCarimbo) request.Headers.Add(IntegracaoOeCabecalhos.CarimboTempo, instante);
        if (!semAssinatura) request.Headers.Add(IntegracaoOeCabecalhos.Assinatura, assinatura ?? IntegracaoOeCredencial.Assinar(instante, texto, segredo ?? Segredo));
        return await factory.CreateClient().SendAsync(request, Ct);
    }

    /// <summary>Cabeçalho comum de uma solicitação.</summary>
    public static JsonObject Cabecalho(string numero, int versao, string tipo, string tenant, string abertaEm, JsonObject dados, JsonArray itens,
        JsonObject? cadastros = null) => new()
    {
        ["numeroSolicitacao"] = numero,
        ["versao"] = versao,
        ["tipoOperacao"] = tipo,
        ["codigoTenant"] = tenant,
        ["responsavelOe"] = new JsonObject { ["nome"] = "Fulano do OE", ["login"] = "fulano.oe" },
        ["abertaEm"] = abertaEm,
        ["versaoRegistradaEm"] = abertaEm,
        ["itens"] = itens,
        ["dadosPropostos"] = dados,
        ["cadastros"] = cadastros ?? new JsonObject(),
    };

    public static JsonArray Item(string idCicloOe, string numeroSerie, int? cicloId = null, string? papel = null, int? ativoId = null)
    {
        var item = new JsonObject { ["idCicloOe"] = idCicloOe, ["numeroSerie"] = numeroSerie };
        if (cicloId is { } c) item["cicloId"] = c;
        if (ativoId is { } a) item["ativoId"] = a;
        if (papel is not null) item["papel"] = papel;
        return [item];
    }

    /// <summary>Inclusão de ciclo (Pendente) do Projeto informado.</summary>
    public static JsonObject Inclusao(string numero, int versao = 1, string tenant = "BU1", string projeto = "PRJ-1", string serie = "SN-NOVO",
        string abertaEm = "2026-11-20T10:00:00-03:00", string? idCicloOe = null, string partNumber = "PN-1") =>
        Cabecalho(numero, versao, SolicitacaoOeTipo.InclusaoCiclo, tenant, abertaEm,
            new JsonObject { ["numeroSerie"] = serie, ["partNumber"] = partNumber, ["codigoProjeto"] = projeto, ["status"] = "PENDENTE" },
            Item(idCicloOe ?? $"OE-{numero}", serie),
            new JsonObject
            {
                ["projeto"] = new JsonObject { ["codigo"] = projeto, ["nome"] = $"Projeto {projeto}" },
                ["modelo"] = new JsonObject { ["partNumber"] = partNumber },
            });

    /// <summary>Mudança de status (Encerramento não precisa de NF) de um ciclo existente.</summary>
    public static JsonObject Encerramento(string numero, int cicloId, string serie, string projeto, int versao = 1, string tenant = "BU1",
        string abertaEm = "2026-11-20T10:00:00-03:00") =>
        Cabecalho(numero, versao, SolicitacaoOeTipo.Encerramento, tenant, abertaEm,
            new JsonObject { ["dataEncerramento"] = "2026-11-19", ["motivo"] = "Encerrado no OE" },
            Item($"OE-C{cicloId}", serie, cicloId),
            new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = projeto } });

    /// <summary>Solicitações gravadas (sem filtro de empresa), pelo Nº.</summary>
    public static Task<List<SolicitacaoOe>> SolicitacoesAsync(ApiFactory factory, string? numero = null) =>
        factory.WithDbAsync(db => db.SolicitacoesOe.AsNoTracking().Where(s => numero == null || s.NumeroSolicitacao == numero).OrderBy(s => s.Id)
            .ToListAsync(Ct));

    public static Task<List<SolicitacaoOeVersao>> VersoesAsync(ApiFactory factory, int solicitacaoId) =>
        factory.WithDbAsync(db => db.SolicitacaoOeVersoes.AsNoTracking().Where(v => v.SolicitacaoId == solicitacaoId).OrderBy(v => v.Versao).ToListAsync(Ct));

    /// <summary>
    /// Bloco B14: a chamada do middleware às rotas do conflito de versão e da confirmação de entrega — o conteúdo assinado é
    /// <c>"{carimbo}.{tenant}.{corpo}"</c> (no GET, o corpo é <c>"GET {rota}"</c>) ou, sem tenant na assinatura (entregas), <c>"{carimbo}.{corpo}"</c>.
    /// </summary>
    public static async Task<HttpResponseMessage> MiddlewareAsync(ApiFactory factory, HttpMethod metodo, string rota, string? tenant, JsonNode? corpo = null,
        string segredo = Segredo, bool tenantNaAssinatura = true)
    {
        var texto = corpo?.ToJsonString() ?? string.Empty;
        var carimbo = Carimbo(factory);
        var conteudo = metodo == HttpMethod.Get ? $"GET {rota}" : texto;
        if (tenantNaAssinatura) conteudo = $"{tenant}.{conteudo}";
        using var request = new HttpRequestMessage(metodo, rota);
        if (metodo != HttpMethod.Get) request.Content = Http.Body(texto);
        request.Headers.Add(IntegracaoOeCabecalhos.ChaveAcesso, Chave);
        request.Headers.Add(IntegracaoOeCabecalhos.CarimboTempo, carimbo);
        request.Headers.Add(IntegracaoOeCabecalhos.Assinatura, IntegracaoOeCredencial.Assinar(carimbo, conteudo, segredo));
        if (tenant is not null) request.Headers.Add("X-Tenant-Id", tenant);
        return await factory.CreateClient().SendAsync(request, Ct);
    }

    /// <summary>Altera a solicitação direto no banco (dado preparado no teste: a decisão é da ABI-04).</summary>
    public static Task AlterarAsync(ApiFactory factory, string numero, Action<SolicitacaoOe> alterar, int? businessUnitId = null) =>
        factory.WithDbAsync(async db =>
        {
            var s = await db.SolicitacoesOe.SingleAsync(x => x.NumeroSolicitacao == numero && (businessUnitId == null || x.BusinessUnitId == businessUnitId), Ct);
            alterar(s);
            return await db.SaveChangesAsync(Ct);
        });
}
