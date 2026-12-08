using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Webhooks;

/// <summary>Resolução de nomes (DNS do sistema operacional) para conferir o destino dos webhooks. Nos testes, um dublê — nenhum teste consulta DNS.</summary>
public interface IHostAddressResolver
{
    /// <summary>Endereços do nome; falha de resolução lança (quem chama decide: o guarda não bloqueia nome que não resolve, como o Node).</summary>
    Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken = default);
}

/// <summary>
/// Política de destino dos webhooks (proteção contra SSRF) — a mesma do <c>utils/ssrfGuard.ts</c>/<c>config/webhookSettings.ts</c> do Node desde 30/11
/// (antes o Node liberava loopback e redes privadas; ADR-025/ADR-027). Bloqueados sempre: link-local/metadados (169.254.0.0/16, fe80::/10), multicast,
/// "this network" (0.0.0.0/8, ::) e reservados (240.0.0.0/4). Internos — loopback (127.0.0.0/8, ::1), redes privadas (10/8, 172.16/12, 192.168/16,
/// fc00::/7, fec0::/10) e o CGNAT (100.64.0.0/10) — bloqueados por padrão, salvo:
/// <list type="bullet">
/// <item><c>WEBHOOK_ALLOW_PRIVATE_TARGETS=true</c>: libera os destinos internos (desenvolvimento/homologação);</item>
/// <item><c>WEBHOOK_ALLOWED_TARGET_NETWORKS</c>: lista de redes/IPs internos liberados (ex.: o IP do Techub Middleware: <c>10.0.5.20/32</c>).</item>
/// </list>
/// A lista nunca libera os bloqueados de sempre.
/// </summary>
public sealed partial class WebhookTargetPolicy
{
    public const string AllowPrivateVariable = "WEBHOOK_ALLOW_PRIVATE_TARGETS";
    public const string AllowedNetworksVariable = "WEBHOOK_ALLOWED_TARGET_NETWORKS";

    public bool AllowPrivateTargets { get; set; }

    public List<IPNetwork> AllowedNetworks { get; } = [];

    /// <summary>
    /// <c>parseAllowedTargetNetworks</c> do Node: itens separados por vírgula, ponto e vírgula ou espaço (qualquer espaço em branco); cada item é uma
    /// rede CIDR ("10.0.5.0/24", "fd00::/8" — os bits além do prefixo são ignorados, como o <c>BlockList.addSubnet</c>) ou um IP sozinho (= /32 ou
    /// /128). IP no formato estrito do <c>net.isIP</c> (IPv4 em quatro decimais sem zero à esquerda; sem zona "%"), prefixo de 1 a 3 dígitos até 32/128.
    /// Item inválido = erro na subida (o Node também recusa a subida).
    /// </summary>
    public static IReadOnlyList<IPNetwork> ParseNetworks(string? value)
    {
        var networks = new List<IPNetwork>();
        foreach (var item in ListSeparators().Split(value ?? string.Empty).Where(s => s.Length > 0))
            networks.Add(TryParseNetwork(item) ?? throw new InvalidOperationException($"{AllowedNetworksVariable}: \"{item}\" não é IP nem rede (CIDR)."));
        return networks;
    }

    private static IPNetwork? TryParseNetwork(string item)
    {
        var slash = item.IndexOf('/');
        var addressText = slash >= 0 ? item[..slash] : item;
        if (addressText.Contains('%') || !TryParseStrictIp(addressText, out var address)) return null;
        var maxPrefix = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
        var prefixText = slash >= 0 ? item[(slash + 1)..] : maxPrefix.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (prefixText.Length is < 1 or > 3 || !prefixText.All(char.IsAsciiDigit)) return null;
        var prefix = int.Parse(prefixText, System.Globalization.CultureInfo.InvariantCulture);
        if (prefix > maxPrefix) return null;
        var bytes = address.GetAddressBytes();
        for (var bit = prefix; bit < bytes.Length * 8; bit++) bytes[bit / 8] &= (byte)~(0x80 >> (bit % 8));
        return new IPNetwork(new IPAddress(bytes), prefix);
    }

    /// <summary><c>net.isIP</c>: IPv4 só em quatro decimais (0–255, sem zero à esquerda); IPv6 pelo leitor do .NET (com ":").</summary>
    private static bool TryParseStrictIp(string text, out IPAddress address)
    {
        address = IPAddress.None;
        if (text.Contains(':'))
            return IPAddress.TryParse(text, out address!) && address.AddressFamily == AddressFamily.InterNetworkV6;
        var parts = text.Split('.');
        if (parts.Length != 4 || parts.Any(p => p.Length is < 1 or > 3 || !p.All(char.IsAsciiDigit) || (p.Length > 1 && p[0] == '0')
                                                 || int.Parse(p, System.Globalization.CultureInfo.InvariantCulture) > 255))
            return false;
        address = IPAddress.Parse(text);
        return true;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"[,;\s]+")]
    private static partial System.Text.RegularExpressions.Regex ListSeparators();
}

