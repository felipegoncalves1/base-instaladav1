using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.SolicitacoesOe;

/// <summary>Um item (Ativo e ciclo) da solicitação recebida.</summary>
public sealed record SolicitacaoOeItemEntrada(int Ordem, string IdCicloOe, int? CicloId, string NumeroSerie, int? AtivoId, string? Papel);

/// <summary>
/// A Solicitação de Conciliação recebida, com a estrutura conferida (ABI-01), os JSONs como chegaram e os dados que a fila usa, tirados dos dados
/// propostos e, na falta, dos dados cadastrais.
/// </summary>
public sealed record SolicitacaoOeEntrada(
    string NumeroSolicitacao,
    int Versao,
    string TipoOperacao,
    string CodigoTenant,
    string ResponsavelNome,
    string ResponsavelLogin,
    DateTime AbertaEm,
    DateTime VersaoRegistradaEm,
    string? Justificativa,
    IReadOnlyList<string> DependeDe,
    string? SolicitacaoRelacionada,
    IReadOnlyList<SolicitacaoOeItemEntrada> Itens,
    JsonObject DadosPropostos,
    JsonObject? ValoresAnteriores,
    JsonArray? Documentos,
    JsonObject Cadastros)
{
    /// <summary>O item principal: o ciclo de origem nas operações de dois ciclos (papel Origem/Substituído); senão o primeiro.</summary>
    public SolicitacaoOeItemEntrada ItemPrincipal => Itens.FirstOrDefault(i => SolicitacaoOeItemPapel.EhOrigem(i.Papel)) ?? Itens[0];

    /// <summary>Código do Projeto: o dos dados propostos; senão o dos dados cadastrais.</summary>
    public string? ProjetoCodigo => Maiusculas(SolicitacaoOeLeitor.Texto(DadosPropostos["codigoProjeto"]) ?? Cadastro("projeto", "codigo"));

    public string? NumeroContrato => SolicitacaoOeLeitor.Texto(DadosPropostos["numeroContrato"]) ?? Cadastro("contrato", "numero");

    /// <summary>Código de Terceiros da loja (o de destino na Troca de Endereço), completado no formato <c>CCCCCC/LL</c> quando reconhecido.</summary>
    public string? LojaCodigoTerceiros
    {
        get
        {
            var codigo = SolicitacaoOeLeitor.Texto(DadosPropostos["codigoTerceiros"]) ?? SolicitacaoOeLeitor.Texto(DadosPropostos["codigoTerceirosDestino"])
                         ?? Cadastro("loja", "codigoTerceiros");
            return codigo is null ? null : Cliente.CompletarCodigoTerceiros(codigo) ?? codigo;
        }
    }

    public string? LojaNome => Cadastro("loja", "nomeFantasia") ?? Cadastro("loja", "nome");

    public string? ModeloPartNumber => SolicitacaoOeLeitor.Texto(DadosPropostos["partNumber"]) ?? SolicitacaoOeLeitor.Texto(DadosPropostos["partNumberNovo"])
                                       ?? Cadastro("modelo", "partNumber");

    /// <summary>O Ativo que a confirmação pode criar: o da Inclusão de ciclo e a máquina nova da Troca técnica (número de série normalizado).</summary>
    public string? NumeroSerieProposto => TipoOperacao switch
    {
        SolicitacaoOeTipo.InclusaoCiclo => Ativo.NormalizarNumeroSerie(SolicitacaoOeLeitor.Texto(DadosPropostos["numeroSerie"])),
        SolicitacaoOeTipo.TrocaTecnica => Ativo.NormalizarNumeroSerie(SolicitacaoOeLeitor.Texto(DadosPropostos["numeroSerieNovo"])),
        _ => null,
    };

    private string? Cadastro(string grupo, string campo) => Cadastros[grupo] is JsonObject obj ? SolicitacaoOeLeitor.Texto(obj[campo]) : null;

    private static string? Maiusculas(string? valor) => valor?.ToUpperInvariant();
}

