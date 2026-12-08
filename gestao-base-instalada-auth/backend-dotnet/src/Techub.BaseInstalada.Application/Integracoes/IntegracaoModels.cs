using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Json;
using Techub.Core.Application.Security;

namespace Techub.BaseInstalada.Application.Integracoes;

/// <summary>Mensagens do IntegracoesController e do IntegracaoEscopoService do Node (copiadas como estão).</summary>
public static class IntegracaoMessages
{
    public const string Processado = "Escopo contratado processado com sucesso.";
    public const string Sucesso = "Success";

    public const string PayloadInvalido = "Payload inválido.";

    // Bloco B10 (ABI-12 e AJ-ABI-01): o Modelo novo da importação segue as regras da tela (CAT-02).
    public const string ModeloPartNumberObrigatorio = "Modelo.partNumber é obrigatório para criar o Modelo.";
    public const string ModeloCodigoProdutoObrigatorio = "Modelo.codigoTerceiros (Código do Produto) é obrigatório para criar o Modelo.";
    public const string SourceSystemObrigatorio = "sourceSystem é obrigatório.";
    public const string ItensObrigatorios = "itens é obrigatório e não pode estar vazio.";
    public const string ClienteObrigatorio = "cliente é obrigatório.";
    public const string ProjetoObrigatorio = "projeto é obrigatório.";
    public const string ProjetoCamposObrigatorios = "projeto.codigoProjeto e projeto.nomeProjeto são obrigatórios.";
    public const string IdInvalido = "ID inválido.";
    public const string ImportacaoNaoEncontrada = "Importação não encontrada.";
    public const string ReparoIgnorada = "Importações ignoradas por idempotência não podem ser reparadas.";
    public const string RazaoSocialObrigatoria = "Cliente.razaoSocial é obrigatório para criar um novo cliente.";

    // AJ-API-01 (bloco B08): a loja (Cliente) de cada item pelo Código de Terceiros, com o Vínculo de Cliente.
    public const string FormatoAntigo =
        "Formato antigo do item: a loja vem em \"loja\" com os campos do Cliente (codigoTerceiros, razaoSocial, cnpj, endereço em campos, tipo e "
        + "responsável); \"localidade\" não é mais aceito.";
    public const string LojaObrigatoria = "Loja é obrigatória (loja.codigoTerceiros e os campos do Cliente).";
    public const string LojaCodigoObrigatorio = "Loja.codigoTerceiros é obrigatório.";
    public const string LojaCodigoFormato = "Loja.codigoTerceiros: Informe o Código de Terceiros no formato 000000/00 (cliente/loja).";
    public const string LojaInativa = "A loja {0} está Inativa.";
    public const string LojaSemPermissao = "A loja {0} não existe e a importação não pode criá-la: o usuário não tem a permissão clientes – incluir.";
    public const string LojaInvalida = "A loja {0} não pode ser criada: {1}";
    public const string VinculoSemPermissao =
        "A loja {0} não tem Vínculo de Cliente vigente com o Projeto {1} e a importação não pode criá-lo: o usuário não tem a permissão "
        + "vinculos_clientes – incluir.";
    public const string VinculoCruzaria =
        "A loja {0} não tem Vínculo de Cliente vigente com o Projeto {1}, e o vínculo a criar ({2}) cruzaria outro vínculo da loja com o mesmo Projeto "
        + "e Contrato, inclusive Encerrado.";
    public const string DivergenciaCnpj = "Divergência: o CNPJ do item ({0}) é diferente do CNPJ da loja {1} ({2}); o cadastro da loja não foi alterado.";
    public const string DivergenciaEndereco = "Divergência: o endereço do item é diferente do endereço da loja {0}; o cadastro da loja não foi alterado.";
    public const string JustificativaVinculo = "Criado pela importação do escopo contratado.";

    public static string Formatar(string template, params object?[] args) => string.Format(CultureInfo.InvariantCulture, template, args);
    public const string ItemErroInesperado = "Erro inesperado no processamento do item.";
    public const string ReparoErroInesperado = "Erro inesperado no reparo do item.";
    public const string ImportacaoSemAcesso = "Acesso não autorizado a esta importação.";

