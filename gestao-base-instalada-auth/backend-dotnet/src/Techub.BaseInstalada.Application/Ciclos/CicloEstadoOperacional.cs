using System.Globalization;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>Os cadastros citados no ciclo, lidos do banco (sem filtro de empresa nem de exclusão), para o estado operacional (bloco B10, ABI-14).</summary>
public sealed record CicloEstadoRelacionados(
    string? CodigoUnidadeNegocio,
    CicloEstadoAtivo? Ativo,
    CicloEstadoProjeto? Projeto,
    CicloEstadoContrato? Contrato,
    CicloEstadoLoja? Loja,
    int? CicloSubstitutoId)
{
    /// <summary>Bloco B11 (ABI-13): o Aditivo do ciclo (o Contrato é o de origem).</summary>
    public CicloEstadoContrato? Aditivo { get; init; }
}

/// <summary>O Ativo do ciclo, com o Modelo (Part Number, Código do Produto, nome, Fabricante e Tecnologia de Equipamento).</summary>
public sealed record CicloEstadoAtivo(int Id, string? NumeroSerie, string Status, string Descricao, CicloEstadoModelo? Modelo);

/// <summary>O Modelo do Ativo. O Tipo de Ativo não vai ao OE (AJ-ABI-01: o Modelo do OE não o tem).</summary>
public sealed record CicloEstadoModelo(int Id, string? PartNumber, string? CodigoProduto, string Nome, string? Fabricante, string? Tecnologia);

public sealed record CicloEstadoProjeto(int Id, string Codigo, string Nome, DateTime? DataInicio, DateTime? DataFim);

public sealed record CicloEstadoContrato(int Id, string Numero, string Tipo);

public sealed record CicloEstadoLoja(int Id, string? CodigoTerceiros, string RazaoSocial, string? NomeFantasia, string? Cnpj, string? Logradouro,
    string? Numero, string? Complemento, string? Bairro, string? Cidade, string? Uf, string? Cep);

/// <summary>A operação que gerou o evento de ciclo (<c>data.operacao</c>, ABI-14).</summary>
public static class CicloOperacao
{
    public const string Inclusao = "INCLUSAO";
    public const string MudancaStatus = "MUDANCA_STATUS";
    public const string Alteracao = "ALTERACAO";

    // Bloco B12: as operações com dois ciclos (um evento por operação, com o estado operacional dos dois).
    public const string TrocaEnderecoIniciada = "TROCA_ENDERECO_INICIADA";
    public const string TrocaEnderecoConcluida = "TROCA_ENDERECO_CONCLUIDA";
    public const string TrocaEnderecoDesistida = "TROCA_ENDERECO_DESISTIDA";
    public const string TrocaEnderecoConvertidaDevolucao = "TROCA_ENDERECO_CONVERTIDA_DEVOLUCAO";
    public const string MudancaVinculo = "MUDANCA_VINCULO";
    public const string TrocaTecnica = "TROCA_TECNICA";
    public const string TrocaTecnicaDesistida = "TROCA_TECNICA_DESISTIDA";
}

/// <summary>Os tipos de evento das operações com dois ciclos (bloco B12 — ABI-08, ABI-09 e ABI-17).</summary>
public static class CicloEventoMovimentacao
{
    public const string TrocaEnderecoIniciada = "ciclo.troca_endereco_iniciada";
    public const string TrocaEnderecoConcluida = "ciclo.troca_endereco_concluida";
    public const string TrocaEnderecoDesistida = "ciclo.troca_endereco_desistida";
    public const string TrocaEnderecoConvertidaDevolucao = "ciclo.troca_endereco_convertida_devolucao";
    public const string MudancaVinculoRegistrada = "ciclo.mudanca_vinculo_registrada";
    public const string TrocaTecnicaRegistrada = "ciclo.troca_tecnica_registrada";
    public const string TrocaTecnicaDesistida = "ciclo.troca_tecnica_desistida";
}

