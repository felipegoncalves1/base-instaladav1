using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Clientes;

/// <summary>
/// Tabela <c>vinculos_clientes</c> (bloco B07 — CLI-04): a ligação da loja (Cliente) com um Projeto e, opcionalmente, com um Contrato desse Projeto,
/// com Vigência Inicial e Final (vazia = indeterminada). O vínculo sem Contrato vale para qualquer Contrato do Projeto. Sem exclusão: a correção do
/// Cliente ou do Projeto é feita encerrando o vínculo (CLI-05) e criando outro. Substitui as ligações antigas <c>cliente_projetos</c> e
/// <c>cliente_contratos</c>, que a CLI-07 converte.
/// </summary>
public partial class VinculoCliente : Entity<int>, IBusinessUnitScoped, IAudited, IVersioned
{
    public int BusinessUnitId { get; set; }

    public int ClienteId { get; set; }

    public int ProjetoId { get; set; }

    /// <summary>Contrato do Projeto, do tipo Contrato (nulo = vínculo no nível do Projeto).</summary>
    public int? ContratoId { get; set; }

    /// <summary>Vigência Inicial (data).</summary>
    public DateTime VigenciaInicial { get; set; }

    /// <summary>Vigência Final (data; nula = indeterminada). No encerramento, a data de encerramento.</summary>
    public DateTime? VigenciaFinal { get; set; }

    /// <summary>Ativo (na inclusão) ou Encerrado (CLI-05, CLI-06 e o encerramento do Projeto).</summary>
    public string Status { get; set; } = VinculoClienteStatus.Ativo;

    /// <summary>
    /// Marca "Encerrado antes do início" [proposta] (CLI-06, AJ-PRJ-01 e AJ-CTR-01): o vínculo encerrado antes de começar fica com a Vigência Final
    /// igual à Inicial e não conta como vínculo vigente em nenhuma data.
    /// </summary>
    public bool EncerradoAntesDoInicio { get; set; }

    /// <summary>Justificativa (até 500): opcional na inclusão; a do encerramento quando encerrado.</summary>
    public string? Justificativa { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// Tabela <c>vinculos_clientes_cobertura</c> (bloco B07 — CLI-05, "Operações simultâneas" [proposta]): uma linha por loja com a versão da cobertura
/// dos ciclos dela. Toda operação que depende da cobertura dos ciclos da loja (inclusão, edição e encerramento do vínculo; inativação do cliente;
/// e, na AJ-BI-01, a inclusão de ciclo) lê a linha antes de conferir e grava a versão seguinte na mesma transação: duas operações simultâneas sobre a
/// mesma loja não passam as duas — a segunda falha na concorrência otimista, confere de novo e é recusada com a lista dos ciclos, na mensagem da
/// própria operação.
/// </summary>
public class VinculoClienteCobertura : IBusinessUnitScoped, IAudited, IVersioned
{
    /// <summary>A loja (chave da linha).</summary>
    public int ClienteId { get; set; }

    public int BusinessUnitId { get; set; }

    public int Version { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Tabela <c>vinculos_clientes_origens</c> (bloco B08 — CLI-07, regras 5 e 6): o identificador de cada ligação antiga (<c>cliente_projetos</c> ou
/// <c>cliente_contratos</c>) que deu origem ao Vínculo de Cliente na conversão. O vínculo resultante da junção de ligações sobrepostas idênticas guarda
/// todas as origens.
/// </summary>
public class VinculoClienteOrigem : Entity<int>, IBusinessUnitScoped, IAudited
{
    public const string ClienteProjetos = "cliente_projetos";
    public const string ClienteContratos = "cliente_contratos";

    public int BusinessUnitId { get; set; }

    public int VinculoClienteId { get; set; }

    /// <summary>A tabela da ligação antiga: <c>cliente_projetos</c> ou <c>cliente_contratos</c>.</summary>
    public string TabelaOrigem { get; set; } = ClienteProjetos;

    /// <summary>O identificador da ligação antiga.</summary>
    public int RegistroOrigemId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