    public const string ProcessarErro = "Erro interno ao processar escopo contratado.";
    public const string ProcessarErroCodigo = "INTEGRATION_SCOPE_ERROR";
    public const string ListarErro = "Erro ao listar importações.";
    public const string BuscarErro = "Erro ao buscar importação.";
    public const string DiagnosticoErro = "Erro ao gerar diagnóstico.";
    public const string RepararErro = "Erro ao reparar importação.";
    public const string ItensErro = "Erro ao listar itens do escopo contratado.";

    public const int MaxItens = 500;

    public static string LoteExcedido => $"O lote excede o limite de {MaxItens} itens por chamada.";
}

/// <summary>Constantes do fluxo (as do Node).</summary>
public static class Integracao
{
    public const string FlowType = "ESCOPO_CONTRATADO";
    public const string Endpoint = "/api/v1/integracoes/escopo-contratado";

    public const string Processando = "PROCESSANDO";
    public const string Processado = "PROCESSADO";
    public const string ProcessadoComErros = "PROCESSADO_COM_ERROS";
    public const string Erro = "ERRO";
    public const string Ignorado = "IGNORADO_POR_IDEMPOTENCIA";
    public const string Validado = "VALIDADO";

    /// <summary>Situações que bloqueiam o reenvio (só a importação totalmente processada; ERRO e PROCESSADO_COM_ERROS podem ser reenviadas).</summary>
    public static readonly string[] Blocking = [Processado, Ignorado];

    /// <summary>
    /// <c>httpStatusForImportStatus</c> do Node (30/11): o status da resposta do recebimento pela situação final — o mesmo valor vai para a resposta e
    /// para <c>integration_logs.http_status</c> (antes o log gravava 200 mesmo respondendo 201/207/422).
    /// </summary>
    public static int HttpStatusFor(string status) => status switch
    {
        Ignorado => 200,
        Erro => 422,
        ProcessadoComErros => 207,
        _ => 201,
    };
}

/// <summary>
/// <c>resolveIntegracaoPagination</c> do Node (30/11) sobre o <c>x ? Number(x) : undefined</c> da query: valor ausente, não numérico (NaN), infinito,
/// zero, negativo ou acima de 2⁵³−1 = padrão (página 1, 20 por página); fração arredondada para baixo; tamanho com teto de 100. Antes <c>page=x</c>
/// ecoava <c>null</c>, <c>pageSize=x</c> listava tudo e <c>pageSize=-1</c> dava 500.
/// </summary>
public static class IntegracaoPagination
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    private const double MaxSafeInteger = 9007199254740991d;

    public static (long Page, int PageSize, long Offset) Resolve(string? rawPage, string? rawPageSize)
    {
        var page = ValidPositive(rawPage) ?? 1;
        var pageSize = (int)Math.Min(ValidPositive(rawPageSize) ?? DefaultPageSize, MaxPageSize);
        return (page, pageSize, (page - 1) * pageSize);
    }

    private static long? ValidPositive(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null; // o "x ? Number(x) : undefined" do controller
        var number = NodeCompat.JsNumber(raw);
        if (double.IsNaN(number) || double.IsInfinity(number)) return null;
        var floored = Math.Floor(number);
        return floored is >= 1 and <= MaxSafeInteger ? (long)floored : null;
    }
}

/// <summary>
/// <c>result_json</c> da importação (Node de 30/11): <see cref="Build"/> mascara como antes, menos os identificadores (<c>sourceSystem</c>, <c>externalId</c>
/// e o <c>externalItemId</c> de cada item), que já ficam sem máscara nas colunas — antes um id numérico de 10 a 14 dígitos era gravado como telefone/CPF/
/// CNPJ mascarado e o reenvio idempotente respondia o id estragado. <see cref="Restore"/> (o <c>restoreStoredIdentifiers</c>) recupera os identificadores
/// de importações antigas pelas colunas: o id do item só quando um único valor gravado gera aquela máscara.
/// </summary>
public static class IntegracaoStoredResult
{
    /// <summary><c>buildStoredResult</c>: o resultado mascarado com os identificadores originais, nas mesmas posições.</summary>
    public static JsonObject Build(JsonObject result)
    {
        var masked = SensitiveDataMasker.Mask(result) as JsonObject ?? [];
        masked["sourceSystem"] = result["sourceSystem"]?.DeepClone();
        masked["externalId"] = result["externalId"]?.DeepClone();
        if (masked["items"] is JsonArray maskedItems && result["items"] is JsonArray items)
            for (var i = 0; i < maskedItems.Count; i++)
                if (maskedItems[i] is JsonObject item)
                    item["externalItemId"] = i < items.Count && items[i] is JsonObject original ? original["externalItemId"]?.DeepClone() : null;
        return masked;
    }

