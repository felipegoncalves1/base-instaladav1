using System.Globalization;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Filiais;

/// <summary>
/// Relatório da conversão das filiais atuais (FIL-01), sem cortar nem inventar valor — as mesmas regras do SQL da migration
/// <c>B02_Filiais</c>:
/// <list type="number">
/// <item>A filial excluída logicamente que repete o código de outra da mesma empresa (sem diferenciar maiúsculas) e não tem uso (nenhum ciclo a
/// referencia como filial de saída ou de entrada) continua excluída: fora da conversão e da unicidade.</item>
/// <item>Sobre as demais (as não excluídas e as excluídas que viram Inativas): código com mais de 30 caracteres, código repetido na empresa sem
/// diferenciar maiúsculas (inclusive com a excluída que tem uso) e descrição com mais de 120 caracteres.</item>
/// </list>
/// A comparação do código segue <see cref="Filial.ChaveCodigo"/> (a do índice único do SQL Server, collation <c>_CI_AI</c>).
/// </summary>
public static class FilialConversaoRelatorio
{
    public sealed record Resultado(IReadOnlyList<int> AConverter, IReadOnlyList<int> PermanecemExcluidas, IReadOnlyList<FilialConversaoItemDto> Itens);

    public static Resultado Gerar(IEnumerable<FilialConversaoRow> filiais)
    {
        var lista = filiais.OrderBy(f => f.BusinessUnitId).ThenBy(f => f.Id).ToList();
        var porCodigo = lista.GroupBy(Chave).ToDictionary(g => g.Key, g => g.Count());
        var permanecem = lista.Where(f => f.Excluida && !f.Usada && porCodigo[Chave(f)] > 1).Select(f => f.Id).ToHashSet();

        var participantes = lista.Where(f => !permanecem.Contains(f.Id)).ToList();
        var repetidos = participantes.GroupBy(Chave).Where(g => g.Count() > 1).SelectMany(g => g.Select(f => f.Id)).ToHashSet();

        var itens = new List<FilialConversaoItemDto>();
        foreach (var f in participantes)
        {
            var motivos = new List<string>();
            if (f.Codigo.Length > Filial.CodigoMaxLength) motivos.Add(FilialConversaoMotivo.CodigoTamanho);
            if (repetidos.Contains(f.Id)) motivos.Add(FilialConversaoMotivo.CodigoRepetido);
            if (f.Nome.Length > Filial.DescricaoMaxLength) motivos.Add(FilialConversaoMotivo.DescricaoTamanho);
            if (motivos.Count > 0)
                itens.Add(new FilialConversaoItemDto(f.Id, f.BusinessUnitId, f.EmpresaCodigo, f.Codigo, f.Nome, f.Status, f.Excluida, f.Codigo.Length,
                    f.Nome.Length, motivos, motivos.Select(FilialConversaoMotivo.Descricao).ToList()));
        }

        return new Resultado(participantes.Where(f => f.Excluida).Select(f => f.Id).ToList(), [.. permanecem.Order()], itens);
    }

    private static (int, string) Chave(FilialConversaoRow f) => (f.BusinessUnitId, Filial.ChaveCodigo(f.Codigo));
}

/// <summary>
/// Conversão das filiais atuais (FIL-01). Roda como migração (<c>B02_Filiais</c>) quando o relatório está vazio; com pendência, a migração não
/// converte e o administrador global, depois de corrigir os códigos e as descrições na edição, aciona a conversão por aqui — que confere o
/// relatório de novo e, com pendência, não roda e indica o relatório. A conversão: o Código passa a Código da Filial no ERP e o Nome a Descrição
/// (as colunas continuam as mesmas); a filial excluída logicamente vira Inativa (trilha <c>conversao_filial</c> por filial), salvo a que repete o
/// código de outra e não tem uso, que continua excluída; marca <c>FILIAIS_CONVERSAO_FIL01</c> em <c>system_configs</c>.
/// </summary>
public sealed class FilialConversaoService(
    IFilialConversaoRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Chave de <c>system_configs</c> gravada quando a conversão roda (valor: data e hora da conversão).</summary>
    public const string MarcaConfigKey = "FILIAIS_CONVERSAO_FIL01";

    /// <summary>GET /api/v1/filiais/conversao.</summary>
    public async Task<FilialConversaoRelatorioDto> RelatorioAsync(CancellationToken cancellationToken = default)
    {
        var marca = await repository.FindMarcaAsync(cancellationToken);
        var relatorio = FilialConversaoRelatorio.Gerar(await repository.ListAsync(cancellationToken));
        return new FilialConversaoRelatorioDto(marca is not null, marca, marca is null ? relatorio.AConverter.Count : 0,
            relatorio.PermanecemExcluidas.Count, relatorio.Itens);
    }

    /// <summary>
    /// POST /api/v1/filiais/conversao: já executada = 409; relatório com pendência = 409 indicando o relatório (as pendências nos detalhes) e nada
    /// gravado; senão converte numa transação.
    /// </summary>
    public async Task<Result<FilialConversaoResultadoDto>> ConverterAsync(CancellationToken cancellationToken = default)
    {
        if (await repository.FindMarcaAsync(cancellationToken) is not null)
            return new Error(ErrorType.Conflict, FilialMessages.ConversaoJaExecutada, "CONVERSION_ALREADY_EXECUTED");

        var relatorio = FilialConversaoRelatorio.Gerar(await repository.ListAsync(cancellationToken));
        if (relatorio.Itens.Count > 0)
            return new Error(ErrorType.Conflict, FilialMessages.ConversaoBloqueada, "CONVERSION_BLOCKED_BY_REPORT",
                relatorio.Itens.Select(i => ErrorDetail.Of(("code", "FILIAL_COM_PENDENCIA"), ("id", i.Id), ("empresa", i.EmpresaCodigo),
                    ("filial", i.Codigo), ("motivos", string.Join("; ", i.DescricaoMotivos)))).ToList());

        var executadaEm = clock.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var convertidas = 0;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var filial in await repository.ListParaConverterAsync(relatorio.AConverter, ct))
            {
                var antes = new AuditValues
                {
                    ["status"] = filial.Status,
                    ["deleted_at"] = filial.DeletedAt?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                };
                filial.Status = FilialStatus.Inativo;
                filial.DeletedAt = null;
                repository.AddAuditLog(direct.FromEntry(new AuditEntry("conversao_filial", "filiais", AuditResult.Success)
                {
                    ActorUserId = currentUser.Id,
                    BusinessUnitId = filial.BusinessUnitId,
                    RecordId = filial.Id,
                    OldValues = antes,
                    NewValues = new AuditValues
                    {
                        ["status"] = FilialStatus.Inativo,
                        ["deleted_at"] = null,
                        ["justificativa"] = FilialMessages.JustificativaConversao,
                    },
                }));
                convertidas++;
            }
            repository.AddMarca(executadaEm);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        return new FilialConversaoResultadoDto(convertidas, relatorio.PermanecemExcluidas.Count, executadaEm);
    }
}
