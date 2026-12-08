using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.VinculosClientes;

/// <summary>Mensagens do Vínculo de Cliente (bloco B07 — CLI-04, CLI-05; texto das histórias; as sem texto definido, no mesmo estilo).</summary>
public static class VinculoClienteMessages
{
    public const string NotFound = "Vínculo de Cliente não encontrado.";

    // Campos
    public const string CampoObrigatorio = "O campo {0} é obrigatório.";
    public const string CampoMaximo = "O campo {0} permite no máximo {1} caracteres.";
    public const string DataInvalida = "Informe uma data válida no campo {0}.";
    public const string FinalAntesDaInicial = "A Vigência Final deve ser igual ou posterior à Vigência Inicial.";
    public const string ClienteNaoEncontrado = "Cliente não encontrado na empresa ativa.";
    public const string ProjetoNaoEncontrado = "Projeto não encontrado na empresa ativa.";
    public const string ContratoNaoEncontrado = "Contrato não encontrado na empresa ativa.";
    public const string ClienteInativo = "O Cliente {0} está Inativo e não aceita Vínculo de Cliente novo.";
    public const string ContratoNaoAtivo = "O Contrato {0} está {1} e não aceita Vínculo de Cliente novo.";
    public const string ContratoDeOutroProjeto = "O Contrato {0} não pertence ao Projeto {1}.";

    /// <summary>CLI-04: o Contrato de origem do Aditivo ainda não existe no cadastro (ABI-13); a mensagem sai sem o número dele.</summary>
    public const string AditivoNaoRecebeVinculo = "Aditivo não recebe vínculo: informe o Contrato de origem.";

    /// <summary>Bloco B11 (ABI-13): com o Contrato pai cadastrado, a mensagem da CLI-04 traz o número do Contrato de origem.</summary>
    public static string AditivoNaoRecebeVinculoDe(string? numeroContratoPai) =>
        string.IsNullOrWhiteSpace(numeroContratoPai) ? AditivoNaoRecebeVinculo : $"Aditivo não recebe vínculo: informe o Contrato de origem {numeroContratoPai}.";

    public const string Duplicado = "Já existe vínculo deste Cliente com o mesmo Projeto e Contrato na vigência informada.";
    public const string SomenteLeitura = "Vínculo encerrado é somente leitura.";
    public const string ClienteNaoMuda = "O Cliente do vínculo não muda depois de gravado: encerre o vínculo e crie outro.";
    public const string ProjetoNaoMuda = "O Projeto do vínculo não muda depois de gravado: encerre o vínculo e crie outro.";

    // CLI-05 — encerramento
    public const string JustificativaObrigatoria = "Informe a justificativa.";
    public const string DataEncerramentoObrigatoria = "Informe a data de encerramento.";
    public const string DataEncerramentoAntesDoInicio = "A data de encerramento deve ser igual ou posterior à Vigência Inicial ({0}).";
    public const string DataEncerramentoForaDaVigencia = "A data de encerramento deve estar entre a Vigência Inicial ({0}) e a Vigência Final ({1}).";
    public const string EncerramentoSemCobertura =
        "O vínculo não pode ser encerrado: os ciclos {0} ficariam sem vínculo. Encerre os ciclos ou crie outro vínculo antes.";
    public const string EdicaoSemCobertura =
        "O vínculo não pode ser alterado: os ciclos {0} ficariam sem vínculo. Encerre os ciclos ou crie outro vínculo antes.";