/// <summary>Resultado da leitura do corpo: a entrada (estrutura válida) ou a lista dos erros, com o que deu para identificar (para o registro).</summary>
public sealed record SolicitacaoOeLeitura(SolicitacaoOeEntrada? Entrada, IReadOnlyList<ErrorDetail> Erros, string? Numero, int? Versao, string? Tipo,
    string? CodigoTenant);

/// <summary>
/// Leitura e conferência da estrutura da Solicitação de Conciliação (ABI-01, "Validação do recebimento"): cabeçalho completo, tipo conhecido,
/// campos obrigatórios do tipo e documentos legíveis. A empresa do Tenant é conferida depois (no recebimento); a validade operacional é da análise
/// (ABI-03). Todos os erros voltam de uma vez, cada um com o campo (o caminho no corpo, ex.: <c>dadosPropostos.dataDevolucao</c>).
/// <para>
/// Contrato do corpo (camelCase, proposto para a especificação do middleware): <c>numeroSolicitacao</c>, <c>versao</c>, <c>tipoOperacao</c>,
/// <c>codigoTenant</c>, <c>responsavelOe { nome, login }</c>, <c>abertaEm</c>, <c>versaoRegistradaEm</c>, <c>justificativa</c>, <c>dependeDe</c> (lista de
/// Nºs), <c>solicitacaoRelacionada</c>, <c>itens [{ idCicloOe, cicloId, numeroSerie, ativoId, papel }]</c>, <c>dadosPropostos</c> (campos do tipo),
/// <c>valoresAnterioresOe</c> (opcional: o valor anterior no OE de cada campo proposto), <c>documentos [{ tipo, nomeArquivo, conteudo }]</c> (XML da NF
/// de envio ou de devolução, como texto) e <c>cadastros</c> (Projeto, Contrato, loja e Modelo citados).
/// </para>
/// </summary>
public static partial class SolicitacaoOeLeitor
{
    public const int MaxItens = 50;
    public const int MaxDependencias = 50;

    public const string DocumentoNfEnvio = "NF_ENVIO_XML";
    public const string DocumentoNfDevolucao = "NF_DEVOLUCAO_XML";
    private static readonly string[] TiposDocumento = [DocumentoNfEnvio, DocumentoNfDevolucao];

    private static readonly string[] StatusInclusao = [.. CicloStatus.Cadastro];
    private static readonly string[] StatusDevolucao = [CicloStatus.EmProcessoDevolucao, CicloStatus.Devolvido];
    private static readonly string[] StatusComMotivo = [CicloStatus.EmProcessoDevolucao, CicloStatus.Devolvido, CicloStatus.Encerrado, CicloStatus.Cancelado];
    private static readonly string[] StatusDestinoTroca = [CicloStatus.Pendente, CicloStatus.Ativo];
    private static readonly string[] CamposCorrecao =
        ["numeroSerie", "dataEnvio", "nfEnvio", "dataImplantacao", "dataSolicitacaoDevolucao", "dataDevolucao", "nfDevolucao"];
    private static readonly string[] CamposMudancaVinculo = ["codigoTerceiros", "codigoProjeto", "numeroContrato"];

    public static SolicitacaoOeLeitura Ler(string corpo, TimeZoneInfo? fuso = null)
    {
        JsonObject? raiz;
        try
        {
            raiz = JsonNode.Parse(corpo, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = false }) as JsonObject;
            if (raiz is not null) Materializar(raiz); // chave repetida = corpo inválido (aqui, e não no meio da conferência)
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            raiz = null;
        }
        if (raiz is null)
            return new SolicitacaoOeLeitura(null, [ErrorDetail.Field("corpo", "O corpo da solicitação precisa ser um objeto JSON válido.")], null, null, null, null);

        var erros = new List<ErrorDetail>();
        void Erro(string campo, string mensagem) => erros.Add(ErrorDetail.Field(campo, mensagem));

        // Cabeçalho
        var numero = TextoObrigatorio(raiz, "numeroSolicitacao", "Nº da solicitação", 60, Erro);
        int? versao = Inteiro(raiz["versao"]);
        if (raiz["versao"] is null) Erro("versao", "Versão é obrigatória.");
        else if (versao is not >= 1) Erro("versao", "Versão precisa ser um número inteiro a partir de 1.");
        var tipo = Texto(raiz["tipoOperacao"]);
        if (tipo is null) Erro("tipoOperacao", "Tipo da operação é obrigatório.");
        else if (!SolicitacaoOeTipo.IsValid(tipo)) Erro("tipoOperacao", $"Tipo da operação desconhecido: {tipo}.");
        var tenant = TextoObrigatorio(raiz, "codigoTenant", "Código do Tenant", 10, Erro)?.ToUpperInvariant();

