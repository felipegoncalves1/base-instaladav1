using System.Globalization;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Contratos;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ativos;

/// <summary>Motivos do relatório de verificação da ABI-12 (bloco B10).</summary>
public static class AtivoConversaoMotivo
{
    public const string NumeroContratoTamanho = "NUMERO_CONTRATO_TAMANHO";
    public const string NumeroContratoRepetido = "NUMERO_CONTRATO_REPETIDO";
    public const string NumeroSerieTamanho = "NUMERO_SERIE_TAMANHO";
    public const string NumeroSerieRepetido = "NUMERO_SERIE_REPETIDO";

    public static string Descricao(string motivo) => motivo switch
    {
        NumeroContratoTamanho => "Número do Contrato acima de 50 caracteres.",
        NumeroContratoRepetido => "Número do Contrato repetido no Projeto (sem diferenciar maiúsculas).",
        NumeroSerieTamanho => "Número de série acima de 100 caracteres (sem espaços nas pontas e com espaços simples).",
        NumeroSerieRepetido => "Número de série repetido na empresa depois da normalização (maiúsculas e espaços simples).",
        _ => motivo,
    };
}

/// <summary>Contrato (não excluído) para o relatório.</summary>
public sealed record ContratoConversaoRow(int Id, int BusinessUnitId, string? EmpresaCodigo, int ProjetoId, string NumeroContrato);

/// <summary>Ativo para o relatório e a conversão (inclusive os excluídos logicamente: a conversão dos status vale para todos).</summary>
public sealed record AtivoConversaoRow(int Id, int BusinessUnitId, string? EmpresaCodigo, string? NumeroSerie, string Status, bool Excluido);

/// <summary>
/// Linha do relatório: a empresa, o cadastro (Contrato ou Ativo), o identificador, o campo e o valor (ABI-12), com o tamanho e os motivos.
/// </summary>
public sealed record AtivoConversaoItemDto(int BusinessUnitId, string? Empresa, string Cadastro, int Id, string Campo, string? Valor, int Tamanho,
    IReadOnlyList<string> Motivos, IReadOnlyList<string> DescricaoMotivos);

/// <summary>
/// Relatório de verificação da ABI-12: situação (executada ou não) e o que a conversão faria (números de Contrato e de série a normalizar, Ativos que
/// passam a Baixado ou a Ativo, ciclos vigentes que recebem o status operacional "Em manutenção") e as pendências (com alguma, a conversão não roda).
/// </summary>
public sealed record AtivoConversaoRelatorioDto(bool ConversaoExecutada, string? ConversaoExecutadaEm, int ContratosANormalizar, int AtivosANormalizar,
    int AtivosABaixar, int AtivosEmManutencaoAAtivar, IReadOnlyList<AtivoConversaoItemDto> Itens);

/// <summary>Resultado da conversão acionada pela Api.</summary>
public sealed record AtivoConversaoResultadoDto(int ContratosNormalizados, int AtivosNormalizados, int AtivosBaixados, int AtivosAtivados,
    int CiclosEmManutencao, string ExecutadaEm);

