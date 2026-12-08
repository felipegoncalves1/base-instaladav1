using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Eventos;

namespace Techub.BaseInstalada.Application.VinculosClientes;

/// <summary>
/// Persistência do Vínculo de Cliente (bloco B07 — CLI-04, CLI-05 e CLI-06). Toda consulta já vem restrita à empresa ativa (filtro global do Data).
/// A cobertura dos ciclos da loja (<see cref="CoberturaAsync"/>/<see cref="TocarCoberturaAsync"/>) é o token das operações simultâneas: lida no
/// começo da operação, gravada com a versão seguinte na mesma transação.
/// </summary>
public interface IVinculoClienteRepository
{
    /// <summary>Lista da tela (filtros, ordenação e página já resolvidos) e o total.</summary>
    Task<(IReadOnlyList<VinculoClienteRow> Items, int Total)> ListAsync(VinculoClienteListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>O vínculo com os nomes do cliente, do Projeto e do Contrato, ou nulo.</summary>
    Task<VinculoClienteRow?> GetRowAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>O vínculo rastreado (para alterar), ou nulo.</summary>
    Task<VinculoCliente?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Vínculos da loja (rastreados), em ordem de Vigência Inicial; com <paramref name="projetoId"/>, só os desse Projeto; com
    /// <paramref name="somenteAtivos"/>, só os Ativos.
    /// </summary>
    Task<IReadOnlyList<VinculoCliente>> ListDaLojaAsync(int clienteId, int? projetoId, bool somenteAtivos, CancellationToken cancellationToken = default);

    /// <summary>Vínculos Ativos do Projeto (rastreados) — o encerramento e o cancelamento do Projeto os encerram (PRJ-03).</summary>
    Task<IReadOnlyList<VinculoCliente>> ListAtivosDoProjetoAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Vínculos Ativos com o Contrato (rastreados) — o encerramento e o cancelamento do Contrato os encerram (AJ-CTR-01, bloco B08); os vínculos da
    /// loja no nível do Projeto (sem Contrato) não entram.
    /// </summary>
    Task<IReadOnlyList<VinculoCliente>> ListAtivosDoContratoAsync(int contratoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ciclos não encerrados da loja (não excluídos, status diferente de Encerrado e Cancelado), pelo código; com <paramref name="projetoId"/>, só os
    /// desse Projeto. Antes da AJ-BI-01, a loja do ciclo é o <c>cliente_id</c> que estiver no ciclo.
    /// </summary>
    Task<IReadOnlyList<CicloDaLojaRow>> ListCiclosNaoEncerradosAsync(int clienteId, int? projetoId, CancellationToken cancellationToken = default);

    Task<VinculoClienteClienteRef?> FindClienteAsync(int clienteId, CancellationToken cancellationToken = default);

    Task<VinculoClienteProjetoRef?> FindProjetoAsync(int projetoId, CancellationToken cancellationToken = default);

    Task<VinculoClienteContratoRef?> FindContratoAsync(int contratoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clientes para escolha (CLI-04): busca opcional em Razão Social, Nome Fantasia, CNPJ, Código de Terceiros, logradouro e cidade (todas as
    /// palavras); <paramref name="somenteAtivos"/> = só os Ativos; <paramref name="id"/> = só esse cliente (a etiqueta do filtro). Pela Razão Social.
    /// </summary>
    Task<IReadOnlyList<VinculoClienteOpcaoClienteDto>> ListOpcoesClientesAsync(IReadOnlyList<VinculoClienteBuscaPalavra> palavras, bool somenteAtivos,
        int? id, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Projetos da empresa — só os Ativos, ou com <paramref name="todos"/> em qualquer situação (o filtro da lista) — (com
    /// <paramref name="restrictToProjetoIds"/>, só esses), busca opcional por código ou nome, pelo código.
    /// </summary>
    Task<IReadOnlyList<VinculoClienteOpcaoProjetoDto>> ListOpcoesProjetosAsync(string? search, IReadOnlyCollection<int>? restrictToProjetoIds, int limit,
        bool todos = false, CancellationToken cancellationToken = default);

    /// <summary>Contratos do tipo Contrato do Projeto (sem os Aditivos) — só os Ativos, ou com <paramref name="todos"/> em qualquer situação —, pelo número.</summary>
    Task<IReadOnlyList<VinculoClienteOpcaoContratoDto>> ListOpcoesContratosAsync(int projetoId, bool todos = false,
        CancellationToken cancellationToken = default);

    /// <summary>A linha da cobertura da loja, rastreada (criada, ainda não gravada, se a loja ainda não tem).</summary>
    Task<VinculoClienteCobertura> CoberturaAsync(int clienteId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marca a cobertura lida para gravar com a versão seguinte (concorrência otimista contra a versão lida). Chamado depois das conferências e antes
    /// da gravação.
    /// </summary>
    Task TocarCoberturaAsync(VinculoClienteCobertura cobertura, CancellationToken cancellationToken = default);

    /// <summary>Esquece tudo o que o contexto rastreia (para conferir de novo, do banco, depois de uma corrida perdida).</summary>
    void DescartarRastreados();

    void Add(VinculoCliente vinculo);

    /// <summary>Linha da trilha gravada na mesma transação.</summary>
    void AddAuditLog(AuditLog log);

    /// <summary>Evento de domínio (outbox) gravado na mesma transação.</summary>
    void AddEvent(DomainEvent domainEvent);
}
