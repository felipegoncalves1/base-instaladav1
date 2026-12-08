using System.Globalization;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>Uma NF corrigida (número, série, data de emissão "AAAA-MM-DD" e chave de acesso); o que vier nulo não muda.</summary>
public sealed record NfCorrigida(string? Numero, string? Serie, string? DataEmissao, string? ChaveAcesso);

/// <summary>
/// Bloco B14 (ABI-04): a Correção de dados do ciclo confirmada por Solicitação de Conciliação — os campos que o OE corrige (Data de Envio, NF de Envio
/// e o XML, Data de Implantação, Data da Solicitação de Devolução, Data de Devolução, NF de devolução e o XML). O que vier nulo não muda. O número de
/// série é do Ativo (corrigido pela alteração do Ativo, não aqui).
/// </summary>
public sealed record CorrecaoCicloInput
{
    public string? DataEnvio { get; init; }
    public NfCorrigida? NfEnvio { get; init; }
    public string? XmlNfEnvio { get; init; }
    public string? DataImplantacao { get; init; }
    public string? DataSolicitacaoDevolucao { get; init; }
    public string? DataDevolucao { get; init; }
    public NfCorrigida? NfDevolucao { get; init; }
    public string? XmlNfDevolucao { get; init; }

    /// <summary>Só a NF de devolução e a Data de Devolução (a correção aceita no ciclo Encerrado ou Cancelado — ABI-03/ABI-04).</summary>
    public bool SoDevolucao => DataEnvio is null && NfEnvio is null && XmlNfEnvio is null && DataImplantacao is null && DataSolicitacaoDevolucao is null;
}

public sealed partial class CicloService
{
    /// <summary>Data da Solicitação de Devolução (as mensagens da correção).</summary>
    public const string DataSolicitacaoDevolucaoRotulo = "Data da Solicitação de Devolução";

    private static readonly string[] CamposNfDevolucao =
        ["nf_devolucao", "nf_devolucao_numero", "nf_devolucao_serie", "nf_devolucao_data_emissao", "nf_devolucao_chave_acesso", "nf_devolucao_xml"];

    /// <summary>"O ciclo {código} está {Encerrado|Cancelado}." (ABI-03, verificação "Ciclo encerrado").</summary>
    public static string CicloEncerradoMensagem(string codigo, string status) => $"O ciclo {codigo} está {CicloStatus.LabelOrSelf(status)}.";

