using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Projetos;

/// <summary>Mensagens do Projeto (bloco B03 — PRJ-01 a PRJ-05; texto das histórias, as sem texto definido no mesmo estilo).</summary>
public static class ProjetoMessages
{
    public const string NotFound = "Projeto não encontrado.";

    // PRJ-01 — cadastro
    public const string CampoObrigatorio = "O campo {0} é obrigatório.";
    public const string CampoMaximo = "O campo {0} permite no máximo {1} caracteres.";
    public const string DataInvalida = "O campo {0} deve ser uma data válida.";
    public const string CodigoRepetido = "Já existe projeto cadastrado com o código informado.";
    public const string NomeRepetido = "Já existe projeto cadastrado com o nome informado.";
    public const string FimAntesDoInicio = "A data de fim deve ser maior ou igual à data de início.";
    public const string SegmentoInvalido = "O campo Segmento deve ser Corporativo ou Governo.";
    public const string Criado = "Projeto criado com sucesso.";

    // PRJ-02 — edição
    public const string CodigoIntegracao = "O código do projeto de origem Integração não pode ser alterado.";
    public const string CodigoComVinculos = "O projeto possui registros vinculados e o código não pode ser alterado.";
    public const string ConflitoEdicao = "Este registro foi alterado por outro usuário. Recarregue para continuar.";
    public const string Atualizado = "Projeto atualizado com sucesso.";

    // PRJ-03 — situação
    public const string TransicaoNaoPermitida = "Transição de situação não permitida para o projeto.";
    public const string JustificativaObrigatoria = "Informe a justificativa.";
    public const string CiclosNaoEncerrados = "O projeto tem Ciclos da Base Instalada não encerrados e não pode ser encerrado nem cancelado.";
    public const string ContratosAtivos = "O projeto tem Contratos Ativos e não pode ser encerrado nem cancelado.";
    public const string JustificativaEncerramentoVinculo = "Encerramento do Projeto";
    public const string JustificativaCancelamentoVinculo = "Cancelamento do Projeto";

    // PRJ-04 — exclusão
    public const string ExclusaoComVinculos = "O projeto possui registros vinculados e não pode ser excluído. Use a inativação ou o encerramento.";
    public const string Excluido = "Projeto excluído com sucesso.";

    // PRJ-05 — consulta (abrangência)
    public const string ForaDoContexto = "O Projeto está fora da sua abrangência.";
    public const string ForaDoContextoCode = "projeto-fora-do-contexto";

    // Conversões (PRJ-01 Segmento; PRJ-03 situações)
    public const string RelatorioSegmento = "Relatório da conversão do Segmento dos projetos carregado.";
    public const string SegmentoBloqueado =
        "A conversão do Segmento não foi executada: corrija na tela os projetos listados no relatório da conversão do Segmento.";
    public const string SegmentoJaExecutado = "A conversão do Segmento dos projetos já foi executada.";
    public const string SegmentoExecutado = "Conversão do Segmento dos projetos executada com sucesso.";
    public const string RelatorioSituacoes = "Relatório da conversão das situações dos projetos carregado.";
    public const string SituacoesBloqueado =
        "A conversão das situações não foi executada: corrija na tela os projetos listados no relatório da conversão das situações.";
    public const string SituacoesJaExecutado = "A conversão das situações dos projetos já foi executada.";
    public const string SituacoesExecutado = "Conversão das situações dos projetos executada com sucesso.";
    public const string JustificativaConversaoSegmento = "Conversão PRJ-01: Segmento na forma da lista.";
    public const string JustificativaConversaoSituacoes = "Conversão PRJ-03: situações do Novo OE.";

    // Lista e vínculos (mantidas)
    public static string ClienteInvalido(int clienteId) =>
        $"Cliente ID {clienteId} não encontrado, inativo ou pertencente a outra Business Unit.";

    public static string Obrigatorio(string campo) => string.Format(CultureInfo.InvariantCulture, CampoObrigatorio, campo);

    public static string Maximo(string campo, int n) => string.Format(CultureInfo.InvariantCulture, CampoMaximo, campo, n);

    public static string Data(string campo) => string.Format(CultureInfo.InvariantCulture, DataInvalida, campo);

    /// <summary>"Projeto {Encerrado|Cancelado} é somente leitura."</summary>
    public static string SomenteLeitura(string status) => $"Projeto {ProjetoStatus.Label(status)} é somente leitura.";

    /// <summary>Mensagens de sucesso das ações de situação.</summary>
    public static string SituacaoAlterada(string acao) => acao switch
    {
        ProjetoAcao.Inativar => "Projeto inativado com sucesso.",
        ProjetoAcao.Bloquear => "Projeto bloqueado com sucesso.",
        ProjetoAcao.Reativar => "Projeto reativado com sucesso.",
        ProjetoAcao.Encerrar => "Projeto encerrado com sucesso.",
        _ => "Projeto cancelado com sucesso.",
    };
}