/// <summary>
/// Estado operacional do ciclo (bloco B10, ABI-14 — dona da estrutura; AJ-ABI-01 acrescenta o Código do Produto): o conjunto de dados que a aplicação
/// envia ao Novo OE para cada ciclo. A mesma estrutura vai nos eventos de ciclo e será reaproveitada na resposta à Solicitação de Conciliação (ABI-04),
/// no estado diário e na carga inicial (ABI-15). Grupos: <c>identificacao</c>, <c>ativo</c>, <c>vinculos</c>, <c>status</c>, <c>datasDocumentos</c>,
/// <c>relacionamentos</c>, <c>controle</c> e <c>cadastros</c> (os dados de cada cadastro citado, para o middleware criar no OE o que falta lá). Datas
/// (colunas DATE) em "AAAA-MM-DD"; data e hora em ISO UTC. O XML das NFs não vai no estado (só nos eventos que registram ou alteram a NF).
/// <para>
/// Loja com Código de Terceiros pendente (CLI-07, D-005 Q-019 a) [proposta]: a loja sem código vai com o código vazio (<c>null</c>) e
/// <c>codigoTerceirosPendente: true</c>, nos Vínculos e no bloco <c>cadastros</c>. O ID do Ciclo no OE (ABI-01) ainda não existe no cadastro: vai vazio.
/// Bloco B11 (ABI-13): o Contrato é o de origem e o Aditivo, quando houver, vai em <c>numeroAditivo</c> e em <c>cadastros.aditivo</c>. Bloco B12
/// (ABI-08/ABI-09/ABI-17): os campos de movimentação (ciclo de origem, motivo e Data de Saída da Localidade de Origem) vêm do ciclo; o substituto da
/// troca técnica não conta o ciclo novo Cancelado pela desistência.
/// </para>
/// </summary>
public static class CicloEstadoOperacional
{
    /// <summary>Monta o estado com os valores atuais do ciclo (a entidade, já com a alteração aplicada) e os cadastros lidos do banco.</summary>
    public static JsonObject Montar(BaseInstaladaCiclo c, CicloEstadoRelacionados r, TimeSpan utcOffset)
    {
        var lojaPendente = r.Loja is { } l && string.IsNullOrWhiteSpace(l.CodigoTerceiros);
        var codigoLoja = r.Loja is { } comCodigo && !lojaPendente ? comCodigo.CodigoTerceiros : null;
        return new JsonObject
        {
            ["identificacao"] = new JsonObject
            {
                ["id"] = c.Id,
                ["cicloCodigo"] = c.CicloCodigo,
                ["idCicloOe"] = null,
                ["codigoUnidadeNegocio"] = r.CodigoUnidadeNegocio,
            },
            ["ativo"] = new JsonObject
            {
                ["id"] = c.AtivoId,
                ["numeroSerie"] = r.Ativo?.NumeroSerie,
                ["partNumber"] = r.Ativo?.Modelo?.PartNumber,
                ["status"] = r.Ativo?.Status,
            },
            ["vinculos"] = new JsonObject
            {
                ["codigoProjeto"] = r.Projeto?.Codigo,
                ["contratoId"] = c.ContratoId,
                ["numeroContrato"] = r.Contrato?.Numero,
                ["numeroAditivo"] = r.Aditivo?.Numero,
                ["loja"] = r.Loja is null ? null : new JsonObject
                {
                    ["codigoTerceiros"] = codigoLoja,
                    ["codigoTerceirosPendente"] = lojaPendente,
                },
            },
            ["status"] = new JsonObject
            {
                ["status"] = c.Status,
                ["ultimaMudancaStatusEm"] = Instante(c.UltimoStatusEm, utcOffset),
            },
            ["datasDocumentos"] = new JsonObject
            {
                ["dataInicio"] = Data(c.DataInicio),
                ["dataEnvio"] = Data(c.DataNfSaida),
                ["nfEnvio"] = new JsonObject
                {
                    ["numero"] = c.NfSaida,
                    ["serie"] = c.NfSaidaSerie,
                    ["chaveAcesso"] = c.ChaveAcessoNfSaida,
                },
                ["dataImplantacao"] = Data(c.DataAtivacao),
                ["dataSolicitacaoDevolucao"] = Data(c.DataSolicitacaoDevolucao),
                ["motivoDevolucao"] = c.MotivoDevolucao,
                ["dataDevolucao"] = Data(c.DataDevolucao),
                ["nfDevolucao"] = new JsonObject
                {
                    ["numero"] = c.NfDevolucaoNumero ?? c.NfDevolucao,
                    ["serie"] = c.NfDevolucaoSerie,
                    ["dataEmissao"] = Data(c.NfDevolucaoDataEmissao),
                    ["chaveAcesso"] = c.NfDevolucaoChaveAcesso,
                },
                ["dataEncerramento"] = Data(c.DataEncerramento ?? (c.Situacao == CicloSituacao.Encerrado && c.Status != CicloStatus.Cancelado ? c.DataFim : null)),
                ["motivoEncerramento"] = c.MotivoEncerramento,
                ["dataCancelamento"] = Data(c.DataCancelamento ?? (c.Status == CicloStatus.Cancelado ? c.DataFim : null)),
                ["motivoCancelamento"] = c.MotivoCancelamento,
            },
            ["relacionamentos"] = new JsonObject
            {
                ["trocaTecnica"] = c.TrocaTecnica,
                ["cicloSubstituidoId"] = c.CicloSubstitutoId,
                ["cicloSubstitutoId"] = r.CicloSubstitutoId,
                // Bloco B12 (ABI-08/ABI-09): a movimentação do ciclo novo (Troca de Endereço, devolução com ciclo novo, mudança de Contrato ou de Projeto).
                ["cicloOrigemId"] = c.CicloOrigemId,
                ["motivoMovimentacao"] = c.MotivoMovimentacao,
                ["dataSaidaLocalidadeOrigem"] = Data(c.DataSaidaLocalidadeOrigem),
            },
            ["controle"] = new JsonObject
            {
                ["ultimaAlteracaoEm"] = Instante(c.UpdatedAt == default ? null : c.UpdatedAt, utcOffset),
                ["versao"] = c.Version,
            },
            ["cadastros"] = new JsonObject
            {
                ["projeto"] = r.Projeto is not { } p ? null : new JsonObject
                {
                    ["id"] = p.Id,
                    ["codigo"] = p.Codigo,
                    ["nome"] = p.Nome,
                    ["dataInicio"] = Data(p.DataInicio),
                    ["dataFim"] = Data(p.DataFim),
                },
                ["contrato"] = r.Contrato is not { } k ? null : new JsonObject
                {
                    ["id"] = k.Id,
                    ["numero"] = k.Numero,
                    ["tipo"] = k.Tipo,
                },
                ["aditivo"] = r.Aditivo is not { } ad ? null : new JsonObject
                {
                    ["id"] = ad.Id,
                    ["numero"] = ad.Numero,
                    ["tipo"] = ad.Tipo,
                },
                ["loja"] = r.Loja is not { } loja ? null : new JsonObject
                {
                    ["id"] = loja.Id,
                    ["codigoTerceiros"] = codigoLoja,
                    ["codigoTerceirosPendente"] = lojaPendente,
                    ["razaoSocial"] = loja.RazaoSocial,
                    ["nomeFantasia"] = loja.NomeFantasia,
                    ["cnpj"] = loja.Cnpj,
                    ["endereco"] = new JsonObject
                    {
                        ["logradouro"] = loja.Logradouro,
                        ["numero"] = loja.Numero,
                        ["complemento"] = loja.Complemento,
                        ["bairro"] = loja.Bairro,
                        ["cidade"] = loja.Cidade,
                        ["uf"] = loja.Uf,
                        ["cep"] = loja.Cep,
                    },
                },
                ["modelo"] = r.Ativo?.Modelo is not { } m ? null : new JsonObject
                {
                    ["id"] = m.Id,
                    ["partNumber"] = m.PartNumber,
                    // AJ-ABI-01: o Código do Produto, para o OE criar o Modelo que ainda não tem (o Modelo ainda sem código vai com null — nada é inventado).
                    ["codigoProduto"] = string.IsNullOrWhiteSpace(m.CodigoProduto) ? null : m.CodigoProduto,
                    ["nome"] = m.Nome,
                    ["fabricante"] = m.Fabricante,
                    ["tecnologia"] = m.Tecnologia,
                },
                ["ativo"] = r.Ativo is null ? null : new JsonObject { ["descricao"] = r.Ativo.Descricao },
            },
        };
    }

