using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Filiais;

namespace Techub.BaseInstalada.Application.Filiais;

/// <summary>
/// Persistência das filiais. As consultas do cadastro já vêm restritas à empresa ativa e sem as excluídas logicamente (filtros globais).
/// </summary>
public interface IFilialRepository
{
    Task<(IReadOnlyList<FilialDto> Items, int Total)> ListAsync(FilialListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Filial rastreada (para alterar), ou nula.</summary>
    Task<Filial?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Já existe filial não excluída (Ativa ou Inativa) com este código na empresa ativa, sem diferenciar maiúsculas (exceto
    /// <paramref name="exceptId"/>)? (FIL-01: único na empresa, inclusive entre inativas.)
    /// </summary>
    Task<bool> ExistsCodigoAsync(string codigo, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ciclos não encerrados (status diferente de Encerrado e Cancelado), não excluídos, da empresa ativa, em que a filial é a de saída da NF
    /// de Envio ou a de entrada da NF de devolução: o total e os primeiros <paramref name="limit"/> pelo código.
    /// </summary>
    Task<(int Total, IReadOnlyList<FilialUsoCicloRow> Items)> ListCiclosNaoEncerradosAsync(int filialId, int limit,
        CancellationToken cancellationToken = default);

    /// <summary>Autocomplete: filiais Ativas da empresa, busca em código, descrição, código de terceiros, CNPJ e cidade, por código.</summary>
    Task<IReadOnlyList<LookupItemDto<FilialLookupMeta>>> LookupAsync(string? search, int limit, CancellationToken cancellationToken = default);

    void Add(Filial filial);

    /// <summary>Registro da trilha acrescentado ao contexto (entra na mesma gravação da filial).</summary>
    void AddAuditLog(AuditLog log);
}

/// <summary>
/// Conversão das filiais atuais (FIL-01), de todas as empresas — só do administrador global. As leituras ignoram os filtros globais (empresa e
/// exclusão lógica); a gravação é um processo de sistema (cada filial grava com a própria empresa).
/// </summary>
public interface IFilialConversaoRepository
{
    /// <summary>Todas as filiais (inclusive excluídas), com o código da empresa e se algum ciclo (mesmo excluído) a referencia.</summary>
    Task<IReadOnlyList<FilialConversaoRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>As filiais informadas, rastreadas, para converter (o escopo passa a processo de sistema).</summary>
    Task<IReadOnlyList<Filial>> ListParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Valor da marca da conversão em <c>system_configs</c> (data e hora), ou nulo se ainda não rodou.</summary>
    Task<string?> FindMarcaAsync(CancellationToken cancellationToken = default);

    void AddMarca(string value);

    void AddAuditLog(AuditLog log);
}
