using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Historico;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Tests;

internal sealed class FakeChangeHistoryRepository : IChangeHistoryRepository
{
    public HashSet<(string Table, int Id)> Records { get; } = [];
    public List<HistoryAuditRow> Rows { get; } = [];
    public Dictionary<string, Dictionary<int, string>> Labels { get; } = [];
    public List<(string Table, int[] Ids)> LabelRequests { get; } = [];

    public Task<bool> RecordExistsAsync(string table, int recordId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Records.Contains((table, recordId)));

    public Task<IReadOnlyList<HistoryAuditRow>> ListAuditAsync(string table, int recordId, int limit, CancellationToken cancellationToken = default,
        IReadOnlyCollection<string>? actions = null) =>
        Task.FromResult<IReadOnlyList<HistoryAuditRow>>(Rows.Where(r => actions == null || actions.Contains(r.Action)).Take(limit).ToList());

    public Task<IReadOnlyDictionary<int, string>> LoadLabelsAsync(string table, IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        LabelRequests.Add((table, ids.Order().ToArray()));
        var map = Labels.GetValueOrDefault(table) ?? [];
        return Task.FromResult<IReadOnlyDictionary<int, string>>(ids.Where(map.ContainsKey).ToDictionary(id => id, id => map[id]));
    }
}

/// <summary>Regras do histórico de alterações (HistoryService do Node): tipo, diferenças, chaves estrangeiras, quem fez.</summary>
public sealed class ChangeHistoryServiceTests
{
    private readonly FakeChangeHistoryRepository _repository = new();
    private readonly ChangeHistoryService _service;
    private int _nextId = 1;

