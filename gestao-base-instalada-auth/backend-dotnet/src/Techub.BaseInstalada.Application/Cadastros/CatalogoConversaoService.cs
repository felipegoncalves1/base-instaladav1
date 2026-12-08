using System.Globalization;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Cadastros;

/// <summary>
/// Relatório de verificação do catálogo (CAT-05), antes de converter, sem gerar código nem cortar valor — as mesmas regras do SQL da migração
/// <c>B05_CatalogoEquipamentos</c>. Tudo é conferido dentro de cada empresa:
/// <list type="number">
/// <item>O cadastro excluído logicamente que não tem uso (Modelo, Ativo ou item de integração) e repete o nome (Fabricante, Tecnologia, Tipo de Ativo)
/// ou o Part Number/Código de Terceiros (Modelo) de outro continua excluído: fora da conversão e da unicidade. <b>Decisão de borda</b> (a mesma do
/// B03): o excluído sem uso que voltaria fora das regras (tamanho acima do limite, Modelo sem Part Number ou sem Código de Terceiros) também continua
/// excluído — não pode ser corrigido na tela.</item>
/// <item>Pendências, sobre os demais (os não excluídos e os excluídos que voltam como Inativos — o excluído com uso que repete outro é impedimento):
/// nome acima de 120 e nome repetido pela forma normalizada (<see cref="CatalogoRegras.ChaveNome"/>); no Modelo, Part Number e Código de Terceiros não
/// informados, acima de 60/40 e repetidos (<see cref="CatalogoRegras.ChaveCodigo"/>).</item>
/// </list>
/// </summary>
public static class CatalogoConversaoRelatorio
{
    public const string Modelos = "modelos_ativo";

    public sealed record Resultado(
        IReadOnlyList<(string Cadastro, int Id)> AConverter,
        IReadOnlyList<(string Cadastro, int Id)> PermanecemExcluidos,
        IReadOnlyList<CatalogoConversaoItemDto> Pendencias,
        IReadOnlyList<CatalogoConversaoItemDto> Casos);

    public static Resultado Gerar(IEnumerable<CatalogoSimplesRow> simples, IEnumerable<CatalogoModeloRow> modelos)
    {
        var aConverter = new List<(string, int)>();
        var permanecem = new List<(string, int)>();
        var pendencias = new List<CatalogoConversaoItemDto>();
        var casos = new List<CatalogoConversaoItemDto>();
        var porCadastro = simples.ToLookup(s => s.Cadastro);

        foreach (var tipo in CadastroTipo.All)
        {
            var lista = porCadastro[tipo.Table].OrderBy(s => s.BusinessUnitId).ThenBy(s => s.Id).ToList();
            var todos = lista.GroupBy(Chave).ToDictionary(g => g.Key, g => g.Count());
            var fica = lista.Where(s => s.Excluido && !s.Usado && (todos[Chave(s)] > 1 || s.Nome.Length > CatalogoRegras.NomeMaxLength))
                .Select(s => s.Id).ToHashSet();

            var participantes = lista.Where(s => !fica.Contains(s.Id)).ToList();
            var repetidos = participantes.GroupBy(Chave).Where(g => g.Count() > 1).SelectMany(g => g).Select(s => s.Id).ToHashSet();
            foreach (var s in lista)
            {
                if (fica.Contains(s.Id))
                {
                    // Continua excluído: fora da conversão e do relatório (só a contagem).
                    permanecem.Add((tipo.Table, s.Id));
                    continue;
                }
                var motivos = new List<string>();
                if (repetidos.Contains(s.Id)) motivos.Add(CatalogoConversaoMotivo.NomeRepetido);
                if (s.Nome.Length > CatalogoRegras.NomeMaxLength) motivos.Add(CatalogoConversaoMotivo.NomeTamanho);
                if (motivos.Count > 0) pendencias.Add(Item(s, motivos));
                if (s.Excluido)
                {
                    aConverter.Add((tipo.Table, s.Id));
                    casos.Add(Item(s, [CatalogoConversaoMotivo.ExcluidoInativo]));
                }
            }
        }

        var modelosLista = modelos.OrderBy(m => m.BusinessUnitId).ThenBy(m => m.Id).ToList();
        var pnTodos = Contagem(modelosLista, m => m.PartNumber);
        var codTodos = Contagem(modelosLista, m => m.CodigoProduto);
        var ficaModelo = modelosLista
            .Where(m => m.Excluido && !m.Usado
                        && (Repete(pnTodos, m, m.PartNumber) || Repete(codTodos, m, m.CodigoProduto) || MotivosDeRegra(m).Count > 0))
            .Select(m => m.Id).ToHashSet();

        var participantesModelo = modelosLista.Where(m => !ficaModelo.Contains(m.Id)).ToList();
        var pnParticipantes = Contagem(participantesModelo, m => m.PartNumber);
        var codParticipantes = Contagem(participantesModelo, m => m.CodigoProduto);
        foreach (var m in modelosLista)
        {
            if (ficaModelo.Contains(m.Id))
            {
                permanecem.Add((Modelos, m.Id));
                continue;
            }
            var motivos = MotivosDeRegra(m);
            if (Repete(pnParticipantes, m, m.PartNumber)) motivos.Add(CatalogoConversaoMotivo.PartNumberRepetido);
            if (Repete(codParticipantes, m, m.CodigoProduto)) motivos.Add(CatalogoConversaoMotivo.CodigoProdutoRepetido);
            if (motivos.Count > 0) pendencias.Add(Item(m, Ordenar(motivos)));
            if (m.Excluido)
            {
                aConverter.Add((Modelos, m.Id));
                casos.Add(Item(m, [CatalogoConversaoMotivo.ExcluidoInativo]));
            }
        }

        return new Resultado(aConverter, permanecem, pendencias, casos);
    }

