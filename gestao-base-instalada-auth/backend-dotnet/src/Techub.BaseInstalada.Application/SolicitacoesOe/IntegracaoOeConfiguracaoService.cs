using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>A configuração gravada da integração com o OE (lida de <c>system_configs</c>).</summary>
public sealed record IntegracaoOeConfiguracao(bool Habilitada, string? ChaveAcessoHash, string? SegredoCifrado, string HorarioEstadoDiario,
    DateTime? CredenciaisGeradasEm)
{
    public const string ChaveHabilitada = "OE_INTEGRACAO_HABILITADA";
    public const string ChaveHash = "OE_CHAVE_ACESSO_HASH";
    public const string ChaveSegredo = "OE_SEGREDO_ASSINATURA";
    public const string ChaveHorario = "OE_HORARIO_ESTADO_DIARIO";
    public const string ChaveGeradasEm = "OE_CREDENCIAIS_GERADAS_EM";
    public const string HorarioPadrao = "02:00";

    public static readonly string[] Chaves = [ChaveHabilitada, ChaveHash, ChaveSegredo, ChaveHorario, ChaveGeradasEm];

    public bool CredenciaisGeradas => !string.IsNullOrEmpty(ChaveAcessoHash) && !string.IsNullOrEmpty(SegredoCifrado);

    public static IntegracaoOeConfiguracao De(IEnumerable<SystemConfigEntry> linhas)
    {
        var valores = linhas.ToDictionary(l => l.Key, l => l.Value, StringComparer.Ordinal);
        DateTime? geradasEm = valores.TryGetValue(ChaveGeradasEm, out var em)
                              && DateTime.TryParse(em, CultureInfo.InvariantCulture, DateTimeStyles.None, out var data) ? data : null;
        return new IntegracaoOeConfiguracao(
            valores.TryGetValue(ChaveHabilitada, out var hab) && hab == "true",
            valores.GetValueOrDefault(ChaveHash),
            valores.GetValueOrDefault(ChaveSegredo),
            valores.TryGetValue(ChaveHorario, out var horario) && IntegracaoOeCredencial.HorarioValido(horario) ? horario : HorarioPadrao,
            geradasEm);
    }
}

/// <summary>
/// Credencial técnica da rota de entrada (ABI-01): a chave de acesso (guardada só como SHA-256), a assinatura <c>sha256=&lt;hex&gt;</c> do HMAC-SHA256
/// de <c>"{carimbo}.{corpo}"</c> com o segredo (o mesmo formato da assinatura dos webhooks de saída, <see cref="WebhookSignature"/>; o carimbo entra na
/// assinatura para a janela de 5 minutos não poder ser trocada) e o carimbo de tempo até 5 minutos de diferença. Comparações em tempo constante.
/// </summary>
public static partial class IntegracaoOeCredencial
{
    /// <summary>Motivos da recusa (só na trilha: a resposta é sempre a mesma, sem dizer qual parte falhou).</summary>
    public const string SemChave = "chamada sem a chave de acesso";
    public const string ChaveErrada = "chave de acesso inválida";
    public const string SemAssinatura = "chamada sem a assinatura do corpo";
    public const string AssinaturaInvalida = "assinatura do corpo inválida";
    public const string SemCarimbo = "chamada sem o carimbo de tempo";
    public const string CarimboForaDoPrazo = "carimbo de tempo inválido ou fora da janela de 5 minutos";
    public const string SemCredencialGerada = "integração sem chave e segredo gerados";

