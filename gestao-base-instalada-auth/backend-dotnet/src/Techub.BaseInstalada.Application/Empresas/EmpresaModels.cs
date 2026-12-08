using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Application.Empresas;

/// <summary>Mensagens das histórias EMP-01 a EMP-05 (texto das histórias; as sem texto definido seguem o mesmo estilo).</summary>
public static class EmpresaMessages
{
    // EMP-01 — cadastro
    public const string CampoObrigatorio = "O campo {0} é obrigatório.";
    public const string CampoMaximo = "O campo {0} permite no máximo {1} caracteres.";
    public const string CodigoAlfanumerico = "O campo Código da Empresa aceita apenas letras e números.";
    public const string DataInvalida = "O campo {0} deve ser uma data válida.";
    public const string CodigoRepetido = "Já existe empresa cadastrada com o código informado.";
    public const string CnpjInvalido = "O CNPJ informado é inválido.";
    public const string CnpjRepetido = "Já existe empresa cadastrada com o CNPJ informado.";
    public const string VigenciaInvalida = "A data de fim de vigência deve ser maior ou igual à data de início.";
    public const string AdministradorNaoEncontrado = "O usuário informado como Administrador da Empresa não foi encontrado.";
    public const string Cadastrada = "Empresa cadastrada com sucesso.";

    // EMP-02 — edição
    public const string CodigoTravado = "O código da empresa não pode ser alterado: já existem registros vinculados.";
    public const string EncerradaSomenteLeitura = "Empresa encerrada é somente leitura.";
    public const string ConflitoEdicao = "Este registro foi alterado por outro usuário. Recarregue para continuar.";
    public const string Atualizada = "Empresa atualizada com sucesso.";

    // EMP-03 — situação
    public const string JustificativaObrigatoria = "Informe a justificativa.";
    public const string TransicaoNaoPermitida = "Transição de situação não permitida para a empresa.";
    public const string Trava =
        "A empresa tem cadastros ativos ou ciclos não encerrados e não pode ser {0}: {1} Clientes, {2} Projetos, {3} Contratos, {4} Ativos e {5} ciclos.";
    public const string SituacaoAlterada = "Situação da empresa alterada com sucesso.";

    // EMP-04 — consulta
    public const string NaoEncontrada = "Empresa não encontrada.";
    public const string Listadas = "Empresas carregadas.";
    public const string Carregada = "Empresa carregada.";

    // EMP-05 — conversão e relatórios
    public const string RelatorioCodigo = "Relatório de tamanhos e formatos do código carregado.";
    public const string RelatorioPendencias = "Relatório de pendências do cadastro carregado.";
    public const string ConversaoBloqueada =
        "A conversão das Business Units não foi executada: corrija os códigos listados no relatório de tamanhos e formatos do código.";
    public const string ConversaoJaExecutada = "A conversão das Business Units já foi executada.";
    public const string ConversaoExecutada = "Conversão das Business Units executada com sucesso.";
    public const string RazaoSocialNaoInformada = "Razão Social não informada";
    public const string CnpjNaoInformado = "CNPJ não informado";

    // Erros inesperados (fallback das rotas)
    public const string ListarErro = "Erro ao carregar as empresas.";
    public const string CarregarErro = "Erro ao carregar a empresa.";
    public const string CadastrarErro = "Erro ao cadastrar a empresa.";
    public const string AtualizarErro = "Erro ao atualizar a empresa.";
    public const string SituacaoErro = "Erro ao alterar a situação da empresa.";
    public const string RelatorioErro = "Erro ao carregar o relatório.";
    public const string ConversaoErro = "Erro ao executar a conversão das Business Units.";

    public static string Obrigatorio(string campo) => string.Format(System.Globalization.CultureInfo.InvariantCulture, CampoObrigatorio, campo);

    public static string Maximo(string campo, int n) => string.Format(System.Globalization.CultureInfo.InvariantCulture, CampoMaximo, campo, n);
}

/// <summary>Rótulos dos campos nas mensagens e nomes dos campos no JSON (detalhes do erro por campo).</summary>
public static class EmpresaCampos
{
    public const string Codigo = "Código da Empresa";
    public const string Nome = "Nome da Empresa";
    public const string RazaoSocial = "Razão Social";
    public const string Cnpj = "CNPJ";
    public const string Descricao = "Descrição";
    public const string DataInicio = "Data de Início de Vigência";
    public const string DataFim = "Data de Fim de Vigência";
    public const string Justificativa = "Justificativa";

    public const string CodigoField = "code";
    public const string NomeField = "name";
    public const string RazaoSocialField = "razao_social";
    public const string CnpjField = "cnpj";
    public const string DescricaoField = "descricao";
    public const string DataInicioField = "data_inicio_vigencia";
    public const string DataFimField = "data_fim_vigencia";
    public const string AdministradorField = "administrador_user_id";
    public const string JustificativaField = "justificativa";
    public const string AcaoField = "acao";
}

