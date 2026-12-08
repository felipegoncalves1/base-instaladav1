using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Cadastros;

namespace Techub.BaseInstalada.Application.Cadastros;

/// <summary>
/// Persistência do catálogo de equipamentos da empresa ativa. Toda consulta já vem restrita à empresa ativa e sem os excluídos logicamente (filtros
/// globais) — exceto onde indicado. Desde a CAT-01 a inativação não exclui: o Inativo continua nas consultas.
/// </summary>
public interface ICadastroRepository
{
    // ── Fabricantes, tecnologias e tipos de ativo ──

    Task<(IReadOnlyList<CadastroSimplesListItemDto> Items, int Total)> ListAsync(CadastroTipo tipo, CadastroListFilter filter,
        CancellationToken cancellationToken = default);

    /// <summary>Registro rastreado (para alterar), ou nulo.</summary>
    Task<ICadastroSimples?> GetAsync(CadastroTipo tipo, int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Nomes que contam para a unicidade (CAT-01): os registros não excluídos da empresa (Ativos e Inativos) e, até a conversão da CAT-05, os
    /// excluídos logicamente que têm uso (voltam como Inativos na conversão). O excluído sem uso não conta.
    /// </summary>
    Task<IReadOnlyList<CatalogoRegistroRow>> ListNomesAsync(CadastroTipo tipo, CancellationToken cancellationToken = default);

    /// <summary>Registro da empresa, Ativo e não excluído (opções do Modelo). Id nulo (NaN) = não existe.</summary>
    Task<bool> ExistsAtivoAsync(CadastroTipo tipo, int? id, CancellationToken cancellationToken = default);

    /// <summary>Autocomplete: Ativo da empresa, busca em nome e código de terceiros, por nome, até <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<LookupItemDto<CadastroLookupMeta>>> LookupAsync(CadastroTipo tipo, string? search, int limit,
        CancellationToken cancellationToken = default);

    void Add(ICadastroSimples cadastro);

    // ── Modelos de ativo ──

    /// <summary>Listagem com fabricante (junção interna, mesmo excluído), tecnologia (externa) e tipo (interna, mesmo excluído).</summary>
    Task<(IReadOnlyList<ModeloAtivoDto> Items, int Total)> ListModelosAsync(ModeloAtivoListFilter filter, CancellationToken cancellationToken = default);

    Task<ModeloAtivoDto?> GetModeloDetailAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Modelo rastreado (para alterar), ou nulo.</summary>
    Task<ModeloAtivo?> GetModeloAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Part Number e Código do Produto que contam para a unicidade (CAT-02): os modelos não excluídos da empresa e, até a conversão, os excluídos
    /// com uso.
    /// </summary>
    Task<IReadOnlyList<ModeloChaveRow>> ListChavesModelosAsync(CancellationToken cancellationToken = default);

    /// <summary>Modelo em uso (CAT-02): tem Ativo, em qualquer situação (inclusive o excluído logicamente).</summary>
    Task<bool> ModeloEmUsoAsync(int modeloId, CancellationToken cancellationToken = default);

    /// <summary>Autocomplete de modelos Ativos da empresa (nomes de fabricante/tecnologia/tipo só se não excluídos), por nome.</summary>
    Task<IReadOnlyList<LookupItemDto<ModeloAtivoLookupMeta>>> LookupModelosAsync(ModeloAtivoLookupFilter filter,
        CancellationToken cancellationToken = default);

    void Add(ModeloAtivo modelo);

    // ── Relatório da conversão (CAT-05) da empresa ativa e a trilha da transação ──

    /// <summary>Os quatro cadastros da empresa ativa, inclusive os excluídos logicamente, com o uso de cada um (relatório da CAT-05).</summary>
    Task<(IReadOnlyList<CatalogoSimplesRow> Simples, IReadOnlyList<CatalogoModeloRow> Modelos)> ListConversaoAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Data da conversão do catálogo (marca em <c>system_configs</c>), ou nulo se ainda não rodou.</summary>
    Task<string?> FindMarcaConversaoAsync(CancellationToken cancellationToken = default);

    void AddAuditLog(AuditLog log);
}

/// <summary>
/// Leituras e gravações do catálogo de <b>outras empresas</b> na réplica (CAT-03/CAT-04) — a única exceção ao isolamento por empresa (CTX-06). A
/// implementação é marcada com <c>[ReplicaDoCatalogo]</c>; a gravação em outra empresa só é aceita dentro de <see cref="LiberarGravacao"/>, para a
/// empresa de destino já conferida pela operação.
/// </summary>
public interface ICatalogoReplicaRepository
{
    /// <summary>
    /// Cadastros (Fabricante, Tecnologia ou Tipo de Ativo) das empresas informadas que contam para "já possui" (os não excluídos e, até a conversão,
    /// os excluídos com uso — como Inativos). Só nome, Código de Terceiros e situação.
    /// </summary>
    Task<IReadOnlyList<CatalogoRegistroRow>> ListCadastrosAsync(CadastroTipo tipo, IReadOnlyCollection<int> empresas,
        CancellationToken cancellationToken = default);

    /// <summary>Part Number, Código do Produto e situação dos modelos das empresas informadas (os não excluídos e os excluídos com uso).</summary>
    Task<IReadOnlyList<ModeloChaveRow>> ListModelosAsync(IReadOnlyCollection<int> empresas, CancellationToken cancellationToken = default);

    /// <summary>Libera a gravação na empresa de destino (já conferida) até o descarte do objeto devolvido.</summary>
    IDisposable LiberarGravacao(int empresaDestino);

    void Add(ICadastroSimples cadastro);

    void Add(ModeloAtivo modelo);

    void AddAuditLog(AuditLog log);

    /// <summary>Descarta do contexto o que ficou pendente de uma gravação que falhou (a próxima empresa não leva junto).</summary>
    void DescartarPendentes();
}

/// <summary>
/// Leituras do catálogo de todas as empresas para a conversão da CAT-05 — processo de sistema acionado só pelo administrador global, com as mesmas
/// regras da migração.
/// </summary>
public interface ICatalogoConversaoRepository
{
    Task<(IReadOnlyList<CatalogoSimplesRow> Simples, IReadOnlyList<CatalogoModeloRow> Modelos)> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Os cadastros excluídos que voltam como Inativos, rastreados (o escopo passa a processo de sistema).</summary>
    Task<IReadOnlyList<ICadastroSimples>> ListSimplesParaConverterAsync(CadastroTipo tipo, IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModeloAtivo>> ListModelosParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    Task<string?> FindMarcaAsync(CancellationToken cancellationToken = default);

    void AddMarca(string value);

    void AddAuditLog(AuditLog log);

    /// <summary>O índice único e os tamanhos novos no banco (o mesmo SQL da migração), na transação da conversão; sem banco relacional, nada.</summary>
    Task AplicarRegrasNoBancoAsync(CancellationToken cancellationToken = default);
}