    /// <summary>Algum item com o id mascarado (contém "*")? Só as importações gravadas antes da correção precisam dos ids das colunas.</summary>
    public static bool NeedsItemIds(JsonObject stored) =>
        stored["items"] is JsonArray items
        && items.Any(item => item is JsonObject o && o["externalItemId"] is JsonValue v && v.TryGetValue<string>(out var id)
                             && id.Contains('*', StringComparison.Ordinal));

    /// <summary><c>restoreStoredIdentifiers</c>: sistema de origem e id do lote das colunas; o id do item só quando a máscara é inequívoca.</summary>
    public static JsonObject Restore(JsonObject stored, string? sourceSystem, string? externalId, IReadOnlyList<string> externalItemIds)
    {
        if (!string.IsNullOrEmpty(sourceSystem)) stored["sourceSystem"] = sourceSystem;
        if (!string.IsNullOrEmpty(externalId) && stored["externalId"] is not null) stored["externalId"] = externalId;
        var rawIds = externalItemIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();
        if (stored["items"] is not JsonArray items || rawIds.Count == 0) return stored;
        foreach (var node in items)
        {
            if (node is not JsonObject item || item["externalItemId"] is not JsonValue value || !value.TryGetValue<string>(out var current)) continue;
            if (rawIds.Contains(current, StringComparer.Ordinal)) continue;
            var candidates = rawIds.Where(id => MaskedIdentifier(id) == current).ToList();
            if (candidates.Count == 1) item["externalItemId"] = candidates[0];
        }
        return stored;
    }

    /// <summary>O valor que o <c>sanitizePayload</c> grava para um identificador do resultado (<c>{ externalItemId: valor }</c>).</summary>
    public static string MaskedIdentifier(string value) =>
        SensitiveDataMasker.Mask(new JsonObject { ["externalItemId"] = value }) is JsonObject masked
        && masked["externalItemId"] is JsonValue v && v.TryGetValue<string>(out var text) ? text : value;
}

/// <summary>
/// Um valor de texto do corpo com a semântica do JavaScript que o Node usa: <see cref="Present"/> (a chave veio), <see cref="Truthy"/> (o
/// <c>if (x)</c> do valor original) e <see cref="Value"/> (o <c>String(x)</c> que o MySQL gravaria; nulo para <c>null</c>/ausente — o
/// <c>x ?? null</c>).
/// </summary>
public readonly record struct JsText(bool Present, bool Truthy, string? Value)
{
    public static JsText Absent => default;

    /// <summary>Texto de mentira para os testes e para montar entradas à mão.</summary>
    public static JsText Of(string? value) => value is null ? new JsText(true, false, null) : new JsText(true, value.Length > 0, value);
}

public sealed record EscopoClienteInput(JsText Cnpj, JsText CodigoTerceiros, JsText RazaoSocial, JsText NomeFantasia, JsText Endereco, JsText Cidade,
    JsText Estado, JsText Cep);

public sealed record EscopoProjetoInput(JsText CodigoProjeto, JsText NomeProjeto, JsText Descricao, JsText Segmento, JsText DataInicio, JsText DataFim);

public sealed record EscopoContratoInput(JsText NumeroContrato, JsText Descricao, JsText Tipo, JsText DataInicio, JsText DataFim, JsText Status);

/// <summary>
/// A loja do item (AJ-API-01, bloco B08): os campos do Cliente (loja) da CLI-01 — <c>codigoTerceiros</c> (obrigatório), <c>razaoSocial</c>, <c>cnpj</c>,
/// <c>nomeFantasia</c>, o endereço em campos (<c>endereco</c>, <c>numero</c>, <c>complemento</c>, <c>bairro</c>, <c>cidade</c>, <c>uf</c>, <c>cep</c>),
/// <c>tipo</c> e o responsável (<c>responsavelNome</c>, <c>responsavelEmail</c>, <c>responsavelTelefone</c>).
/// </summary>
public sealed record EscopoLojaInput(JsText CodigoTerceiros, JsText RazaoSocial, JsText NomeFantasia, JsText Cnpj, JsText Endereco, JsText Numero,
    JsText Complemento, JsText Bairro, JsText Cidade, JsText Uf, JsText Cep, JsText Tipo, JsText ResponsavelNome, JsText ResponsavelEmail,
    JsText ResponsavelTelefone);