    /// <summary>Motivos de tamanho e de obrigatório do Modelo (Part Number e Código de Terceiros vazios contam como não informados).</summary>
    private static List<string> MotivosDeRegra(CatalogoModeloRow m)
    {
        var motivos = new List<string>();
        if (Vazio(m.PartNumber)) motivos.Add(CatalogoConversaoMotivo.PartNumberNaoInformado);
        if (Vazio(m.CodigoProduto)) motivos.Add(CatalogoConversaoMotivo.CodigoProdutoNaoInformado);
        if (m.PartNumber is { } pn && pn.Length > CatalogoRegras.PartNumberMaxLength) motivos.Add(CatalogoConversaoMotivo.PartNumberTamanho);
        if (m.CodigoProduto is { } cod && cod.Length > CatalogoRegras.CodigoProdutoMaxLength) motivos.Add(CatalogoConversaoMotivo.CodigoProdutoTamanho);
        if (m.Nome.Length > CatalogoRegras.NomeMaxLength) motivos.Add(CatalogoConversaoMotivo.NomeTamanho);
        return motivos;
    }

    private static readonly string[] OrdemMotivos =
    [
        CatalogoConversaoMotivo.PartNumberNaoInformado, CatalogoConversaoMotivo.PartNumberRepetido, CatalogoConversaoMotivo.PartNumberTamanho,
        CatalogoConversaoMotivo.CodigoProdutoNaoInformado, CatalogoConversaoMotivo.CodigoProdutoRepetido, CatalogoConversaoMotivo.CodigoProdutoTamanho,
        CatalogoConversaoMotivo.NomeTamanho,
    ];

    private static List<string> Ordenar(List<string> motivos) => [.. motivos.OrderBy(m => Array.IndexOf(OrdemMotivos, m))];

    private static bool Vazio(string? value) => string.IsNullOrEmpty(value?.Trim(' '));

    private static (int, string) Chave(CatalogoSimplesRow s) => (s.BusinessUnitId, CatalogoRegras.ChaveNome(s.Nome));

    private static Dictionary<(int, string), int> Contagem(IEnumerable<CatalogoModeloRow> modelos, Func<CatalogoModeloRow, string?> codigo) =>
        modelos.Where(m => !Vazio(codigo(m))).GroupBy(m => (m.BusinessUnitId, CatalogoRegras.ChaveCodigo(codigo(m)))).ToDictionary(g => g.Key, g => g.Count());

    private static bool Repete(Dictionary<(int, string), int> contagem, CatalogoModeloRow m, string? codigo) =>
        !Vazio(codigo) && contagem.TryGetValue((m.BusinessUnitId, CatalogoRegras.ChaveCodigo(codigo)), out var n) && n > 1;

    private static CatalogoConversaoItemDto Item(CatalogoSimplesRow s, IReadOnlyList<string> motivos) =>
        new(s.Cadastro, s.Id, s.BusinessUnitId, s.EmpresaCodigo, s.Nome, null, null, s.Status, s.Excluido, motivos,
            motivos.Select(CatalogoConversaoMotivo.Descricao).ToList());

    private static CatalogoConversaoItemDto Item(CatalogoModeloRow m, IReadOnlyList<string> motivos) =>
        new(Modelos, m.Id, m.BusinessUnitId, m.EmpresaCodigo, m.Nome, m.PartNumber, m.CodigoProduto, m.Status, m.Excluido, motivos,
            motivos.Select(CatalogoConversaoMotivo.Descricao).ToList());
}

