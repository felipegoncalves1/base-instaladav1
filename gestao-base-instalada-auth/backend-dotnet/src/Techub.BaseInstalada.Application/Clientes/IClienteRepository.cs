using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Application.Clientes;

/// <summary>Palavra da busca única (CLI-03): o texto como digitado e a forma do CNPJ sem máscara (nula quando não sobra letra nem número).</summary>
public sealed record ClienteBuscaPalavra(string Texto, string? Cnpj);

/// <summary>
/// Filtros já resolvidos da listagem (CLI-03): palavras da busca (o cliente precisa ter todas), rede (código do cliente completado ou raiz do CNPJ;
/// <see cref="RedeInvalida"/> = filtro informado fora dos dois formatos, lista vazia), UFs, situação, Projeto/Contrato (com o Projeto do Contrato,
/// <see cref="ContratoProjetoId"/>: o Vínculo de Cliente sem Contrato vale para qualquer Contrato do Projeto), CNPJ e código por parte do valor,
/// ordenação validada.
/// </summary>
public sealed record ClienteListFilter(
    IReadOnlyList<ClienteBuscaPalavra> Palavras,
    string? Status,
    string? Cnpj,
    string? CodigoTerceiros,
    int? ProjetoId,
    int? ContratoId,
    string Sort,
    int Offset,
    int Limit,
    IReadOnlyList<string>? Ufs = null,
    string? RedeCodigo = null,
    string? RedeCnpjRaiz = null,
    bool RedeInvalida = false,
    bool Descending = false,
    int? ContratoProjetoId = null,
    bool SemCodigoTerceiros = false)
{
    /// <summary>Busca de uma palavra só (compatibilidade com quem monta o filtro direto).</summary>
    public string? Search => Palavras.Count == 0 ? null : string.Join(' ', Palavras.Select(p => p.Texto));
}

/// <summary>
/// Persistência dos clientes e vínculos. Toda consulta já vem restrita à empresa ativa e, salvo indicação, sem os excluídos logicamente (filtros
/// globais do Data). As conferências das unicidades e da trava do código consideram também os excluídos (CLI-01/CLI-02: ativos ou inativos).
/// </summary>
public interface IClienteRepository
{
    Task<(IReadOnlyList<ClienteListItemDto> Items, int Total)> ListAsync(ClienteListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Cliente rastreado (para alterar), ou nulo.</summary>
    Task<Cliente?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Cliente da empresa (inclusive excluído) com algum dos códigos informados (exceto <paramref name="exceptId"/>), ou nulo.</summary>
    Task<ClienteCodigoOwner?> FindCodigoTerceirosOwnerAsync(IReadOnlyCollection<string> codigos, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>Endereços em campos dos clientes da empresa (inclusive excluídos) com este CNPJ, exceto <paramref name="exceptId"/>.</summary>
    Task<IReadOnlyList<ClienteEnderecoRow>> ListEnderecosDoCnpjAsync(string cnpj, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>O cliente tem Vínculo de Cliente (CLI-04, bloco B07), em qualquer situação (Ativo ou Encerrado)?</summary>
    Task<bool> HasVinculoAsync(int clienteId, CancellationToken cancellationToken = default);

    /// <summary>O cliente tem ciclo, em qualquer situação (inclusive excluído logicamente)?</summary>
    Task<bool> HasCicloAsync(int clienteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Vínculos de Cliente da loja (CLI-04) em ordem cronológica — Vigência Inicial e cadastro (com <paramref name="restrictToProjetoIds"/>, só os desses
    /// Projetos).
    /// </summary>
    Task<IReadOnlyList<ClienteVinculoDto>> ListVinculosAsync(int clienteId, IReadOnlyCollection<int>? restrictToProjetoIds,
        CancellationToken cancellationToken = default);

    /// <summary>Ciclos (não excluídos) da loja, do mais recente, até <paramref name="limit"/>, e o total (com restrição, só os desses Projetos).</summary>
    Task<(int Total, IReadOnlyList<ClienteCicloDto> Items)> ListCiclosAsync(int clienteId, IReadOnlyCollection<int>? restrictToProjetoIds, int limit,
        CancellationToken cancellationToken = default);

    Task<ContratoRef?> FindContratoAsync(int contratoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Autocomplete: clientes ATIVO da BU, busca opcional (LIKE em razão social, nome fantasia, CNPJ e código de terceiros),
    /// por razão social, até <paramref name="limit"/>.
    /// </summary>
    Task<IReadOnlyList<LookupItemDto<ClienteLookupMeta>>> LookupAsync(string? search, int limit, CancellationToken cancellationToken = default);

    void Add(Cliente cliente);

    /// <summary>Linha da trilha gravada na mesma transação do caso de uso.</summary>
    void AddAuditLog(AuditLog log);
}
