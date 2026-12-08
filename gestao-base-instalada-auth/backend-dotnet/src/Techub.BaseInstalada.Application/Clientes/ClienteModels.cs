using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Clientes;

/// <summary>Mensagens do Cliente (loja) (bloco B06 — CLI-01, CLI-02, CLI-03 e CLI-08: texto das histórias; as sem texto, no mesmo estilo).</summary>
public static class ClienteMessages
{
    public const string NotFound = "Cliente não encontrado.";
    public const string StatusInvalido = "Status inválido.";

    // CLI-01 — campos
    public const string CampoObrigatorio = "O campo {0} é obrigatório.";
    public const string CampoMaximo = "O campo {0} permite no máximo {1} caracteres.";
    public const string CnpjInvalido = "O CNPJ informado é inválido.";
    public const string UfInvalida = "O campo UF deve ser uma unidade federativa válida.";
    public const string CepInvalido = "Informe o CEP no formato 00000-000.";
    public const string EmailInvalido = "Informe um e-mail válido no campo Responsável – E-mail.";
    public const string TipoInvalido = "O campo Tipo deve ser Matriz, Filial, CD, Loja, Escritório, Unidade ou Outro.";
    public const string CodigoTerceirosFormato = "Informe o Código de Terceiros no formato 000000/00 (cliente/loja).";
    public const string CodigoTerceirosRepetido = "O Código de Terceiros {0} já pertence ao cliente {1}.";
    public const string CnpjEnderecoRepetido = "Já existe cliente cadastrado com o CNPJ e endereço informados.";

    // CLI-02 / CLI-08 — trava do Código de Terceiros
    public const string CodigoTerceirosTravado = "Não pode ser alterado: o cliente tem vínculos ou ciclos, e o OE identifica a loja por este código.";
    public const string CodigoTerceirosIntegracao = "O Código de Terceiros de Cliente de origem Integração não pode ser alterado.";

    // Vínculos antigos (cliente_projetos/cliente_contratos, até a CLI-07)
    public const string ProjetoNotFound = "Projeto não encontrado ou não pertence à Business Unit ativa.";
    public const string ProjetoInactive = "O projeto informado não está ativo.";
    public const string ProjetoForbidden = "Acesso não autorizado ao projeto informado.";
    public const string ContratoNotFound = "Contrato não encontrado ou não pertence à Business Unit ativa.";
    public const string ContratoInactive = "O contrato informado não está ativo.";
    public const string ContratoForbidden = "Acesso não autorizado ao contrato informado.";
    public const string ProjetoLinkExists = "Vínculo cliente-projeto já existe.";
    public const string ContratoLinkExists = "Vínculo cliente-contrato já existe.";
    public const string LinkNotFound = "Vínculo não encontrado.";

    // CLI-06 — inativação e reativação (bloco B07)
    public const string TransicaoNaoPermitida = "Transição de situação não permitida para o cliente.";
    public const string JustificativaObrigatoria = "Informe a justificativa.";
    public const string InativacaoComCiclos = "O cliente não pode ser inativado: tem os ciclos {0} não encerrados.";
    public const string Inativado = "Cliente inativado com sucesso.";
    public const string Reativado = "Cliente reativado com sucesso.";
    public const string InativarErro = "Erro ao inativar cliente.";
    public const string ReativarErro = "Erro ao reativar cliente.";

    public static string Obrigatorio(string campo) => string.Format(CultureInfo.InvariantCulture, CampoObrigatorio, campo);

    public static string Maximo(string campo, int n) => string.Format(CultureInfo.InvariantCulture, CampoMaximo, campo, n);

    /// <summary>"O Código de Terceiros 000244/04 já pertence ao cliente Razão Social – Nome Fantasia." (sem Nome Fantasia, só a Razão Social).</summary>
    public static string CodigoRepetido(string codigo, string razaoSocial, string? nomeFantasia) =>
        string.Format(CultureInfo.InvariantCulture, CodigoTerceirosRepetido, codigo,
            string.IsNullOrWhiteSpace(nomeFantasia) ? razaoSocial : $"{razaoSocial} – {nomeFantasia}");
}