    /// <summary>
    /// Início do <c>data</c> de um evento de ciclo: a operação e os identificadores no primeiro nível (o filtro de situação e o filtro JSON das
    /// assinaturas de webhook leem o primeiro nível — <c>statusNovo</c>/<c>status</c>, <c>projetoId</c>…). O estado operacional vai por último
    /// (<see cref="ComEstado"/>).
    /// </summary>
    public static JsonObject Cabecalho(BaseInstaladaCiclo c, string operacao, string? codigoUnidadeNegocio) => new()
    {
        ["operacao"] = operacao,
        ["cicloId"] = c.Id,
        ["cicloCodigo"] = c.CicloCodigo,
        ["status"] = c.Status,
        ["ativoId"] = c.AtivoId,
        ["clienteId"] = c.ClienteId,
        ["projetoId"] = c.ProjetoId,
        ["contratoId"] = c.ContratoId,
        ["businessUnitId"] = c.BusinessUnitId,
        ["businessUnitCodigo"] = codigoUnidadeNegocio,
    };

    /// <summary>Põe o estado operacional no fim do <c>data</c>.</summary>
    public static JsonObject ComEstado(JsonObject data, JsonObject estado)
    {
        data["estadoOperacional"] = estado;
        return data;
    }

    private static string? Data(DateTime? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Instante(DateTime? value, TimeSpan utcOffset) => value is { } v ? NodeCompat.ToIsoUtc(v, utcOffset) : null;
}

/// <summary>Leitura dos cadastros citados no ciclo para o estado operacional (Data).</summary>
public interface ICicloEstadoRepository
{
    Task<CicloEstadoRelacionados> FindRelacionadosAsync(BaseInstaladaCiclo ciclo, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloco B15 (ABI-15): os cadastros citados de vários ciclos de uma vez (um lote de até 500 do estado diário e da carga inicial) — as mesmas leituras
    /// de <see cref="FindRelacionadosAsync"/>, em poucas consultas (uma por cadastro), pelo id do ciclo.
    /// </summary>
    Task<IReadOnlyDictionary<int, CicloEstadoRelacionados>> ListRelacionadosAsync(IReadOnlyCollection<BaseInstaladaCiclo> ciclos,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Eventos de ciclo com o estado operacional (bloco B10, ABI-14): monta o <c>data</c> (operação, identificadores, campos do evento e o estado do ciclo
/// com a versão já da alteração) e grava o evento na transação da operação (<see cref="DomainEventService.AddAsync"/>: falha = a operação é desfeita).
/// </summary>
public sealed class CicloEventos(ICicloEstadoRepository repository, DomainEventService domainEvents, ICurrentUser currentUser, IClock clock)
{
    /// <summary>
    /// O estado operacional (também o dos dois ciclos das movimentações, bloco B12) e o XML das NFs vão sem a máscara de dados sensíveis (o contrato com
    /// o OE — ver <see cref="DomainEventRequest.SemMascara"/>).
    /// </summary>
    public static readonly IReadOnlyCollection<string> SemMascara = ["estadoOperacional", "estadosOperacionais", "xmlNf", "nfDevolucaoXml"];

    /// <summary>
    /// Bloco B12 (ABI-08, ABI-09, ABI-17): o evento único de uma operação com dois ciclos, gravado na transação da operação. O <c>data</c> é o do
    /// <paramref name="agregado"/> (a operação, os identificadores no primeiro nível e o <c>estadoOperacional</c> dele, como todo evento de ciclo), com os
    /// campos da operação e <c>estadosOperacionais</c>: o estado operacional de cada ciclo pelo papel na operação (origem/destino, encerrado/novo,
    /// novo/substituido). Nenhum <c>ciclo.status_alterado</c> sai das passagens que fazem parte da operação.
    /// </summary>
    public async Task RegistrarOperacaoAsync(string eventType, BaseInstaladaCiclo agregado, string operacao,
        IReadOnlyList<(string Papel, BaseInstaladaCiclo Ciclo)> ciclos, Action<JsonObject>? extra = null, CancellationToken cancellationToken = default)
    {
        var request = await PedidoAsync(eventType, agregado, operacao, extra, cancellationToken: cancellationToken);
        var estados = new JsonObject();
        foreach (var (papel, ciclo) in ciclos)
            estados[papel] = ReferenceEquals(ciclo, agregado)
                ? request.Payload!["estadoOperacional"]!.DeepClone()
                : await EstadoAsync(ciclo, cancellationToken);
        request.Payload!["estadosOperacionais"] = estados;
        await domainEvents.AddAsync(request, cancellationToken);
    }

    /// <summary>O estado operacional atual do ciclo (a entidade como está, inclusive com alterações ainda não gravadas).</summary>
    public async Task<JsonObject> EstadoAsync(BaseInstaladaCiclo ciclo, CancellationToken cancellationToken = default) =>
        CicloEstadoOperacional.Montar(ciclo, await repository.FindRelacionadosAsync(ciclo, cancellationToken), clock.UtcOffset);

    /// <summary>O pedido do evento (para quem acumula e grava no fim da própria transação, como a integração do escopo contratado).</summary>
    public async Task<DomainEventRequest> PedidoAsync(string eventType, BaseInstaladaCiclo ciclo, string operacao, Action<JsonObject>? extra = null,
        int? actorUserId = null, string source = "WEB_APP", CancellationToken cancellationToken = default)
    {
        var relacionados = await repository.FindRelacionadosAsync(ciclo, cancellationToken);
        var data = CicloEstadoOperacional.Cabecalho(ciclo, operacao, relacionados.CodigoUnidadeNegocio);
        extra?.Invoke(data);
        CicloEstadoOperacional.ComEstado(data, CicloEstadoOperacional.Montar(ciclo, relacionados, clock.UtcOffset));
        return new DomainEventRequest(eventType, "ciclo", ciclo.Id)
        {
            BusinessUnitId = ciclo.BusinessUnitId,
            ClienteId = ciclo.ClienteId,
            ProjetoId = ciclo.ProjetoId,
            ContratoId = ciclo.ContratoId,
            AtivoId = ciclo.AtivoId,
            CicloId = ciclo.Id,
            ActorUserId = actorUserId ?? currentUser.Id,
            Source = source,
            Payload = data,
            SemMascara = SemMascara,
        };
    }

    /// <summary>Monta e acrescenta o evento ao contexto da operação (vai para o banco no próximo <c>SaveChanges</c>, na mesma transação).</summary>
    public async Task RegistrarAsync(string eventType, BaseInstaladaCiclo ciclo, string operacao, Action<JsonObject>? extra = null,
        CancellationToken cancellationToken = default) =>
        await domainEvents.AddAsync(await PedidoAsync(eventType, ciclo, operacao, extra, cancellationToken: cancellationToken), cancellationToken);
}
