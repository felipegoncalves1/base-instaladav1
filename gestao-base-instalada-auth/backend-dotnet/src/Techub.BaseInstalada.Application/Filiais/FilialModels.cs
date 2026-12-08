using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Filiais;

/// <summary>Mensagens da filial (bloco B02 — FIL-01 e AJ-BI-03; texto das histórias, as sem texto definido no mesmo estilo).</summary>
public static class FilialMessages
{
    public const string NotFound = "Filial não encontrada.";
    public const string StatusInvalido = "Status inválido.";

    // FIL-01 — cadastro e edição
    public const string CampoObrigatorio = "O campo {0} é obrigatório.";
    public const string CampoMaximo = "O campo {0} permite no máximo {1} caracteres.";
    public const string CodigoRepetido = "Já existe filial cadastrada com este código nesta empresa.";
    public const string CnpjInvalido = "O CNPJ informado é inválido.";
    public const string UfInvalida = "O campo UF deve ser uma unidade federativa válida.";
    public const string Criada = "Filial criada com sucesso.";
    public const string Atualizada = "Filial atualizada com sucesso.";

    // FIL-01 — inativação e reativação
    public const string JustificativaObrigatoria = "Informe a justificativa.";
    public const string TransicaoNaoPermitida = "Transição de situação não permitida para a filial.";
    public const string EmUso = "A filial é usada em ciclos não encerrados e não pode ser inativada.";
    public const string Inativada = "Filial inativada com sucesso.";
    public const string Reativada = "Filial reativada com sucesso.";

    // FIL-01 — conversão das filiais atuais
    public const string RelatorioConversao = "Relatório da conversão das filiais carregado.";
    public const string ConversaoBloqueada =
        "A conversão das filiais não foi executada: corrija as pendências listadas no relatório da conversão.";
    public const string ConversaoJaExecutada = "A conversão das filiais já foi executada.";
    public const string ConversaoExecutada = "Conversão das filiais executada com sucesso.";
    public const string JustificativaConversao = "Conversão FIL-01: filial excluída logicamente passa a Inativa.";

    // AJ-BI-03 — filial nas NFs do ciclo
    public const string CicloNaoEncontrada = "Filial não encontrada ou não pertence à empresa ativa.";
    public const string CicloSaidaInativa = "Filial de saída não está ativa.";
    public const string CicloEntradaInativa = "Filial de entrada não está ativa.";

    // Erros inesperados (fallback das rotas)
    public const string InativarErro = "Erro ao inativar a filial.";
    public const string ReativarErro = "Erro ao reativar a filial.";
    public const string RelatorioErro = "Erro ao carregar o relatório da conversão das filiais.";
    public const string ConversaoErro = "Erro ao executar a conversão das filiais.";

    public static string Obrigatorio(string campo) => string.Format(CultureInfo.InvariantCulture, CampoObrigatorio, campo);

    public static string Maximo(string campo, int n) => string.Format(CultureInfo.InvariantCulture, CampoMaximo, campo, n);
}

/// <summary>Rótulos dos campos nas mensagens e nomes dos campos no JSON (detalhes do erro por campo). Os nomes técnicos continuam os de antes.</summary>
public static class FilialCampos
{
    public const string Codigo = "Código da Filial no ERP";
    public const string Descricao = "Descrição";
    public const string CodigoTerceiros = "Código de Terceiros";
    public const string Cnpj = "CNPJ";
    public const string InscricaoEstadual = "Inscrição Estadual";
    public const string Cidade = "Cidade";
    public const string Uf = "UF";
    public const string Justificativa = "Justificativa";

    public const string CodigoField = "codigo";
    public const string DescricaoField = "nome";
    public const string CodigoTerceirosField = "codigo_terceiros";
    public const string CnpjField = "cnpj";
    public const string InscricaoEstadualField = "inscricao_estadual";
    public const string CidadeField = "cidade";
    public const string UfField = "estado";
    public const string JustificativaField = "justificativa";
}

/// <summary>Em qual NF do ciclo a filial é usada (AJ-BI-03): a de saída da NF de Envio ou a de entrada da NF de devolução.</summary>
public enum FilialUsoCiclo
{
    Saida,
    Entrada,
}

/// <summary>
/// Filial (listagem, detalhe, resposta da inclusão, da edição e das ações de situação): todas as colunas na ordem da tabela, inclusive
/// <c>deleted_at</c> (sempre nulo), a coluna gerada <c>active_unique_key</c> e a <c>version</c>. <c>codigo</c> = Código da Filial no ERP;
/// <c>nome</c> = Descrição; CNPJ sem máscara e em maiúsculas.
/// </summary>
public sealed record FilialDto(
    int Id,
    int BusinessUnitId,
    string Codigo,
    string Nome,
    string? CodigoTerceiros,
    string? Cnpj,
    string? InscricaoEstadual,
    string? Cidade,
    string? Estado,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? DeletedAt,
    int? ActiveUniqueKey,
    int Version)
{
    public static FilialDto From(Filial f) => new(f.Id, f.BusinessUnitId, f.Codigo, f.Nome, f.CodigoTerceiros, f.Cnpj, f.InscricaoEstadual,
        f.Cidade, f.Estado, f.Status, f.CreatedAt, f.UpdatedAt, f.DeletedAt, f.DeletedAt is null ? 1 : null, f.Version);
}

