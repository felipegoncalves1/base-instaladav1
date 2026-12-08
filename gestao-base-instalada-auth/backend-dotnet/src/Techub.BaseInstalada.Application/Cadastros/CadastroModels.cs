using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Cadastros;

/// <summary>
/// Um dos cadastros simples do catálogo (CAT-01): tabela (ações da trilha <c>criacao_&lt;tabela&gt;</c>, <c>edicao_&lt;tabela&gt;</c>,
/// <c>inativacao_&lt;tabela&gt;</c>, <c>reativacao_&lt;tabela&gt;</c>), agregado dos eventos, módulo de permissão e os textos da tela e das mensagens.
/// </summary>
public sealed record CadastroTipo(
    string Table,
    string Aggregate,
    string Module,
    string Rotulo,
    string Singular,
    bool Feminino)
{
    public static readonly CadastroTipo Fabricantes = new("fabricantes", "fabricante", "fabricantes", "Fabricante", "fabricante", false);
    public static readonly CadastroTipo Tecnologias = new("tecnologias", "tecnologia", "tecnologias", "Tecnologia", "tecnologia", true);
    public static readonly CadastroTipo TiposAtivo = new("tipos_ativo", "tipo_ativo", "tipos_ativo", "Tipo de Ativo", "tipo de ativo", false);

    public static readonly IReadOnlyList<CadastroTipo> All = [Fabricantes, Tecnologias, TiposAtivo];

    private string Artigo => Feminino ? "a" : "o";

    /// <summary>"Já existe fabricante cadastrado com este nome." (CAT-01).</summary>
    public string NomeRepetido => $"Já existe {Singular} cadastrad{Artigo} com este nome.";

    /// <summary>"Transição de situação não permitida para o fabricante." (CAT-01).</summary>
    public string TransicaoNaoPermitida => $"Transição de situação não permitida para {Artigo} {Singular}.";

    /// <summary>"(já possui fabricante com este nome)" — empresa de destino desabilitada na réplica (CAT-03).</summary>
    public string JaPossui => $"(já possui {Singular} com este nome)";

    /// <summary>A réplica só aceita o cadastro de origem Ativo (CAT-03).</summary>
    public string OrigemInativa => $"{(Feminino ? "A" : "O")} {Singular} está Inativ{Artigo} e não pode ser replicad{Artigo}.";

    /// <summary>Dependência do Modelo Inativa no destino (CAT-04): "Fabricante inativo no destino".</summary>
    public string InativoNoDestino => $"{Rotulo} inativ{Artigo} no destino";

    /// <summary>Dependência com Código de Terceiros diferente no destino (CAT-04).</summary>
    public string CodigoDiferenteNoDestino => $"{Rotulo} com Código de Terceiros diferente no destino";

    /// <summary>Falta a permissão de incluir a dependência no destino (CAT-04).</summary>
    public string SemPermissaoNoDestino => $"Sem permissão para incluir {Rotulo} no destino";

    /// <summary>"cria Fabricante X" (o "(cria Fabricante X)" da prévia, CAT-04).</summary>
    public string Cria(string nome) => $"cria {Rotulo} {nome}";

    /// <summary>Registro novo (vazio) da tabela.</summary>
    public ICadastroSimples Novo() => Table switch
    {
        "fabricantes" => new Fabricante(),
        "tecnologias" => new Tecnologia(),
        "tipos_ativo" => new TipoAtivo(),
        _ => throw new InvalidOperationException($"Cadastro desconhecido: {Table}."),
    };

    public static CadastroTipo? FromTable(string table) => All.FirstOrDefault(t => t.Table == table);
}

/// <summary>Mensagens do catálogo de equipamentos (Épico 3).</summary>
public static class CadastroMessages
{
    public const string NotFound = "Registro não encontrado.";
    public const string ModeloNotFound = "Modelo de ativo não encontrado.";

    private const string CampoObrigatorio = "O campo {0} é obrigatório.";
    private const string CampoMaximo = "O campo {0} permite no máximo {1} caracteres.";

    public const string Nome = "Nome";
    public const string CodigoTerceiros = "Código de Terceiros";
    public const string Fabricante = "Fabricante";
    public const string Tecnologia = "Tecnologia de Equipamento";
    public const string TipoAtivo = "Tipo de Ativo";
    public const string PartNumber = "Part Number";
    public const string CodigoProduto = "Código do Produto";
    public const string Descricao = "Descrição";
    public const string Justificativa = "Justificativa";

    // CAT-01 — inativação e reativação
    public const string JustificativaObrigatoria = "Informe a justificativa.";

