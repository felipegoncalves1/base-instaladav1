using System.Text;
using System.Xml;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Danfe;

/// <summary>Valor da árvore que o fast-xml-parser do Node monta: texto, objeto (elementos e atributos) ou lista (elementos repetidos).</summary>
internal abstract class XmlValue
{
    /// <summary><c>String(valor)</c> do JavaScript.</summary>
    public abstract string ToJsString();
}

internal sealed class XmlText(string value) : XmlValue
{
    public string Value { get; } = value;

    public override string ToJsString() => Value;
}

internal sealed class XmlObject : XmlValue
{
    private readonly Dictionary<string, XmlValue> _properties = new(StringComparer.Ordinal);

    public XmlValue? this[string key] => _properties.GetValueOrDefault(key);

    /// <summary>Acrescenta a propriedade; repetida vira lista (o fast-xml-parser junta elementos irmãos de mesmo nome).</summary>
    public void Add(string key, XmlValue value)
    {
        if (!_properties.TryGetValue(key, out var existing)) _properties[key] = value;
        else if (existing is XmlList list) list.Items.Add(value);
        else _properties[key] = new XmlList([existing, value]);
    }

    /// <summary>Atributo (repetido: vale o último, como no fast-xml-parser).</summary>
    public void SetAttribute(string key, XmlValue value) => _properties[key] = value;

    public override string ToJsString() => "[object Object]";
}

internal sealed class XmlList(List<XmlValue> items) : XmlValue
{
    public List<XmlValue> Items { get; } = items;

    public override string ToJsString() => string.Join(",", Items.Select(i => i.ToJsString()));
}

