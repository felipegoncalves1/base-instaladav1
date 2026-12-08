using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.SolicitacoesOe;

/// <summary>
/// Tabela <c>oe_solicitacoes</c> (bloco B13 — ABI-01/ABI-02): a Solicitação de Conciliação aberta no Novo OE, uma por empresa e Nº da solicitação.
/// Guarda a situação na aplicação, a versão vigente (a única que pode ser decidida — ABI-04), a data de abertura no OE (a mesma em todas as versões e a
/// base da contagem de 3 dias) e, copiados da versão vigente, os dados que a fila filtra e agrupa (tipo, Projeto, Contrato, loja, Modelo, o ciclo e o
/// número de série do item principal). Os campos da decisão (<see cref="DecididaPor"/>, <see cref="MotivoDecisao"/>...), do conflito de versão e da
/// resposta ao OE já existem para a ABI-04/ABI-05 preencherem; o recebimento (ABI-01) só grava o conflito Em conciliação e o aviso de reanálise.
/// </summary>
public partial class SolicitacaoOe : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete, IVersioned
{
    public int BusinessUnitId { get; set; }

    /// <summary>Nº da solicitação no OE (único na empresa: o mesmo Nº pode existir em outro Tenant).</summary>
    public string NumeroSolicitacao { get; set; } = string.Empty;

    /// <summary>Tipo da operação da versão vigente (<see cref="SolicitacaoOeTipo"/>).</summary>
    public string TipoOperacao { get; set; } = string.Empty;

    /// <summary>Situação na aplicação (<see cref="SolicitacaoOeSituacao"/>).</summary>
    public string Situacao { get; set; } = SolicitacaoOeSituacao.AguardandoAnalise;

    /// <summary>Versão vigente (a maior recebida).</summary>
    public int VersaoVigente { get; set; }

    /// <summary>Versão decidida (Confirmada ou Recusada — ABI-04); nula enquanto não decidida.</summary>
    public int? VersaoDecidida { get; set; }

    /// <summary>"Aberta em" no OE (horário de São Paulo): a mesma em todas as versões; base da contagem de 3 dias (RN-BI-I03).</summary>
    public DateTime AbertaEm { get; set; }

    public string ResponsavelOeNome { get; set; } = string.Empty;

    public string ResponsavelOeLogin { get; set; } = string.Empty;

    /// <summary>Nº da Troca de Endereço desistida (só na Desistência da Troca de Endereço).</summary>
    public string? SolicitacaoRelacionada { get; set; }

    /// <summary>"Obsoleta — desistência recebida" (Q-060 f): a Troca de Endereço com desistência recebida não pode mais ser confirmada.</summary>
    public bool Obsoleta { get; set; }

    /// <summary>Código do Projeto da solicitação: o dos dados propostos; sem ele, o dos dados cadastrais; sem os dois, o do ciclo do item principal.</summary>
    public string? ProjetoCodigo { get; set; }

    /// <summary>Número do Contrato (dados propostos ou dados cadastrais).</summary>
    public string? NumeroContrato { get; set; }

    /// <summary>Código de Terceiros da loja (dados propostos ou dados cadastrais), no formato <c>CCCCCC/LL</c> quando reconhecido.</summary>
    public string? LojaCodigoTerceiros { get; set; }

    /// <summary>Nome Fantasia da loja informado pelo OE (dados cadastrais).</summary>
    public string? LojaNome { get; set; }

    /// <summary>Part Number do Modelo proposto (Inclusão de ciclo e máquina nova da Troca técnica).</summary>
    public string? ModeloPartNumber { get; set; }

    /// <summary>Número de série (normalizado) do Ativo que a confirmação pode criar (Inclusão de ciclo e máquina nova da Troca técnica).</summary>
    public string? NumeroSerieProposto { get; set; }

    /// <summary>Item principal (o ciclo de origem nas operações de dois ciclos): número de série normalizado.</summary>
    public string? NumeroSerie { get; set; }

    /// <summary>Item principal: identificador do ciclo na aplicação informado pelo OE (sem FK — a validade é conferida na análise, ABI-03).</summary>
    public int? CicloId { get; set; }

    /// <summary>Item principal: ID do Ciclo no OE.</summary>
    public string? IdCicloOe { get; set; }