/// <summary>Query string da listagem (page/pageSize com <c>Number(...)</c>).</summary>
public sealed record FilialListQuery(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    string? Status = null,
    string? Cidade = null,
    string? Estado = null,
    string? Sort = null);

/// <summary>Filtros resolvidos (<paramref name="CnpjSearch"/>: a busca sem pontuação e em maiúsculas, para o CNPJ sem máscara).</summary>
public sealed record FilialListFilter(string? Search, string? CnpjSearch, string? Status, string? Cidade, string? Estado, string Sort,
    int Offset, int Limit);

/// <summary>Corpo do POST /api/v1/filiais. A situação enviada é ignorada: a filial nasce Ativa.</summary>
public sealed record CreateFilialInput
{
    public string? Codigo { get; init; }
    public string? Nome { get; init; }
    public string? CodigoTerceiros { get; init; }
    public string? Cnpj { get; init; }
    public string? InscricaoEstadual { get; init; }
    public string? Cidade { get; init; }
    public string? Estado { get; init; }

    /// <summary>Ignorada (FIL-01: Ativa na inclusão).</summary>
    public string? Status { get; init; }
}

/// <summary>
/// Corpo do PUT/PATCH /api/v1/filiais/:id: só os campos enviados mudam (o ausente fica como está); enviado, o campo segue as regras da
/// inclusão (Código e Descrição obrigatórios). A situação enviada é ignorada: muda só pela inativação e pela reativação.
/// </summary>
public sealed record UpdateFilialInput
{
    public Optional<string?> Codigo { get; init; }
    public Optional<string?> Nome { get; init; }
    public Optional<string?> CodigoTerceiros { get; init; }
    public Optional<string?> Cnpj { get; init; }
    public Optional<string?> InscricaoEstadual { get; init; }
    public Optional<string?> Cidade { get; init; }
    public Optional<string?> Estado { get; init; }

    /// <summary>Ignorada (FIL-01: o formulário de edição não tem o campo Situação).</summary>
    public string? Status { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista; ausente ou inválida = grava sem conferir).</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Corpo da inativação e da reativação: justificativa (obrigatória, até 1000) e a versão lida (opcional).</summary>
public sealed record FilialSituacaoInput
{
    public string? Justificativa { get; init; }

    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Ciclo não encerrado que usa a filial (a lista da recusa da inativação).</summary>
public sealed record FilialUsoCicloRow(int CicloId, string CicloCodigo, string Status, bool Saida, bool Entrada);

/// <summary><c>meta</c> do lookup de filiais.</summary>
public sealed record FilialLookupMeta(string Codigo, string Nome, string? CodigoTerceiros, string? Cidade, string? Estado);

// ── Conversão das filiais atuais (FIL-01) ────────────────────────────────────────────────────────────────────────────

/// <summary>Filial (de todas as empresas, inclusive excluídas) para o relatório da conversão; <see cref="Usada"/> = referenciada por algum ciclo.</summary>
public sealed record FilialConversaoRow(int Id, int BusinessUnitId, string? EmpresaCodigo, string Codigo, string Nome, string Status, bool Excluida,
    bool Usada);

/// <summary>Motivos do relatório da conversão.</summary>
public static class FilialConversaoMotivo
{
    public const string CodigoTamanho = "CODIGO_TAMANHO";
    public const string CodigoRepetido = "CODIGO_REPETIDO";
    public const string DescricaoTamanho = "DESCRICAO_TAMANHO";

    public static string Descricao(string motivo) => motivo switch
    {
        CodigoTamanho => $"Código com mais de {Filial.CodigoMaxLength} caracteres",
        CodigoRepetido => "Código repetido na empresa sem diferenciar maiúsculas",
        DescricaoTamanho => $"Descrição com mais de {Filial.DescricaoMaxLength} caracteres",
        _ => motivo,
    };
}

/// <summary>Item do relatório da conversão (pendência). <c>excluida</c>: a filial excluída logicamente que tem uso.</summary>
public sealed record FilialConversaoItemDto(int Id, int BusinessUnitId, string? EmpresaCodigo, string Codigo, string Nome, string Status, bool Excluida,
    int TamanhoCodigo, int TamanhoDescricao, IReadOnlyList<string> Motivos, IReadOnlyList<string> DescricaoMotivos);

/// <summary>
/// Relatório da conversão: situação (executada ou não), quantas filiais excluídas viram Inativas (<see cref="AConverter"/>), quantas continuam
/// excluídas (repetem o código de outra e não têm uso) e as pendências (a conversão só roda sem elas).
/// </summary>
public sealed record FilialConversaoRelatorioDto(bool ConversaoExecutada, string? ConversaoExecutadaEm, int AConverter, int PermanecemExcluidas,
    IReadOnlyList<FilialConversaoItemDto> Itens);

/// <summary>Resultado da conversão acionada pela Api.</summary>
public sealed record FilialConversaoResultadoDto(int FiliaisConvertidas, int PermaneceramExcluidas, string ExecutadaEm);