/// <summary>
/// Relatório de verificação da ABI-12 (bloco B10) — as mesmas regras do SQL da migration <c>B10_EventosVersaoCodigosAtivo</c>, sem cortar nem inventar
/// valor. Só as regras desta história: número do Contrato acima de 50 ou repetido no Projeto sem diferenciar maiúsculas (Contratos não excluídos);
/// número de série acima de 100 ou repetido na empresa depois da normalização (Ativos não excluídos). O código da empresa, o código e a Data de Início
/// do Projeto, os nomes do catálogo e o Part Number ficam nos relatórios da EMP-05, da PRJ-03 e da CAT-05. A comparação segue a collation `_CI_AI` do
/// banco (<see cref="CatalogoRegras.ChaveCodigo"/>: sem pontas, caixa e acento).
/// </summary>
public static class AtivoConversaoRelatorio
{
    public static IReadOnlyList<AtivoConversaoItemDto> Gerar(IEnumerable<ContratoConversaoRow> contratos, IEnumerable<AtivoConversaoRow> ativos)
    {
        var itens = new List<AtivoConversaoItemDto>();
        var listaContratos = contratos.OrderBy(c => c.BusinessUnitId).ThenBy(c => c.Id).ToList();
        var contratosRepetidos = listaContratos.GroupBy(c => (c.ProjetoId, CatalogoRegras.ChaveCodigo(c.NumeroContrato)))
            .Where(g => g.Count() > 1).SelectMany(g => g.Select(c => c.Id)).ToHashSet();
        foreach (var c in listaContratos)
        {
            var numero = c.NumeroContrato.Trim();
            var motivos = new List<string>();
            if (numero.Length > ContratoMessages.NumeroMaxLength) motivos.Add(AtivoConversaoMotivo.NumeroContratoTamanho);
            if (contratosRepetidos.Contains(c.Id)) motivos.Add(AtivoConversaoMotivo.NumeroContratoRepetido);
            if (motivos.Count > 0)
                itens.Add(new AtivoConversaoItemDto(c.BusinessUnitId, c.EmpresaCodigo, "Contrato", c.Id, "numero_contrato", c.NumeroContrato, numero.Length,
                    motivos, motivos.Select(AtivoConversaoMotivo.Descricao).ToList()));
        }

        var listaAtivos = ativos.Where(a => !a.Excluido && Ativo.NormalizarNumeroSerie(a.NumeroSerie) is not null)
            .OrderBy(a => a.BusinessUnitId).ThenBy(a => a.Id).ToList();
        var seriesRepetidas = listaAtivos.GroupBy(a => (a.BusinessUnitId, CatalogoRegras.ChaveCodigo(Ativo.NormalizarNumeroSerie(a.NumeroSerie))))
            .Where(g => g.Count() > 1).SelectMany(g => g.Select(a => a.Id)).ToHashSet();
        foreach (var a in listaAtivos)
        {
            var normalizado = Ativo.NormalizarNumeroSerie(a.NumeroSerie)!;
            var motivos = new List<string>();
            if (normalizado.Length > Ativo.NumeroSerieMaxLength) motivos.Add(AtivoConversaoMotivo.NumeroSerieTamanho);
            if (seriesRepetidas.Contains(a.Id)) motivos.Add(AtivoConversaoMotivo.NumeroSerieRepetido);
            if (motivos.Count > 0)
                itens.Add(new AtivoConversaoItemDto(a.BusinessUnitId, a.EmpresaCodigo, "Ativo", a.Id, "numero_serie", a.NumeroSerie, normalizado.Length,
                    motivos, motivos.Select(AtivoConversaoMotivo.Descricao).ToList()));
        }
        return itens.OrderBy(i => i.BusinessUnitId).ThenBy(i => i.Cadastro, StringComparer.Ordinal).ThenBy(i => i.Id).ToList();
    }

    /// <summary>O número do Contrato muda na conversão (só os espaços das pontas saem)?</summary>
    public static bool ContratoMuda(ContratoConversaoRow c) => !string.Equals(c.NumeroContrato, c.NumeroContrato.Trim(), StringComparison.Ordinal);

    /// <summary>O número de série muda na conversão (forma normalizada diferente da gravada)? Só os Ativos não excluídos.</summary>
    public static bool SerieMuda(AtivoConversaoRow a) =>
        !a.Excluido && a.NumeroSerie is not null && !string.Equals(a.NumeroSerie, Ativo.NormalizarNumeroSerie(a.NumeroSerie), StringComparison.Ordinal);

    /// <summary>A situação nova do Ativo na conversão (INATIVO e DESCARTADO → Baixado; EM_MANUTENCAO → Ativo), ou nulo se não muda.</summary>
    public static string? StatusConvertido(string status) => status switch
    {
        AtivoStatus.Inativo or AtivoStatus.Descartado => AtivoStatus.Baixado,
        AtivoStatus.EmManutencao => AtivoStatus.Ativo,
        _ => null,
    };
}

/// <summary>Persistência da conversão da ABI-12 (todas as empresas: processo de sistema acionado pelo administrador global).</summary>
public interface IAtivoConversaoRepository
{
    Task<IReadOnlyList<ContratoConversaoRow>> ListContratosAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AtivoConversaoRow>> ListAtivosAsync(CancellationToken cancellationToken = default);