/// <summary>
/// Leitura do XML no formato do <c>new XMLParser({ ignoreAttributes: false, attributeNamePrefix: '@_', parseTagValue: false,
/// trimValues: true })</c> do fast-xml-parser 5.8 (DanfeService do Node), sobre o <see cref="XmlReader"/> com proteção contra XXE:
/// <list type="bullet">
/// <item>elemento só com texto = texto (aparado como o <c>trim()</c> do JavaScript; vazio = ""); com atributos ou filhos = objeto,
/// atributos como <c>@_nome</c> (nome como escrito, com prefixo; valor também aparado) e texto misto em <c>#text</c>; irmãos de mesmo nome = lista;
/// elementos com prefixo ficam com o nome qualificado (<c>nfe:NFe</c>), como no Node;</item>
/// <item>só as 5 entidades do XML são traduzidas (<c>&amp;lt;</c>, <c>&amp;gt;</c>, <c>&amp;amp;</c>, <c>&amp;apos;</c>,
/// <c>&amp;quot;</c>); referências numéricas e entidades desconhecidas ficam como texto (<c>&amp;#65;</c>), como no Node;</item>
/// <item>tolerante como o fast-xml-parser: texto fora de elemento é ignorado, várias raízes valem, e um erro de sintaxe encerra a
/// leitura com o que foi lido até ali (XML cortado ainda devolve os campos lidos);</item>
/// <item><b>DTD proibida</b> (<c>&lt;!DOCTYPE</c>): o .NET recusa o XML ("XML inválido ou mal-formado."), sem resolver entidades
/// nem buscar recurso externo — proteção contra XXE e expansão de entidades (o fast-xml-parser aceitava entidades internas; ADR-021).</item>
/// </list>
/// </summary>
internal static class FastXmlTree
{
    /// <summary>Árvore do XML (o objeto raiz, com os elementos de primeiro nível); nulo se o XML tiver DTD (recusado).</summary>
    public static XmlObject? Parse(string xml)
    {
        var text = StripDeclaration(xml);
        if (text.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase)) return null;

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            ConformanceLevel = ConformanceLevel.Fragment,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
            CheckCharacters = false,
        };
        var root = new Frame(string.Empty, isRoot: true);
        var stack = new Stack<Frame>();
        stack.Push(root);
        using var stringReader = new StringReader(EscapeUnknownEntities(text));
        using var reader = XmlReader.Create(stringReader, settings);
        try
        {
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        var frame = new Frame(reader.Name, isRoot: false);
                        if (reader.HasAttributes)
                        {
                            while (reader.MoveToNextAttribute()) frame.Attributes.Add(("@_" + reader.Name, NodeCompat.JsTrim(reader.Value)));
                            reader.MoveToElement();
                        }
                        if (reader.IsEmptyElement) stack.Peek().AddChild(frame.Name, frame.Build());
                        else stack.Push(frame);
                        break;
                    case XmlNodeType.EndElement:
                        if (stack.Count > 1)
                        {
                            var done = stack.Pop();
                            stack.Peek().AddChild(done.Name, done.Build());
                        }
                        break;
                    case XmlNodeType.Text:
                    case XmlNodeType.SignificantWhitespace:
                    case XmlNodeType.Whitespace:
                        stack.Peek().Text.Append(NodeCompat.JsTrim(reader.Value));
                        break;
                    case XmlNodeType.CDATA:
                        stack.Peek().Text.Append(reader.Value); // o fast-xml-parser não apara o CDATA
                        break;
                }
            }
        }
        catch (XmlException)
        {
            // Tolerante como o fast-xml-parser: o que foi lido até o erro fica valendo.
        }
        while (stack.Count > 1)
        {
            var open = stack.Pop();
            stack.Peek().AddChild(open.Name, open.Build());
        }
        return root.Object;
    }

    /// <summary>A declaração <c>&lt;?xml ...?&gt;</c> inicial (com espaços antes) sai: o fragmento do XmlReader não a aceita.</summary>
    private static string StripDeclaration(string xml)
    {
        var start = 0;
        while (start < xml.Length && NodeCompat.IsJsWhitespace(xml[start])) start++;
        if (string.CompareOrdinal(xml, start, "<?xml", 0, 5) == 0 && start + 5 < xml.Length && (xml[start + 5] == '?' || char.IsWhiteSpace(xml[start + 5])))
        {
            var end = xml.IndexOf("?>", start, StringComparison.Ordinal);
            return end < 0 ? string.Empty : xml[(end + 2)..];
        }
        return start == 0 ? xml : xml[start..];
    }

    private static readonly string[] KnownEntities = ["lt;", "gt;", "amp;", "apos;", "quot;"];

    /// <summary>
    /// "&amp;" que não abre uma das 5 entidades do XML vira "&amp;amp;" (fora de CDATA e comentários): o XmlReader então devolve o
    /// texto literal, como o fast-xml-parser (que não traduz <c>&amp;#65;</c>, <c>&amp;nbsp;</c> nem "&amp;" solto).
    /// </summary>
    private static string EscapeUnknownEntities(string xml)
    {
        if (!xml.Contains('&')) return xml;
        var output = new StringBuilder(xml.Length + 16);
        var i = 0;
        while (i < xml.Length)
        {
            if (xml[i] == '<' && string.CompareOrdinal(xml, i, "<![CDATA[", 0, 9) == 0)
            {
                var end = xml.IndexOf("]]>", i, StringComparison.Ordinal);
                var stop = end < 0 ? xml.Length : end + 3;
                output.Append(xml, i, stop - i);
                i = stop;
                continue;
            }
            if (xml[i] == '<' && string.CompareOrdinal(xml, i, "<!--", 0, 4) == 0)
            {
                var end = xml.IndexOf("-->", i, StringComparison.Ordinal);
                var stop = end < 0 ? xml.Length : end + 3;
                output.Append(xml, i, stop - i);
                i = stop;
                continue;
            }
            if (xml[i] == '&' && !KnownEntities.Any(e => string.CompareOrdinal(xml, i + 1, e, 0, e.Length) == 0))
            {
                output.Append("&amp;");
                i++;
                continue;
            }
            output.Append(xml[i]);
            i++;
        }
        return output.ToString();
    }

    /// <summary>Elemento em leitura.</summary>
    private sealed class Frame(string name, bool isRoot)
    {
        public string Name { get; } = name;

        public List<(string Key, string Value)> Attributes { get; } = [];

        public StringBuilder Text { get; } = new();

        public XmlObject Object { get; } = new();

        private bool _hasChildren;

        public void AddChild(string name, XmlValue value)
        {
            _hasChildren = true;
            Object.Add(name, value);
        }

        /// <summary>Texto (sem atributos nem filhos) ou objeto com filhos, <c>#text</c> e atributos.</summary>
        public XmlValue Build()
        {
            if (isRoot) return Object;
            if (!_hasChildren && Attributes.Count == 0) return new XmlText(Text.ToString());
            if (Text.Length > 0) Object.SetAttribute("#text", new XmlText(Text.ToString()));
            foreach (var (key, value) in Attributes) Object.SetAttribute(key, new XmlText(value));
            return Object;
        }
    }
}
