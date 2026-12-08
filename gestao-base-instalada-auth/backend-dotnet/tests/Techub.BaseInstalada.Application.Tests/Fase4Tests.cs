using System.Text;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Ativos.Importacao;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Application.Localidades;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.BaseInstalada.Domain.Localidades;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Import;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Etapa 4: validações expostas para o ciclo (validateForCiclo de localidade, filial e ativo), regras puras da importação de
/// ativos (normalizeKey, mapHeaders, classificação), leitura de CSV como o exceljs/fast-csv e o <c>String(n)</c> do JavaScript.
/// </summary>
public sealed class Fase4Tests
{
    private const int Bu = 1;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ── Validações para o ciclo (etapa 5) ────────────────────────────────────────────────────────────────────────────

    private sealed class LocalidadeRepo(params Localidade[] localidades) : ILocalidadeRepository
    {
        public Task<Localidade?> GetAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(localidades.FirstOrDefault(l => l.Id == id && l.BusinessUnitId == Bu && l.DeletedAt == null));
        public Task<(IReadOnlyList<LocalidadeListItemDto> Items, int Total)> ListAsync(LocalidadeListFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<string?> FindClienteNomeAsync(int clienteId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> ClienteExistsAsync(int clienteId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> ExistsCodigoAsync(int clienteId, string codigo, int? exceptId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> HasActiveCicloAsync(int localidadeId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<LookupItemDto<LocalidadeLookupMeta>>> LookupAsync(int clienteId, string? search, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Add(Localidade localidade) => throw new NotSupportedException();
    }

    private sealed class FilialRepo(params Filial[] filiais) : IFilialRepository
    {
        public Task<Filial?> GetAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(filiais.FirstOrDefault(f => f.Id == id && f.BusinessUnitId == Bu && f.DeletedAt == null));
        public Task<(IReadOnlyList<FilialDto> Items, int Total)> ListAsync(FilialListFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> ExistsCodigoAsync(string codigo, int? exceptId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<(int Total, IReadOnlyList<FilialUsoCicloRow> Items)> ListCiclosNaoEncerradosAsync(int filialId, int limit,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<LookupItemDto<FilialLookupMeta>>> LookupAsync(string? search, int limit, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void Add(Filial filial) => throw new NotSupportedException();
        public void AddAuditLog(Domain.Auditoria.AuditLog log) => throw new NotSupportedException();
    }

    private sealed class AtivoRepo(params Ativo[] ativos) : IAtivoRepository
    {
        public Task<Ativo?> GetAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ativos.FirstOrDefault(a => a.Id == id && a.BusinessUnitId == Bu && a.DeletedAt == null));
        public Task<(IReadOnlyList<AtivoListItemDto> Items, int Total)> ListAsync(AtivoListFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<AtivoDetailDto?> GetDetailAsync(int id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<AtivoModeloRef?> FindModeloAtivoAsync(int modeloId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> ExistsNumeroSerieAsync(string numeroSerie, int? exceptId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> ExistsPatrimonioAsync(string patrimonio, int? exceptId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> HasActiveCicloAsync(int ativoId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int?> FindNumeroSerieDonoAsync(string numeroSerieNormalizado, int? exceptId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AtivoCicloAbertoRow>> ListCiclosNaoEncerradosAsync(int ativoId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<LookupItemDto<AtivoLookupMeta>>> LookupAsync(AtivoLookupFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ImportModelo>> ListModelosForImportAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ImportAtivoExistente>> FindForImportAsync(IReadOnlyCollection<string> series, IReadOnlyCollection<string> patrimonios,
            IReadOnlyCollection<string> codigos, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void DiscardChanges() { }
        public void Add(Ativo ativo) => throw new NotSupportedException();
    }

    private static (BusinessUnitContext Bu, FixedClock Clock, AuditService Audit, Eventos.DomainEventService Events, FakeEntitySnapshotService Snapshots) Infra()
    {
        var businessUnit = new BusinessUnitContext();
        businessUnit.Activate(Bu);
        var clock = new FixedClock(new DateTime(2026, 11, 27, 10, 0, 0));
        var user = new FakeCurrentUser();
        return (businessUnit, clock, new AuditService(new FakeAuditTrail(), user, businessUnit),
            Fakes.DomainEvents(new FakeDomainEventStore(), businessUnit, clock), new FakeEntitySnapshotService());
    }

    [Fact]
    public async Task Filial_das_NFs_do_ciclo_precisa_existir_na_empresa_e_estar_ativa_no_campo_da_filial()
    {
        // AJ-BI-03: mensagens "...empresa ativa." e "Filial de {saída|entrada} não está ativa.", no campo da filial de cada NF.
        var (bu, clock, _, events, snapshots) = Infra();
        var ativa = new Filial { BusinessUnitId = Bu, Codigo = "SP", Nome = "SP" }.WithId(1);
        var inativa = new Filial { BusinessUnitId = Bu, Codigo = "RJ", Nome = "RJ", Status = FilialStatus.Inativo }.WithId(2);
        var user = new FakeCurrentUser();
        var service = new FilialService(new FilialRepo(ativa, inativa), new FakeUnitOfWork(() => { }),
            new DirectAuditLog(user, bu, new FakeRequestContext(), clock), events, snapshots, bu, user);

        Assert.Null(await service.ValidateForCicloAsync(1, FilialUsoCiclo.Saida, Ct));
        Assert.Null(await service.ValidateForCicloAsync(1, FilialUsoCiclo.Entrada, Ct));
        var naoEncontrada = await service.ValidateForCicloAsync(99, FilialUsoCiclo.Saida, Ct);
        Assert.Equal("Filial não encontrada ou não pertence à empresa ativa.", naoEncontrada!.Message);
        Assert.Equal("filial_saida_id", naoEncontrada.DetailsOrEmpty[0]["field"]);
        var saida = await service.ValidateForCicloAsync(2, FilialUsoCiclo.Saida, Ct);
        Assert.Equal(("Filial de saída não está ativa.", 400), (saida!.Message, saida.Status));
        var entrada = await service.ValidateForCicloAsync(2, FilialUsoCiclo.Entrada, Ct);
        Assert.Equal("Filial de entrada não está ativa.", entrada!.Message);
        Assert.Equal("nf_devolucao_filial_entrada_id", entrada.DetailsOrEmpty[0]["field"]);
    }

    [Fact]
    public async Task Ativo_para_o_ciclo_precisa_existir_na_BU_e_estar_ativo()
    {
        var (bu, _, audit, events, snapshots) = Infra();
        var ativo = new Ativo { BusinessUnitId = Bu, Descricao = "A" }.WithId(1);
        var manutencao = new Ativo { BusinessUnitId = Bu, Descricao = "M", Status = AtivoStatus.Baixado }.WithId(2);
        var service = new AtivoService(new AtivoRepo(ativo, manutencao), new FakeUnitOfWork(() => { }), audit, events, snapshots, bu,
            new FakeCurrentUser());

        Assert.Null(await service.ValidateForCicloAsync(1, Ct));
        var naoEncontrado = await service.ValidateForCicloAsync(5, Ct);
        Assert.Equal("Ativo não encontrado ou não pertence à Business Unit ativa.", naoEncontrado!.Message);
        Assert.Equal("ativo_id", naoEncontrado.DetailsOrEmpty[0]["field"]);
        Assert.Equal("O ativo informado não está ativo.", (await service.ValidateForCicloAsync(2, Ct))!.Message);
    }

    // ── Importação: regras puras ─────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Número de Série", "numerodeserie")]
    [InlineData("  Código de terceiros ", "codigodeterceiros")]
    [InlineData("EM_MANUTENÇÃO", "emmanutencao")]
    [InlineData("SN-123/ä", "sn123a")]
    [InlineData(null, "")]
    public void NormalizeKey_como_o_Node(string? value, string expected) => Assert.Equal(expected, ImportAtivosClassifier.NormalizeKey(value));

    [Fact]
    public void MapHeaders_primeiro_titulo_de_cada_campo_e_mensagem_das_obrigatorias()
    {
        var (map, error) = ImportAtivosClassifier.MapHeaders(["Situação", "Descricao", "Status", "Código Modelo", "Outra"]);
        Assert.Null(error);
        Assert.Equal("Situação", map!["status"]);
        Assert.Equal("Código Modelo", map["modelo"]);

        var (semMapa, mensagem) = ImportAtivosClassifier.MapHeaders(["Série"]);
        Assert.Null(semMapa);
        Assert.Equal("Colunas obrigatórias ausentes: Descrição, Modelo. Use o modelo da planilha.", mensagem);
    }

    [Fact]
    public void ReadRows_titulo_repetido_vale_a_ultima_coluna_e_linhas_sem_valor_ficam_de_fora()
    {
        var table = new SpreadsheetTable(
        [
            new SpreadsheetRow(1, ["Descrição", "", "Descrição", "Modelo"]),
            new SpreadsheetRow(2, ["primeira", "sem título", "segunda", "M"]),
            new SpreadsheetRow(3, ["", "só na coluna sem título", "", ""]),
        ]);

        var (headers, rows) = ImportAtivosClassifier.ReadRows(table);

        Assert.Equal(["Descrição", "Descrição", "Modelo"], headers);
        var row = Assert.Single(rows);
        Assert.Equal("segunda", row.Values["Descrição"]);
    }

    [Fact]
    public void Classify_vazio_mantem_o_valor_e_comparacao_ignora_caixa_e_acento()
    {
        var modelos = new[] { new ImportModelo(10, "Latitude", "LAT", "ATIVO") };
        var ativos = new[] { new ImportAtivoExistente(1, "Notebook Dell", 10, "SN-1", null, "PAT-1", null, "ATIVO") };
        var (map, _) = ImportAtivosClassifier.MapHeaders(["Descrição", "Modelo", "Série", "Patrimônio", "Situação"]);
        var rows = new[]
        {
            new ImportRow(2, new Dictionary<string, string> { ["Descrição"] = "NOTEBOOK DÉLL", ["Modelo"] = "lat", ["Série"] = "sn-1", ["Patrimônio"] = "", ["Situação"] = "ativo" }),
            new ImportRow(3, new Dictionary<string, string> { ["Descrição"] = "Outro", ["Modelo"] = "Latitude", ["Série"] = "", ["Patrimônio"] = "PAT-1", ["Situação"] = "BAIXADO" }),
        };

        var linhas = ImportAtivosClassifier.Classify(rows, map!, modelos, ativos);

        Assert.Equal(ImportClassificacao.SemAlteracao, linhas[0].Classificacao); // mesma chave normalizada; patrimônio vazio mantém
        Assert.Equal(1, linhas[0].AtivoId);
        Assert.Equal(ImportClassificacao.Substituicao, linhas[1].Classificacao);
        Assert.Equal([new ImportMudanca("descricao", "Notebook Dell", "Outro"), new ImportMudanca("status", "Ativo", "Baixado")], linhas[1].Mudancas);
        Assert.Equal("BAIXADO", ImportAtivosClassifier.StatusDe("Baixado"));
        Assert.Equal("QUALQUER", ImportAtivosClassifier.StatusDe("qualquer"));
        Assert.Null(ImportAtivosClassifier.StatusDe(""));
    }

    // ── CSV (exceljs + fast-csv) ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Csv_com_BOM_ponto_e_virgula_aspas_e_linha_vazia_contando_no_numero()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("a;b,c;d\r\n\"x;\"\"y\"\"\" ; 000123 \r\n\r\nz\n")).ToArray();

        var table = CsvSheetReader.Read(bytes);

        Assert.Equal([1, 2, 3, 4], table.Rows.Select(r => r.Number));
        Assert.Equal(["a", "b,c", "d"], table.Rows[0].Cells);
        Assert.Equal(["x;\"y\"", "000123"], table.Rows[1].Cells); // texto como digitado (o exceljs perdia o zero à esquerda)
        Assert.Empty(table.Rows[2].Cells);
        Assert.Equal("z", table.Rows[3].Cell(1));
        Assert.Equal("", table.Rows[3].Cell(5));
    }

    [Theory]
    [InlineData("a,b;c\n1", ',')]
    [InlineData("a;b;c,d\n1", ';')]
    [InlineData("a;b\r\n1,2,3,4", ';')]
    [InlineData("a,b", ',')]
    public void Csv_separador_pela_primeira_linha(string text, char expected) => Assert.Equal(expected, CsvSheetReader.DetectDelimiter(text));

    [Theory]
    [InlineData("a;b\n\"aberta;x")]
    [InlineData("\"fechada\"depois;x")]
    public void Csv_malformado_e_ilegivel(string text) =>
        Assert.Throws<SpreadsheetReadException>(() => CsvSheetReader.Read(Encoding.UTF8.GetBytes(text)));

    // ── String(n) do JavaScript (células numéricas do .xlsx) ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData(12345d, "12345")]
    [InlineData(1.5d, "1.5")]
    [InlineData(-0.25d, "-0.25")]
    [InlineData(0.000001d, "0.000001")]
    [InlineData(0.0000001d, "1e-7")]
    [InlineData(1e15d, "1000000000000000")]
    [InlineData(1e21d, "1e+21")]
    [InlineData(1.5e21d, "1.5e+21")]
    [InlineData(123456789012345d, "123456789012345")]
    [InlineData(0.1d + 0.2d, "0.30000000000000004")]
    [InlineData(-0d, "0")]
    public void NumberToString_como_o_JavaScript(double value, string expected) => Assert.Equal(expected, NodeCompat.NumberToString(value));
}