    /// <summary>Em reanálise: o motivo da recusa da solicitação de que esta depende (ABI-01/ABI-04).</summary>
    public string? MotivoReanalise { get; set; }

    /// <summary>Em reanálise: a solicitação recusada de que esta depende (o link da tela).</summary>
    public int? SolicitacaoRecusadaId { get; set; }

    /// <summary>Conflito de versão (<see cref="SolicitacaoOeConflito"/>): Em conciliação, Conciliado ou Pendente de regularização.</summary>
    public string? ConflitoSituacao { get; set; }

    /// <summary>Resposta ao OE (<see cref="SolicitacaoOeResposta"/>): Aguardando entrega, Aceita pelo middleware, Entregue ao OE ou Falha na entrega.</summary>
    public string? RespostaSituacao { get; set; }

    /// <summary>Evento (<c>domain_events.event_id</c>) da última resposta ao OE (o aviso de reanálise, na ABI-01; as decisões, na ABI-04).</summary>
    public string? RespostaEventoId { get; set; }

    /// <summary>Usuário que decidiu (ABI-04).</summary>
    public int? DecididaPor { get; set; }

    public DateTime? DecididaEm { get; set; }

    /// <summary>Motivo da decisão (o da recusa, que vai para a reanálise das dependentes).</summary>
    public string? MotivoDecisao { get; set; }

    /// <summary>
    /// Bloco B14 (ABI-04): a decisão gravada (<see cref="SolicitacaoOeDecisao"/>: Confirmada ou Recusada). Fica gravada também no Conflito de versão: o
    /// conflito Conciliado devolve a solicitação à situação da decisão.
    /// </summary>
    public string? Decisao { get; set; }

    /// <summary>Bloco B14 (ABI-04): o estado operacional enviado ao OE na decisão (os ciclos envolvidos pelo papel, em JSON — o mesmo da resposta).</summary>
    public string? DecisaoEstadoJson { get; set; }

    /// <summary>Bloco B14 (ABI-04): data e hora da entrega ao OE, confirmada pelo middleware (<c>POST /integracoes/oe/entregas</c>).</summary>
    public DateTime? RespostaEntregueEm { get; set; }

    /// <summary>Bloco B14 (ABI-04): a versão vigente no OE informada no último resultado da conciliação.</summary>
    public int? ConflitoVersaoOe { get; set; }

    /// <summary>Bloco B14 (ABI-04): no resultado não consistente, os campos que divergem (JSON como chegou do middleware).</summary>
    public string? ConflitoDivergenciasJson { get; set; }

    /// <summary>Bloco B14 (ABI-04): o último resultado da conciliação aplicado (a repetição da mesma tentativa não muda nada).</summary>
    public string? ConflitoResultadoJson { get; set; }

    /// <summary>Bloco B14 (ABI-04): quando o conflito mudou pela última vez (resultado da conciliação ou regularização).</summary>
    public DateTime? ConflitoAtualizadoEm { get; set; }

    /// <summary>Bloco B14 (ABI-04): quem registrou a regularização do conflito de versão.</summary>
    public int? RegularizadaPor { get; set; }

    public DateTime? RegularizadaEm { get; set; }

    /// <summary>Bloco B14 (ABI-04): a justificativa da regularização (obrigatória).</summary>
    public string? RegularizacaoJustificativa { get; set; }

    /// <summary>Bloco B15 (ABI-05): o último pedido de correção ao OE — a inconsistência (o que impede a confirmação).</summary>
    public string? CorrecaoInconsistencia { get; set; }

    /// <summary>Bloco B15 (ABI-05): a correção esperada no OE.</summary>
    public string? CorrecaoOQueCorrigir { get; set; }

    /// <summary>Bloco B15 (ABI-05): os campos afetados (seleção entre os campos da solicitação), em JSON (lista de nomes).</summary>
    public string? CorrecaoCamposJson { get; set; }

    /// <summary>Bloco B15 (ABI-05): quem pediu a correção.</summary>
    public int? CorrecaoSolicitadaPor { get; set; }

    public DateTime? CorrecaoSolicitadaEm { get; set; }