    // CAT-02 — Modelo
    public const string PartNumberObrigatorio = "O campo Part Number é obrigatório.";
    public const string CodigoProdutoObrigatorio = "O campo Código do Produto é obrigatório.";
    public const string PartNumberRepetido = "Já existe modelo com este Part Number na empresa.";
    public const string CodigoProdutoRepetido = "Já existe modelo com este Código do Produto na empresa.";
    public const string PartNumberImutavel = "O Part Number não pode ser alterado.";
    public const string ModeloEmUso = "O modelo está em uso e não pode trocar Fabricante, Tecnologia nem Tipo de Ativo.";
    public const string CodigoProdutoEmUso = "O modelo está em uso e não pode trocar o Código do Produto.";
    public const string ModeloTransicaoNaoPermitida = "Transição de situação não permitida para o modelo.";
    public const string FabricanteInvalido = "Fabricante não encontrado, inativo ou de outra empresa.";
    public const string TecnologiaInvalida = "Tecnologia não encontrada, inativa ou de outra empresa.";
    public const string TipoAtivoInvalido = "Tipo de ativo não encontrado, inativo ou de outra empresa.";

    // CAT-03/CAT-04 — réplica
    public const string ReplicaForaDaAdministracao = "Empresa fora da sua administração.";
    public const string ReplicaEmpresaIndisponivel = "A empresa não está disponível para a réplica.";
    public const string ReplicaFalha = "Não foi possível gravar nesta empresa.";
    public const string ReplicaSemEmpresas = "Selecione ao menos uma empresa de destino.";
    public const string ModeloOrigemInativo = "O modelo está Inativo e não pode ser replicado.";
    public const string ModeloOrigemIncompleto = "O modelo precisa ter Part Number e Código do Produto para ser replicado.";
    public const string ReplicaPartNumberExiste = "Part Number já existe";
    public const string ReplicaPartNumberExisteInativo = "Part Number já existe, porém inativo";
    public const string ReplicaCodigoProdutoExiste = "Código do Produto já existe";
    public const string ReplicaDependenciasNaoConfirmadas = "Confirme a criação das dependências que faltam no destino.";
    public const string NenhumaOutraEmpresa = "Nenhuma outra empresa tem este cadastro.";

    // CAT-05 — conversão
    public const string RelatorioConversao = "Relatório de verificação do catálogo carregado.";
    public const string RelatorioErro = "Erro ao carregar o relatório de verificação do catálogo.";
    public const string ConversaoBloqueada =
        "A conversão do catálogo não foi executada: corrija as pendências listadas no relatório de verificação.";
    public const string ConversaoJaExecutada = "A conversão do catálogo já foi executada.";
    public const string ConversaoExecutada = "Conversão do catálogo executada com sucesso.";
    public const string ConversaoErro = "Erro ao executar a conversão do catálogo.";
    public const string JustificativaConversao = "Conversão CAT-05: cadastro excluído logicamente passa a Inativo.";

    public static string Obrigatorio(string campo) => string.Format(CultureInfo.InvariantCulture, CampoObrigatorio, campo);

    public static string Maximo(string campo, int max) => string.Format(CultureInfo.InvariantCulture, CampoMaximo, campo, max);
}

/// <summary>Campos do JSON (o <c>field</c> dos erros).</summary>
public static class CadastroCampos
{
    public const string Nome = "nome";
    public const string CodigoTerceiros = "codigo_terceiros";
    public const string FabricanteId = "fabricante_id";
    public const string TecnologiaId = "tecnologia_id";
    public const string TipoAtivoId = "tipo_ativo_id";
    public const string PartNumber = "part_number";
    public const string CodigoProduto = "codigo_produto";
    public const string Descricao = "descricao";
    public const string Justificativa = "justificativa";
}

/// <summary>Linha da listagem e detalhe de Fabricante, Tecnologia e Tipo de Ativo.</summary>
public sealed record CadastroSimplesListItemDto(int Id, int BusinessUnitId, string Nome, string? CodigoTerceiros, string Status,
    DateTime CreatedAt, DateTime UpdatedAt)
{
    public static CadastroSimplesListItemDto From(ICadastroSimples c) =>
        new(c.Id, c.BusinessUnitId, c.Nome, c.CodigoTerceiros, c.Status, c.CreatedAt, c.UpdatedAt);
}

/// <summary>Resposta da inclusão: o id e, com "Replicar também para" (CAT-03), o resultado por empresa.</summary>
public sealed record CadastroCriadoDto(
    int Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CatalogoReplicaResultadoDto>? Replica = null);