    /// <summary>
    /// A correção dos dados do ciclo pela Solicitação de Conciliação (ABI-04, "Correção de dados"): as mesmas regras da edição — chave de acesso com 44
    /// dígitos, a Data de Implantação só de Ativo em diante e a coerência das datas (ABI-10) —, a versão do ciclo somada, um evento
    /// (<c>ciclo.dados_fiscais_alterados</c> ou <c>ciclo.alterado</c>, com o XML quando a NF muda) e a trilha <c>edicao_ciclo</c> com a operação. No ciclo
    /// Encerrado ou Cancelado, só a NF de devolução e a Data de Devolução, sem mudar o status. Sem mudança de fato, nada é gravado.
    /// </summary>
    public async Task<Result> CorrigirDadosAsync(int id, CorrecaoCicloInput input, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;
        if (ciclo.Situacao == CicloSituacao.Encerrado && !input.SoDevolucao) return Error.Validation(CicloEncerradoMensagem(ciclo.CicloCodigo, ciclo.Status));

        var updates = new AuditValues();
        var erros = new List<CampoInvalido>();
        string? Data(string? texto, string campo, string rotulo)
        {
            if (texto is null) return null;
            if (Comum.NodeDates.ParseFilter(texto) is not { } dia)
            {
                erros.Add(new CampoInvalido(campo, $"{rotulo}: data inválida."));
                return null;
            }
            return dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        if (input.NfEnvio is { } nfEnvio)
        {
            if (BaseInstaladaCiclo.TextoOuNulo(nfEnvio.Numero) is { } numero) updates["nf_saida"] = numero;
            if (BaseInstaladaCiclo.TextoOuNulo(nfEnvio.Serie) is { } serie) updates["nf_saida_serie"] = serie;
            if (BaseInstaladaCiclo.TextoOuNulo(nfEnvio.ChaveAcesso) is { } chave)
            {
                if (CicloValues.Digits(chave) != 44) erros.Add(new CampoInvalido("chave_acesso_nf_saida", CicloMessages.ChaveAcessoInvalida));
                else updates["chave_acesso_nf_saida"] = chave;
            }
            if (input.DataEnvio is null && Data(nfEnvio.DataEmissao, "data_nf_saida", CicloDatas.DataEnvio) is { } emissao) updates["data_nf_saida"] = emissao;
        }
        if (Data(input.DataEnvio, "data_nf_saida", CicloDatas.DataEnvio) is { } envio) updates["data_nf_saida"] = envio;
        if (BaseInstaladaCiclo.TextoOuNulo(input.XmlNfEnvio) is { } xmlEnvio) updates["xml_nf"] = xmlEnvio;
        if (input.DataImplantacao is not null)
        {
            if (!CicloStatus.DeAtivoEmDiante.Contains(ciclo.Status)) erros.Add(new CampoInvalido("data_ativacao", CicloMessages.DataImplantacaoAntesDoAtivo));
            else if (Data(input.DataImplantacao, "data_ativacao", CicloDatas.DataImplantacao) is { } implantacao) updates["data_ativacao"] = implantacao;
        }
        if (Data(input.DataSolicitacaoDevolucao, "data_solicitacao_devolucao", DataSolicitacaoDevolucaoRotulo) is { } solicitacao)
            updates["data_solicitacao_devolucao"] = solicitacao;
        if (Data(input.DataDevolucao, "data_devolucao", CicloDatas.DataDevolucao) is { } devolucao) updates["data_devolucao"] = devolucao;
        if (input.NfDevolucao is { } nfDevolucao)
        {
            if (BaseInstaladaCiclo.TextoOuNulo(nfDevolucao.Numero) is { } numero) updates["nf_devolucao_numero"] = numero;
            if (BaseInstaladaCiclo.TextoOuNulo(nfDevolucao.Serie) is { } serie) updates["nf_devolucao_serie"] = serie;
            if (Data(nfDevolucao.DataEmissao, "nf_devolucao_data_emissao", "Data de emissão da NF de devolução") is { } emissao)
                updates["nf_devolucao_data_emissao"] = emissao;
            if (BaseInstaladaCiclo.TextoOuNulo(nfDevolucao.ChaveAcesso) is { } chave) updates["nf_devolucao_chave_acesso"] = chave;
        }
        if (BaseInstaladaCiclo.TextoOuNulo(input.XmlNfDevolucao) is { } xmlDevolucao) updates["nf_devolucao_xml"] = xmlDevolucao;
        if (erros.Count > 0) return Campos(erros);

        // ABI-10: as mesmas regras de datas da edição (Envio e Implantação) e as saídas corrigidas (não futuras e não anteriores à Implantação).
        if (ConferirDatasDaEdicao(ciclo, updates) is { } datasInvalidas) return datasInvalidas;
        var implantacaoFinal = updates.TryGetValue("data_ativacao", out var nova) ? CicloValues.ToDateColumn(nova) : ciclo.DataAtivacao;
        if (updates.TryGetValue("data_devolucao", out var dev) && CicloValues.ToDateColumn(dev) is { } dataDevolucao)
            erros.AddRange(CicloDatas.Saida(dataDevolucao, CicloDatas.DataDevolucao, implantacaoFinal, Today).Select(m => new CampoInvalido("data_devolucao", m)));
        if (updates.TryGetValue("data_solicitacao_devolucao", out var sol) && CicloValues.ToDateColumn(sol) is { } dataSolicitacao
            && dataSolicitacao.Date > Today)
            erros.Add(new CampoInvalido("data_solicitacao_devolucao", CicloDatas.Futura(DataSolicitacaoDevolucaoRotulo)));
        if (erros.Count > 0) return Campos(erros);

        var before = Row(ciclo);
        var alteracao = Alteracao(before, updates);
        if (alteracao is null) return Result.Success(); // nada mudou de fato
        Apply(ciclo, updates);
        await RegistrarAlteracaoAsync(ciclo, alteracao, cancellationToken);
        if (await SalvarAsync(id, cancellationToken) is { } conflito) return conflito;

        var depois = new AuditValues(updates) { ["operacao"] = "correcao_solicitacao_oe" };
        await audit.SuccessAsync("edicao_ciclo", Entity, id, new AuditValues
        {
            ["status"] = before["status"],
            ["situacao"] = before["situacao"],
        }, depois, cancellationToken);
        return Result.Success();
    }
}
