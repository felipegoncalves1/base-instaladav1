using System.Text.RegularExpressions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;
using Techub.Core.Domain.ValueObjects;

namespace Techub.BaseInstalada.Application.Danfe;

/// <summary>Mensagens do DanfeController/DanfeService do Node.</summary>
public static class DanfeMessages
{
    public const string XmlInvalido = "XML inválido ou mal-formado.";
    public const string NaoEhNfe = "XML não é uma NF-e válida (infNFe não encontrado).";
    public const string XmlObrigatorio = "XML da NF-e é obrigatório.";
    public const string IdInvalido = "ID do ciclo inválido.";
    public const string CicloNaoEncontrado = "Ciclo não encontrado.";
    public const string AcessoNegado = "Acesso não autorizado a este ciclo.";
    public const string SemXml = "Este ciclo não possui XML da NF-e armazenado.";
    public const string ErroGerar = "Erro ao gerar o DANFE.";
    public const string ErroProcessar = "Erro ao processar o XML.";
}

/// <summary>
/// <c>DanfeService.parseNfeXml</c> do Node, linha a linha sobre a árvore do <see cref="FastXmlTree"/> (a mesma do fast-xml-parser):
/// raiz <c>nfeProc</c> ou <c>NFe</c> (ou o próprio <c>infNFe</c>); chave pelo <c>@_Id</c> de <c>infNFe</c> sem o "NFe" (se tiver 44
/// caracteres) ou pelo <c>protNFe/infProt/chNFe</c>; textos pelo <c>str()</c> (<c>String(v).trim()</c>, vazio = nulo); CNPJ/CPF,
/// CEP e telefone formatados; valores pelo <c>brl()</c> (<c>parseFloat</c> + pt-BR com 2 casas; inválido = "0,00"). Erros (400):
/// "XML inválido ou mal-formado." (só com DTD, recusada) e "XML não é uma NF-e válida (infNFe não encontrado).".
/// </summary>
public static partial class NfeXmlParser
{
    public static Result<NfeParsedData> Parse(string xml)
    {
        var parsed = FastXmlTree.Parse(xml);
        if (parsed is null) return Error.Validation(DanfeMessages.XmlInvalido);

        // const root = parsed?.nfeProc ?? parsed?.NFe ?? parsed; const nfe = root?.NFe ?? root; const infNFe = nfe?.infNFe;
        XmlValue root = parsed["nfeProc"] ?? parsed["NFe"] ?? parsed;
        var nfe = Get(root, "NFe") ?? root;
        var infNFe = Get(nfe, "infNFe");
        if (!Truthy(infNFe)) return Error.Validation(DanfeMessages.NaoEhNfe);

        var chaveAcesso = ExtractChave(infNFe);
        if (chaveAcesso is null)
        {
            var prot = Get(root, "protNFe") ?? Get(Get(parsed, "nfeProc"), "protNFe");
            chaveAcesso = Str(Get(Get(prot, "infProt"), "chNFe"));
        }

        var ide = Get(infNFe, "ide") ?? Empty;
        var numero = Str(Get(ide, "nNF"));
        var serie = Str(Get(ide, "serie"));
        var dhEmi = Str(Get(ide, "dhEmi")) ?? Str(Get(ide, "dEmi"));
        var dataEmissao = dhEmi is null ? null : Substring10(dhEmi);

        var emit = Get(infNFe, "emit") ?? Empty;
        var ender = Get(emit, "enderEmit") ?? Empty;
        var emitente = new NfeEmitente(
            FormatCnpj(Str(Get(emit, "CNPJ")) ?? Str(Get(emit, "CPF"))),
            Str(Get(emit, "xNome")),
            Str(Get(emit, "xFant")),
            Str(Get(emit, "IE")),
            Str(Get(ender, "xLgr")),
            Str(Get(ender, "nro")),
            Str(Get(ender, "xBairro")),
            Str(Get(ender, "xMun")),
            Str(Get(ender, "UF")),
            FormatCep(Str(Get(ender, "CEP"))),
            FormatFone(Str(Get(emit, "fone")) ?? Str(Get(ender, "fone"))));

        var dest = Get(infNFe, "dest") ?? Empty;
        var enderD = Get(dest, "enderDest") ?? Empty;
        var destinatario = new NfeDestinatario(
            FormatCnpj(Str(Get(dest, "CNPJ")) ?? Str(Get(dest, "CPF"))),
            Str(Get(dest, "xNome")),
            Str(Get(dest, "IE")),
            Str(Get(enderD, "xLgr")),
            Str(Get(enderD, "nro")),
            Str(Get(enderD, "xBairro")),
            Str(Get(enderD, "xMun")),
            Str(Get(enderD, "UF")),
            FormatCep(Str(Get(enderD, "CEP"))));

        var itens = NormalizeDet(Get(infNFe, "det")).Select(d =>
        {
            var prod = Get(d, "prod") ?? Empty;
            return new NfeItem(
                Str(Get(d, "@_nItem")) ?? string.Empty,
                Str(Get(prod, "cProd")) ?? string.Empty,
                Str(Get(prod, "xProd")) ?? string.Empty,
                Str(Get(prod, "NCM")) ?? string.Empty,
                Str(Get(prod, "CFOP")) ?? string.Empty,
                Str(Get(prod, "uCom")) ?? string.Empty,
                Brl(Get(prod, "qCom")),
                Brl(Get(prod, "vUnCom")),
                Brl(Get(prod, "vProd")));
        }).ToList();

        var icmsTot = Get(Get(infNFe, "total"), "ICMSTot") ?? Empty;
        var totais = new NfeTotais(
            Brl(Get(icmsTot, "vBC")),
            Brl(Get(icmsTot, "vICMS")),
            Brl(Get(icmsTot, "vIPI")),
            Brl(Get(icmsTot, "vPIS")),
            Brl(Get(icmsTot, "vCOFINS")),
            Brl(Get(icmsTot, "vProd")),
            Brl(Get(icmsTot, "vFrete")),
            Brl(Get(icmsTot, "vSeg")),
            Brl(Get(icmsTot, "vDesc")),
            Brl(Get(icmsTot, "vOutro")),
            Brl(Get(icmsTot, "vNF")));

        var infProt = Get(Get(root, "protNFe"), "infProt") ?? Get(Get(Get(parsed, "nfeProc"), "protNFe"), "infProt") ?? Empty;
        var protocolo = Str(Get(infProt, "nProt"));
        var dhRecbto = Str(Get(infProt, "dhRecbto"));
        var dataAutorizacao = dhRecbto is null ? null : Substring10(dhRecbto);
        var xMotivo = Str(Get(infProt, "xMotivo"));

        return new NfeParsedData(chaveAcesso, numero, serie, dataEmissao, FormatDate(dataEmissao), Str(Get(ide, "natOp")), emitente, destinatario,
            itens, totais, protocolo, dataAutorizacao, FormatDate(dataAutorizacao), xMotivo);
    }

