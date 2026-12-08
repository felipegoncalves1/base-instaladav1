using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace Techub.Core.Api.Http;

/// <summary>
/// <c>trust proxy</c> do Express (<c>TRUST_PROXY</c>): em quem confiar no <c>X-Forwarded-For</c> para achar o IP do cliente (o <c>req.ip</c> do
/// Node, usado no limite de requisições e na trilha). <c>false</c> (padrão) = o IP da conexão; <c>true</c> = o primeiro endereço do cabeçalho;
/// número = quantos proxies à frente; lista = redes/IPs confiáveis (com os nomes <c>loopback</c>, <c>linklocal</c> e <c>uniquelocal</c>), como o
/// <c>proxy-addr</c> do Express.
/// </summary>
public sealed partial class TrustProxySetting
{
    private readonly Func<IPAddress?, int, bool> _trust;

    private TrustProxySetting(string description, Func<IPAddress?, int, bool> trust)
    {
        Description = description;
        _trust = trust;
    }

    /// <summary>Sem proxy confiável: o IP da conexão.</summary>
    public static TrustProxySetting None { get; } = new("false", (_, _) => false);

    public string Description { get; }

    public bool TrustsNothing => ReferenceEquals(this, None);

    private static readonly Dictionary<string, string[]> Names = new(StringComparer.Ordinal)
    {
        ["loopback"] = ["127.0.0.1/8", "::1/128"],
        ["linklocal"] = ["169.254.0.0/16", "fe80::/10"],
        ["uniquelocal"] = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7"],
    };

    /// <summary>
    /// <c>parseTrustProxy</c> do <c>env.ts</c> do Node: vazio, "false", "0", "no", "off" = nada; "true", "yes", "on" = tudo; só dígitos = número de
    /// saltos; outro texto = lista de redes separadas por vírgula (entrada inválida = erro na subida, como o <c>proxy-addr</c>).
    /// </summary>
    public static TrustProxySetting Parse(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0 || FalseWords().IsMatch(text)) return None;
        if (TrueWords().IsMatch(text)) return new TrustProxySetting("true", (_, _) => true);
        if (text.All(char.IsAsciiDigit))
        {
            var hops = double.Parse(text, CultureInfo.InvariantCulture);
            return new TrustProxySetting(text, (_, index) => index < hops);
        }

        var networks = new List<IPNetwork>();
        foreach (var raw in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var entry in Names.TryGetValue(raw, out var named) ? named : [raw])
                networks.Add(ParseNetwork(entry));
        }
        return new TrustProxySetting(text, (address, _) => address is not null && networks.Any(n => Contains(n, address)));
    }

    private static IPNetwork ParseNetwork(string entry)
    {
        var slash = entry.IndexOf('/', StringComparison.Ordinal);
        var addressText = slash < 0 ? entry : entry[..slash];
        if (!IPAddress.TryParse(addressText, out var address))
            throw new InvalidOperationException($"TRUST_PROXY: endereço inválido \"{entry}\".");
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var maxBits = address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
        var bits = maxBits;
        if (slash >= 0)
        {
            var suffix = entry[(slash + 1)..];
            if (suffix.All(char.IsAsciiDigit) && suffix.Length > 0) bits = int.Parse(suffix, CultureInfo.InvariantCulture);
            else if (maxBits == 32 && IPAddress.TryParse(suffix, out var mask)) bits = MaskBits(mask);
            else throw new InvalidOperationException($"TRUST_PROXY: rede inválida \"{entry}\".");
            if (bits < 0 || bits > maxBits) throw new InvalidOperationException($"TRUST_PROXY: rede inválida \"{entry}\".");
        }
        var bytes = address.GetAddressBytes();
        for (var i = 0; i < bytes.Length; i++)
        {
            var keep = Math.Clamp(bits - (i * 8), 0, 8);
            bytes[i] &= (byte)(0xFF << (8 - keep));
        }
        return new IPNetwork(new IPAddress(bytes), bits);
    }

    private static int MaskBits(IPAddress mask) =>
        mask.GetAddressBytes().Sum(b => Convert.ToString(b, 2).Count(c => c == '1'));

    /// <summary>Endereço dentro da rede, convertendo IPv4 mapeado em IPv6 (e o contrário), como o <c>proxy-addr</c>.</summary>
    private static bool Contains(IPNetwork network, IPAddress address)
    {
        if (network.BaseAddress.AddressFamily == address.AddressFamily) return network.Contains(address);
        if (address.IsIPv4MappedToIPv6) return network.Contains(address.MapToIPv4());
        return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && network.Contains(address.MapToIPv6());
    }

    /// <summary>
    /// <c>proxyaddr(req, trust)</c>: a cadeia [IP da conexão, ...<c>X-Forwarded-For</c> da direita para a esquerda]; o primeiro endereço não confiável
    /// (ou o último da cadeia, se todos forem). Sem proxy confiável, o IP da conexão. Nulo = sem endereço nenhum.
    /// </summary>
    public string? ClientIp(HttpContext context)
    {
        var socket = context.Connection.RemoteIpAddress?.ToString();
        if (TrustsNothing) return socket;
        var chain = new List<string?> { socket };
        var forwarded = context.Request.Headers["X-Forwarded-For"].ToString();
        if (forwarded.Length > 0)
            chain.AddRange(forwarded.Split(',').Select(a => a.Trim()).Where(a => a.Length > 0).Reverse());
        for (var i = 0; i < chain.Count; i++)
        {
            var parsed = IPAddress.TryParse(chain[i], out var ip) ? ip : null;
            if (!_trust(parsed, i)) return chain[i];
        }
        return chain[^1];
    }

    [GeneratedRegex("^(false|0|no|off)$", RegexOptions.IgnoreCase)]
    private static partial Regex FalseWords();

    [GeneratedRegex("^(true|yes|on)$", RegexOptions.IgnoreCase)]
    private static partial Regex TrueWords();
}
