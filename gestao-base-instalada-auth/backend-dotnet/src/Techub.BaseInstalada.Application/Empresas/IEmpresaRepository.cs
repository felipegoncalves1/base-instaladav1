using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;

namespace Techub.BaseInstalada.Application.Empresas;

/// <summary>Consultas e gravações das empresas (<c>business_units</c>), da trava da situação e da conversão das BUs.</summary>
public interface IEmpresaRepository
{
    /// <summary>Lista paginada (empresas não excluídas, de todas as situações), com o total.</summary>
    Task<(IReadOnlyList<EmpresaListItemDto> Items, int Total)> ListAsync(EmpresaListFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Empresa não excluída, rastreada.</summary>
    Task<BusinessUnit?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Nome do usuário não excluído; nulo = não existe.</summary>
    Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Alguma empresa — inclusive excluída, em qualquer situação — com este código, sem diferenciar maiúsculas (fora a <paramref name="exceptId"/>).</summary>
    Task<bool> CodeTakenAsync(string code, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>Alguma empresa — inclusive excluída — com este CNPJ sem máscara (fora a <paramref name="exceptId"/>).</summary>
    Task<bool> CnpjTakenAsync(string cnpj, int? exceptId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A empresa tem algum registro vinculado (qualquer tabela com <c>business_unit_id</c> apontando para ela, inclusive excluído logicamente —
    /// cadastros, ciclos, anexos, vínculos de usuários), fora as trilhas (<c>audit_logs</c>, <c>domain_events</c>)?
    /// </summary>
    Task<bool> HasLinkedRecordsAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Clientes, Projetos, Contratos e Ativos com situação Ativo e ciclos não encerrados (não excluídos) da empresa.</summary>
    Task<EmpresaTravaContagem> CountActiveRecordsAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Empresas não excluídas (para os relatórios da conversão), pelo id.</summary>
    Task<IReadOnlyList<EmpresaCadastroRow>> ListCadastroAsync(CancellationToken cancellationToken = default);

    /// <summary>Empresas não excluídas que a conversão altera (código fora de maiúsculas ou sem início de vigência), rastreadas.</summary>
    Task<IReadOnlyList<BusinessUnit>> ListParaConversaoAsync(CancellationToken cancellationToken = default);

    /// <summary>Valor da marca da conversão em <c>system_configs</c> (<c>EMPRESAS_CONVERSAO_BU</c>); nulo = a conversão ainda não rodou.</summary>
    Task<string?> FindConversaoMarcaAsync(CancellationToken cancellationToken = default);

    /// <summary>Grava a marca da conversão.</summary>
    void AddConversaoMarca(string value);

    void Add(BusinessUnit businessUnit);

    void AddAuditLog(AuditLog log);
}