    /// <summary><c>{}</c> do Node (<c>infNFe.ide ?? {}</c>): objeto sem propriedades.</summary>
    private static readonly XmlObject Empty = new();

    /// <summary><c>valor?.chave</c>: só objeto tem propriedades (texto e lista = undefined).</summary>
    private static XmlValue? Get(XmlValue? value, string key) => value is XmlObject obj ? obj[key] : null;

    /// <summary>Verdade do JavaScript: undefined e "" são falsos.</summary>
    private static bool Truthy(XmlValue? value) => value is not null && value is not XmlText { Value.Length: 0 };

    /// <summary><c>str()</c>: undefined = nulo; senão <c>String(v).trim()</c>, vazio = nulo.</summary>
    private static string? Str(XmlValue? value) =>
        value is null ? null : NodeCompat.JsTrim(value.ToJsString()) is { Length: > 0 } text ? text : null;

    /// <summary><c>substring(0, 10)</c>.</summary>
    private static string Substring10(string value) => value.Length <= 10 ? value : value[..10];

    /// <summary><c>formatDate</c>: "AAAA-MM-DD…" → "DD/MM/AAAA"; outro formato = nulo.</summary>
    private static string? FormatDate(string? iso)
    {
        if (string.IsNullOrEmpty(iso)) return null;
        var m = IsoDate().Match(iso);
        return m.Success ? $"{m.Groups[3].Value}/{m.Groups[2].Value}/{m.Groups[1].Value}" : null;
    }

    /// <summary><c>formatCnpj</c>: CNPJ (numérico ou alfanumérico) formatado; 11 dígitos = CPF formatado; senão como veio.</summary>
    private static string? FormatCnpj(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        if (Cnpj.IsFormatValid(value)) return Cnpj.Format(value);
        var d = NonDigits().Replace(value, string.Empty);
        return d.Length == 11 ? $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}" : value;
    }

    /// <summary><c>formatCep</c>: 8 dígitos = "00000-000"; senão como veio.</summary>
    private static string? FormatCep(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var d = NonDigits().Replace(value, string.Empty);
        return d.Length == 8 ? $"{d[..5]}-{d[5..]}" : value;
    }

    /// <summary><c>formatFone</c>: 11 dígitos = "(00) 00000-0000"; 10 = "(00) 0000-0000"; senão como veio.</summary>
    private static string? FormatFone(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var d = NonDigits().Replace(value, string.Empty);
        return d.Length switch
        {
            11 => $"({d[..2]}) {d[2..7]}-{d[7..]}",
            10 => $"({d[..2]}) {d[2..6]}-{d[6..]}",
            _ => value,
        };
    }

    /// <summary><c>brl()</c>: <c>parseFloat(String(v ?? '0'))</c>; NaN = "0,00"; senão pt-BR com 2 casas.</summary>
    private static string Brl(XmlValue? value)
    {
        var n = NodeCompat.ParseFloat(value?.ToJsString() ?? "0");
        return double.IsNaN(n) ? "0,00" : NodeCompat.ToLocalePtBr(n);
    }

    /// <summary><c>extractChave</c>: <c>@_Id</c> texto, sem o "NFe" inicial, com 44 caracteres.</summary>
    private static string? ExtractChave(XmlValue? infNFe)
    {
        if (Get(infNFe, "@_Id") is not XmlText { Value.Length: > 0 } id) return null;
        var chave = id.Value.StartsWith("NFe", StringComparison.Ordinal) ? id.Value[3..] : id.Value;
        return chave.Length == 44 ? chave : null;
    }

    /// <summary><c>normalizeDet</c>: ausente ou "" = nenhum; lista = os itens; outro = um item.</summary>
    private static IReadOnlyList<XmlValue> NormalizeDet(XmlValue? det) => det switch
    {
        null or XmlText { Value.Length: 0 } => [],
        XmlList list => list.Items,
        _ => [det],
    };

    [GeneratedRegex(@"^([0-9]{4})-([0-9]{2})-([0-9]{2})")]
    private static partial Regex IsoDate();

    [GeneratedRegex("[^0-9]")]
    private static partial Regex NonDigits();
}
