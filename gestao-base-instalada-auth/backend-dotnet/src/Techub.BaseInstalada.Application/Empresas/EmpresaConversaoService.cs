using System.Globalization;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Empresas;

/// <summary>
/// Relatório de tamanhos e formatos do código (EMP-05), sobre as empresas não excluídas, sem cortar nem inventar valor: código com mais de
/// 10 caracteres, com caractere fora de A-Z/a-z/0-9 (ou vazio) e repetido sem diferenciar maiúsculas. As mesmas regras do SQL da migration
/// <c>B01_EmpresasAdminGlobal</c>.
/// </summary>
public static class CodigoRelatorio
{
    public static IReadOnlyList<CodigoRelatorioItemDto> Gerar(IEnumerable<EmpresaCadastroRow> empresas)
    {
        var lista = empresas.ToList();
        var repetidos = lista.GroupBy(e => e.Code.ToUpperInvariant(), StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.Select(e => e.Id))
            .ToHashSet();
        var itens = new List<CodigoRelatorioItemDto>();
        foreach (var e in lista.OrderBy(e => e.Id))
        {
            var motivos = new List<string>();
            if (e.Code.Length > BusinessUnit.CodigoMaxLength) motivos.Add(CodigoMotivo.Tamanho);
            if (!BusinessUnit.CodigoAlfanumerico(e.Code)) motivos.Add(CodigoMotivo.Formato);
            if (repetidos.Contains(e.Id)) motivos.Add(CodigoMotivo.Repetido);
            if (motivos.Count > 0) itens.Add(new CodigoRelatorioItemDto(e.Id, e.Code, e.Name, motivos, motivos.Select(CodigoMotivo.Descricao).ToList()));
        }
        return itens;
    }
}

/// <summary>
/// Conversão das Business Units em empresas (EMP-05). Roda como migração (<c>B01_EmpresasAdminGlobal</c>) quando o relatório de código está
/// vazio; com algum código no relatório, a migração não converte e o administrador global, depois de corrigir os códigos na edição (EMP-02),
/// aciona a conversão por aqui — que confere o relatório de novo e, com registro, não roda e indica o relatório. A conversão: código em
/// maiúsculas, Data de Início de Vigência = data de cadastro da BU (onde estiver vazia), Razão Social e CNPJ continuam vazios (nada é
/// inventado), nenhum registro ligado à BU muda; trilha <c>conversao_business_unit</c> por empresa e a marca <c>EMPRESAS_CONVERSAO_BU</c>.
/// O relatório de pendências do cadastro lista as empresas sem Razão Social ou sem CNPJ (não impede a conversão).
/// </summary>
public sealed class EmpresaConversaoService(
    IEmpresaRepository repository,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>GET /api/v1/empresas/relatorios/codigo.</summary>
    public async Task<CodigoRelatorioDto> RelatorioCodigoAsync(CancellationToken cancellationToken = default)
    {
        var marca = await repository.FindConversaoMarcaAsync(cancellationToken);
        var itens = CodigoRelatorio.Gerar(await repository.ListCadastroAsync(cancellationToken));
        return new CodigoRelatorioDto(marca is not null, marca, itens);
    }

    /// <summary>GET /api/v1/empresas/relatorios/pendencias: empresas sem Razão Social ou sem CNPJ, pelo id.</summary>
    public async Task<IReadOnlyList<PendenciaCadastroDto>> RelatorioPendenciasAsync(CancellationToken cancellationToken = default) =>
        (await repository.ListCadastroAsync(cancellationToken))
            .Select(e => new PendenciaCadastroDto(e.Id, e.Code, e.Name, e.Status,
                new[]
                {
                    string.IsNullOrWhiteSpace(e.RazaoSocial) ? EmpresaMessages.RazaoSocialNaoInformada : null,
                    string.IsNullOrWhiteSpace(e.Cnpj) ? EmpresaMessages.CnpjNaoInformado : null,
                }.OfType<string>().ToList()))
            .Where(p => p.Pendencias.Count > 0)
            .ToList();

    /// <summary>
    /// POST /api/v1/empresas/conversao: já convertida = 409; relatório com registro = 409 com a indicação do relatório (os itens nos detalhes) e
    /// nada gravado; senão converte numa transação.
    /// </summary>
    public async Task<Result<ConversaoResultadoDto>> ConverterAsync(CancellationToken cancellationToken = default)
    {
        if (await repository.FindConversaoMarcaAsync(cancellationToken) is not null)
            return new Error(ErrorType.Conflict, EmpresaMessages.ConversaoJaExecutada, "CONVERSION_ALREADY_EXECUTED");

        var relatorio = CodigoRelatorio.Gerar(await repository.ListCadastroAsync(cancellationToken));
        if (relatorio.Count > 0)
            return new Error(ErrorType.Conflict, EmpresaMessages.ConversaoBloqueada, "CONVERSION_BLOCKED_BY_CODE_REPORT",
                relatorio.Select(i => ErrorDetail.Of(("code", "CODIGO_FORA_DO_PADRAO"), ("id", i.Id), ("empresa", i.Code),
                    ("motivos", string.Join("; ", i.DescricaoMotivos)))).ToList());

        var agora = clock.Now;
        var executadaEm = agora.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var convertidas = 0;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var empresa in await repository.ListParaConversaoAsync(ct))
            {
                var antes = Valores(empresa);
                empresa.Code = BusinessUnit.NormalizarCodigo(empresa.Code);
                empresa.DataInicioVigencia ??= empresa.CreatedAt.Date;
                repository.AddAuditLog(direct.FromEntry(new AuditEntry("conversao_business_unit", "business_units", AuditResult.Success)
                {
                    ActorUserId = currentUser.Id,
                    BusinessUnitId = empresa.Id,
                    RecordId = empresa.Id,
                    OldValues = antes,
                    NewValues = Valores(empresa),
                }));
                convertidas++;
            }
            repository.AddConversaoMarca(executadaEm);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        return new ConversaoResultadoDto(convertidas, executadaEm);
    }

    private static AuditValues Valores(BusinessUnit e) => new()
    {
        ["code"] = e.Code,
        ["data_inicio_vigencia"] = e.DataInicioVigencia?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["status"] = e.Status,
    };
}