/// <summary>Fabricante, tecnologia ou tipo de ativo: <c>{ nome, codigoTerceiros }</c>.</summary>
public sealed record EscopoCadastroInput(JsText Nome, JsText CodigoTerceiros);

public sealed record EscopoModeloInput(JsText Nome, JsText PartNumber, JsText CodigoTerceiros);

/// <summary>
/// Um item do lote (os objetos ausentes são nulos). AJ-API-01: a loja vem em <c>loja</c>; <see cref="FormatoAntigo"/> = o item traz
/// <c>localidade</c> (o formato antigo, recusado).
/// </summary>
public sealed record EscopoItemInput(JsText ExternalItemId, EscopoLojaInput? Loja, EscopoCadastroInput? Fabricante, EscopoCadastroInput? TipoAtivo,
    EscopoCadastroInput? Tecnologia, EscopoModeloInput? Modelo, int? Quantidade, JsText Observacao, bool FormatoAntigo = false);

/// <summary>Corpo do POST /api/v1/integracoes/escopo-contratado já conferido pelo controller (<see cref="Raw"/> = o corpo como veio).</summary>
public sealed record EscopoPayload(string SourceSystem, JsText ExternalId, JsText Description, EscopoClienteInput Cliente, EscopoProjetoInput Projeto,
    EscopoContratoInput? Contrato, IReadOnlyList<EscopoItemInput> Itens, JsonElement Raw);

/// <summary>Cabeçalhos do processamento: correlação da requisição e <c>idempotency-key</c> (vazio = nulo).</summary>
public sealed record ProcessHeaders(string? CorrelationId, string? IdempotencyKey);

/// <summary>
/// Leitura do corpo da integração com a semântica do JavaScript (convenção do ADR-012, "tipos no corpo"): texto, número e booleano viram o
/// <c>String()</c>; objeto ou lista num campo de texto = <see cref="Invalid"/> (a rota responde 400 INVALID_JSON); objeto ausente, nulo ou que
/// não é objeto = sem campos; <c>quantidade</c> = número inteiro (ou texto com um inteiro), outro valor = inválido.
/// </summary>
public sealed class EscopoPayloadReader
{
    public bool Invalid { get; private set; }

    /// <summary>Monta o payload (o controller já conferiu <c>sourceSystem</c>, <c>itens</c>, <c>cliente</c> e <c>projeto</c>).</summary>
    public EscopoPayload Read(JsonElement body)
    {
        var cliente = NodeCompat.Property(body, "cliente");
        var projeto = NodeCompat.Property(body, "projeto");
        var contrato = Obj(NodeCompat.Property(body, "contrato"));
        var itens = NodeCompat.Property(body, "itens")!.Value.EnumerateArray().Select(ReadItem).ToList();
        return new EscopoPayload(
            NodeCompat.Property(body, "sourceSystem")!.Value.GetString()!,
            Text(body, "externalId"), Text(body, "description"),
            new EscopoClienteInput(Text(cliente, "cnpj"), Text(cliente, "codigoTerceiros"), Text(cliente, "razaoSocial"), Text(cliente, "nomeFantasia"),
                Text(cliente, "endereco"), Text(cliente, "cidade"), Text(cliente, "estado"), Text(cliente, "cep")),
            new EscopoProjetoInput(Text(projeto, "codigoProjeto"), Text(projeto, "nomeProjeto"), Text(projeto, "descricao"), Text(projeto, "segmento"),
                Text(projeto, "dataInicio"), Text(projeto, "dataFim")),
            contrato is { } c
                ? new EscopoContratoInput(Text(c, "numeroContrato"), Text(c, "descricao"), Text(c, "tipo"), Text(c, "dataInicio"), Text(c, "dataFim"),
                    Text(c, "status"))
                : null,
            itens, body);
    }