/// <summary>
/// Conversão do catálogo atual (CAT-05). Roda como migração (<c>B05_CatalogoEquipamentos</c>) quando o relatório está sem pendência; com pendência a
/// migração não converte e, depois da correção na tela (a edição da CAT-01/CAT-02 aceita a correção dos registros listados), o administrador global
/// aciona a conversão por aqui — que confere o relatório de novo e, com pendência, não roda e informa as pendências (409). A conversão: o Código de
/// Terceiros do Modelo passa a ser o Código do Produto (o mesmo valor, na mesma coluna); o cadastro excluído logicamente vira Inativo (trilha
/// <c>conversao_&lt;tabela&gt;</c>), salvo o que continua excluído; marca <c>CATALOGO_CONVERSAO_CAT05</c>; e, na mesma transação, o índice único e
/// os tamanhos novos no banco.
/// </summary>
public sealed class CatalogoConversaoService(
    ICatalogoConversaoRepository repository,
    ICadastroRepository cadastros,
    IUnitOfWork unitOfWork,
    DirectAuditLog direct,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Chave de <c>system_configs</c> gravada quando a conversão roda (valor: data e hora da conversão).</summary>
    public const string MarcaConfigKey = "CATALOGO_CONVERSAO_CAT05";

    /// <summary>GET /api/v1/cadastros/modelos-ativo/relatorio-conversao: o relatório da empresa ativa (permissão <c>modelos_ativo</c> consultar).</summary>
    public async Task<CatalogoConversaoRelatorioDto> RelatorioEmpresaAsync(CancellationToken cancellationToken = default)
    {
        var marca = await cadastros.FindMarcaConversaoAsync(cancellationToken);
        var (simples, modelos) = await cadastros.ListConversaoAsync(cancellationToken);
        return Dto(marca, CatalogoConversaoRelatorio.Gerar(simples, modelos));
    }

    /// <summary>GET /api/v1/cadastros/conversao: o relatório de todas as empresas (administrador global).</summary>
    public async Task<CatalogoConversaoRelatorioDto> RelatorioAsync(CancellationToken cancellationToken = default)
    {
        var marca = await repository.FindMarcaAsync(cancellationToken);
        var (simples, modelos) = await repository.ListAsync(cancellationToken);
        return Dto(marca, CatalogoConversaoRelatorio.Gerar(simples, modelos));
    }

    /// <summary>POST /api/v1/cadastros/conversao: já executada = 409; com pendência = 409 com as pendências nos detalhes e nada gravado.</summary>
    public async Task<Result<CatalogoConversaoResultadoDto>> ConverterAsync(CancellationToken cancellationToken = default)
    {
        if (await repository.FindMarcaAsync(cancellationToken) is not null)
            return new Error(ErrorType.Conflict, CadastroMessages.ConversaoJaExecutada, "CONVERSION_ALREADY_EXECUTED");

        var (simples, modelos) = await repository.ListAsync(cancellationToken);
        var relatorio = CatalogoConversaoRelatorio.Gerar(simples, modelos);
        if (relatorio.Pendencias.Count > 0)
            return new Error(ErrorType.Conflict, CadastroMessages.ConversaoBloqueada, "CONVERSION_BLOCKED_BY_REPORT",
                relatorio.Pendencias.Select(i => ErrorDetail.Of(("code", "CATALOGO_COM_PENDENCIA"), ("cadastro", i.Cadastro), ("id", i.Id),
                    ("empresa", i.EmpresaCodigo), ("nome", i.Nome), ("motivos", string.Join("; ", i.DescricaoMotivos)))).ToList());

        var executadaEm = clock.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var convertidos = 0;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var tipo in CadastroTipo.All)
            {
                var ids = relatorio.AConverter.Where(a => a.Cadastro == tipo.Table).Select(a => a.Id).ToList();
                foreach (var cadastro in await repository.ListSimplesParaConverterAsync(tipo, ids, ct))
                {
                    repository.AddAuditLog(Audit(tipo.Table, cadastro.BusinessUnitId, cadastro.Id, cadastro.Status, cadastro.DeletedAt));
                    cadastro.Status = CadastroStatus.Inativo;
                    cadastro.DeletedAt = null;
                    convertidos++;
                }
            }
            var modeloIds = relatorio.AConverter.Where(a => a.Cadastro == CatalogoConversaoRelatorio.Modelos).Select(a => a.Id).ToList();
            foreach (var modelo in await repository.ListModelosParaConverterAsync(modeloIds, ct))
            {
                repository.AddAuditLog(Audit(CatalogoConversaoRelatorio.Modelos, modelo.BusinessUnitId, modelo.Id, modelo.Status, modelo.DeletedAt));
                modelo.Status = CadastroStatus.Inativo;
                modelo.DeletedAt = null;
                convertidos++;
            }
            repository.AddMarca(executadaEm);
            await unitOfWork.SaveChangesAsync(ct);
            await repository.AplicarRegrasNoBancoAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        return new CatalogoConversaoResultadoDto(convertidos, relatorio.PermanecemExcluidos.Count, executadaEm);
    }

    private static CatalogoConversaoRelatorioDto Dto(string? marca, CatalogoConversaoRelatorio.Resultado relatorio) =>
        new(marca is not null, marca, marca is null ? relatorio.AConverter.Count : 0, relatorio.PermanecemExcluidos.Count, relatorio.Pendencias,
            relatorio.Casos);

    private Domain.Auditoria.AuditLog Audit(string tabela, int businessUnitId, int id, string status, DateTime? deletedAt) =>
        direct.FromEntry(new AuditEntry($"conversao_{tabela}", tabela, AuditResult.Success)
        {
            ActorUserId = currentUser.Id,
            BusinessUnitId = businessUnitId,
            RecordId = id,
            OldValues = new AuditValues
            {
                ["status"] = status,
                ["deleted_at"] = deletedAt?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
            },
            NewValues = new AuditValues
            {
                ["status"] = CadastroStatus.Inativo,
                ["deleted_at"] = null,
                ["justificativa"] = CadastroMessages.JustificativaConversao,
            },
        });
}