    /// <summary>Bloco B15 (ABI-05): a versão vigente chegou depois de um pedido de correção (o indicador "Nova versão após correção").</summary>
    public bool NovaVersaoAposCorrecao { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public int Version { get; set; }
}

/// <summary>
/// Tabela <c>oe_solicitacao_versoes</c> (bloco B13 — ABI-01): cada versão recebida, com o cabeçalho, os dados propostos, os valores anteriores no OE, os
/// dados cadastrais (<c>cadastros</c>) e os documentos em JSON, como chegaram. A chave de idempotência é a empresa (Tenant), o Nº e a versão (índice
/// único); a resposta do primeiro recebimento fica gravada para a repetição receber a mesma.
/// </summary>
public class SolicitacaoOeVersao : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    public int SolicitacaoId { get; set; }

    public string NumeroSolicitacao { get; set; } = string.Empty;

    public int Versao { get; set; }

    /// <summary>Situação da versão (<see cref="SolicitacaoOeVersaoSituacao"/>): Vigente, Substituída ou Conflito de versão.</summary>
    public string SituacaoVersao { get; set; } = SolicitacaoOeVersaoSituacao.Vigente;

    public string TipoOperacao { get; set; } = string.Empty;

    public string ResponsavelOeNome { get; set; } = string.Empty;

    public string ResponsavelOeLogin { get; set; } = string.Empty;

    /// <summary>"Versão registrada em" no OE (horário de São Paulo).</summary>
    public DateTime VersaoRegistradaEm { get; set; }

    /// <summary>Data e hora do recebimento pela aplicação (horário de São Paulo).</summary>
    public DateTime RecebidaEm { get; set; }

    public string? Justificativa { get; set; }

    public string? SolicitacaoRelacionada { get; set; }

    public string DadosPropostosJson { get; set; } = "{}";

    public string? ValoresAnterioresJson { get; set; }

    public string CadastrosJson { get; set; } = "{}";

    public string? DocumentosJson { get; set; }

    /// <summary>Status HTTP da resposta do primeiro recebimento (201 gravada; 409 conflito de versão).</summary>
    public int RespostaStatus { get; set; }

    /// <summary>Resposta do primeiro recebimento (o <c>data</c> do 201 ou os detalhes do 409), devolvida igual na repetição.</summary>
    public string RespostaJson { get; set; } = "{}";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>
/// Tabela <c>oe_solicitacao_itens</c> (bloco B13 — ABI-01): os Ativos e ciclos de cada versão — o ID do Ciclo no OE, o identificador do ciclo na
/// aplicação (quando já existe nela), o número de série (normalizado) e o identificador do Ativo na aplicação (quando o OE o tem), com o papel nas
/// operações de dois ciclos. Os identificadores da aplicação vêm do OE e não têm FK: a validade é conferida na análise (ABI-03).
/// </summary>
public class SolicitacaoOeItem : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    public int SolicitacaoId { get; set; }

    public int VersaoId { get; set; }

    public int Versao { get; set; }

    /// <summary>Ordem do item na versão (a do OE).</summary>
    public int Ordem { get; set; }

    /// <summary>Papel nas operações de dois ciclos (<see cref="SolicitacaoOeItemPapel"/>); nulo nas de um ciclo.</summary>
    public string? Papel { get; set; }

    public string IdCicloOe { get; set; } = string.Empty;

    public int? CicloId { get; set; }

    public string NumeroSerie { get; set; } = string.Empty;

    public int? AtivoId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>
/// Tabela <c>oe_solicitacao_dependencias</c> (bloco B13 — ABI-01): de que solicitações a versão depende ("Depende de") e, na desistência, a Troca de
/// Endereço relacionada. Guarda o Nº (a outra pode ainda não ter chegado); o indicador "Bloqueada por dependência" é calculado na consulta.
/// </summary>
public class SolicitacaoOeDependencia : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    public int SolicitacaoId { get; set; }

    public int VersaoId { get; set; }

    public int Versao { get; set; }

    /// <summary><see cref="SolicitacaoOeDependenciaTipo"/>: Depende de, ou a Troca de Endereço relacionada da desistência.</summary>
    public string Tipo { get; set; } = SolicitacaoOeDependenciaTipo.Dependencia;

    /// <summary>Nº da solicitação de que esta depende.</summary>
    public string NumeroSolicitacao { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}