    private EscopoItemInput ReadItem(JsonElement item)
    {
        var loja = Obj(NodeCompat.Property(item, "loja"));
        var formatoAntigo = Obj(NodeCompat.Property(item, "localidade")) is not null;
        var fabricante = Obj(NodeCompat.Property(item, "fabricante"));
        var tipoAtivo = Obj(NodeCompat.Property(item, "tipoAtivo"));
        var tecnologia = Obj(NodeCompat.Property(item, "tecnologia"));
        var modelo = Obj(NodeCompat.Property(item, "modelo"));
        return new EscopoItemInput(
            Text(item, "externalItemId"),
            loja is { } l
                ? new EscopoLojaInput(Text(l, "codigoTerceiros"), Text(l, "razaoSocial"), Text(l, "nomeFantasia"), Text(l, "cnpj"), Text(l, "endereco"),
                    Text(l, "numero"), Text(l, "complemento"), Text(l, "bairro"), Text(l, "cidade"), Text(l, "uf"), Text(l, "cep"), Text(l, "tipo"),
                    Text(l, "responsavelNome"), Text(l, "responsavelEmail"), Text(l, "responsavelTelefone"))
                : null,
            fabricante is { } f ? new EscopoCadastroInput(Text(f, "nome"), Text(f, "codigoTerceiros")) : null,
            tipoAtivo is { } t ? new EscopoCadastroInput(Text(t, "nome"), Text(t, "codigoTerceiros")) : null,
            tecnologia is { } g ? new EscopoCadastroInput(Text(g, "nome"), Text(g, "codigoTerceiros")) : null,
            modelo is { } m ? new EscopoModeloInput(Text(m, "nome"), Text(m, "partNumber"), Text(m, "codigoTerceiros")) : null,
            Quantidade(NodeCompat.Property(item, "quantidade")),
            Text(item, "observacao"),
            formatoAntigo);
    }

    /// <summary>Objeto do corpo: ausente ou <c>null</c> = nulo; outro valor que não é objeto (texto, número, lista) não tem campos.</summary>
    private static JsonElement? Obj(JsonElement? value) => value is null or { ValueKind: JsonValueKind.Null } ? null : value;

    private JsText Text(JsonElement? parent, string name)
    {
        var value = parent is { ValueKind: JsonValueKind.Object } ? NodeCompat.Property(parent, name) : null;
        switch (value)
        {
            case null: return JsText.Absent;
            case { ValueKind: JsonValueKind.Null }: return new JsText(true, false, null);
            case { ValueKind: JsonValueKind.String } text:
                var s = text.GetString()!;
                return new JsText(true, s.Length > 0, s);
            case { ValueKind: JsonValueKind.Number } number:
                var d = number.GetDouble();
                return new JsText(true, d != 0 && !double.IsNaN(d), NodeCompat.NumberToString(d));
            case { ValueKind: JsonValueKind.True }: return new JsText(true, true, "true");
            case { ValueKind: JsonValueKind.False }: return new JsText(true, false, "false");
            default:
                Invalid = true;
                return JsText.Absent;
        }
    }

    private int? Quantidade(JsonElement? value)
    {
        double number;
        switch (value)
        {
            case null or { ValueKind: JsonValueKind.Null }: return null;
            case { ValueKind: JsonValueKind.Number } n: number = n.GetDouble(); break;
            case { ValueKind: JsonValueKind.String } s: number = NodeCompat.JsNumber(s.GetString()); break;
            default:
                Invalid = true;
                return null;
        }
        if (double.IsNaN(number) || Math.Floor(number) != number || number is > int.MaxValue or < int.MinValue)
        {
            Invalid = true;
            return null;
        }
        return (int)number;
    }
}

// ── Consultas ────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Página: <c>{ data, total, page, pageSize }</c>, com a página e o tamanho resolvidos (<see cref="IntegracaoPagination"/>).</summary>
public sealed record IntegracaoPageDto<T>(
    IReadOnlyList<T> Data,
    int Total,
    long Page,
    [property: JsonPropertyName("pageSize")] int PageSize);

/// <summary>Item de GET /importacoes: as colunas do <c>select</c> do <c>listImports</c>, na ordem, e as duas contagens.</summary>
public sealed record ImportListItemDto(int Id, string FlowType, string SourceSystem, string? ExternalId, string? CorrelationId, string Status,
    string? Description, int TotalItems, int ProcessedItems, int FailedItems, int? RequestedBy, DateTime? ReceivedAt, DateTime? ProcessedAt,
    DateTime CreatedAt, int TotalAtivosCriados, int TotalCiclosCriados);

/// <summary>GET /importacoes/:id: as colunas do <c>getImport</c>, na ordem.</summary>
public sealed record ImportDetailDto(int Id, string FlowType, string SourceSystem, string? ExternalId, string? CorrelationId, string? IdempotencyKey,
    string Status, string? Description, int TotalItems, int ProcessedItems, int FailedItems, int? RequestedBy, DateTime? ReceivedAt,
    DateTime? ProcessedAt, DateTime CreatedAt);

