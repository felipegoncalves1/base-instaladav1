using System.Globalization;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>Os dados de um ciclo que o painel "Conferência para o OE" confere (lidos do banco, sem filtros, pela leitura do painel).</summary>
public sealed record CicloConferenciaDados(
    int CicloId,
    string CicloCodigo,
    string Status,
    int AtivoId,
    int? ClienteId,
    int? ProjetoId,
    int? ContratoId,
    DateTime? DataNfSaida,
    DateTime? DataAtivacao,
    DateTime? DataDevolucao,
    DateTime? DataEncerramento,
    string? AtivoNumeroSerie,
    string? AtivoStatus,
    string? AtivoDescricao,
    string? LojaNome,
    string? LojaCodigoTerceiros,
    string? LojaStatus,
    string? ProjetoCodigo,
    string? ContratoNumero,
    string? ContratoTipo,
    string? ContratoStatus,
    DateTime? ContratoDataFim,
    bool ContratoExcluido,
    int? ContratoPaiId,
    int? AditivoId,
    string? AditivoNumero,
    int? AditivoContratoPaiId,
    bool VinculoVigenteHoje,
    IReadOnlyList<string> OutrosCiclosVigentes);

/// <summary>Para onde ir corrigir um ponto do painel: o ciclo, o Contrato (ou o Aditivo), a loja, o Ativo ou os Vínculos de Clientes da loja.</summary>
public sealed record CicloPendenciaLinkDto(
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("projeto_id")] int? ProjetoId = null);

/// <summary>Um ponto do painel: o código da verificação, o nome dela (como a história escreve), a mensagem e o link para corrigir.</summary>
public sealed record CicloPendenciaOeDto(string Codigo, string Verificacao, string Mensagem, CicloPendenciaLinkDto Link);

/// <summary>Resposta de <c>GET /api/v1/base-instalada/:id/conferencia-oe</c>: o ciclo (código, status, Projeto) e os pontos.</summary>
public sealed record CicloConferenciaOeDto(int CicloId, string CicloCodigo, string Status, int? ProjetoId, string? ProjetoCodigo,
    IReadOnlyList<CicloPendenciaOeDto> Pendencias)
{
    public int Total => Pendencias.Count;
}

/// <summary>Os tipos de link do painel.</summary>
public static class CicloPendenciaLink
{
    public const string Ciclo = "ciclo";
    public const string Contrato = "contrato";
    public const string Cliente = "cliente";
    public const string Ativo = "ativo";
    public const string VinculosClientes = "vinculos_clientes";
}

/// <summary>
/// Painel "Conferência para o OE" (bloco B11, ABI-10, com a verificação da ABI-13): os pontos que deixariam o ciclo inconsistente no OE. O painel
/// é informativo e não bloqueia. Decisão de leitura (ADR-038): o ciclo final (Encerrado ou Cancelado) não tem pendência — as verificações valem
/// para o ciclo não final; "de Ativo em diante" = Ativo, Em movimentação, Em processo de devolução e Devolvido. A consulta da Base Instalada
/// conta os mesmos pontos em SQL (<c>CicloRepository</c>) — a equivalência é conferida nos testes.
/// </summary>
public static class CicloConferenciaOe
{
    public const string ContratoAusente = "CONTRATO_AUSENTE";
    public const string LojaAusente = "LOJA_AUSENTE";
    public const string LojaSemCodigoTerceiros = "LOJA_SEM_CODIGO_TERCEIROS";
    public const string VinculoClienteAusente = "VINCULO_CLIENTE_AUSENTE";
    public const string NumeroSerieAusente = "NUMERO_SERIE_AUSENTE";
    public const string DataImplantacaoAusente = "DATA_IMPLANTACAO_AUSENTE";
    public const string DatasIncoerentes = "DATAS_INCOERENTES";
    public const string ContratoNaoAtivoOuVencido = "CONTRATO_NAO_ATIVO_OU_VENCIDO";
    public const string LojaInativa = "LOJA_INATIVA";
    public const string AtivoForaDeUso = "ATIVO_FORA_DE_USO_COM_CICLO_NAO_FINAL";
    public const string MaisDeUmCicloVigente = "MAIS_DE_UM_CICLO_VIGENTE";
    public const string AditivoSemContratoPai = "ADITIVO_SEM_CONTRATO_PAI";

    /// <summary>O aviso do Aditivo antigo sem Contrato pai (ABI-13).</summary>
    public const string AvisoContratoPai = "Contrato pai obrigatório para a integração com o OE";