/// <summary>Rótulos dos campos nas mensagens e nomes dos campos no JSON (detalhes do erro por campo).</summary>
public static class ClienteCampos
{
    public const string RazaoSocial = "Razão Social";
    public const string NomeFantasia = "Nome Fantasia";
    public const string Cnpj = "CNPJ";
    public const string Endereco = "Endereço";
    public const string Numero = "Número";
    public const string Complemento = "Complemento";
    public const string Bairro = "Bairro";
    public const string Cidade = "Cidade";
    public const string Uf = "UF";
    public const string Cep = "CEP";
    public const string CodigoTerceiros = "Código de Terceiros";
    public const string Tipo = "Tipo";
    public const string ResponsavelNome = "Responsável – Nome";
    public const string ResponsavelEmail = "Responsável – E-mail";
    public const string ResponsavelTelefone = "Responsável – Telefone";
    public const string Justificativa = "Justificativa";

    public const string RazaoSocialField = "razao_social";
    public const string NomeFantasiaField = "nome_fantasia";
    public const string CnpjField = "cnpj";
    public const string EnderecoField = "endereco";
    public const string NumeroField = "numero";
    public const string ComplementoField = "complemento";
    public const string BairroField = "bairro";
    public const string CidadeField = "cidade";
    public const string UfField = "uf";
    public const string CepField = "cep";
    public const string CodigoTerceirosField = "codigo_terceiros";
    public const string TipoField = "tipo";
    public const string ResponsavelNomeField = "responsavel_nome";
    public const string ResponsavelEmailField = "responsavel_email";
    public const string ResponsavelTelefoneField = "responsavel_telefone";
    public const string StatusField = "status";
    public const string JustificativaField = "justificativa";
}

/// <summary>
/// Linha da listagem (CLI-03): Razão Social, Nome Fantasia, CNPJ (sem máscara), Código de Terceiros, o endereço em campos (<c>endereco</c> =
/// logradouro; no cliente anterior à CLI-01, o endereço numa linha só), situação e origem.
/// </summary>
public sealed record ClienteListItemDto(
    int Id,
    int BusinessUnitId,
    string RazaoSocial,
    string? NomeFantasia,
    string Cnpj,
    string Endereco,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Cidade,
    string? Uf,
    string? Cep,
    string? CodigoTerceiros,
    string Status,
    string Origem,
    DateTime CreatedAt,
    DateTime UpdatedAt)
{
    public static ClienteListItemDto From(Cliente c) =>
        new(c.Id, c.BusinessUnitId, c.RazaoSocial, c.NomeFantasia, c.Cnpj, c.Endereco, c.Numero, c.Complemento, c.Bairro, c.Cidade, c.Uf, c.Cep,
            c.CodigoTerceiros, c.Status, c.Origem, c.CreatedAt, c.UpdatedAt);

    /// <summary>Avisos do cadastro (bloco B08 — CLI-07): "Endereço a completar" e "Código de Terceiros obrigatório".</summary>
    public IReadOnlyList<string> Avisos => Cliente.AvisosDe(Endereco, Numero, Bairro, Cidade, Uf, Cep, CodigoTerceiros);
}

/// <summary>
/// Vínculo de Cliente no detalhe do cliente (CLI-03 com a CLI-04, bloco B07): Projeto, Contrato, Vigência Inicial e Final ("AAAA-MM-DD"), situação
/// e a marca "Encerrado antes do início", em ordem cronológica.
/// </summary>
public sealed record ClienteVinculoDto(
    int Id,
    int ProjetoId,
    string CodigoProjeto,
    string NomeProjeto,
    int? ContratoId,
    string? NumeroContrato,
    string VigenciaInicial,
    string? VigenciaFinal,
    string Status,
    bool EncerradoAntesDoInicio);

/// <summary>Ciclo da loja no detalhe (CLI-03): ID do Ciclo, ativo (número de série) e situação, com o Projeto.</summary>
public sealed record ClienteCicloDto(
    int Id,
    string CicloCodigo,
    int AtivoId,
    string? NumeroSerie,
    string? AtivoDescricao,
    string Status,
    int? ProjetoId,
    string? CodigoProjeto);