        string? responsavelNome = null, responsavelLogin = null;
        if (raiz["responsavelOe"] is JsonObject responsavel)
        {
            responsavelNome = TextoObrigatorio(responsavel, "nome", "Nome do responsável no OE", 200, (c, m) => Erro($"responsavelOe.{c}", m));
            responsavelLogin = TextoObrigatorio(responsavel, "login", "Login do responsável no OE", 120, (c, m) => Erro($"responsavelOe.{c}", m));
        }
        else Erro("responsavelOe", "Responsável no OE é obrigatório (nome e login).");

        var abertaEm = DataHoraObrigatoria(raiz, "abertaEm", "Aberta em", fuso, Erro);
        var registradaEm = DataHoraObrigatoria(raiz, "versaoRegistradaEm", "Versão registrada em", fuso, Erro);
        var justificativa = Texto(raiz["justificativa"]);
        if (justificativa is { Length: > 2000 }) Erro("justificativa", "Justificativa do OE permite no máximo 2000 caracteres.");

        var dependeDe = new List<string>();
        if (raiz["dependeDe"] is { } dep)
        {
            if (dep is not JsonArray lista) Erro("dependeDe", "Depende de precisa ser uma lista de Nºs de solicitação.");
            else if (lista.Count > MaxDependencias) Erro("dependeDe", $"Depende de permite no máximo {MaxDependencias} solicitações.");
            else
            {
                for (var i = 0; i < lista.Count; i++)
                {
                    var n = Texto(lista[i]);
                    if (n is null || n.Length > 60) Erro($"dependeDe[{i}]", "Nº da solicitação de que esta depende inválido.");
                    else if (!dependeDe.Contains(n, StringComparer.Ordinal) && n != numero) dependeDe.Add(n);
                }
            }
        }

        var relacionada = Texto(raiz["solicitacaoRelacionada"]);
        if (relacionada is { Length: > 60 }) Erro("solicitacaoRelacionada", "Solicitação relacionada permite no máximo 60 caracteres.");

        // Itens
        var itens = new List<SolicitacaoOeItemEntrada>();
        if (raiz["itens"] is not JsonArray itensJson || itensJson.Count == 0) Erro("itens", "Itens são obrigatórios (Ativos e ciclos envolvidos).");
        else if (itensJson.Count > MaxItens) Erro("itens", $"Itens permite no máximo {MaxItens} registros.");
        else
        {
            for (var i = 0; i < itensJson.Count; i++)
            {
                var campo = $"itens[{i}]";
                if (itensJson[i] is not JsonObject item) { Erro(campo, "Item inválido."); continue; }
                var idOe = TextoObrigatorio(item, "idCicloOe", "ID do Ciclo no OE", 60, (c, m) => Erro($"{campo}.{c}", m));
                var serieTexto = TextoObrigatorio(item, "numeroSerie", "Número de série", 120, (c, m) => Erro($"{campo}.{c}", m));
                int? cicloId = null, ativoId = null;
                if (item["cicloId"] is { } c1 && c1.GetValueKind() != JsonValueKind.Null)
                {
                    cicloId = Inteiro(c1);
                    if (cicloId is not > 0) Erro($"{campo}.cicloId", "Identificador do ciclo na aplicação inválido.");
                }
                if (item["ativoId"] is { } a1 && a1.GetValueKind() != JsonValueKind.Null)
                {
                    ativoId = Inteiro(a1);
                    if (ativoId is not > 0) Erro($"{campo}.ativoId", "Identificador do Ativo na aplicação inválido.");
                }
                var papel = Texto(item["papel"])?.ToUpperInvariant();
                if (papel is not null && !SolicitacaoOeItemPapel.Todos.Contains(papel)) Erro($"{campo}.papel", $"Papel do item desconhecido: {papel}.");
                if (idOe is not null && serieTexto is not null)
                    itens.Add(new SolicitacaoOeItemEntrada(i + 1, idOe, cicloId, Ativo.NormalizarNumeroSerie(serieTexto) ?? serieTexto, ativoId, papel));
            }
        }