    public ChangeHistoryServiceTests()
    {
        _service = new ChangeHistoryService(_repository, new FixedClock(new DateTime(2026, 11, 26, 10, 0, 0)));
        _repository.Records.Add(("clientes", 7));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private void Row(string action, string? oldValues, string? newValues, int? actor = 5, string? actorName = "Ana", DateTime? at = null) =>
        _repository.Rows.Add(new HistoryAuditRow(_nextId++, action, oldValues, newValues, at ?? new DateTime(2026, 11, 20, 15, 30, 0), actor, actorName));

    private async Task<IReadOnlyList<HistoryEntryDto>> GetAsync() => (await _service.GetAsync(HistoryResources.Clientes, 7, Ct)).Value;

    private static string Json(JsonNode? node) => node?.ToJsonString() ?? "null";

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task Id_invalido_e_404(int? id)
    {
        var result = await _service.GetAsync(HistoryResources.Clientes, id, Ct);

        Assert.Equal((404, "Registro não encontrado."), (result.Error!.Status, result.Error.Message));
        Assert.Null(result.Error.Code); // código padrão do status: NOT_FOUND
    }

    [Fact]
    public async Task Registro_fora_da_BU_e_404()
    {
        var result = await _service.GetAsync(HistoryResources.Clientes, 8, Ct);

        Assert.Equal((ErrorType.NotFound, "Registro não encontrado ou não pertence à BU ativa."), (result.Error!.Type, result.Error.Message));
    }

    [Fact]
    public async Task Criacao_alteracao_e_exclusao_campo_a_campo()
    {
        Row("criacao_cliente", null, """{"business_unit_id":1,"razao_social":"Alfa","nome_fantasia":"","cnpj":"11222333000181","status":"ATIVO","codigo_terceiros":null}""");
        Row("edicao_cliente", """{"razao_social":"Alfa","cnpj":"11222333000181","status":"ATIVO"}""", """{"razao_social":"Alfa Ltda","status":"ATIVO","endereco":"Rua B"}""");
        Row("inativacao_cliente", """{"status":"ATIVO","updated_at":"x"}""", """{"status":"INATIVO","deleted_at":"2026-11-26T13:00:00.000Z"}""");
        Row("exclusao_vinculo", """{"projeto_id":3}""", null);

        var entries = await GetAsync();

        Assert.Equal(["create", "update", "update", "delete"], entries.Select(e => e.Type));
        Assert.Equal(["razao_social", "cnpj", "status"], entries[0].Changes.Select(c => c.Field)); // sem técnicos, vazios e nulos
        Assert.All(entries[0].Changes, c => Assert.Null(c.OldValue));
        Assert.Equal(["razao_social:\"Alfa\"→\"Alfa Ltda\"", "endereco:null→\"Rua B\""],
            entries[1].Changes.Select(c => $"{c.Field}:{Json(c.OldValue)}→{Json(c.NewValue)}")); // cnpj não veio no novo; status igual
        Assert.Equal(["status:\"ATIVO\"→\"INATIVO\""], entries[2].Changes.Select(c => $"{c.Field}:{Json(c.OldValue)}→{Json(c.NewValue)}"));
        Assert.Null(Assert.Single(entries[3].Changes).NewValue);
    }

    [Fact]
    public async Task Alteracao_sem_mudanca_sai_do_historico()
    {
        Row("edicao_cliente", """{"status":"ATIVO","valor":1}""", """{"status":"ATIVO","valor":1.0,"updated_at":"agora"}""");

        Assert.Empty(await GetAsync());
    }

    [Fact]
    public async Task Igualdade_como_JSON_stringify()
    {
        Assert.True(ChangeHistoryService.SameAsJson(JsonNode.Parse("[1,2]"), JsonNode.Parse("[1.0,2]")));
        Assert.False(ChangeHistoryService.SameAsJson(JsonNode.Parse("1"), JsonNode.Parse("\"1\"")));
        Assert.False(ChangeHistoryService.SameAsJson(JsonNode.Parse("""{"a":1,"b":2}"""), JsonNode.Parse("""{"b":2,"a":1}""")));
        Assert.True(ChangeHistoryService.SameAsJson(null, null));
        Assert.False(ChangeHistoryService.SameAsJson(JsonNode.Parse("true"), JsonNode.Parse("false")));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Chaves_estrangeiras_viram_texto_em_lote()
    {
        _repository.Labels["projetos"] = new() { [3] = "PRJ-3 - Três", [4] = "PRJ-4 - Quatro" };
        _repository.Labels["contratos"] = new() { [9] = "CT-009" };
        Row("edicao_cliente", """{"projetoIds":[3],"contrato_id":9}""", """{"projetoIds":[3,4,77],"contrato_id":"9"}""");
        Row("edicao_cliente", """{"projeto_id":4}""", """{"projeto_id":0}""");

        var entries = await GetAsync();

        Assert.Equal("""["PRJ-3 - Três"]""", entries[0].Changes[0].OldValue!.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        Assert.Equal(["PRJ-3 - Três", "PRJ-4 - Quatro", "(registro não encontrado)"], entries[0].Changes[0].NewValue!.AsArray().Select(n => n!.GetValue<string>()));
        var contrato = Assert.Single(entries[0].Changes, c => c.Field == "contrato_id"); // 9 × "9": JSON diferente = mudança (como o Node)
        Assert.Equal(("CT-009", "CT-009"), (contrato.OldValue!.GetValue<string>(), contrato.NewValue!.GetValue<string>()));
        Assert.Equal("(registro não encontrado)", entries[1].Changes[0].NewValue!.GetValue<string>()); // id 0
        Assert.Equal("PRJ-4 - Quatro", entries[1].Changes[0].OldValue!.GetValue<string>());
        Assert.Equal(["contratos:9", "projetos:3,4,77"],
            _repository.LabelRequests.OrderBy(r => r.Table).Select(r => $"{r.Table}:{string.Join(',', r.Ids)}"));
    }

    [Fact]
    public async Task Quem_fez_e_quando()
    {
        Row("criacao_cliente", null, """{"status":"ATIVO"}""", actor: 5, actorName: "Ana", at: new DateTime(2026, 11, 20, 15, 30, 0));
        Row("criacao_cliente", null, """{"status":"ATIVO"}""", actor: 6, actorName: null);
        Row("criacao_cliente", null, """{"status":"ATIVO"}""", actor: null, actorName: null, at: null);
        _repository.Rows[2] = _repository.Rows[2] with { CreatedAt = null };

        var entries = await GetAsync();

        Assert.Equal("2026-11-20T18:30:00.000Z", entries[0].At); // horário local (−03:00) → UTC
        Assert.Equal(new HistoryActorDto(5, "Ana"), entries[0].Actor);
        Assert.Equal(new HistoryActorDto(6, "Usuário removido"), entries[1].Actor);
        Assert.Null(entries[2].Actor);
        Assert.Equal("1970-01-01T00:00:00.000Z", entries[2].At); // new Date(null)
    }

    [Theory]
    [InlineData("""{"a":1}""", true)]
    [InlineData("\"{\\\"a\\\":1}\"", true)] // JSON gravado duas vezes
    [InlineData("[1,2]", false)]
    [InlineData("\"texto\"", false)]
    [InlineData("nao-json", false)]
    [InlineData(null, false)]
    public void Valores_gravados_viram_objeto(string? json, bool isObject) =>
        Assert.Equal(isObject, ChangeHistoryService.ParseObject(json) is not null);

    [Theory]
    [InlineData("exclusao_cliente", null, null, "delete")]
    [InlineData("exclusao_cliente", """{"a":1}""", "{}", "update")] // {} é "verdadeiro" no JS: não é exclusão
    [InlineData("cancelado_lote", """{"a":1}""", null, "delete")]
    [InlineData("cadastro_x", """{"a":1}""", """{"a":2}""", "create")]
    [InlineData("qualquer", null, """{"a":2}""", "create")]
    [InlineData("qualquer", """{"a":1}""", """{"a":2}""", "update")]
    public void Tipo_do_evento(string action, string? oldValues, string? newValues, string expected) =>
        Assert.Equal(expected, ChangeHistoryService.EntryType(action, ChangeHistoryService.ParseObject(oldValues), ChangeHistoryService.ParseObject(newValues)));
}