/// <summary>Linha da lista de empresas (EMP-04): código, nome, razão social, CNPJ, vigência e situação.</summary>
public sealed record EmpresaListItemDto(
    int Id,
    string Code,
    string Name,
    string? RazaoSocial,
    string? Cnpj,
    DateTime? DataInicioVigencia,
    DateTime? DataFimVigencia,
    string Status);

/// <summary>
/// Empresa (detalhe, resposta da inclusão e da edição). <see cref="CodigoEditavel"/>: sem registro vinculado (ou listada no relatório de
/// código antes da conversão — EMP-05); <see cref="CnpjEditavel"/>: CNPJ ainda vazio; <see cref="AcoesSituacao"/>: as ações possíveis na
/// situação atual (EMP-03). A Encerrada não tem nada editável.
/// </summary>
public sealed record EmpresaDto(
    int Id,
    string Code,
    string Name,
    string? RazaoSocial,
    string? Cnpj,
    string? Descricao,
    DateTime? DataInicioVigencia,
    DateTime? DataFimVigencia,
    int? AdministradorUserId,
    string? AdministradorNome,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int Version,
    bool CodigoEditavel,
    bool CnpjEditavel,
    IReadOnlyList<string> AcoesSituacao);

/// <summary>Query da lista: busca única (código ou nome), CNPJ, situações (uma ou várias), página e ordenação.</summary>
public sealed record EmpresaListQuery(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    string? Cnpj = null,
    IReadOnlyList<string>? Status = null,
    string? Sort = null,
    string? Order = null);

/// <summary>Filtros resolvidos da lista (CNPJ sem máscara e em maiúsculas; situações válidas).</summary>
public sealed record EmpresaListFilter(string? Search, string? Cnpj, IReadOnlyList<string> Status, string Sort, bool Descending, int Offset, int Limit);

/// <summary>Corpo da inclusão (POST) e da edição (PUT) da empresa. A situação enviada é ignorada (Ativa na inclusão; muda só pela EMP-03).</summary>
public sealed record EmpresaInput
{
    public string? Code { get; init; }
    public string? Name { get; init; }
    public string? RazaoSocial { get; init; }
    public string? Cnpj { get; init; }
    public string? Descricao { get; init; }
    public string? DataInicioVigencia { get; init; }
    public string? DataFimVigencia { get; init; }
    public int? AdministradorUserId { get; init; }

    /// <summary>Ignorada: a situação muda só pelas ações da EMP-03.</summary>
    public string? Status { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista; ausente ou inválida = grava sem conferir).</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Corpo da mudança de situação: ação (<see cref="EmpresaAcao"/>) e justificativa.</summary>
public sealed record EmpresaSituacaoInput
{
    public string? Acao { get; init; }
    public string? Justificativa { get; init; }
}

/// <summary>Quantidades da trava da inativação e do encerramento (EMP-03).</summary>
public sealed record EmpresaTravaContagem(int Clientes, int Projetos, int Contratos, int Ativos, int Ciclos)
{
    public bool Vazia => Clientes + Projetos + Contratos + Ativos + Ciclos == 0;
}

/// <summary>Empresa não excluída, para os relatórios da conversão (EMP-05).</summary>
public sealed record EmpresaCadastroRow(int Id, string Code, string Name, string Status, string? RazaoSocial, string? Cnpj);

/// <summary>Motivos do relatório de tamanhos e formatos do código.</summary>
public static class CodigoMotivo
{
    public const string Tamanho = "TAMANHO";
    public const string Formato = "FORMATO";
    public const string Repetido = "REPETIDO";

    public static string Descricao(string motivo) => motivo switch
    {
        Tamanho => $"Código com mais de {BusinessUnit.CodigoMaxLength} caracteres",
        Formato => "Código com caractere não alfanumérico",
        Repetido => "Código repetido sem diferenciar maiúsculas",
        _ => motivo,
    };
}

/// <summary>Item do relatório de tamanhos e formatos do código.</summary>
public sealed record CodigoRelatorioItemDto(int Id, string Code, string Name, IReadOnlyList<string> Motivos, IReadOnlyList<string> DescricaoMotivos);

/// <summary>Relatório de tamanhos e formatos do código + situação da conversão.</summary>
public sealed record CodigoRelatorioDto(bool ConversaoExecutada, string? ConversaoExecutadaEm, IReadOnlyList<CodigoRelatorioItemDto> Itens);

/// <summary>Item do relatório de pendências do cadastro (empresa sem Razão Social ou sem CNPJ).</summary>
public sealed record PendenciaCadastroDto(int Id, string Code, string Name, string Status, IReadOnlyList<string> Pendencias);

/// <summary>Resultado da conversão acionada pela Api.</summary>
public sealed record ConversaoResultadoDto(int EmpresasConvertidas, string ExecutadaEm);