        // Dados propostos, valores anteriores, documentos e dados cadastrais
        var dados = raiz["dadosPropostos"] as JsonObject;
        if (dados is null) Erro("dadosPropostos", "Dados propostos são obrigatórios.");
        JsonObject? anteriores = null;
        if (raiz["valoresAnterioresOe"] is { } ant && ant.GetValueKind() != JsonValueKind.Null)
        {
            anteriores = ant as JsonObject;
            if (anteriores is null) Erro("valoresAnterioresOe", "Valores anteriores no OE precisam ser um objeto (campo e valor).");
        }
        var cadastros = raiz["cadastros"] as JsonObject;
        if (cadastros is null) Erro("cadastros", "Dados cadastrais (cadastros) são obrigatórios.");

        JsonArray? documentos = null;
        var tiposDeDocumento = new HashSet<string>(StringComparer.Ordinal);
        if (raiz["documentos"] is { } docs && docs.GetValueKind() != JsonValueKind.Null)
        {
            documentos = docs as JsonArray;
            if (documentos is null) Erro("documentos", "Documentos precisam ser uma lista.");
            else
            {
                for (var i = 0; i < documentos.Count; i++)
                {
                    var campo = $"documentos[{i}]";
                    if (documentos[i] is not JsonObject doc) { Erro(campo, "Documento inválido."); continue; }
                    var tipoDoc = Texto(doc["tipo"])?.ToUpperInvariant();
                    if (tipoDoc is null || !TiposDocumento.Contains(tipoDoc))
                    {
                        Erro($"{campo}.tipo", $"Tipo do documento inválido. Use: {string.Join(", ", TiposDocumento)}.");
                        continue;
                    }
                    var conteudo = doc["conteudo"] is JsonValue v && v.TryGetValue<string>(out var texto) ? texto : null;
                    if (string.IsNullOrWhiteSpace(conteudo)) Erro($"{campo}.conteudo", "O conteúdo (XML) do documento é obrigatório.");
                    else if (!XmlLegivel(conteudo)) Erro($"{campo}.conteudo", "O XML do documento não é legível.");
                    else tiposDeDocumento.Add(tipoDoc);
                }
            }
        }

        if (dados is not null && tipo is not null && SolicitacaoOeTipo.IsValid(tipo))
            ConferirTipo(tipo, dados, justificativa, relacionada, tiposDeDocumento, Erro);

        if (erros.Count > 0 || numero is null || versao is null || tipo is null || tenant is null || responsavelNome is null || responsavelLogin is null
            || abertaEm is null || registradaEm is null || dados is null || cadastros is null)
            return new SolicitacaoOeLeitura(null, erros, numero, versao, tipo, tenant);