/// <summary>A importação no diagnóstico (o <c>select</c> do <c>getDiagnostico</c>).</summary>
public sealed record DiagnosticoImportDto(int Id, string FlowType, string SourceSystem, string? ExternalId, string Status, int TotalItems,
    int ProcessedItems, int FailedItems, DateTime? ReceivedAt, DateTime? ProcessedAt, int? RequestedBy);

/// <summary>Item do diagnóstico, com os nomes das junções e as contagens de ativos e ciclos.</summary>
/// <remarks>AJ-API-01 (bloco B08): a loja (Cliente) no lugar da Localidade — Código de Terceiros e Nome Fantasia.</remarks>
public sealed record DiagnosticoItemDto(int Id, string? ExternalItemId, string Status, string? ErrorMessage, int? ClienteId, int? ProjetoId,
    int? ContratoId, int? ModeloAtivoId, int QuantidadeContratada, int QuantidadeImplantada, int QuantidadePendente,
    string? ClienteNome, string? NomeProjeto, string? LojaCodigoTerceiros, string? LojaNomeFantasia, string? ModeloNome, int AtivosCount, int CiclosCount,
    int CiclosSemCliente);

/// <summary>Indicadores do diagnóstico (camelCase, como o Node).</summary>
public sealed record DiagnosticoKpisDto(
    [property: JsonPropertyName("totalAtivos")] int TotalAtivos,
    [property: JsonPropertyName("totalCiclos")] int TotalCiclos,
    [property: JsonPropertyName("itensSemAtivos")] int ItensSemAtivos,
    [property: JsonPropertyName("itensSemCliente")] int ItensSemCliente,
    [property: JsonPropertyName("ciclosSemFkPopulada")] int CiclosSemFkPopulada);

/// <summary>GET /importacoes/:id/diagnostico: <c>{ importacao, kpis, alertas, itens }</c> (cada alerta com as chaves do seu tipo).</summary>
public sealed record DiagnosticoDto(DiagnosticoImportDto Importacao, DiagnosticoKpisDto Kpis, JsonArray Alertas,
    IReadOnlyList<DiagnosticoItemDto> Itens);

/// <summary>Item de GET /escopo-contratado/itens: as colunas do <c>select</c> do <c>listEscopoItens</c>, na ordem.</summary>
/// <remarks>AJ-API-01 (bloco B08): a loja (Cliente) no lugar da Localidade — Código de Terceiros, Nome Fantasia, cidade e UF.</remarks>
public sealed record EscopoItemListDto(int Id, int IntegrationImportId, string? ExternalItemId, int? ClienteId, int? ProjetoId, int? ContratoId,
    int? ModeloAtivoId, int? FabricanteId, int? TipoAtivoId, int? TecnologiaId, string? PartNumber, string? CodigoTerceirosModelo,
    int QuantidadeContratada, int QuantidadeImplantada, int QuantidadePendente, string Status, string? Observacao, string? ErrorMessage,
    DateTime CreatedAt, string? ClienteNome, string? NomeProjeto, string? CodigoProjeto, string? NumeroContrato, string? LojaCodigoTerceiros,
    string? LojaNomeFantasia, string? Cidade, string? Uf, string? ModeloNome, string? ModeloPartNumber, string? FabricanteNome, string? TipoAtivoNome,
    string? TecnologiaNome, int AtivosCount, int CiclosCount);

/// <summary>POST /importacoes/:id/reparar: <c>{ importId, reparados, accessGranted, erros }</c>.</summary>
public sealed record ReparoResultDto(
    [property: JsonPropertyName("importId")] int ImportId,
    [property: JsonPropertyName("reparados")] int Reparados,
    [property: JsonPropertyName("accessGranted")] int AccessGranted,
    [property: JsonPropertyName("erros")] IReadOnlyList<string> Erros);

