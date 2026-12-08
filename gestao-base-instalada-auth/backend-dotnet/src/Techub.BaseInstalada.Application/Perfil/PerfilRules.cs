using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Techub.BaseInstalada.Application.Acesso;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Perfil;

/// <summary>Erro 400 de um campo do formulário (<c>new PreferencesError(message, 400, [{ field, message }])</c>).</summary>
internal static class PerfilErrors
{
    public static Error Field(string field, string message) => Error.Validation(message, field);
}

/// <summary>
/// <c>parsePreferencesChange</c> do UserPreferencesService do Node (zod <c>.strict()</c>): só os campos informados, cada um na lista
/// permitida; campo desconhecido é erro; ao menos um campo. Os erros vêm todos em <c>details</c> (<c>field</c> nulo para campo não
/// reconhecido), na ordem do zod: <c>menuLayout</c>, <c>theme</c>, <c>menuColor</c> e, por último, os desconhecidos.
/// </summary>
public static class InterfacePreferencesRules
{
    private static readonly string[] Known = ["menuLayout", "theme", "menuColor"];

    /// <summary>A alteração validada (só os campos informados) ou o erro 400.</summary>
    public static Result<IReadOnlyDictionary<string, string>> Parse(JsonElement? body)
    {
        if (body is not { } json || json.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return Error.Validation(PerfilMessages.InformeUmaPreferencia); // body ?? {}
        if (json.ValueKind != JsonValueKind.Object)
        {
            var message = $"Expected object, received {ZodType(json)}";
            return new Error(ErrorType.Validation, message, Details: [ErrorDetail.Of(("field", null), ("message", message))]);
        }

        var issues = new List<(string? Field, string Message)>();
        var change = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in Known)
        {
            if (!json.TryGetProperty(key, out var value)) continue;
            var (allowed, message) = key switch
            {
                "menuLayout" => (InterfacePreferencesDto.MenuLayouts, PerfilMessages.MenuLayoutInvalido),
                "theme" => (InterfacePreferencesDto.Themes, PerfilMessages.TemaInvalido),
                _ => (InterfacePreferencesDto.MenuColors, PerfilMessages.CorInvalida),
            };
            if (value.ValueKind == JsonValueKind.String && allowed.Contains(value.GetString())) change[key] = value.GetString()!;
            else issues.Add((key, message));
        }
        var unknown = json.EnumerateObject().Select(p => p.Name).Where(name => !Known.Contains(name)).ToList();
        if (unknown.Count > 0) issues.Add((null, PerfilMessages.CampoNaoReconhecido(unknown)));

        if (issues.Count > 0)
            return new Error(ErrorType.Validation, issues[0].Message,
                Details: issues.Select(i => ErrorDetail.Of(("field", i.Field), ("message", i.Message))).ToArray());
        if (change.Count == 0) return Error.Validation(PerfilMessages.InformeUmaPreferencia);
        return change;
    }

    /// <summary>Tipo do valor como o zod nomeia (<c>getParsedType</c>).</summary>
    private static string ZodType(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => "array",
        JsonValueKind.String => "string",
        JsonValueKind.Number => "number",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        _ => "unknown",
    };
}

/// <summary>
/// Regras puras do ListPreferencesService do Node: identificador de tabela/tela, preferência de tabela (colunas ocultas e
/// densidade), campos do filtro salvo e o nome comparável (sem acento, minúsculo, espaços simples).
/// </summary>
public static class ListPreferences
{
    public const int SavedFiltersPerScreen = 20;
    public const int SavedFiltersPerAccount = 200;
    public const int MaxHidden = 50;
    public const int MaxQuery = 2000;
    public const string Comfortable = "comfortable";
    public static readonly string[] Densities = [Comfortable, "compact"];

    /// <summary><c>parseKey</c>: texto com <c>/^[a-z0-9][a-z0-9-]{0,59}$/</c>; senão 400 no campo informado.</summary>
    public static Result<string> ParseKey(string? value, string field) =>
        value is { Length: >= 1 and <= 60 } key && IsLowerAlnum(key[0]) && key.All(c => IsLowerAlnum(c) || c == '-')
            ? key
            : PerfilErrors.Field(field, PerfilMessages.IdentificadorInvalido);

