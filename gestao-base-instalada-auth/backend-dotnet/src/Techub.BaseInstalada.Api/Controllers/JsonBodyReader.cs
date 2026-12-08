using System.Text.Json;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Campos de um corpo JSON lido livre (<c>JsonElement</c>), para as rotas que distinguem "não enviado" de <c>null</c> e testam a verdade
/// do JavaScript. Corpo que não é objeto (lista, ausente) não tem campos — o <c>const { x } = req.body</c> do Node dá <c>undefined</c>.
/// Campo com tipo errado (ex.: número onde vai texto) marca <see cref="Invalid"/>: a rota responde 400 INVALID_JSON, como as rotas com
/// DTO (convenção do ADR-012, "tipos no corpo").
/// </summary>
internal sealed class JsonBodyReader(JsonElement? body)
{
    public bool Invalid { get; private set; }

    /// <summary>Valor como veio (ausente = nulo).</summary>
    public JsonElement? Raw(string name) => NodeCompat.Property(body, name);

    /// <summary>Texto: ausente = não enviado; <c>null</c> = enviado nulo; texto = o texto; outro tipo = inválido.</summary>
    public Optional<string?> Text(string name) => Text(Raw(name));

    public Optional<string?> Text(JsonElement? value)
    {
        switch (value)
        {
            case null: return Optional<string?>.Unset;
            case { ValueKind: JsonValueKind.Null }: return new Optional<string?>(null);
            case { ValueKind: JsonValueKind.String } text: return new Optional<string?>(text.GetString());
            default:
                Invalid = true;
                return Optional<string?>.Unset;
        }
    }

    /// <summary>Texto do <c>typeof x === 'string' ? x : ''</c> do Node (senhas): outro tipo vale "" (não é erro de tipo).</summary>
    public string StringOrEmpty(string name) => Raw(name) is { ValueKind: JsonValueKind.String } text ? text.GetString()! : string.Empty;
}