/// <summary>
/// Filtros resolvidos de GET /importacoes (BU = a ativa, pelo filtro global). <see cref="AllowedProjectIds"/>: projetos liberados do acesso restrito
/// (nulo = acesso à BU inteira) — só as importações sem item de projeto fora deles (o <c>applyImportProjectScope</c> do Node).
/// <see cref="SomenteDoProjetoId"/>: o Projeto ativo (bloco B09, AJ-API-02) — só as importações com item desse Projeto (e nenhum de outro).
/// </summary>
public sealed record ImportListFilter(string? FlowType, string? SourceSystem, string? ExternalId, string? Status, DateTime? From, DateTime? To,
    long Offset, int Take, IReadOnlyCollection<int>? AllowedProjectIds = null, int? SomenteDoProjetoId = null)
{
    /// <summary>Busca única do cabeçalho (contém): ID externo, sistema de origem, ID de correlação ou descrição.</summary>
    public string? Search { get; init; }
}

/// <summary>
/// Filtros resolvidos de GET /escopo-contratado/itens. <see cref="AllowedProjectIds"/>: item de projeto liberado, ou sem projeto de importação visível
/// (nulo = acesso à BU inteira). <see cref="SomenteDoProjetoId"/>: o Projeto ativo (bloco B09, AJ-API-02) — só os itens desse Projeto.
/// </summary>
public sealed record EscopoItemFilter(int? ImportId, int? ClienteId, int? ProjetoId, int? ContratoId, int? ModeloAtivoId,
    bool FilterImport, bool FilterCliente, bool FilterProjeto, bool FilterContrato, bool FilterModelo, string? Status,
    string? Search, long Offset, int Take, IReadOnlyCollection<int>? AllowedProjectIds = null, int? SomenteDoProjetoId = null);

/// <summary>
/// Consultas e gravações da integração de escopo contratado (o IntegracaoEscopoService do Node acessa as tabelas direto). Os filtros globais de
/// BU (a ativa, já validada) e de exclusão lógica valem salvo onde o método diz o contrário; as buscas devolvem entidades rastreadas.
/// </summary>
public interface IIntegracaoRepository
{
    // ── Importação e log ──
    Task<IntegrationImport?> FindBlockingImportByKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    Task<IntegrationImport?> FindBlockingImportByExternalAsync(string sourceSystem, string externalId, CancellationToken cancellationToken = default);

    Task<IntegrationImport?> FindImportAsync(int importId, CancellationToken cancellationToken = default);

    void AddImport(IntegrationImport import);

    void AddLog(IntegrationLog log);

