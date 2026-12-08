using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.Application.Projetos;

/// <summary>
/// Persistência dos projetos e dos vínculos com clientes. Toda consulta já vem restrita à empresa ativa e sem os excluídos logicamente (filtros
/// globais) — exceto onde indicado.
/// </summary>
public interface IProjetoRepository
{
    Task<(IReadOnlyList<ProjetoListItemDto> Items, int Total)> ListAsync(ProjetoListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Projeto rastreado (para alterar), ou nulo.</summary>
    Task<Projeto?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Já existe projeto não excluído com este código na empresa, sem diferenciar maiúsculas (exceto <paramref name="exceptId"/>)?</summary>
    Task<bool> ExistsCodigoAsync(string codigo, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>Já existe projeto não excluído com este nome na empresa, sem diferenciar maiúsculas (exceto <paramref name="exceptId"/>)?</summary>
    Task<bool> ExistsNomeAsync(string nome, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>Relacionamentos do projeto (Contratos, ligações com clientes, ciclos e itens de importação), inclusive os excluídos logicamente.</summary>
    Task<ProjetoRelacionamentosDto> CountRelacionamentosAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>Ciclos não excluídos com status diferente de ENCERRADO e CANCELADO (inclusive PENDENTE): o total e os primeiros <paramref name="limit"/>.</summary>
    Task<(int Total, IReadOnlyList<ProjetoCicloAbertoRow> Items)> ListCiclosNaoEncerradosAsync(int projetoId, int limit,
        CancellationToken cancellationToken = default);

    /// <summary>Contratos não excluídos com situação ATIVO, pelo número.</summary>
    Task<IReadOnlyList<ProjetoContratoAtivoRow>> ListContratosAtivosAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>Contratos não excluídos do projeto (detalhe), pelo número.</summary>
    Task<IReadOnlyList<ProjetoContratoDto>> ListContratosAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>Lojas do projeto (AJ-PRJ-01): os Vínculos de Cliente (Ativos e Encerrados) com a loja, o Contrato, a vigência e a situação.</summary>
    Task<IReadOnlyList<ProjetoLojaDto>> ListLojasAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// "Projetos selecionados" do usuário na empresa ativa (abrangência, AJ-USR-02 — até a entrega dela, as linhas PROJECT_RESTRICTED ativas de
    /// <c>user_project_access</c>): os projetos não excluídos, em qualquer situação.
    /// </summary>
    Task<IReadOnlyList<int>> ListAbrangenciaAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Valor da marca de <c>system_configs</c> (conversões), ou nulo.</summary>
    Task<string?> FindMarcaAsync(string key, CancellationToken cancellationToken = default);


    /// <summary>
    /// Autocomplete: projetos ATIVO da BU (com <paramref name="restrictToProjetoIds"/>, só esses; com
    /// <paramref name="clienteId"/>, só os vinculados ao cliente), busca em código, nome e descrição, por código.
    /// </summary>
    Task<IReadOnlyList<LookupItemDto<ProjetoLookupMeta>>> LookupAsync(string? search, int limit, int? clienteId,
        IReadOnlyCollection<int>? restrictToProjetoIds, CancellationToken cancellationToken = default);

    void Add(Projeto projeto);

    void AddAuditLog(AuditLog log);
}

/// <summary>Projeto (de todas as empresas, inclusive excluídos) para os relatórios das conversões.</summary>
public sealed record ProjetoConversaoRow(int Id, int BusinessUnitId, string? EmpresaCodigo, string CodigoProjeto, string NomeProjeto, string? Segmento,
    string Status, bool Excluido, bool TemDataInicio);

/// <summary>
/// Conversões dos projetos atuais (PRJ-01 Segmento e PRJ-03 situações), de todas as empresas: leituras sem os filtros globais; a gravação é um
/// processo de sistema (cada projeto com a própria empresa).
/// </summary>
public interface IProjetoConversaoRepository
{
    Task<IReadOnlyList<ProjetoConversaoRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Os projetos (rastreados, inclusive excluídos) para converter; passa o escopo da requisição a processo de sistema.</summary>
    Task<IReadOnlyList<Projeto>> ListParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    Task<string?> FindMarcaAsync(string key, CancellationToken cancellationToken = default);

    void AddMarca(string key, string value);

    void AddAuditLog(AuditLog log);

    /// <summary>
    /// As regras da PRJ-01 no banco, depois da conversão das situações (o mesmo SQL da migration <c>B03_Projetos</c>): o CHECK das cinco situações,
    /// código até 10 e Data de Início obrigatória para os não excluídos e o índice único do nome. Sem banco relacional (testes), nada.
    /// </summary>
    Task AplicarRegrasNoBancoAsync(CancellationToken cancellationToken = default);
}