    /// <summary>Gera a chave de acesso (<c>oe_</c> + 32 bytes aleatórios em base64url) e o segredo de assinatura (32 bytes em hex).</summary>
    public static (string Chave, string Segredo) Gerar() =>
        ("oe_" + Base64Url(RandomNumberGenerator.GetBytes(32)), Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)));

    public static string Hash(string chave) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(chave)));

    /// <summary>A assinatura esperada para o carimbo e o corpo (o que o middleware envia em <c>x-oe-signature</c>).</summary>
    public static string Assinar(string carimbo, string corpo, string segredo) => WebhookSignature.Sign($"{carimbo}.{corpo}", segredo);

    /// <summary>Nulo = credencial válida; senão o motivo da recusa (para a trilha).</summary>
    public static string? Conferir(IntegracaoOeConfiguracao configuracao, SolicitacaoOeChamada chamada, DateTime agoraUtc, Func<string, string> decifrar)
    {
        if (!configuracao.CredenciaisGeradas) return SemCredencialGerada;
        if (string.IsNullOrEmpty(chamada.ChaveAcesso)) return SemChave;
        if (!IgualEmTempoConstante(Hash(chamada.ChaveAcesso), configuracao.ChaveAcessoHash!)) return ChaveErrada;
        if (string.IsNullOrEmpty(chamada.CarimboTempo)) return SemCarimbo;
        if (Instante(chamada.CarimboTempo) is not { } instante
            || (agoraUtc - instante).Duration() > IntegracaoOeCabecalhos.JanelaCarimbo)
            return CarimboForaDoPrazo;
        if (string.IsNullOrEmpty(chamada.Assinatura)) return SemAssinatura;
        var segredo = decifrar(configuracao.SegredoCifrado!);
        return WebhookSignature.Verify($"{chamada.CarimboTempo}.{chamada.Corpo}", chamada.Assinatura, segredo) ? null : AssinaturaInvalida;
    }

    /// <summary>O instante do carimbo: segundos Unix, ou data e hora ISO 8601 com fuso (UTC).</summary>
    public static DateTime? Instante(string carimbo)
    {
        var texto = carimbo.Trim();
        if (texto.Length is > 0 and <= 12 && texto.All(char.IsAsciiDigit)
            && long.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var segundos))
            return DateTimeOffset.FromUnixTimeSeconds(segundos).UtcDateTime;
        return DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instante) && TemFuso().IsMatch(texto)
            ? instante.UtcDateTime
            : null;
    }

    /// <summary>"HH:mm" entre 00:00 e 23:59.</summary>
    public static bool HorarioValido(string? horario) => horario is not null && Horario().IsMatch(horario);

    private static bool IgualEmTempoConstante(string a, string b)
    {
        var x = Encoding.UTF8.GetBytes(a);
        var y = Encoding.UTF8.GetBytes(b);
        return x.Length == y.Length && CryptographicOperations.FixedTimeEquals(x, y);
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [GeneratedRegex(@"^([01]\d|2[0-3]):[0-5]\d$")]
    private static partial Regex Horario();

    [GeneratedRegex(@"(Z|[+-]\d{2}:?\d{2})$", RegexOptions.IgnoreCase)]
    private static partial Regex TemFuso();
}