/// <summary>
/// Modelo com Fabricante, Tecnologia e Tipo de Ativo (nome, Código de Terceiros e situação — a tela mostra "(inativo)" no valor gravado e
/// Inativo) e o Código do Produto (CAT-02; a coluna <c>codigo_terceiros</c>).
/// </summary>
public sealed record ModeloAtivoDto(
    int Id,
    int BusinessUnitId,
    int FabricanteId,
    string? FabricanteNome,
    string? FabricanteCodigoTerceiros,
    string? FabricanteStatus,
    int? TecnologiaId,
    string? TecnologiaNome,
    string? TecnologiaCodigoTerceiros,
    string? TecnologiaStatus,
    int TipoAtivoId,
    string? TipoAtivoNome,
    string? TipoAtivoCodigoTerceiros,
    string? TipoAtivoStatus,
    string Nome,
    string? PartNumber,
    string? CodigoProduto,
    string? Descricao,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>O que trava a edição do Modelo (nulo = editável), com o motivo para a tela (CAT-02).</summary>
public sealed record ModeloTravasDto(string? PartNumber, string? CodigoProduto, string? Relacoes);

/// <summary>Detalhe do Modelo: o <see cref="ModeloAtivoDto"/>, se está em uso (tem Ativo, em qualquer situação) e as travas da edição.</summary>
public sealed record ModeloAtivoDetailDto(
    int Id,
    int BusinessUnitId,
    int FabricanteId,
    string? FabricanteNome,
    string? FabricanteCodigoTerceiros,
    string? FabricanteStatus,
    int? TecnologiaId,
    string? TecnologiaNome,
    string? TecnologiaCodigoTerceiros,
    string? TecnologiaStatus,
    int TipoAtivoId,
    string? TipoAtivoNome,
    string? TipoAtivoCodigoTerceiros,
    string? TipoAtivoStatus,
    string Nome,
    string? PartNumber,
    string? CodigoProduto,
    string? Descricao,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    bool EmUso,
    ModeloTravasDto Travas)
{
    public static ModeloAtivoDetailDto From(ModeloAtivoDto m, bool emUso, ModeloTravasDto travas) =>
        new(m.Id, m.BusinessUnitId, m.FabricanteId, m.FabricanteNome, m.FabricanteCodigoTerceiros, m.FabricanteStatus, m.TecnologiaId,
            m.TecnologiaNome, m.TecnologiaCodigoTerceiros, m.TecnologiaStatus, m.TipoAtivoId, m.TipoAtivoNome, m.TipoAtivoCodigoTerceiros,
            m.TipoAtivoStatus, m.Nome, m.PartNumber, m.CodigoProduto, m.Descricao, m.Status, m.CreatedAt, m.UpdatedAt, emUso, travas);
}

/// <summary>Query string da listagem dos cadastros simples (page/pageSize já lidos com <c>parseInt</c>).</summary>
public sealed record CadastroListQuery(int? Page = null, int? PageSize = null, string? Search = null, string? Status = null, string? Sort = null);

/// <summary>Query string da listagem de modelos (filtros por fabricante, tecnologia e tipo com <c>parseInt</c>).</summary>
public sealed record ModeloAtivoListQuery(int? Page = null, int? PageSize = null, string? Search = null, string? Status = null,
    string? Sort = null, int? FabricanteId = null, int? TecnologiaId = null, int? TipoAtivoId = null);

/// <summary>Filtros resolvidos da listagem dos cadastros simples.</summary>
public sealed record CadastroListFilter(string? Search, string? Status, string Sort, int Offset, int Limit);

/// <summary>Filtros resolvidos da listagem de modelos.</summary>
public sealed record ModeloAtivoListFilter(string? Search, string? Status, int? FabricanteId, int? TecnologiaId, int? TipoAtivoId,
    string Sort, int Offset, int Limit);

/// <summary>Corpo do POST dos cadastros simples; <see cref="ReplicarPara"/> = "Replicar também para" (CAT-03).</summary>
public sealed record CadastroSimplesCreateInput
{
    public string? Nome { get; init; }
    public string? CodigoTerceiros { get; init; }
    public IReadOnlyList<int>? ReplicarPara { get; init; }
}

/// <summary>Corpo do PUT/PATCH dos cadastros simples (só os campos enviados; a situação enviada é ignorada — muda só pelas ações).</summary>
public sealed record CadastroSimplesUpdateInput
{
    public Optional<string?> Nome { get; init; }
    public Optional<string?> Status { get; init; }
    public Optional<string?> CodigoTerceiros { get; init; }
}

/// <summary>Corpo da inativação e da reativação.</summary>
public sealed record CatalogoSituacaoInput
{
    public string? Justificativa { get; init; }
}

/// <summary>Corpo do POST de modelos (ids lidos como o <c>parseInt</c> do Node).</summary>
public sealed record ModeloAtivoCreateInput
{
    public JsonElement? FabricanteId { get; init; }
    public JsonElement? TecnologiaId { get; init; }
    public JsonElement? TipoAtivoId { get; init; }
    public string? Nome { get; init; }
    public string? PartNumber { get; init; }
    public string? CodigoProduto { get; init; }
    public string? Descricao { get; init; }
}

/// <summary>Corpo do PUT/PATCH de modelos (só os campos enviados; a situação enviada é ignorada).</summary>
public sealed record ModeloAtivoUpdateInput
{
    public Optional<JsonElement?> FabricanteId { get; init; }
    public Optional<JsonElement?> TecnologiaId { get; init; }
    public Optional<JsonElement?> TipoAtivoId { get; init; }
    public Optional<string?> Nome { get; init; }
    public Optional<string?> PartNumber { get; init; }
    public Optional<string?> CodigoProduto { get; init; }
    public Optional<string?> Descricao { get; init; }
    public Optional<string?> Status { get; init; }
}

/// <summary><c>meta</c> dos lookups de fabricantes, tecnologias e tipos de ativo.</summary>
public sealed record CadastroLookupMeta(string? CodigoTerceiros);

/// <summary><c>meta</c> do lookup de modelos de ativo (o Código do Produto continua em <c>codigo_terceiros</c> para as telas que já o leem).</summary>
public sealed record ModeloAtivoLookupMeta(
    string? Fabricante,
    int FabricanteId,
    string? FabricanteCodigoTerceiros,
    string? Tecnologia,
    int? TecnologiaId,
    string? TecnologiaCodigoTerceiros,
    string? TipoAtivo,
    int TipoAtivoId,
    string? TipoAtivoCodigoTerceiros,
    string? PartNumber,
    string? CodigoTerceiros);

/// <summary>Filtros do lookup de modelos (ids já lidos com <c>Number</c>; 0/NaN = sem filtro).</summary>
public sealed record ModeloAtivoLookupFilter(string? Search, int Limit, int? FabricanteId, int? TecnologiaId, int? TipoAtivoId);

// ── Réplica (CAT-03/CAT-04) ──────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Resultados da réplica por empresa de destino (CAT-03).</summary>
public static class ReplicaResultado
{
    public const string Criado = "criado";
    public const string Impedido = "impedido";
    public const string NaoPermitido = "nao_permitido";
    public const string Negado = "negado";
    public const string Falha = "falha";
}

/// <summary>Empresa de destino na lista da réplica: habilitada ou desabilitada com o motivo.</summary>
public sealed record CatalogoDestinoDto(int BusinessUnitId, string Codigo, string Nome, bool Habilitada, string? Motivo);

/// <summary>Resultado da réplica numa empresa: criado (com o id novo e as dependências criadas), impedido, não permitido, negado ou falha.</summary>
public sealed record CatalogoReplicaResultadoDto(int BusinessUnitId, string? Codigo, string? Nome, string Resultado, string? Motivo, int? Id,
    IReadOnlyList<string> Criados);

/// <summary>Corpo do POST da réplica: as empresas marcadas e, no Modelo, a confirmação da criação das dependências.</summary>
public sealed record CatalogoReplicarInput
{
    public IReadOnlyList<int>? Empresas { get; init; }
    public bool ConfirmarDependencias { get; init; }
}

/// <summary>Outra empresa disponível para o usuário com o mesmo cadastro ("Empresas com este cadastro", CAT-03).</summary>
public sealed record CatalogoEmpresaDto(int BusinessUnitId, string Codigo, string Nome);

/// <summary>Prévia da réplica do Modelo numa empresa (CAT-04): disponível (com as dependências que cria) ou impedida (com os motivos).</summary>
public sealed record ModeloReplicaPreviaDto(int BusinessUnitId, string Codigo, string Nome, bool Disponivel, IReadOnlyList<string> Impedimentos,
    IReadOnlyList<string> Cria);

/// <summary>Cadastro do catálogo numa empresa (lido pela réplica): id, empresa, nome, Código de Terceiros e situação.</summary>
public sealed record CatalogoRegistroRow(int Id, int BusinessUnitId, string Nome, string? CodigoTerceiros, string Status);

/// <summary>Chaves do Modelo numa empresa (lidas pela réplica): Part Number, Código do Produto e situação.</summary>
public sealed record ModeloChaveRow(int Id, int BusinessUnitId, string? PartNumber, string? CodigoProduto, string Status);

/// <summary>Empresa candidata da réplica (as Ativas do usuário, menos a ativa).</summary>
public sealed record CatalogoEmpresaCandidata(int BusinessUnitId, string Codigo, string Nome, string Status, bool TemVinculo);

// ── Conversão (CAT-05) ───────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Cadastro simples para o relatório da conversão: com a empresa, se está excluído logicamente e se tem uso (Modelo, Ativo, item de integração).</summary>
public sealed record CatalogoSimplesRow(string Cadastro, int Id, int BusinessUnitId, string? EmpresaCodigo, string Nome, string Status, bool Excluido,
    bool Usado);

/// <summary>Modelo para o relatório da conversão: com a empresa, se está excluído logicamente e se tem uso (Ativo, item de integração).</summary>
public sealed record CatalogoModeloRow(int Id, int BusinessUnitId, string? EmpresaCodigo, string Nome, string? PartNumber, string? CodigoProduto,
    string Status, bool Excluido, bool Usado);

/// <summary>Item do relatório: o cadastro (tabela), o registro e os motivos (códigos e descrições).</summary>
public sealed record CatalogoConversaoItemDto(string Cadastro, int Id, int BusinessUnitId, string? EmpresaCodigo, string Nome, string? PartNumber,
    string? CodigoProduto, string Status, bool Excluido, IReadOnlyList<string> Motivos, IReadOnlyList<string> DescricaoMotivos);

/// <summary>Relatório de verificação do catálogo (CAT-05): situação, as contagens, as pendências (a conversão só roda sem elas) e os casos.</summary>
public sealed record CatalogoConversaoRelatorioDto(bool ConversaoExecutada, string? ConversaoExecutadaEm, int AConverter, int PermanecemExcluidos,
    IReadOnlyList<CatalogoConversaoItemDto> Pendencias, IReadOnlyList<CatalogoConversaoItemDto> Casos);

/// <summary>Resultado da conversão acionada pela Api.</summary>
public sealed record CatalogoConversaoResultadoDto(int CadastrosConvertidos, int PermaneceramExcluidos, string ExecutadaEm);

/// <summary>Motivos e casos do relatório da conversão do catálogo.</summary>
public static class CatalogoConversaoMotivo
{
    public const string NomeRepetido = "NOME_REPETIDO";
    public const string NomeTamanho = "NOME_TAMANHO";
    public const string PartNumberNaoInformado = "PART_NUMBER_NAO_INFORMADO";
    public const string CodigoProdutoNaoInformado = "CODIGO_PRODUTO_NAO_INFORMADO";
    public const string PartNumberRepetido = "PART_NUMBER_REPETIDO";
    public const string CodigoProdutoRepetido = "CODIGO_PRODUTO_REPETIDO";
    public const string PartNumberTamanho = "PART_NUMBER_TAMANHO";
    public const string CodigoProdutoTamanho = "CODIGO_PRODUTO_TAMANHO";

    public const string ExcluidoInativo = "EXCLUIDO_INATIVO";

    /// <summary>Motivos que liberam a correção do Part Number na edição antes da conversão (CAT-02).</summary>
    public static readonly IReadOnlySet<string> DoPartNumber = new HashSet<string> { PartNumberNaoInformado, PartNumberRepetido, PartNumberTamanho };

    /// <summary>Motivos que liberam o preenchimento e a correção do Código do Produto no Modelo em uso antes da conversão (CAT-02).</summary>
    public static readonly IReadOnlySet<string> DoCodigoProduto = new HashSet<string> { CodigoProdutoNaoInformado, CodigoProdutoRepetido, CodigoProdutoTamanho };

    public static string Descricao(string motivo) => motivo switch
    {
        NomeRepetido => "Nome repetido na empresa pela forma normalizada",
        NomeTamanho => $"Nome acima de {CatalogoRegras.NomeMaxLength} caracteres",
        PartNumberNaoInformado => "Part Number não informado",
        CodigoProdutoNaoInformado => "Código de Terceiros não informado",
        PartNumberRepetido => "Part Number repetido na empresa",
        CodigoProdutoRepetido => "Código de Terceiros repetido na empresa",
        PartNumberTamanho => $"Part Number acima de {CatalogoRegras.PartNumberMaxLength} caracteres",
        CodigoProdutoTamanho => $"Código de Terceiros acima de {CatalogoRegras.CodigoProdutoMaxLength} caracteres",
        ExcluidoInativo => "Excluído logicamente: passa a Inativo e volta às consultas",
        _ => motivo,
    };
}