/// <summary>
/// Detalhe do cliente (CLI-03 e CLI-08): os dados cadastrais (para toda a empresa), a origem (somente leitura), a trava do Código de Terceiros
/// (CLI-02/CLI-08, para o formulário mostrar o campo bloqueado com o motivo), os Vínculos de Cliente (só com <c>vinculos_clientes</c> consultar —
/// <see cref="VinculosVisiveis"/>) e os ciclos dos Projetos permitidos ao usuário e a <c>version</c> (conflito de edição).
/// </summary>
public sealed record ClienteDetailDto(
    int Id,
    int BusinessUnitId,
    string RazaoSocial,
    string? NomeFantasia,
    string Cnpj,
    string Endereco,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Cidade,
    string? Uf,
    string? Cep,
    string? CodigoTerceiros,
    string? Tipo,
    string? ResponsavelNome,
    string? ResponsavelEmail,
    string? ResponsavelTelefone,
    string Status,
    string Origem,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    bool CodigoTerceirosBloqueado,
    string? MotivoCodigoTerceirosBloqueado,
    bool VinculosVisiveis,
    IReadOnlyList<ClienteVinculoDto> Vinculos,
    IReadOnlyList<ClienteCicloDto> Ciclos,
    int CiclosTotal,
    [property: JsonPropertyName("version")] int Version,
    string? CodigoLojaPlanilha = null,
    int? LocalidadeOrigemId = null,
    string? Observacao = null,
    IReadOnlyList<string>? Avisos = null)
{
    /// <summary>
    /// O detalhe, com o "Código da loja na planilha", a Localidade de origem, a observação da conversão e os avisos do cadastro (bloco B08 — CLI-07).
    /// </summary>
    public static ClienteDetailDto From(Cliente c, string? motivoBloqueio, bool vinculosVisiveis, IReadOnlyList<ClienteVinculoDto> vinculos,
        IReadOnlyList<ClienteCicloDto> ciclos, int ciclosTotal) =>
        new(c.Id, c.BusinessUnitId, c.RazaoSocial, c.NomeFantasia, c.Cnpj, c.Endereco, c.Numero, c.Complemento, c.Bairro, c.Cidade, c.Uf, c.Cep,
            c.CodigoTerceiros, c.Tipo, c.ResponsavelNome, c.ResponsavelEmail, c.ResponsavelTelefone, c.Status, c.Origem, c.CreatedAt, c.UpdatedAt,
            motivoBloqueio is not null, motivoBloqueio, vinculosVisiveis, vinculos, ciclos, ciclosTotal, c.Version, c.CodigoLojaPlanilha,
            c.LocalidadeOrigemId, c.Observacao, c.Avisos());
}