/// <summary>Rótulos dos campos nas mensagens e nomes dos campos no JSON (detalhes do erro por campo).</summary>
public static class ProjetoCampos
{
    public const string Codigo = "Código do Projeto";
    public const string Nome = "Nome do Projeto";
    public const string Descricao = "Descrição";
    public const string Segmento = "Segmento";
    public const string DataInicio = "Data de Início";
    public const string DataFim = "Data de Fim";
    public const string Justificativa = "Justificativa";

    public const string CodigoField = "codigo_projeto";
    public const string NomeField = "nome_projeto";
    public const string DescricaoField = "descricao";
    public const string SegmentoField = "segmento";
    public const string DataInicioField = "data_inicio";
    public const string DataFimField = "data_fim";
    public const string JustificativaField = "justificativa";
}

/// <summary>Linha da listagem: as colunas da tabela (com a origem).</summary>
public sealed record ProjetoListItemDto(
    int Id,
    int BusinessUnitId,
    string CodigoProjeto,
    string NomeProjeto,
    string? Descricao,
    string? Segmento,
    DateTime? DataInicio,
    DateTime? DataFim,
    string Status,
    string Origem,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>Contrato do projeto no detalhe (PRJ-05).</summary>
public sealed record ProjetoContratoDto(int Id, string NumeroContrato, string Tipo, string Status, DateTime? DataInicio, DateTime? DataFim);

/// <summary>
/// Loja do projeto no detalhe (AJ-PRJ-01, bloco B08): cada Vínculo de Cliente do Projeto (Ativo ou Encerrado), com o Código de Terceiros, o Nome
/// Fantasia, o Contrato (vazio = todos os Contratos do Projeto), a vigência ("AAAA-MM-DD") e a situação.
/// </summary>
public sealed record ProjetoLojaDto(int Id, int ClienteId, string? CodigoTerceiros, string? NomeFantasia, string RazaoSocial, string Cnpj, int? ContratoId,
    string? NumeroContrato, string VigenciaInicial, string? VigenciaFinal, string Status, bool EncerradoAntesDoInicio, DateTime CreatedAt);

/// <summary>
/// Relacionamentos do projeto (PRJ-02 e PRJ-04): Contrato em qualquer situação, Vínculo de Cliente (desde a CLI-07, só a tabela
/// <c>vinculos_clientes</c>), ciclo e item da importação do escopo contratado — inclusive os excluídos logicamente.
/// </summary>
public sealed record ProjetoRelacionamentosDto(int Contratos, int VinculosClientes, int Ciclos, int ItensImportacao)
{
    [JsonIgnore]
    public bool Algum => Contratos + VinculosClientes + Ciclos + ItensImportacao > 0;
}

/// <summary>
/// Detalhe (PRJ-05): as colunas da tabela, a <c>version</c>, as ações de situação possíveis, se é somente leitura, se o código pode ser trocado (e o
/// motivo), se pode ser excluído (e o motivo), os relacionamentos, os Contratos e as lojas (AJ-PRJ-01: pelos Vínculos de Cliente, só com
/// <c>vinculos_clientes</c> consultar — <see cref="LojasVisiveis"/>; os <c>clienteIds</c> do formulário saíram).
/// </summary>
public sealed record ProjetoDetailDto(
    int Id,
    int BusinessUnitId,
    string CodigoProjeto,
    string NomeProjeto,
    string? Descricao,
    string? Segmento,
    DateTime? DataInicio,
    DateTime? DataFim,
    string Status,
    string Origem,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    [property: JsonPropertyName("version")] int Version,
    IReadOnlyList<string> AcoesSituacao,
    bool SomenteLeitura,
    bool CodigoEditavel,
    string? MotivoCodigoBloqueado,
    bool PodeExcluir,
    string? MotivoExclusaoBloqueada,
    ProjetoRelacionamentosDto Relacionamentos,
    IReadOnlyList<ProjetoContratoDto> Contratos,
    IReadOnlyList<ProjetoLojaDto> Lojas,
    bool LojasVisiveis = false);

/// <summary>Cliente vinculado ao projeto (GET /api/v1/projetos/:id/clientes).</summary>
public sealed record ProjetoClienteDto(int Id, int ClienteId, string? NomeFantasia, string RazaoSocial, string Cnpj, DateTime CreatedAt);

/// <summary>
/// Query string da listagem (PRJ-05): busca única por código ou nome (sem diferenciar acento e maiúsculas), situação (uma ou várias, separadas por
/// vírgula), Segmento, período de vigência (os Projetos cuja vigência cruza o período), ordenação e paginação.
/// </summary>
public sealed record ProjetoListQuery(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    string? Status = null,
    string? Segmento = null,
    string? CodigoProjeto = null,
    string? PeriodoInicio = null,
    string? PeriodoFim = null,
    string? Sort = null,
    string? Order = null);

/// <summary>Filtros resolvidos da listagem (<paramref name="Abrangencia"/>: os projetos do usuário com "Projetos selecionados"; nulo = todos).</summary>
public sealed record ProjetoListFilter(string? Search, IReadOnlyList<string> Status, string? Segmento, string? CodigoProjeto, DateTime? PeriodoInicio,
    DateTime? PeriodoFim, IReadOnlyCollection<int>? Abrangencia, string Sort, bool Descending, int Offset, int Limit);

/// <summary>
/// Corpo do POST /api/v1/projetos. A empresa é a do contexto; a situação (Ativo) e a origem (Interno) são da aplicação — as enviadas são ignoradas.
/// Os clientes continuam no formulário até a AJ-PRJ-01.
/// </summary>
public sealed record CreateProjetoInput
{
    public string? CodigoProjeto { get; init; }
    public string? NomeProjeto { get; init; }
    public string? Descricao { get; init; }
    public string? Segmento { get; init; }
    public string? DataInicio { get; init; }
    public string? DataFim { get; init; }

    /// <summary>Ignorada (PRJ-01: Ativo na inclusão).</summary>
    public string? Status { get; init; }

    /// <summary>Lista de ids (lida por <see cref="ProjetoClienteIds.Parse"/>; outro tipo = não enviada).</summary>
    [JsonPropertyName("clienteIds")]
    public JsonElement? ClienteIds { get; init; }
}

/// <summary>
/// Corpo do PUT/PATCH /api/v1/projetos/:id: só os campos enviados (enviado = regras da PRJ-01, conferidas no valor alterado). A situação, a origem e
/// a empresa enviadas são ignoradas (PRJ-02).
/// </summary>
public sealed record UpdateProjetoInput
{
    public Optional<string?> CodigoProjeto { get; init; }
    public Optional<string?> NomeProjeto { get; init; }
    public Optional<string?> Descricao { get; init; }
    public Optional<string?> Segmento { get; init; }
    public Optional<string?> DataInicio { get; init; }
    public Optional<string?> DataFim { get; init; }

    /// <summary>Ignorada (PRJ-02: a situação muda só pelas ações da PRJ-03).</summary>
    public string? Status { get; init; }

    [JsonPropertyName("clienteIds")]
    public JsonElement? ClienteIds { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista; ausente ou inválida = grava sem conferir).</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Corpo das ações de situação e da exclusão: justificativa (obrigatória nas ações, até 1000) e a versão lida (opcional).</summary>
public sealed record ProjetoSituacaoInput
{
    public string? Justificativa { get; init; }

    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>parseClienteIds do controller do Node.</summary>
public static class ProjetoClienteIds
{
    /// <summary>Lista → <c>raw.map(Number).filter(n =&gt; !isNaN(n) &amp;&amp; n &gt; 0)</c>; ausente, null ou outro tipo = nulo (não sincroniza).</summary>
    public static IReadOnlyList<int>? Parse(JsonElement? raw) =>
        raw is { ValueKind: JsonValueKind.Array } array
            ? array.EnumerateArray().Select(item => NodeCompat.ToNumber(item)).Where(n => n is > 0).Select(n => n!.Value).ToList()
            : null;
}

/// <summary><c>meta</c> do autocomplete de projetos.</summary>
public sealed record ProjetoLookupMeta(string CodigoProjeto, string NomeProjeto, string? Segmento);

/// <summary>Resultado do lookup: os itens e se o usuário restrito não tem nenhum projeto ("Lookup projetos — sem acesso.").</summary>
public sealed record ProjetoLookupResult(IReadOnlyList<Lookups.LookupItemDto<ProjetoLookupMeta>> Items, bool SemAcesso);

/// <summary>Cliente ATIVO da BU (para vincular ao projeto).</summary>
public sealed record ProjetoClienteRef(int Id, string RazaoSocial);

/// <summary>Ciclo não encerrado do projeto (a lista da recusa do encerramento e do cancelamento).</summary>
public sealed record ProjetoCicloAbertoRow(int CicloId, string CicloCodigo, int AtivoId, string? AtivoNumeroSerie, string? AtivoDescricao, string Status);

/// <summary>Contrato Ativo do projeto (a lista da recusa do encerramento e do cancelamento).</summary>
public sealed record ProjetoContratoAtivoRow(int ContratoId, string NumeroContrato);