/// <summary>Classificação de um endereço de destino.</summary>
public enum TargetAddressKind
{
    /// <summary>Destino permitido.</summary>
    Allowed,

    /// <summary>Bloqueado sempre (link-local/metadados, multicast, não especificado, reservado) — o <c>never</c> do Node.</summary>
    NeverAllowed,

    /// <summary>Interno (loopback, rede privada, CGNAT): bloqueado salvo a política liberar — o <c>internal</c> do Node.</summary>
    Internal,
}

/// <summary>
/// <c>assertSafeTargetUrl</c> do <c>utils/ssrfGuard.ts</c> do Node (30/11): URL completa, protocolo http/https e destino permitido (o IP da URL ou
/// todos os endereços do nome). Nome que não resolve passa (erro de rede, não SSRF — como o Node). Usado na inclusão/alteração da assinatura (recusa =
/// 400 no campo <c>targetUrl</c>) e antes de cada tentativa de entrega; o Worker também confere cada conexão aberta (DNS trocado entre a conferência e a
/// conexão — <see cref="Classify"/>, o <c>createSafeLookup</c> do Node).
/// </summary>
public sealed class WebhookTargetGuard(IHostAddressResolver resolver, IOptions<WebhookTargetPolicy> policy)
{
    /// <summary>Mensagem de recusa (com o texto do Node) ou nulo quando o destino é permitido.</summary>
    public async Task<string?> CheckAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!TryParseUrl(url, out var uri)) return WebhookMessages.UrlInvalida;
        if (uri.Scheme is not ("http" or "https")) return WebhookMessages.ProtocoloInvalido;

        var host = uri.DnsSafeHost;
        if (IPAddress.TryParse(host, out var literal))
            return Classify(literal) switch
            {
                TargetAddressKind.NeverAllowed => WebhookMessages.IpBloqueado,
                TargetAddressKind.Internal => WebhookMessages.IpInterno,
                _ => null,
            };

        IReadOnlyList<IPAddress> addresses;
        try
        {
            addresses = await resolver.ResolveAsync(host, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null; // DNS falhou: não é SSRF — a tentativa de entrega trata como erro de rede
        }
        // O bloqueio de sempre primeiro (a mensagem antiga), depois o dos destinos internos — a ordem do blockedHostMessage do Node.
        var kinds = addresses.Select(Classify).ToList();
        if (kinds.Contains(TargetAddressKind.NeverAllowed)) return WebhookMessages.HostBloqueado(host);
        return kinds.Contains(TargetAddressKind.Internal) ? WebhookMessages.HostInterno(host) : null;
    }

    /// <summary>
    /// <c>new URL(texto)</c>: só URL absoluta com "esquema:" no início (caminho solto não vira <c>file://</c>, como no .NET em Linux). Espaços nas pontas
    /// são tirados (o WHATWG URL também tira).
    /// </summary>
    public static bool TryParseUrl(string? text, out Uri uri)
    {
        uri = null!;
        var trimmed = NodeCompat.JsTrim(text ?? string.Empty);
        var colon = trimmed.IndexOf(':');
        if (colon <= 0 || !char.IsAsciiLetter(trimmed[0]) || !trimmed[..colon].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.')) return false;
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed)) return false;
        uri = parsed;
        return true;
    }

    /// <summary>Classificação do endereço (IPv4 mapeado em IPv6 conferido como IPv4, como o Node).</summary>
    public TargetAddressKind Classify(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var kind = BaseClassify(address);
        if (kind != TargetAddressKind.Internal) return kind;
        var rules = policy.Value;
        if (rules.AllowPrivateTargets || rules.AllowedNetworks.Any(n => n.Contains(address))) return TargetAddressKind.Allowed;
        return TargetAddressKind.Internal;
    }

    private static TargetAddressKind BaseClassify(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            if (b[0] == 0 || (b[0] == 169 && b[1] == 254) || b[0] >= 224) return TargetAddressKind.NeverAllowed; // 0/8, link-local, multicast, 240/4
            if (b[0] == 127 || b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168)
                || (b[0] == 100 && b[1] is >= 64 and <= 127))
                return TargetAddressKind.Internal;
            return TargetAddressKind.Allowed;
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            if (address.Equals(IPAddress.IPv6Any) || (b[0] == 0xfe && (b[1] & 0xc0) == 0x80) || b[0] == 0xff) return TargetAddressKind.NeverAllowed;
            if (address.Equals(IPAddress.IPv6Loopback) || (b[0] & 0xfe) == 0xfc || (b[0] == 0xfe && (b[1] & 0xc0) == 0xc0)) return TargetAddressKind.Internal;
            return TargetAddressKind.Allowed;
        }
        return TargetAddressKind.NeverAllowed;
    }
}