    // Mensagens de sucesso e de falha das rotas
    public const string Listados = "Vínculos de Clientes listados com sucesso.";
    public const string Encontrado = "Vínculo de Cliente encontrado.";
    public const string Criado = "Vínculo de Cliente criado com sucesso.";
    public const string Atualizado = "Vínculo de Cliente atualizado com sucesso.";
    public const string Encerrado = "Vínculo de Cliente encerrado com sucesso.";
    public const string Opcoes = "Opções listadas com sucesso.";
    public const string ListarErro = "Erro ao listar os Vínculos de Clientes.";
    public const string CarregarErro = "Erro ao carregar o Vínculo de Cliente.";
    public const string CriarErro = "Erro ao criar o Vínculo de Cliente.";
    public const string AtualizarErro = "Erro ao atualizar o Vínculo de Cliente.";
    public const string EncerrarErro = "Erro ao encerrar o Vínculo de Cliente.";
    public const string OpcoesErro = "Erro ao listar as opções do Vínculo de Cliente.";

    /// <summary>Justificativa gravada nos vínculos encerrados pela inativação do cliente (CLI-06).</summary>
    public const string JustificativaInativacaoCliente = "Inativação do cliente";

    public static string Obrigatorio(string campo) => string.Format(CultureInfo.InvariantCulture, CampoObrigatorio, campo);

    public static string Maximo(string campo, int n) => string.Format(CultureInfo.InvariantCulture, CampoMaximo, campo, n);

    public static string Data(string campo) => string.Format(CultureInfo.InvariantCulture, DataInvalida, campo);

    public static string Formatar(string template, params object?[] args) => string.Format(CultureInfo.InvariantCulture, template, args);

    /// <summary>Data na mensagem: dd/MM/aaaa.</summary>
    public static string DataTexto(DateTime data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>"BI-2026-000001, BI-2026-000002" (até <paramref name="limite"/> códigos; os demais como "e mais N").</summary>
    public static string ListaDeCiclos(IReadOnlyList<string> codigos, int limite = 50) =>
        codigos.Count <= limite
            ? string.Join(", ", codigos)
            : $"{string.Join(", ", codigos.Take(limite))} e mais {codigos.Count - limite}";
}

/// <summary>Rótulos dos campos nas mensagens e nomes dos campos no JSON (detalhes do erro por campo).</summary>
public static class VinculoClienteCampos
{
    public const string Cliente = "Cliente";
    public const string Projeto = "Projeto";
    public const string Contrato = "Contrato";
    public const string VigenciaInicial = "Vigência Inicial";
    public const string VigenciaFinal = "Vigência Final";
    public const string Justificativa = "Justificativa";
    public const string DataEncerramento = "Data de encerramento";

    public const string ClienteField = "cliente_id";
    public const string ProjetoField = "projeto_id";
    public const string ContratoField = "contrato_id";
    public const string VigenciaInicialField = "vigencia_inicial";
    public const string VigenciaFinalField = "vigencia_final";
    public const string JustificativaField = "justificativa";
    public const string DataEncerramentoField = "data_encerramento";
}

/// <summary>Datas sem hora do vínculo no JSON: "AAAA-MM-DD" (a tela mostra dd/MM/aaaa sem conversão de fuso).</summary>
public static class VinculoDatas
{
    public static string Texto(DateTime data) => data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string? Texto(DateTime? data) => data?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Data da tela: "AAAA-MM-DD" (ou o começo de um ISO "AAAA-MM-DDT..."), data de calendário válida; senão nula.</summary>
    public static DateTime? Ler(string? valor)
    {
        var texto = valor?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        var corte = texto.IndexOfAny(['T', 't', ' ']);
        if (corte > 0) texto = texto[..corte];
        return DateTime.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data) ? data.Date : null;
    }
}

