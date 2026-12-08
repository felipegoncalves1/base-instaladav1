// Gerado a partir de catalog.json (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Ciclos;

/// <summary>Tabela <c>base_instalada_ciclos</c>.</summary>
public partial class BaseInstaladaCiclo : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete, IVersioned
{
    public int BusinessUnitId { get; set; }

    public string CicloCodigo { get; set; } = string.Empty;

    public int AtivoId { get; set; }

    public int? ClienteId { get; set; }

    public int? ProjetoId { get; set; }

    public int? ContratoId { get; set; }

    /// <summary>
    /// Aditivo pelo qual o equipamento entrou (bloco B11, ABI-13 — D-004, Q-009): opcional; o ciclo fica sempre no Contrato de origem
    /// (<see cref="ContratoId"/>) e este campo só aceita um Aditivo daquele Contrato.
    /// </summary>
    public int? AditivoId { get; set; }

    public int? LocalidadeId { get; set; }

    public string? IdPricing { get; set; }

    public string? NumeroSerialLogico { get; set; }

    public string Status { get; set; } = "PENDENTE";

    public string? StatusOperacional { get; set; }

    public bool Monitoramento { get; set; } = false;

    public string? MotivoMonitoramento { get; set; }

    public string? NfSaida { get; set; }

    public string? NfSaidaSerie { get; set; }

    public int? FilialSaidaId { get; set; }

    public DateTime? DataNfSaida { get; set; }

    public string? ChaveAcessoNfSaida { get; set; }

    public string? ObservacaoFiscal { get; set; }

    public string? XmlNf { get; set; }

    public string? NfDevolucao { get; set; }

    public string? NfDevolucaoNumero { get; set; }

    public string? NfDevolucaoSerie { get; set; }

    public DateTime? NfDevolucaoDataEmissao { get; set; }

    public string? NfDevolucaoChaveAcesso { get; set; }

    public string? NfDevolucaoXml { get; set; }

    public int? NfDevolucaoFilialEntradaId { get; set; }

    public string? NfDevolucaoObservacao { get; set; }

    public bool TrocaTecnica { get; set; } = false;

    public int? CicloSubstitutoId { get; set; }

    public string? Observacao { get; set; }

    public string? Localizacao { get; set; }

    public decimal? ValorAmortizacao { get; set; }

    public int? ParcelaTotal { get; set; }

    public int? ParcelaAtual { get; set; }

    public decimal? SaldoResidual { get; set; }

    public DateTime DataInicio { get; set; }

    public DateTime? DataAtivacao { get; set; }

    public DateTime? DataPrevistaImplantacao { get; set; }

    public DateTime? DataSolicitacaoDevolucao { get; set; }

    public DateTime? DataDevolucao { get; set; }

    public DateTime? DataCancelamento { get; set; }

    public DateTime? DataEncerramento { get; set; }

    public string? MotivoDevolucao { get; set; }

    public string? MotivoCancelamento { get; set; }

    public string? MotivoEncerramento { get; set; }

    public string? JustificativaTransicao { get; set; }

    public DateTime? UltimoStatusEm { get; set; }

    public int? UltimoStatusPor { get; set; }

    public DateTime? DataFim { get; set; }

    public string Situacao { get; set; } = "ATIVO";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public int? EscopoContratadoItemId { get; set; }

    public int? IntegrationImportId { get; set; }

    public string? OrigemIntegracao { get; set; }

    /// <summary>Versão do ciclo (bloco B10, ABI-14): começa em 1 e soma 1 a cada alteração de dado ou de status.</summary>
    public int Version { get; set; } = 1;

    /// <summary>
    /// Ciclo de origem (bloco B12, ABI-08/ABI-09): o ciclo anterior do mesmo Ativo de que este nasceu — Troca de Endereço, devolução com ciclo novo,
    /// mudança de Contrato ou de Projeto.
    /// </summary>
    public int? CicloOrigemId { get; set; }

    /// <summary>Motivo da movimentação (bloco B12): <see cref="CicloMotivoMovimentacao"/>.</summary>
    public string? MotivoMovimentacao { get; set; }

    /// <summary>Data de Saída da Localidade de Origem (bloco B12, ABI-08): só no destino da Troca de Endereço.</summary>
    public DateTime? DataSaidaLocalidadeOrigem { get; set; }
}