/// <summary>
/// Corpo do POST /api/v1/clientes/:id/inativar e /reativar (CLI-06): <c>{ justificativa, version? }</c> — justificativa obrigatória, até 1000
/// [proposta].
/// </summary>
public sealed record ClienteSituacaoInput
{
    public string? Justificativa { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista). Ausente ou inválida = grava sem conferir.</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Resposta da inclusão: <c>{ id }</c>.</summary>
public sealed record ClienteCreatedDto(int Id);

/// <summary>Os campos do Cliente (loja) conferidos pelas regras da CLI-01 (<see cref="ClienteService.ConferirCampos"/>), normalizados.</summary>
public sealed record ClienteLojaCampos(string RazaoSocial, string? NomeFantasia, string Cnpj, string Endereco, string Numero, string? Complemento,
    string Bairro, string Cidade, string Uf, string Cep, string CodigoTerceiros, string? Tipo, string? ResponsavelNome, string? ResponsavelEmail,
    string? ResponsavelTelefone)
{
    /// <summary>Um Cliente (loja) novo da empresa, Ativo, com o código conferido e a origem informada.</summary>
    public Cliente NovoCliente(int businessUnitId, string origem) => new()
    {
        BusinessUnitId = businessUnitId,
        RazaoSocial = RazaoSocial,
        NomeFantasia = NomeFantasia,
        Cnpj = Cnpj,
        Endereco = Endereco,
        Numero = Numero,
        Complemento = Complemento,
        Bairro = Bairro,
        Cidade = Cidade,
        Uf = Uf,
        Cep = Cep,
        CodigoTerceiros = CodigoTerceiros,
        CodigoTerceirosConferido = true,
        Tipo = Tipo,
        ResponsavelNome = ResponsavelNome,
        ResponsavelEmail = ResponsavelEmail,
        ResponsavelTelefone = ResponsavelTelefone,
        Status = ClienteStatus.Ativo,
        Origem = origem,
    };
}

/// <summary>
/// Filtros, paginação e ordenação da listagem (query string do GET /api/v1/clientes — CLI-03): busca única, rede, UF (uma ou várias, separadas por
/// vírgula), situação, Projeto e Contrato; <c>cnpj</c> e <c>codigo_terceiros</c> continuam como filtros por parte do valor.
/// </summary>
public sealed record ClienteListQuery(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    string? Status = null,
    string? Cnpj = null,
    string? CodigoTerceiros = null,
    int? ProjetoId = null,
    int? ContratoId = null,
    string? Sort = null,
    string? Uf = null,
    string? Rede = null,
    string? Order = null,
    bool SemCodigoTerceiros = false);

/// <summary>
/// Corpo do POST /api/v1/clientes (CLI-01): os campos do Cliente (loja). A empresa é a do contexto; a situação nasce Ativa e a origem, Interno — a
/// empresa, a situação, a origem e os antigos <c>projetoIds</c>/<c>contratoIds</c> enviados são ignorados.
/// </summary>
public sealed record CreateClienteInput
{
    public string? RazaoSocial { get; init; }
    public string? NomeFantasia { get; init; }
    public string? Cnpj { get; init; }
    public string? Endereco { get; init; }
    public string? Numero { get; init; }
    public string? Complemento { get; init; }
    public string? Bairro { get; init; }
    public string? Cidade { get; init; }
    public string? Uf { get; init; }
    public string? Cep { get; init; }
    public string? CodigoTerceiros { get; init; }
    public string? Tipo { get; init; }
    public string? ResponsavelNome { get; init; }
    public string? ResponsavelEmail { get; init; }
    public string? ResponsavelTelefone { get; init; }
}

/// <summary>
/// Corpo do PUT/PATCH /api/v1/clientes/:id (CLI-02): só os campos enviados mudam (<see cref="Optional{T}"/> distingue "não enviado" de "enviado
/// com null"); enviado, o campo segue as regras da inclusão, e o cliente precisa ficar com os obrigatórios da CLI-01 preenchidos. A empresa, a
/// situação (CLI-06) e a origem (CLI-08) enviadas são ignoradas.
/// </summary>
public sealed record UpdateClienteInput
{
    public Optional<string?> RazaoSocial { get; init; }
    public Optional<string?> NomeFantasia { get; init; }
    public Optional<string?> Cnpj { get; init; }
    public Optional<string?> Endereco { get; init; }
    public Optional<string?> Numero { get; init; }
    public Optional<string?> Complemento { get; init; }
    public Optional<string?> Bairro { get; init; }
    public Optional<string?> Cidade { get; init; }
    public Optional<string?> Uf { get; init; }
    public Optional<string?> Cep { get; init; }
    public Optional<string?> CodigoTerceiros { get; init; }
    public Optional<string?> Tipo { get; init; }
    public Optional<string?> ResponsavelNome { get; init; }
    public Optional<string?> ResponsavelEmail { get; init; }
    public Optional<string?> ResponsavelTelefone { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista). Ausente ou inválida = grava sem conferir, como no Node.</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary><c>meta</c> do autocomplete de clientes (GET /api/v1/lookups/clientes).</summary>
public sealed record ClienteLookupMeta(string? NomeFantasia, string Cnpj, string? CodigoTerceiros);

/// <summary>Projeto mínimo para validar o vínculo.</summary>
public sealed record ProjetoRef(int Id, string Status, string CodigoProjeto = "");

/// <summary>Contrato mínimo para validar o vínculo.</summary>
public sealed record ContratoRef(int Id, int ProjetoId, string Status);

/// <summary>Cliente dono de um Código de Terceiros (mensagem da unicidade).</summary>
public sealed record ClienteCodigoOwner(int Id, string RazaoSocial, string? NomeFantasia);

/// <summary>Endereço em campos de outro cliente com o mesmo CNPJ (unicidade de CNPJ e endereço, comparada pela chave do Domain).</summary>
public sealed record ClienteEnderecoRow(int Id, string Endereco, string? Numero, string? Complemento, string? Cep);