    /// <summary>Os Contratos informados, rastreados (o escopo passa a processo de sistema).</summary>
    Task<IReadOnlyList<Contrato>> ListContratosParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Os Ativos informados, rastreados, inclusive os excluídos logicamente.</summary>
    Task<IReadOnlyList<Ativo>> ListAtivosParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>Os ciclos vigentes (Pendente, Em implantação ou Ativo, não excluídos) dos Ativos informados, rastreados.</summary>
    Task<IReadOnlyList<BaseInstaladaCiclo>> ListCiclosVigentesAsync(IReadOnlyCollection<int> ativoIds, CancellationToken cancellationToken = default);

    Task<string?> FindMarcaAsync(CancellationToken cancellationToken = default);

    void AddMarca(string value);

    void AddAuditLog(Domain.Auditoria.AuditLog log);
}

/// <summary>
/// Conversão da ABI-12 (bloco B10): roda como migração quando o relatório está vazio; com pendência, a migração não converte (não falha) e o
/// administrador global, depois das correções pelas telas de Contratos e de Ativos, aciona por aqui — que confere o relatório de novo (com pendência:
/// 409 indicando o relatório, nada gravado). Só dados (sem DDL pela aplicação): o número do Contrato sem os espaços das pontas; o número de série
/// normalizado; INATIVO e DESCARTADO → Baixado, EM_MANUTENCAO → Ativo com o status operacional "Em manutenção" no ciclo vigente (a versão do ciclo
/// soma 1); trilha <c>conversao_contrato</c>/<c>conversao_ativo</c>/<c>conversao_ciclo</c> por registro; marca <c>ATIVOS_CONVERSAO_ABI12</c>. Os
/// tamanhos (50/100) e a situação só Ativo/Baixado ficam no banco pelos CHECKs da migration (sem verificar as linhas antigas).
/// </summary>
public sealed class AtivoConversaoService(
    IAtivoConversaoRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Chave de <c>system_configs</c> gravada quando a conversão roda (valor: data e hora da conversão).</summary>
    public const string MarcaConfigKey = "ATIVOS_CONVERSAO_ABI12";

    public const string RelatorioCarregado = "Relatório de verificação de Contratos e Ativos carregado.";
    public const string RelatorioErro = "Erro ao carregar o relatório de verificação de Contratos e Ativos.";
    public const string ConversaoExecutadaMensagem = "Conversão de Contratos e Ativos executada com sucesso.";
    public const string ConversaoErro = "Erro ao executar a conversão de Contratos e Ativos.";
    public const string ConversaoBloqueada =
        "A conversão de Contratos e Ativos não foi executada: corrija os registros listados no relatório de verificação e rode de novo.";
    public const string ConversaoJaExecutada = "A conversão de Contratos e Ativos já foi executada.";

    private const int Lote = 500;

    /// <summary>GET /api/v1/ativos/conversao.</summary>
    public async Task<AtivoConversaoRelatorioDto> RelatorioAsync(CancellationToken cancellationToken = default)
    {
        var marca = await repository.FindMarcaAsync(cancellationToken);
        var contratos = await repository.ListContratosAsync(cancellationToken);
        var ativos = await repository.ListAtivosAsync(cancellationToken);
        var itens = AtivoConversaoRelatorio.Gerar(contratos, ativos);
        var executada = marca is not null;
        return new AtivoConversaoRelatorioDto(executada, marca,
            executada ? 0 : contratos.Count(AtivoConversaoRelatorio.ContratoMuda),
            executada ? 0 : ativos.Count(AtivoConversaoRelatorio.SerieMuda),
            executada ? 0 : ativos.Count(a => AtivoConversaoRelatorio.StatusConvertido(a.Status) == AtivoStatus.Baixado),
            executada ? 0 : ativos.Count(a => a.Status == AtivoStatus.EmManutencao),
            itens);
    }

    /// <summary>POST /api/v1/ativos/conversao: já executada = 409; relatório com pendência = 409 indicando o relatório; senão converte numa transação.</summary>
    public async Task<Result<AtivoConversaoResultadoDto>> ConverterAsync(CancellationToken cancellationToken = default)
    {
        if (await repository.FindMarcaAsync(cancellationToken) is not null)
            return new Error(ErrorType.Conflict, ConversaoJaExecutada, "CONVERSION_ALREADY_EXECUTED");
        var contratos = await repository.ListContratosAsync(cancellationToken);
        var ativos = await repository.ListAtivosAsync(cancellationToken);
        var itens = AtivoConversaoRelatorio.Gerar(contratos, ativos);
        if (itens.Count > 0)
            return new Error(ErrorType.Conflict, ConversaoBloqueada, "CONVERSION_BLOCKED_BY_REPORT",
                itens.Select(i => ErrorDetail.Of(("code", "REGISTRO_FORA_DAS_REGRAS"), ("empresa", i.Empresa), ("cadastro", i.Cadastro), ("id", i.Id),
                    ("campo", i.Campo), ("valor", i.Valor), ("motivos", string.Join("; ", i.DescricaoMotivos)))).ToList());

        var executadaEm = clock.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        int contratosNormalizados = 0, ativosNormalizados = 0, baixados = 0, ativados = 0, ciclosManutencao = 0;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var lote in contratos.Where(AtivoConversaoRelatorio.ContratoMuda).Select(c => c.Id).Chunk(Lote))
                foreach (var contrato in await repository.ListContratosParaConverterAsync(lote, ct))
                {
                    var antes = contrato.NumeroContrato;
                    contrato.NumeroContrato = antes.Trim();
                    Trilha("conversao_contrato", "contratos", contrato.BusinessUnitId, contrato.Id,
                        new AuditValues { ["numero_contrato"] = antes }, new AuditValues { ["numero_contrato"] = contrato.NumeroContrato });
                    contratosNormalizados++;
                }

            var emManutencao = new List<int>();
            var alvos = ativos.Where(a => AtivoConversaoRelatorio.SerieMuda(a) || AtivoConversaoRelatorio.StatusConvertido(a.Status) is not null)
                .Select(a => a.Id);
            foreach (var lote in alvos.Chunk(Lote))
                foreach (var ativo in await repository.ListAtivosParaConverterAsync(lote, ct))
                {
                    var antes = new AuditValues();
                    var depois = new AuditValues();
                    if (ativo.DeletedAt is null && Ativo.NormalizarNumeroSerie(ativo.NumeroSerie) is { } serie
                        && !string.Equals(serie, ativo.NumeroSerie, StringComparison.Ordinal))
                    {
                        antes["numero_serie"] = ativo.NumeroSerie;
                        depois["numero_serie"] = serie;
                        ativo.NumeroSerie = serie;
                        ativosNormalizados++;
                    }
                    if (AtivoConversaoRelatorio.StatusConvertido(ativo.Status) is { } novo)
                    {
                        antes["status"] = ativo.Status;
                        depois["status"] = novo;
                        if (ativo.Status == AtivoStatus.EmManutencao)
                        {
                            emManutencao.Add(ativo.Id);
                            ativados++;
                        }
                        else baixados++;
                        ativo.Status = novo;
                    }
                    if (depois.Count > 0) Trilha("conversao_ativo", "ativos", ativo.BusinessUnitId, ativo.Id, antes, depois);
                }

            foreach (var lote in emManutencao.Chunk(Lote))
                foreach (var ciclo in await repository.ListCiclosVigentesAsync(lote, ct))
                {
                    if (ciclo.StatusOperacional == CicloStatusOperacional.EmManutencao) continue;
                    Trilha("conversao_ciclo", "base_instalada_ciclos", ciclo.BusinessUnitId, ciclo.Id,
                        new AuditValues { ["status_operacional"] = ciclo.StatusOperacional },
                        new AuditValues { ["status_operacional"] = CicloStatusOperacional.EmManutencao, ["motivo"] = "Ativo EM_MANUTENCAO convertido em Ativo (ABI-12)" });
                    ciclo.StatusOperacional = CicloStatusOperacional.EmManutencao; // a versão do ciclo soma 1 na gravação (interceptor de versão)
                    ciclosManutencao++;
                }

            repository.AddMarca(executadaEm);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        return new AtivoConversaoResultadoDto(contratosNormalizados, ativosNormalizados, baixados, ativados, ciclosManutencao, executadaEm);
    }

    private void Trilha(string action, string entity, int businessUnitId, int recordId, AuditValues antes, AuditValues depois) =>
        repository.AddAuditLog(direct.FromEntry(new AuditEntry(action, entity, AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = businessUnitId,
            RecordId = recordId,
            OldValues = antes,
            NewValues = depois,
        }));
}