    /// <summary>Os pontos do painel, na ordem da tabela da história.</summary>
    public static IReadOnlyList<CicloPendenciaOeDto> Avaliar(CicloConferenciaDados d, DateTime hoje)
    {
        var pontos = new List<CicloPendenciaOeDto>();
        if (CicloStatus.Final(d.Status)) return pontos;
        var deAtivo = CicloStatus.DeAtivoEmDiante.Contains(d.Status);
        var ciclo = new CicloPendenciaLinkDto(CicloPendenciaLink.Ciclo, d.CicloId, d.ProjetoId);
        var ativo = new CicloPendenciaLinkDto(CicloPendenciaLink.Ativo, d.AtivoId);
        var nomeAtivo = string.IsNullOrWhiteSpace(d.AtivoNumeroSerie) ? d.AtivoDescricao ?? $"#{d.AtivoId}" : d.AtivoNumeroSerie;
        void Ponto(string codigo, string verificacao, string mensagem, CicloPendenciaLinkDto link) =>
            pontos.Add(new CicloPendenciaOeDto(codigo, verificacao, mensagem, link));

        if (deAtivo && d.ContratoId is null)
            Ponto(ContratoAusente, "Contrato ausente", "O ciclo de Ativo em diante não tem Contrato.", ciclo);
        if (deAtivo && d.ClienteId is null)
            Ponto(LojaAusente, "Loja ausente", "O ciclo de Ativo em diante não tem Cliente (loja).", ciclo);
        if (deAtivo && d.ClienteId is { } lojaSemCodigo && string.IsNullOrWhiteSpace(d.LojaCodigoTerceiros))
            Ponto(LojaSemCodigoTerceiros, "Loja sem Código de Terceiros", $"A loja {d.LojaNome} não tem Código de Terceiros.",
                new CicloPendenciaLinkDto(CicloPendenciaLink.Cliente, lojaSemCodigo));
        if (d.ClienteId is { } lojaVinculo && d.ProjetoId is not null && !d.VinculoVigenteHoje)
            Ponto(VinculoClienteAusente, "Vínculo de Cliente ausente",
                d.ContratoNumero is { } numero && d.ContratoId is not null
                    ? $"A loja não tem hoje Vínculo de Cliente vigente com o Projeto {d.ProjetoCodigo} e o Contrato {numero}."
                    : $"A loja não tem hoje Vínculo de Cliente vigente com o Projeto {d.ProjetoCodigo}.",
                new CicloPendenciaLinkDto(CicloPendenciaLink.VinculosClientes, lojaVinculo, d.ProjetoId));
        if (deAtivo && string.IsNullOrWhiteSpace(d.AtivoNumeroSerie))
            Ponto(NumeroSerieAusente, "Número de série ausente", "O Ativo do ciclo não tem número de série.", ativo);
        if (deAtivo && d.DataAtivacao is null)
            Ponto(DataImplantacaoAusente, "Data de Implantação ausente", "O ciclo de Ativo em diante não tem Data de Implantação.", ciclo);
        if (CicloDatas.Incoerentes(d.DataNfSaida, d.DataAtivacao, d.DataDevolucao, d.DataEncerramento, hoje))
            Ponto(DatasIncoerentes, "Datas incoerentes", string.Join(" ", MensagensDasDatas(d, hoje)), ciclo);
        if (d.ContratoId is { } contratoId && ContratoForaDeVigor(d.ContratoStatus, d.ContratoExcluido, d.ContratoDataFim, hoje))
            Ponto(ContratoNaoAtivoOuVencido, "Contrato não Ativo ou vencido",
                d.ContratoStatus != ContratoStatus.Ativo || d.ContratoExcluido
                    ? $"O Contrato {d.ContratoNumero} está {ContratoStatus.Label(d.ContratoExcluido ? ContratoStatus.Cancelado : d.ContratoStatus)}."
                    : $"O Contrato {d.ContratoNumero} venceu em {d.ContratoDataFim!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}.",
                new CicloPendenciaLinkDto(CicloPendenciaLink.Contrato, contratoId));
        if (d.ClienteId is { } lojaInativa && d.LojaStatus == ClienteStatus.Inativo)
            Ponto(LojaInativa, "Loja inativa", $"A loja {d.LojaNome} está Inativa.", new CicloPendenciaLinkDto(CicloPendenciaLink.Cliente, lojaInativa));
        if (d.AtivoStatus == AtivoStatus.Baixado)
            Ponto(AtivoForaDeUso, "Ativo fora de uso com ciclo não final",
                $"O Ativo {nomeAtivo} está Baixado e o ciclo não está Encerrado nem Cancelado.", ativo);
        if (CicloStatus.Vigentes.Contains(d.Status) && d.OutrosCiclosVigentes.Count > 0)
            Ponto(MaisDeUmCicloVigente, "Mais de um ciclo vigente",
                $"O Ativo {nomeAtivo} tem outro ciclo vigente: {string.Join(", ", d.OutrosCiclosVigentes)}.", ativo);
        if (d.ContratoId is { } legado && d.ContratoTipo == ContratoTipo.Aditivo && d.ContratoPaiId is null)
            Ponto(AditivoSemContratoPai, "Aditivo sem Contrato pai", $"O Aditivo {d.ContratoNumero} não tem Contrato pai ({AvisoContratoPai}).",
                new CicloPendenciaLinkDto(CicloPendenciaLink.Contrato, legado));
        else if (d.AditivoId is { } aditivoId && d.AditivoContratoPaiId is null)
            Ponto(AditivoSemContratoPai, "Aditivo sem Contrato pai", $"O Aditivo {d.AditivoNumero} não tem Contrato pai ({AvisoContratoPai}).",
                new CicloPendenciaLinkDto(CicloPendenciaLink.Contrato, aditivoId));
        return pontos;
    }

    /// <summary>Contrato com situação diferente de Ativo (ou cancelado, que é excluído logicamente) ou com a data de fim vencida.</summary>
    public static bool ContratoForaDeVigor(string? status, bool excluido, DateTime? dataFim, DateTime hoje) =>
        status != ContratoStatus.Ativo || excluido || (dataFim is { } fim && fim.Date < hoje.Date);

    private static IEnumerable<string> MensagensDasDatas(CicloConferenciaDados d, DateTime hoje)
    {
        if (d.DataNfSaida is { } envio) foreach (var m in CicloDatas.Envio(envio, hoje)) yield return m;
        if (d.DataAtivacao is { } implantacao) foreach (var m in CicloDatas.Implantacao(implantacao, d.DataNfSaida, hoje)) yield return m;
        if (d.DataDevolucao is { } devolucao)
            foreach (var m in CicloDatas.Saida(devolucao, CicloDatas.DataDevolucao, d.DataAtivacao, hoje)) yield return m;
        if (d.DataEncerramento is { } encerramento)
            foreach (var m in CicloDatas.Saida(encerramento, CicloDatas.DataEncerramento, d.DataAtivacao, hoje)) yield return m;
    }
}