/// <summary>
/// Configuração da integração com o OE (ABI-01, Configurações › "Integração com o OE"): única para a aplicação (não por empresa), mantida só pelo
/// administrador global (as rotas usam <c>[RequireGlobalAdmin]</c>). A chave de acesso e o segredo de assinatura são gerados pela aplicação na
/// habilitação (ou de novo, invalidando os anteriores) e aparecem uma vez; a chave fica só como SHA-256 e o segredo cifrado com a chave da aplicação
/// (<see cref="WebhookSecretCrypto"/>, a mesma dos segredos dos webhooks). Toda alteração vai para a trilha, sem a chave nem o segredo.
/// </summary>
public sealed class IntegracaoOeConfiguracaoService(
    ISystemConfigRepository configs,
    IUnitOfWork unitOfWork,
    WebhookSecretCrypto crypto,
    AuditService audit,
    IClock clock)
{
    public async Task<IntegracaoOeConfiguracao> CarregarAsync(CancellationToken cancellationToken = default) =>
        IntegracaoOeConfiguracao.De(await configs.ListAsync(IntegracaoOeConfiguracao.Chaves, cancellationToken));

    /// <summary>GET: a configuração sem a chave e o segredo.</summary>
    public async Task<IntegracaoOeConfiguracaoDto> GetAsync(CancellationToken cancellationToken = default) => Dto(await CarregarAsync(cancellationToken));

    /// <summary>Decifra o segredo de assinatura (a rota de entrada confere a assinatura com ele).</summary>
    public string DecifrarSegredo(string cifrado) => crypto.Decrypt(cifrado);

    /// <summary>
    /// PUT: habilitada (obrigatório) e o horário do estado diário (HH:mm; padrão 02:00). Na habilitação sem chave e segredo gerados, a aplicação gera os
    /// dois e devolve uma vez. Trilha <c>alteracao_configuracao_integracao_oe</c> (habilitada e horário, antes e depois) e, na geração,
    /// <c>geracao_credenciais_integracao_oe</c> — sem os valores.
    /// </summary>
    public async Task<Result<IntegracaoOeGravacaoDto>> GravarAsync(IntegracaoOeConfiguracaoInput input, CancellationToken cancellationToken = default)
    {
        if (input.Habilitada is not { } habilitada) return Error.Validation(SolicitacaoOeMessages.HabilitadaObrigatoria, "habilitada");
        var horario = string.IsNullOrWhiteSpace(input.HorarioEstadoDiario) ? IntegracaoOeConfiguracao.HorarioPadrao : input.HorarioEstadoDiario.Trim();
        if (!IntegracaoOeCredencial.HorarioValido(horario)) return Error.Validation(SolicitacaoOeMessages.HorarioInvalido, "horario_estado_diario");

        var atual = await CarregarAsync(cancellationToken);
        var linhas = new List<SystemConfigEntry>
        {
            new(IntegracaoOeConfiguracao.ChaveHabilitada, habilitada ? "true" : "false"),
            new(IntegracaoOeConfiguracao.ChaveHorario, horario),
        };
        IntegracaoOeCredenciaisDto? credenciais = null;
        if (habilitada && !atual.CredenciaisGeradas)
        {
            var geradas = GerarLinhas(out credenciais);
            if (geradas is null) return Error.Unavailable(SolicitacaoOeMessages.CriptografiaIndisponivel);
            linhas.AddRange(geradas);
        }

        await Gravar(linhas, cancellationToken);
        await audit.SuccessAsync("alteracao_configuracao_integracao_oe", "system_configs", null,
            new AuditValues { ["habilitada"] = atual.Habilitada, ["horario_estado_diario"] = atual.HorarioEstadoDiario },
            new AuditValues { ["habilitada"] = habilitada, ["horario_estado_diario"] = horario, ["credenciais_geradas"] = credenciais is not null },
            cancellationToken);
        if (credenciais is not null) await AuditarGeracaoAsync(atual.CredenciaisGeradas, cancellationToken);
        return new IntegracaoOeGravacaoDto(Dto(await CarregarAsync(cancellationToken)), credenciais);
    }

    /// <summary>POST: gera de novo a chave e o segredo (os anteriores deixam de valer) e devolve os dois uma vez.</summary>
    public async Task<Result<IntegracaoOeGravacaoDto>> GerarCredenciaisAsync(CancellationToken cancellationToken = default)
    {
        var atual = await CarregarAsync(cancellationToken);
        var linhas = GerarLinhas(out var credenciais);
        if (linhas is null || credenciais is null) return Error.Unavailable(SolicitacaoOeMessages.CriptografiaIndisponivel);
        await Gravar(linhas, cancellationToken);
        await AuditarGeracaoAsync(atual.CredenciaisGeradas, cancellationToken);
        return new IntegracaoOeGravacaoDto(Dto(await CarregarAsync(cancellationToken)), credenciais);
    }

    private List<SystemConfigEntry>? GerarLinhas(out IntegracaoOeCredenciaisDto? credenciais)
    {
        var (chave, segredo) = IntegracaoOeCredencial.Gerar();
        string cifrado;
        try
        {
            cifrado = crypto.Encrypt(segredo);
        }
        catch (WebhookException)
        {
            credenciais = null;
            return null;
        }
        credenciais = new IntegracaoOeCredenciaisDto(chave, segredo);
        return
        [
            new(IntegracaoOeConfiguracao.ChaveHash, IntegracaoOeCredencial.Hash(chave)),
            new(IntegracaoOeConfiguracao.ChaveSegredo, cifrado),
            new(IntegracaoOeConfiguracao.ChaveGeradasEm, clock.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)),
        ];
    }

    private async Task Gravar(IReadOnlyList<SystemConfigEntry> linhas, CancellationToken cancellationToken) =>
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await configs.StageUpsertAsync(linhas, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

    private Task AuditarGeracaoAsync(bool substituiu, CancellationToken cancellationToken) =>
        audit.SuccessAsync("geracao_credenciais_integracao_oe", "system_configs", null, null,
            new AuditValues { ["chave_e_segredo_gerados"] = true, ["anteriores_invalidados"] = substituiu }, cancellationToken);

    private static IntegracaoOeConfiguracaoDto Dto(IntegracaoOeConfiguracao c) =>
        new(c.Habilitada, c.CredenciaisGeradas, c.CredenciaisGeradasEm, c.HorarioEstadoDiario);
}