    // ── Itens do escopo ──
    Task<EscopoContratadoItem?> FindItemAsync(int importId, string externalItemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Item VALIDADO, não excluído, de OUTRA importação do mesmo lote (fluxo ESCOPO_CONTRATADO, importação não excluída da BU ativa): mesmo sistema de
    /// origem + id externo do lote (<paramref name="sourceSystem"/>/<paramref name="externalId"/>, se informados) ou mesma chave de idempotência —
    /// o menor id, rastreado (o <c>findExistingItem</c> do Node de 30/11).
    /// </summary>
    Task<EscopoContratadoItem?> FindPriorBatchItemAsync(int importId, string externalItemId, string? sourceSystem, string? externalId,
        string? idempotencyKey, CancellationToken cancellationToken = default);

    /// <summary>Ids externos dos itens da importação (sem filtro de exclusão nem de BU, como o <c>restoreReplayIdentifiers</c> do Node).</summary>
    Task<IReadOnlyList<string>> ListImportExternalItemIdsAsync(int importId, CancellationToken cancellationToken = default);

    /// <summary>A importação tem item (não excluído, da BU ativa) de projeto fora de <paramref name="allowedProjectIds"/>? (o <c>assertImportVisible</c>)</summary>
    Task<bool> ImportHasItemOutsideProjectsAsync(int importId, IReadOnlyCollection<int> allowedProjectIds, CancellationToken cancellationToken = default);

    void AddItem(EscopoContratadoItem item);

    Task<IReadOnlyList<EscopoContratadoItem>> ListImportItemsAsync(int importId, CancellationToken cancellationToken = default);

    // ── Cadastros (busca na BU ativa, não excluídos) ──
    /// <summary>
    /// A loja (Cliente da BU ativa, em qualquer situação) com algum dos códigos informados (as formas do Código de Terceiros completado — AJ-API-01),
    /// o menor id; ou nulo.
    /// </summary>
    Task<Cliente?> FindLojaPorCodigoAsync(IReadOnlyCollection<string> codigos, CancellationToken cancellationToken = default);

    /// <summary>Endereços em campos dos clientes da BU com este CNPJ (a unicidade de CNPJ e endereço da CLI-01).</summary>
    Task<IReadOnlyList<Clientes.ClienteEnderecoRow>> ListEnderecosDoCnpjAsync(string cnpj, CancellationToken cancellationToken = default);

    Task<Projeto?> FindProjetoByCodigoAsync(string codigoProjeto, CancellationToken cancellationToken = default);

    /// <summary>Já existe projeto não excluído com este nome na BU, sem diferenciar maiúsculas (PRJ-01)?</summary>
    Task<bool> ProjetoNomeExistsAsync(string nomeProjeto, CancellationToken cancellationToken = default);

    /// <summary>Código e situação do projeto da BU (não excluído), para a verificação "Projeto aceita inclusão" (PRJ-03); nulo se não existir.</summary>
    Task<(string Codigo, string Status)?> FindProjetoSituacaoAsync(int projetoId, CancellationToken cancellationToken = default);

    Task<Contrato?> FindContratoAsync(string numeroContrato, int projetoId, CancellationToken cancellationToken = default);

    /// <summary>Bloco B11 (ABI-13): o Contrato (ou Aditivo) da BU ativa pelo id, para o reparo levar o ciclo ao Contrato de origem.</summary>
    Task<Contrato?> FindContratoPorIdAsync(int contratoId, CancellationToken cancellationToken = default);

    Task<T?> FindCadastroByCodigoTerceirosAsync<T>(string codigoTerceiros, CancellationToken cancellationToken = default) where T : class, ICadastroSimples;

    Task<T?> FindCadastroByNomeAsync<T>(string nome, CancellationToken cancellationToken = default) where T : class, ICadastroSimples;

    Task<ModeloAtivo?> FindModeloByPartNumberAsync(int fabricanteId, string partNumber, CancellationToken cancellationToken = default);

    Task<ModeloAtivo?> FindModeloByCodigoTerceirosAsync(string codigoTerceiros, CancellationToken cancellationToken = default);

    Task<ModeloAtivo?> FindModeloByNomeAsync(int fabricanteId, int tipoAtivoId, string nome, CancellationToken cancellationToken = default);

    /// <summary>Modelo pelo id na BU ativa, não excluído (o reparo do Node de 30/11; antes, qualquer BU e até excluído).</summary>
    Task<ModeloAtivo?> FindModeloAsync(int modeloId, CancellationToken cancellationToken = default);

    void Add<T>(T entity) where T : class;

    /// <summary>Tira do rastreamento uma entidade acrescentada que não pôde ser gravada (o evento de domínio é de melhor esforço).</summary>
    void Detach(object entity);

    // ── Ativos e ciclos materializados ──
    /// <summary>Ativos não excluídos do item, por id (rastreados).</summary>
    Task<IReadOnlyList<Ativo>> ListItemAtivosAsync(int escopoItemId, CancellationToken cancellationToken = default);

    Task<int> CountItemAtivosAsync(int escopoItemId, CancellationToken cancellationToken = default);

    /// <summary>Ciclo PENDENTE criado pela integração para o ativo (não excluído), rastreado.</summary>
    Task<BaseInstaladaCiclo?> FindPendingIntegrationCicloAsync(int ativoId, CancellationToken cancellationToken = default);

    // ── Acesso por projeto do solicitante ──
    /// <summary>Projetos das entradas PROJECT_RESTRICTED ativas e não excluídas do usuário na BU (0 para a entrada sem projeto), por projeto.</summary>
    Task<IReadOnlyList<int>> ListRestrictedProjectIdsAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);

    Task<bool> RestrictedAccessExistsAsync(int userId, int businessUnitId, int projetoId, CancellationToken cancellationToken = default);

    void AddProjectAccess(UserProjectAccess access);

    /// <summary>Descarta as alterações pendentes (o item seguinte não grava o que a transação do item com falha desfez).</summary>
    void DiscardChanges();

    // ── Consultas ──
    Task<(int Total, IReadOnlyList<ImportListItemDto> Data)> ListImportsAsync(ImportListFilter filter, CancellationToken cancellationToken = default);

    Task<ImportDetailDto?> GetImportAsync(int importId, CancellationToken cancellationToken = default);

    Task<DiagnosticoImportDto?> GetDiagnosticoImportAsync(int importId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DiagnosticoItemDto>> ListDiagnosticoItensAsync(int importId, CancellationToken cancellationToken = default);

    Task<(int Total, IReadOnlyList<EscopoItemListDto> Data)> ListEscopoItensAsync(EscopoItemFilter filter, CancellationToken cancellationToken = default);
}