    /// <summary><c>parseTablePreference</c>: lista obrigatória (sem repetidas, até 50, cada uma <c>/^[A-Za-z0-9_.-]{1,60}$/</c>) e densidade opcional.</summary>
    public static Result<TablePreferenceDto> ParseTablePreference(JsonElement? body)
    {
        var hiddenColumns = NodeCompat.Property(body, "hiddenColumns");
        if (hiddenColumns is not { ValueKind: JsonValueKind.Array } list) return PerfilErrors.Field("hiddenColumns", PerfilMessages.InformeColunas);

        var hidden = new List<string>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) return PerfilErrors.Field("hiddenColumns", PerfilMessages.ColunasInvalidas);
            var column = item.GetString()!;
            if (!hidden.Contains(column, StringComparer.Ordinal)) hidden.Add(column); // [...new Set(lista)]
        }
        if (hidden.Count > MaxHidden || hidden.Any(c => !IsColumn(c))) return PerfilErrors.Field("hiddenColumns", PerfilMessages.ColunasInvalidas);

        // `b.density !== undefined && !DENSITIES.includes(b.density)`: null também é inválido.
        var density = NodeCompat.Property(body, "density");
        if (density is { } d && (d.ValueKind != JsonValueKind.String || !Densities.Contains(d.GetString())))
            return PerfilErrors.Field("density", PerfilMessages.DensidadeInvalida);
        return new TablePreferenceDto(hidden, density?.GetString() ?? Comfortable);
    }

    /// <summary>
    /// <c>parseSavedFilterInput</c>: nome (espaços normalizados, 1 a 60), consulta (sem o "?" inicial, até 2.000) e padrão da tela
    /// (booleano). Na alteração (<paramref name="partial"/>), só o que veio no corpo; na inclusão, nome e consulta sempre.
    /// </summary>
    public static Result<SavedFilterInput> ParseSavedFilterInput(JsonElement? body, bool partial = false)
    {
        string? name = null, query = null;
        bool? isDefault = null;
        var rawName = NodeCompat.Property(body, "name");
        if (rawName is not null || !partial)
        {
            name = rawName is { ValueKind: JsonValueKind.String } n ? NodeCompat.JsTrim(CollapseWhitespace(n.GetString()!)) : string.Empty;
            if (name.Length == 0) return PerfilErrors.Field("name", PerfilMessages.InformeNomeFiltro);
            if (name.Length > 60) return PerfilErrors.Field("name", PerfilMessages.NomeFiltroLongo);
        }
        var rawQuery = NodeCompat.Property(body, "query");
        if (rawQuery is not null || !partial)
        {
            query = rawQuery is { ValueKind: JsonValueKind.String } q ? q.GetString()! : string.Empty;
            if (query.StartsWith('?')) query = query[1..];
            if (query.Length > MaxQuery) return PerfilErrors.Field("query", PerfilMessages.FiltroGrande);
        }
        var rawDefault = NodeCompat.Property(body, "isDefault");
        if (rawDefault is { } flag)
        {
            if (flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return PerfilErrors.Field("isDefault", PerfilMessages.PadraoInvalido);
            isDefault = flag.GetBoolean();
        }
        return new SavedFilterInput(name, query, isDefault);
    }

    /// <summary><c>nameKey</c>: NFD sem as marcas combinantes (U+0300–U+036F), minúsculo, espaços simples, aparado, até 60.</summary>
    public static string NameKey(string name)
    {
        var withoutMarks = new string(name.Normalize(NormalizationForm.FormD).Where(c => c is < (char)0x0300 or > (char)0x036F).ToArray());
        var key = NodeCompat.JsTrim(CollapseWhitespace(withoutMarks.ToLowerInvariant()));
        return key.Length > 60 ? key[..60] : key;
    }

    /// <summary><c>parseHidden</c>: o JSON gravado como lista de textos; inválido = lista vazia.</summary>
    public static IReadOnlyList<string> ParseHidden(string? raw)
    {
        try
        {
            using var document = JsonDocument.Parse(raw ?? string.Empty);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? document.RootElement.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary><c>JSON.stringify(lista)</c> das colunas (os nomes só têm letras, números, "_", "." e "-").</summary>
    public static string SerializeHidden(IReadOnlyList<string> columns) => JsonSerializer.Serialize(columns);

    /// <summary><c>replace(/\s+/g, ' ')</c> com o espaço do JavaScript.</summary>
    public static string CollapseWhitespace(string value)
    {
        var builder = new StringBuilder(value.Length);
        var inSpace = false;
        foreach (var c in value)
        {
            if (NodeCompat.IsJsWhitespace(c))
            {
                if (!inSpace) builder.Append(' ');
                inSpace = true;
            }
            else
            {
                builder.Append(c);
                inSpace = false;
            }
        }
        return builder.ToString();
    }

    private static bool IsLowerAlnum(char c) => c is >= 'a' and <= 'z' or >= '0' and <= '9';

    private static bool IsColumn(string column) =>
        column.Length is >= 1 and <= 60 && column.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-');
}

/// <summary>
/// Foto do perfil (ProfilePhotoService do Node): o navegador recorta em 256 × 256 e reencoda; aqui a imagem é conferida de novo
/// pelo CONTEÚDO (assinatura do formato), pelo tamanho (até 200 KB) e pela ausência de metadados (EXIF/XMP), lendo a estrutura
/// de blocos de cada formato.
/// </summary>
public static class ProfilePhotoRules
{
    public const int MaxBytes = 200 * 1024;
    public const string Webp = "image/webp";
    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";
    public static readonly string[] MimeTypes = [Webp, Jpeg, Png];

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    /// <summary><c>parsePhotoDataUrl</c>: <c>data:image/(webp|jpeg|png);base64,…</c>; erros 400 no campo <c>image</c>, na ordem do Node.</summary>
    public static Result<ParsedPhoto> Parse(JsonElement? input)
    {
        if (input is not { ValueKind: JsonValueKind.String } text || text.GetString() is not { Length: > 0 } value)
            return PerfilErrors.Field("image", PerfilMessages.EnvieImagem);
        if (MatchDataUrl(value) is not { } match) return PerfilErrors.Field("image", PerfilMessages.FormatoNaoAceito);

        var content = DecodeBase64(match.Base64);
        if (content.Length == 0) return PerfilErrors.Field("image", PerfilMessages.ImagemVazia);
        if (content.Length > MaxBytes) return PerfilErrors.Field("image", PerfilMessages.ImagemGrande);
        var detected = DetectImageType(content);
        if (detected is null) return PerfilErrors.Field("image", PerfilMessages.NaoEImagem);
        if (detected != match.MimeType) return PerfilErrors.Field("image", PerfilMessages.TipoNaoCorresponde);
        if (HasEmbeddedMetadata(content, detected)) return PerfilErrors.Field("image", PerfilMessages.ImagemComMetadados);
        return new ParsedPhoto(detected, content);
    }

    /// <summary>Assinatura do formato pelos primeiros bytes (<c>detectImageType</c>).</summary>
    public static string? DetectImageType(byte[] content)
    {
        if (content.Length >= 12 && Ascii(content, 0, 4) == "RIFF" && Ascii(content, 8, 12) == "WEBP") return Webp;
        if (content.Length >= 3 && content[0] == 0xff && content[1] == 0xd8 && content[2] == 0xff) return Jpeg;
        if (content.Length >= 8 && content.AsSpan(0, 8).SequenceEqual(PngSignature)) return Png;
        return null;
    }

    /// <summary><c>hasEmbeddedMetadata</c>: EXIF/XMP nos blocos de cada formato (não procura bytes soltos nos dados comprimidos).</summary>
    public static bool HasEmbeddedMetadata(byte[] content, string mimeType)
    {
        long length = content.Length;
        if (mimeType == Jpeg)
        {
            // Segmentos até o início da imagem (SOS 0xFFDA); APP1 (0xFFE1) com Exif ou XMP.
            long offset = 2;
            while (offset + 4 <= length && content[offset] == 0xff)
            {
                var marker = content[offset + 1];
                if (marker is 0xda or 0xd9) break;
                var segment = (content[offset + 2] << 8) | content[offset + 3];
                if (marker == 0xe1)
                {
                    var head = Latin1(content, offset + 4, offset + 4 + 29);
                    if (head.StartsWith("Exif\0\0", StringComparison.Ordinal) || head.StartsWith("http://ns.adobe.com/xap/1.0/", StringComparison.Ordinal))
                        return true;
                }
                offset += 2 + segment;
            }
            return false;
        }
        if (mimeType == Webp)
        {
            // Contêiner RIFF: blocos 'EXIF' e 'XMP ' (tamanho little-endian, com preenchimento par).
            long offset = 12;
            while (offset + 8 <= length)
            {
                var fourcc = Ascii(content, offset, offset + 4);
                if (fourcc is "EXIF" or "XMP ") return true;
                long size = (uint)(content[offset + 4] | (content[offset + 5] << 8) | (content[offset + 6] << 16) | (content[offset + 7] << 24));
                offset += 8 + size + (size % 2);
            }
            return false;
        }
        // PNG: blocos eXIf e iTXt/tEXt com XMP (tamanho big-endian + tipo + dados + CRC).
        long position = 8;
        while (position + 8 <= length)
        {
            long chunk = (uint)((content[position] << 24) | (content[position + 1] << 16) | (content[position + 2] << 8) | content[position + 3]);
            var type = Ascii(content, position + 4, position + 8);
            if (type == "eXIf") return true;
            if (type is "iTXt" or "tEXt" && Latin1(content, position + 8, position + 8 + 17) == "XML:com.adobe.xmp") return true;
            if (type == "IEND") break;
            position += 12 + chunk;
        }
        return false;
    }

    /// <summary><c>photoVersion</c>: momento do envio (ms, base 36) + 10 primeiros hexadecimais do SHA-256 do conteúdo.</summary>
    public static string Version(byte[] content, long unixMilliseconds) =>
        $"{ToBase36(unixMilliseconds)}-{Convert.ToHexStringLower(SHA256.HashData(content))[..10]}";

    /// <summary><c>Buffer.from(texto, 'base64')</c> do Node: decodifica os grupos completos e ignora o resto (1 caractere solto = nada).</summary>
    public static byte[] DecodeBase64(string base64)
    {
        var output = new byte[base64.Length * 3 / 4 + 3];
        int buffer = 0, bits = 0, count = 0;
        foreach (var c in base64)
        {
            if (c == '=') break;
            var value = c switch
            {
                >= 'A' and <= 'Z' => c - 'A',
                >= 'a' and <= 'z' => c - 'a' + 26,
                >= '0' and <= '9' => c - '0' + 52,
                '+' or '-' => 62,
                '/' or '_' => 63,
                _ => -1,
            };
            if (value < 0) continue;
            buffer = ((buffer << 6) | value) & 0xFFFFFF;
            bits += 6;
            if (bits >= 8)
            {
                bits -= 8;
                output[count++] = (byte)((buffer >> bits) & 0xFF);
            }
        }
        return output[..count];
    }

    private static (string MimeType, string Base64)? MatchDataUrl(string value)
    {
        // /^data:(image\/(?:webp|jpeg|png));base64,([A-Za-z0-9+/]+={0,2})$/
        const string prefix = "data:";
        if (!value.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var mime = MimeTypes.FirstOrDefault(m => value.AsSpan(prefix.Length).StartsWith(m + ";base64,", StringComparison.Ordinal));
        if (mime is null) return null;
        var data = value[(prefix.Length + mime.Length + ";base64,".Length)..];
        var end = data.Length;
        var padding = 0;
        while (end > 0 && data[end - 1] == '=' && padding < 2)
        {
            end--;
            padding++;
        }
        if (end == 0) return null;
        for (var i = 0; i < end; i++)
            if (!(char.IsAsciiLetterOrDigit(data[i]) || data[i] is '+' or '/')) return null;
        return (mime, data);
    }

    /// <summary><c>buffer.toString('ascii', início, fim)</c>: o Node apaga o bit alto de cada byte.</summary>
    private static string Ascii(byte[] content, long start, long end) =>
        new(Slice(content, start, end).Select(b => (char)(b & 0x7f)).ToArray());

    /// <summary><c>buffer.toString('latin1' | 'binary', início, fim)</c>.</summary>
    private static string Latin1(byte[] content, long start, long end) => new(Slice(content, start, end).Select(b => (char)b).ToArray());

    private static byte[] Slice(byte[] content, long start, long end)
    {
        var from = (int)Math.Min(Math.Max(start, 0), content.Length);
        var to = (int)Math.Min(Math.Max(end, from), content.Length);
        return content[from..to];
    }

    private static string ToBase36(long value)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        if (value == 0) return "0";
        var negative = value < 0;
        var n = (ulong)Math.Abs(value);
        var builder = new StringBuilder();
        while (n > 0)
        {
            builder.Insert(0, digits[(int)(n % 36)]);
            n /= 36;
        }
        return (negative ? "-" : string.Empty) + builder.ToString();
    }
}