        var entrada = new SolicitacaoOeEntrada(numero, versao.Value, tipo, tenant, responsavelNome, responsavelLogin, abertaEm.Value, registradaEm.Value,
            justificativa, dependeDe, relacionada, itens, dados, anteriores, documentos, cadastros);
        return new SolicitacaoOeLeitura(entrada, [], numero, versao, tipo, tenant);
    }

    /// <summary>Os campos obrigatórios de cada tipo (ABI-01, "Tipos da operação e dados propostos").</summary>
    private static void ConferirTipo(string tipo, JsonObject dados, string? justificativa, string? relacionada, IReadOnlySet<string> documentos,
        Action<string, string> erro)
    {
        void Obrigatorio(string campo, string rotulo)
        {
            if (!Presente(dados[campo])) erro($"dadosPropostos.{campo}", $"{rotulo} é obrigatório para {SolicitacaoOeTipo.Label(tipo)}.");
        }
        void ObrigatoriaData(string campo, string rotulo)
        {
            if (!Presente(dados[campo])) erro($"dadosPropostos.{campo}", $"{rotulo} é obrigatória para {SolicitacaoOeTipo.Label(tipo)}.");
            else if (Data(dados[campo]) is null) erro($"dadosPropostos.{campo}", $"{rotulo}: data inválida (use AAAA-MM-DD).");
        }
        void DataOpcional(string campo, string rotulo)
        {
            if (Presente(dados[campo]) && Data(dados[campo]) is null) erro($"dadosPropostos.{campo}", $"{rotulo}: data inválida (use AAAA-MM-DD).");
        }
        string? StatusDe(string campo, string rotulo, IReadOnlyCollection<string> permitidos)
        {
            var valor = Texto(dados[campo])?.ToUpperInvariant();
            if (valor is null) erro($"dadosPropostos.{campo}", $"{rotulo} é obrigatório para {SolicitacaoOeTipo.Label(tipo)}.");
            else if (!permitidos.Contains(valor)) erro($"dadosPropostos.{campo}", $"{rotulo} inválido para {SolicitacaoOeTipo.Label(tipo)}: {valor}.");
            else return valor;
            return null;
        }
        void Nf(string campo, string rotulo, bool obrigatoria)
        {
            if (dados[campo] is not JsonObject nf)
            {
                if (obrigatoria || Presente(dados[campo])) erro($"dadosPropostos.{campo}", $"{rotulo} é obrigatória (número, série, data de emissão e chave de acesso).");
                return;
            }
            foreach (var (parte, nome) in new[] { ("numero", "número"), ("serie", "série"), ("dataEmissao", "data de emissão"), ("chaveAcesso", "chave de acesso") })
                if (!Presente(nf[parte])) erro($"dadosPropostos.{campo}.{parte}", $"{rotulo}: {nome} é obrigatório.");
            if (Presente(nf["dataEmissao"]) && Data(nf["dataEmissao"]) is null) erro($"dadosPropostos.{campo}.dataEmissao", $"{rotulo}: data de emissão inválida.");
        }
        void XmlDevolucao()
        {
            if (!documentos.Contains(DocumentoNfDevolucao))
                erro("documentos", "O XML da NF de devolução (documento NF_DEVOLUCAO_XML) é obrigatório.");
        }

        switch (tipo)
        {
            case SolicitacaoOeTipo.InclusaoCiclo:
            {
                Obrigatorio("numeroSerie", "Número de série do Ativo");
                Obrigatorio("partNumber", "Part Number do Modelo");
                Obrigatorio("codigoProjeto", "Código do Projeto");
                var status = StatusDe("status", "Status inicial", StatusInclusao);
                if (status == CicloStatus.Ativo)
                {
                    Obrigatorio("numeroContrato", "Número do Contrato");
                    Obrigatorio("codigoTerceiros", "Código de Terceiros da loja");
                    ObrigatoriaData("dataImplantacao", "Data de Implantação");
                }
                else DataOpcional("dataImplantacao", "Data de Implantação");
                DataOpcional("dataEnvio", "Data de Envio");
                Nf("nfEnvio", "NF de Envio", obrigatoria: false);
                break;
            }
            case SolicitacaoOeTipo.MudancaStatus:
            {
                var status = StatusDe("statusNovo", "Status novo", CicloStatus.Todos);
                ObrigatoriaData("dataEfetiva", "Data efetiva");
                if (status == CicloStatus.Ativo) ObrigatoriaData("dataImplantacao", "Data de Implantação");
                if (status is not null && StatusComMotivo.Contains(status)) Obrigatorio("motivo", "Motivo");
                break;
            }
            case SolicitacaoOeTipo.Devolucao:
            {
                var status = StatusDe("statusNovo", "Status novo", StatusDevolucao);
                Obrigatorio("motivoDevolucao", "Motivo da devolução");
                if (status == CicloStatus.EmProcessoDevolucao) ObrigatoriaData("dataSolicitacaoDevolucao", "Data da Solicitação de Devolução");
                if (status == CicloStatus.Devolvido)
                {
                    ObrigatoriaData("dataDevolucao", "Data de Devolução");
                    Nf("nfDevolucao", "NF de devolução", obrigatoria: true);
                    XmlDevolucao();
                }
                break;
            }
            case SolicitacaoOeTipo.Encerramento:
                ObrigatoriaData("dataEncerramento", "Data do encerramento");
                Obrigatorio("motivo", "Motivo");
                break;
            case SolicitacaoOeTipo.Cancelamento:
                ObrigatoriaData("dataCancelamento", "Data do cancelamento");
                Obrigatorio("motivo", "Motivo");
                break;
            case SolicitacaoOeTipo.TrocaTecnica:
            {
                Obrigatorio("numeroSerieNovo", "Número de série da máquina nova");
                Obrigatorio("partNumberNovo", "Part Number da máquina nova");
                var status = StatusDe("statusCicloNovo", "Status do ciclo novo", StatusInclusao);
                if (status == CicloStatus.Ativo) ObrigatoriaData("dataImplantacao", "Data de Implantação");
                else DataOpcional("dataImplantacao", "Data de Implantação");
                Obrigatorio("codigoTerceiros", "Código de Terceiros da loja");
                Obrigatorio("codigoProjeto", "Código do Projeto");
                Obrigatorio("numeroContrato", "Número do Contrato");
                ObrigatoriaData("dataDevolucaoSubstituida", "Data da devolução da substituída");
                Obrigatorio("motivoDevolucaoSubstituida", "Motivo da devolução da substituída");
                DataOpcional("dataRetiradaCobranca", "Data da Retirada");
                break;
            }
            case SolicitacaoOeTipo.RetiradaCobranca:
                ObrigatoriaData("dataRetirada", "Data da Retirada");
                if (string.IsNullOrWhiteSpace(justificativa)) erro("justificativa", "Justificativa é obrigatória para Retirada da cobrança.");
                break;
            case SolicitacaoOeTipo.CorrecaoDados:
                if (!CamposCorrecao.Any(c => Presente(dados[c])))
                    erro("dadosPropostos", "Correção de dados precisa de pelo menos um destes campos: " + string.Join(", ", CamposCorrecao) + ".");
                foreach (var campo in new[] { "dataEnvio", "dataImplantacao", "dataSolicitacaoDevolucao", "dataDevolucao" }) DataOpcional(campo, campo);
                Nf("nfEnvio", "NF de Envio", obrigatoria: false);
                if (Presente(dados["nfDevolucao"]))
                {
                    Nf("nfDevolucao", "NF de devolução", obrigatoria: true);
                    XmlDevolucao();
                }
                break;
            case SolicitacaoOeTipo.MudancaVinculo:
                if (!CamposMudancaVinculo.Any(c => Presente(dados[c])))
                    erro("dadosPropostos", "Mudança de vínculo precisa da loja, do Projeto ou do Contrato novos (codigoTerceiros, codigoProjeto ou numeroContrato).");
                ObrigatoriaData("dataEfetiva", "Data efetiva");
                break;
            case SolicitacaoOeTipo.TrocaEndereco:
            {
                Obrigatorio("codigoTerceirosDestino", "Código de Terceiros da loja de destino");
                ObrigatoriaData("dataSaidaLocalidadeOrigem", "Data de Saída da Localidade de Origem");
                Obrigatorio("idCicloOeDestino", "ID do Ciclo no OE do destino");
                var status = StatusDe("statusDestino", "Status do ciclo de destino", StatusDestinoTroca);
                if (status == CicloStatus.Ativo) ObrigatoriaData("dataImplantacao", "Data de Implantação");
                break;
            }
            case SolicitacaoOeTipo.DesistenciaTrocaEndereco:
                if (relacionada is null) erro("solicitacaoRelacionada", "Solicitação relacionada é obrigatória na Desistência da Troca de Endereço.");
                if (string.IsNullOrWhiteSpace(justificativa)) erro("justificativa", "Justificativa é obrigatória na Desistência da Troca de Endereço.");
                break;
        }
    }

    // ── Leitura dos valores ─────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Texto aparado (texto ou número, como veio); vazio, nulo ou outro tipo = nulo.</summary>
    public static string? Texto(JsonNode? valor)
    {
        if (valor is not JsonValue v) return null;
        string? texto = v.GetValueKind() switch
        {
            JsonValueKind.String => v.GetValue<string>(),
            JsonValueKind.Number => v.ToJsonString(),
            _ => null,
        };
        texto = texto?.Trim();
        return string.IsNullOrEmpty(texto) ? null : texto;
    }

    /// <summary>Inteiro (número inteiro, ou texto só com dígitos).</summary>
    public static int? Inteiro(JsonNode? valor)
    {
        if (valor is not JsonValue v) return null;
        if (v.GetValueKind() == JsonValueKind.Number)
            return v.TryGetValue<int>(out var n) ? n : v.TryGetValue<decimal>(out var d) && d == decimal.Truncate(d) && d is >= int.MinValue and <= int.MaxValue ? (int)d : null;
        return v.GetValueKind() == JsonValueKind.String && int.TryParse(v.GetValue<string>().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var t) ? t : null;
    }

    /// <summary>Data (AAAA-MM-DD, ou data e hora ISO — vale o dia); inválida = nula.</summary>
    public static DateTime? Data(JsonNode? valor)
    {
        var texto = Texto(valor);
        if (texto is null) return null;
        if (DateTime.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia)) return dia;
        return DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instante) ? instante.Date : null;
    }

    /// <summary>
    /// Data e hora do OE no horário de parede de São Paulo (o das colunas), sem fração de segundo: com fuso (<c>Z</c> ou <c>±hh:mm</c>), convertida; sem
    /// fuso, lida como horário de São Paulo.
    /// </summary>
    public static DateTime? DataHora(JsonNode? valor, TimeZoneInfo? fuso = null)
    {
        var texto = Texto(valor);
        if (texto is null) return null;
        DateTime local;
        if (ComFuso().IsMatch(texto))
        {
            if (!DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instante)) return null;
            local = SaoPauloTime.ToWallClock(instante, fuso);
        }
        else if (DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var semFuso))
            local = DateTime.SpecifyKind(semFuso, DateTimeKind.Unspecified);
        else return null;
        return new DateTime(local.Ticks - local.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
    }

    /// <summary>Percorre o corpo inteiro (os objetos do <see cref="JsonNode"/> são lidos sob demanda e recusam a chave repetida na leitura).</summary>
    private static void Materializar(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (_, filho) in obj) if (filho is not null) Materializar(filho);
                break;
            case JsonArray lista:
                foreach (var filho in lista) if (filho is not null) Materializar(filho);
                break;
        }
    }

    private static bool Presente(JsonNode? valor) => valor switch
    {
        null => false,
        JsonObject obj => obj.Count > 0,
        JsonArray lista => lista.Count > 0,
        JsonValue v when v.GetValueKind() == JsonValueKind.Null => false,
        JsonValue v when v.GetValueKind() == JsonValueKind.String => !string.IsNullOrWhiteSpace(v.GetValue<string>()),
        _ => true,
    };

    private static string? TextoObrigatorio(JsonObject obj, string campo, string rotulo, int maximo, Action<string, string> erro)
    {
        var texto = Texto(obj[campo]);
        if (texto is null)
        {
            erro(campo, $"{rotulo} é obrigatório.");
            return null;
        }
        if (texto.Length > maximo)
        {
            erro(campo, $"{rotulo} permite no máximo {maximo} caracteres.");
            return null;
        }
        return texto;
    }

    private static DateTime? DataHoraObrigatoria(JsonObject obj, string campo, string rotulo, TimeZoneInfo? fuso, Action<string, string> erro)
    {
        if (Texto(obj[campo]) is null)
        {
            erro(campo, $"{rotulo} é obrigatório (data e hora no OE).");
            return null;
        }
        var valor = DataHora(obj[campo], fuso);
        if (valor is null) erro(campo, $"{rotulo}: data e hora inválida (use ISO 8601, ex.: 2026-11-20T10:00:00-03:00).");
        return valor;
    }

    /// <summary>XML legível, sem DTD (nenhuma entidade externa é resolvida).</summary>
    private static bool XmlLegivel(string conteudo)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new StringReader(conteudo), settings);
            while (reader.Read()) { }
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"(Z|[+-]\d{2}:?\d{2})$", RegexOptions.IgnoreCase)]
    private static partial Regex ComFuso();
}