/// <summary>Endereço da loja numa linha para a tela: "Rua das Flores, 100 - Sala 2 — Centro — Campinas/SP" (o anterior à CLI-01, como está gravado).</summary>
public static class LojaEndereco
{
    public static string Formatar(string endereco, string? numero, string? complemento, string? bairro, string? cidade, string? uf)
    {
        var logradouro = numero is null ? endereco : $"{endereco}, {numero}{(string.IsNullOrWhiteSpace(complemento) ? string.Empty : $" - {complemento}")}";
        var local = string.Join('/', new[] { cidade, uf }.Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.Join(" — ", new[] { logradouro, bairro, local }.Where(p => !string.IsNullOrWhiteSpace(p)));
    }
}

/// <summary>
/// Filtros da tela "Vínculos de Clientes" (query string do GET /api/v1/vinculos-clientes — CLI-04): o cliente escolhido (<c>cliente_id</c>) ou
/// por texto (<c>cliente</c>: Razão Social, Nome Fantasia, CNPJ, Código de Terceiros ou endereço), Projeto, Contrato, situação e a vigência que
/// cruza o período (<c>periodo_inicio</c>/<c>periodo_fim</c>). <c>busca</c> é a busca única do cabeçalho: palavras separadas por espaço, todas
/// precisam casar, e cada uma casa com o cliente (os campos do filtro <c>cliente</c>), o Projeto (código ou nome) ou o Contrato (número).
/// </summary>
public sealed record VinculoClienteListQuery(
    int? Page = null,
    int? PageSize = null,
    int? ClienteId = null,
    string? Cliente = null,
    int? ProjetoId = null,
    int? ContratoId = null,
    string? Status = null,
    string? PeriodoInicio = null,
    string? PeriodoFim = null,
    string? Sort = null,
    string? Order = null,
    string? Busca = null);

/// <summary>Palavra da busca do cliente: o texto como digitado e a forma do CNPJ sem máscara (nula quando não sobra letra nem número).</summary>
public sealed record VinculoClienteBuscaPalavra(string Texto, string? Cnpj);

/// <summary>Filtros já resolvidos da listagem (ordenação validada; <see cref="RestrictToProjetoIds"/> = Projetos permitidos, nulo = sem restrição).</summary>
public sealed record VinculoClienteListFilter(
    int? ClienteId,
    IReadOnlyList<VinculoClienteBuscaPalavra> Palavras,
    int? ProjetoId,
    int? ContratoId,
    string? Status,
    DateTime? PeriodoInicio,
    DateTime? PeriodoFim,
    IReadOnlyCollection<int>? RestrictToProjetoIds,
    string Sort,
    bool Descending,
    int Offset,
    int Limit)
{
    /// <summary>Palavras da busca única (<c>busca</c>): cada uma casa com o cliente, o Projeto ou o Contrato; todas precisam casar.</summary>
    public IReadOnlyList<VinculoClienteBuscaPalavra> Busca { get; init; } = [];
}

/// <summary>
/// Linha lida do banco para a lista e o detalhe (com os nomes do cliente, do Projeto e do Contrato). Propriedades de inicialização (e não construtor)
/// para a consulta continuar filtrável e ordenável depois da projeção.
/// </summary>
public sealed record VinculoClienteRow
{
    public int Id { get; init; }
    public int BusinessUnitId { get; init; }
    public int ClienteId { get; init; }
    public string ClienteRazaoSocial { get; init; } = string.Empty;
    public string? ClienteNomeFantasia { get; init; }
    public string? ClienteCodigoTerceiros { get; init; }
    public string ClienteEndereco { get; init; } = string.Empty;
    public string? ClienteNumero { get; init; }
    public string? ClienteComplemento { get; init; }
    public string? ClienteBairro { get; init; }
    public string? ClienteCidade { get; init; }
    public string? ClienteUf { get; init; }
    public string ClienteStatus { get; init; } = string.Empty;
    public int ProjetoId { get; init; }
    public string CodigoProjeto { get; init; } = string.Empty;
    public string NomeProjeto { get; init; } = string.Empty;
    public string ProjetoStatus { get; init; } = string.Empty;
    public int? ContratoId { get; init; }
    public string? NumeroContrato { get; init; }
    public DateTime VigenciaInicial { get; init; }
    public DateTime? VigenciaFinal { get; init; }
    public string Status { get; init; } = string.Empty;
    public bool EncerradoAntesDoInicio { get; init; }
    public string? Justificativa { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime UpdatedAt { get; init; }
    public int Version { get; init; }

    public string ClienteEnderecoFormatado() =>
        LojaEndereco.Formatar(ClienteEndereco, ClienteNumero, ClienteComplemento, ClienteBairro, ClienteCidade, ClienteUf);

    public bool VigenteEm(DateTime data) => new VinculoVigencia(ProjetoId, ContratoId, VigenciaInicial, VigenciaFinal, EncerradoAntesDoInicio).VigenteEm(data);
}

/// <summary>
/// Linha da tela "Vínculos de Clientes" (CLI-04): Cliente (Razão Social, Nome Fantasia, endereço e Código de Terceiros), Projeto, Contrato,
/// Vigência Inicial, Vigência Final ("AAAA-MM-DD"), situação, a marca "Encerrado antes do início" e a indicação "vigente hoje".
/// </summary>
public sealed record VinculoClienteListItemDto(
    int Id,
    int ClienteId,
    string ClienteRazaoSocial,
    string? ClienteNomeFantasia,
    string? ClienteCodigoTerceiros,
    string ClienteEndereco,
    string ClienteStatus,
    int ProjetoId,
    string CodigoProjeto,
    string NomeProjeto,
    int? ContratoId,
    string? NumeroContrato,
    string VigenciaInicial,
    string? VigenciaFinal,
    string Status,
    bool EncerradoAntesDoInicio,
    bool VigenteHoje)
{
    public static VinculoClienteListItemDto From(VinculoClienteRow r, DateTime hoje) =>
        new(r.Id, r.ClienteId, r.ClienteRazaoSocial, r.ClienteNomeFantasia, r.ClienteCodigoTerceiros, r.ClienteEnderecoFormatado(), r.ClienteStatus,
            r.ProjetoId, r.CodigoProjeto, r.NomeProjeto, r.ContratoId, r.NumeroContrato, VinculoDatas.Texto(r.VigenciaInicial),
            VinculoDatas.Texto(r.VigenciaFinal), r.Status, r.EncerradoAntesDoInicio, r.VigenteEm(hoje));
}

/// <summary>Detalhe do vínculo (CLI-04): os campos, a justificativa, a indicação "vigente hoje", <c>somente_leitura</c> (Encerrado) e a versão.</summary>
public sealed record VinculoClienteDetalheDto(
    int Id,
    int BusinessUnitId,
    int ClienteId,
    string ClienteRazaoSocial,
    string? ClienteNomeFantasia,
    string? ClienteCodigoTerceiros,
    string ClienteEndereco,
    string ClienteStatus,
    int ProjetoId,
    string CodigoProjeto,
    string NomeProjeto,
    string ProjetoStatus,
    int? ContratoId,
    string? NumeroContrato,
    string VigenciaInicial,
    string? VigenciaFinal,
    string Status,
    bool EncerradoAntesDoInicio,
    string? Justificativa,
    bool VigenteHoje,
    bool SomenteLeitura,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    [property: JsonPropertyName("version")] int Version)
{
    public static VinculoClienteDetalheDto From(VinculoClienteRow r, DateTime hoje) =>
        new(r.Id, r.BusinessUnitId, r.ClienteId, r.ClienteRazaoSocial, r.ClienteNomeFantasia, r.ClienteCodigoTerceiros, r.ClienteEnderecoFormatado(),
            r.ClienteStatus, r.ProjetoId, r.CodigoProjeto, r.NomeProjeto, r.ProjetoStatus, r.ContratoId, r.NumeroContrato,
            VinculoDatas.Texto(r.VigenciaInicial), VinculoDatas.Texto(r.VigenciaFinal), r.Status, r.EncerradoAntesDoInicio, r.Justificativa,
            r.VigenteEm(hoje), r.Status != VinculoClienteStatus.Ativo, r.CreatedAt, r.UpdatedAt, r.Version);
}

/// <summary>Resposta da inclusão: <c>{ id }</c>.</summary>
public sealed record VinculoClienteCreatedDto(int Id);

/// <summary>
/// Cliente nas opções da tela (CLI-04): busca por Razão Social, Nome Fantasia, CNPJ, Código de Terceiros ou endereço; o novo vínculo só oferece os
/// Ativos (CLI-06: o Inativo não aparece para escolha); o filtro da lista oferece todos. <c>label</c> = "Razão Social (Nome Fantasia) — endereço".
/// </summary>
public sealed record VinculoClienteOpcaoClienteDto(
    int Id,
    string Label,
    string RazaoSocial,
    string? NomeFantasia,
    string Cnpj,
    string? CodigoTerceiros,
    string Endereco,
    string Status);

/// <summary>Projeto nas opções do novo vínculo: Ativo, da empresa e entre os permitidos ao usuário (<c>label</c> = "CÓDIGO — Nome").</summary>
public sealed record VinculoClienteOpcaoProjetoDto(int Id, string Label, string CodigoProjeto, string NomeProjeto);

/// <summary>Contrato nas opções do novo vínculo: Ativo, do Projeto escolhido e do tipo Contrato (os Aditivos não aparecem).</summary>
public sealed record VinculoClienteOpcaoContratoDto(int Id, string Label, string NumeroContrato);

/// <summary>Cliente para conferir o vínculo (situação e nome para a mensagem).</summary>
public sealed record VinculoClienteClienteRef(int Id, string RazaoSocial, string? NomeFantasia, string Status);

/// <summary>Projeto para conferir o vínculo ("Projeto aceita inclusão", PRJ-03).</summary>
public sealed record VinculoClienteProjetoRef(int Id, string CodigoProjeto, string Status);

/// <summary>Contrato para conferir o vínculo (Projeto, tipo e situação).</summary>
public sealed record VinculoClienteContratoRef(int Id, int ProjetoId, string NumeroContrato, string Tipo, string Status)
{
    /// <summary>O número do Contrato de origem do Aditivo (bloco B11, ABI-13); nulo no Contrato e no Aditivo antigo sem Contrato pai.</summary>
    public string? NumeroContratoPai { get; init; }
}

/// <summary>Ciclo não encerrado da loja (status diferente de Encerrado e Cancelado, não excluído), para a cobertura e a trava da inativação.</summary>
public sealed record CicloDaLojaRow(int Id, string CicloCodigo, int? ProjetoId, int? ContratoId, string Status);

/// <summary>Corpo do POST /api/v1/vinculos-clientes (CLI-04). A situação nasce Ativa; a empresa é a do contexto.</summary>
public sealed record CreateVinculoClienteInput
{
    public int? ClienteId { get; init; }
    public int? ProjetoId { get; init; }
    public int? ContratoId { get; init; }
    public string? VigenciaInicial { get; init; }
    public string? VigenciaFinal { get; init; }
    public string? Justificativa { get; init; }
}

/// <summary>
/// Corpo do PUT/PATCH /api/v1/vinculos-clientes/:id (CLI-04): só o Contrato, a Vigência Inicial e a Vigência Final do vínculo Ativo mudam;
/// Cliente e Projeto enviados iguais aos gravados são aceitos, diferentes são recusados. Os demais campos enviados são ignorados.
/// </summary>
public sealed record UpdateVinculoClienteInput
{
    public Optional<int?> ClienteId { get; init; }
    public Optional<int?> ProjetoId { get; init; }
    public Optional<int?> ContratoId { get; init; }
    public Optional<string?> VigenciaInicial { get; init; }
    public Optional<string?> VigenciaFinal { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista). Ausente ou inválida = grava sem conferir.</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Corpo do POST /api/v1/vinculos-clientes/:id/encerrar (CLI-05): <c>{ data_encerramento, justificativa, version? }</c>.</summary>
public sealed record EncerrarVinculoClienteInput
{
    public string? DataEncerramento { get; init; }
    public string? Justificativa { get; init; }

    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}
