using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Personalização da própria conta (<c>/api/auth/me/...</c>), comparada ao ProfileController/UserPreferencesService/
/// ProfilePhotoService/ListPreferencesService do Node: preferências de interface, foto do perfil, preferências de tabela e filtros
/// salvos. Só autenticação; o usuário vem do token.
/// </summary>
public sealed class PerfilApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;

    public async ValueTask InitializeAsync() => _seed = await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Ana() => factory.ClientFor(_seed.Ana, "ana");

    private static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string url, string? json, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private static void AssertDetails(JsonElement error, string expectedJson) => Assert.Equal(expectedJson, error.GetProperty("details").GetRawText());

    private Task<List<Domain.Auditoria.AuditLog>> AuditAsync(string entity) =>
        factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Entity == entity).OrderBy(a => a.Id).ToListAsync(Ct));

    // ── Preferências de interface ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Preferencias_gravam_so_os_campos_informados_com_trilha()
    {
        var data = (await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/preferences", """{"theme":"dark"}""", HttpStatusCode.OK))
            .AssertSuccess("Preferências salvas.");
        Assert.Equal("""{"menuLayout":"side","theme":"dark","menuColor":"verde"}""", data.GetRawText());
        data = (await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/preferences", """{"menuColor":"azul","menuLayout":"top"}""", HttpStatusCode.OK))
            .AssertSuccess("Preferências salvas.");
        Assert.Equal("""{"menuLayout":"top","theme":"dark","menuColor":"azul"}""", data.GetRawText());

        var me = (await (await Ana().GetAsync("/api/auth/me", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal("""{"menuLayout":"top","theme":"dark","menuColor":"azul"}""", me.GetProperty("preferences").GetRawText());

        var trilha = await AuditAsync("user_preferences");
        Assert.Equal(2, trilha.Count);
        Assert.Equal(("preferencias_interface_atualizadas", _seed.Ana, _seed.Ana, _seed.Ana, (int?)null),
            (trilha[0].Action, trilha[0].ActorUserId, trilha[0].TargetUserId, trilha[0].RecordId, trilha[0].BusinessUnitId));
        Assert.Equal("""{"menuLayout":"side","theme":"light","menuColor":"verde"}""", trilha[0].OldValues);
        Assert.Equal("""{"menuLayout":"side","theme":"dark","menuColor":"verde"}""", trilha[0].NewValues);
    }

    [Fact]
    public async Task Preferencias_invalidas_com_os_detalhes_do_zod()
    {
        var url = "/api/auth/me/preferences";
        AssertDetails((await SendAsync(Ana(), HttpMethod.Put, url, """{"theme":"x","foo":1}""", HttpStatusCode.BadRequest))
                .AssertError("VALIDATION_ERROR", "Tema inválido. Use \"light\", \"dark\" ou \"system\"."),
            """[{"field":"theme","message":"Tema inválido. Use \"light\", \"dark\" ou \"system\"."},{"field":null,"message":"Campo não reconhecido: foo."}]""");
        AssertDetails((await SendAsync(Ana(), HttpMethod.Put, url, "{}", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Informe ao menos uma preferência: menuLayout, theme ou menuColor."), "[]");
        (await SendAsync(Ana(), HttpMethod.Put, url, "[]", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Expected object, received array");
        AssertDetails((await SendAsync(Ana(), HttpMethod.Put, url, "\"x\"", HttpStatusCode.BadRequest))
            .AssertError("INVALID_JSON", "Payload JSON inválido."), "[]"); // o body-parser estrito do Node recusa
        Assert.Empty(await AuditAsync("user_preferences"));

        var anonimo = await factory.CreateClient().PutAsync(url, Http.Body("""{"theme":"dark"}"""), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
    }

    // ── Foto do perfil ───────────────────────────────────────────────────────────────────────────────────────────────

    private static byte[] U32Be(int n) => [(byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n];

    private static byte[] PngChunk(string type, byte[] data) => [.. U32Be(data.Length), .. Encoding.Latin1.GetBytes(type), .. data, 0, 0, 0, 0];

    private static readonly byte[] Png =
        [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, .. PngChunk("IHDR", new byte[13]), .. PngChunk("IDAT", [1, 2, 3]), .. PngChunk("IEND", [])];

    private static readonly byte[] PngExif =
        [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, .. PngChunk("IHDR", new byte[13]), .. PngChunk("eXIf", [0x4d, 0x4d]), .. PngChunk("IEND", [])];

    private static readonly byte[] Jpeg = [0xff, 0xd8, 0xff, 0xe0, 0x00, 0x04, 0x4a, 0x46, 0xff, 0xda, 0x00, 0x02, 0xff, 0xd9];

    private static string Image(string mime, byte[] content) =>
        JsonSerializer.Serialize(new { image = $"data:{mime};base64,{Convert.ToBase64String(content)}" });

    [Fact]
    public async Task Foto_envio_leitura_substituicao_e_remocao()
    {
        (await SendAsync(Ana(), HttpMethod.Get, "/api/auth/me/photo", null, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Sem foto do perfil.");

        var salva = (await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/photo", Image("image/png", Png), HttpStatusCode.OK)).AssertSuccess("Foto do perfil salva.");
        Assert.Equal(["version"], salva.Keys());
        var version = salva.GetProperty("version").GetString()!;
        Assert.Matches("^[0-9a-z]+-[0-9a-f]{10}$", version);

        var foto = await Ana().GetAsync("/api/auth/me/photo", Ct);
        Assert.Equal(HttpStatusCode.OK, foto.StatusCode);
        Assert.Equal(Png, await foto.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal("image/png", foto.Content.Headers.ContentType!.MediaType);
        Assert.Equal((long)Png.Length, foto.Content.Headers.ContentLength);
        Assert.Equal("private, max-age=31536000, immutable", foto.Headers.NonValidated["Cache-Control"].ToString());
        Assert.Equal($"\"{version}\"", foto.Headers.ETag!.Tag);
        Assert.Equal("nosniff", foto.Headers.GetValues("X-Content-Type-Options").Single());
        var me = (await (await Ana().GetAsync("/api/auth/me", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(version, me.GetProperty("photo").GetProperty("version").GetString());

        (await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/photo", Image("image/jpeg", Jpeg), HttpStatusCode.OK)).AssertSuccess("Foto do perfil salva.");
        var gravada = await factory.WithDbAsync(db => db.UserProfilePhotos.SingleAsync(p => p.UserId == _seed.Ana, Ct));
        Assert.Equal(("image/jpeg", Jpeg.Length), (gravada.MimeType, gravada.SizeBytes));

        var removida = await SendAsync(Ana(), HttpMethod.Delete, "/api/auth/me/photo", null, HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, removida.AssertSuccess("Foto do perfil removida.").ValueKind);
        (await SendAsync(Ana(), HttpMethod.Get, "/api/auth/me/photo", null, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Sem foto do perfil.");
        (await SendAsync(Ana(), HttpMethod.Delete, "/api/auth/me/photo", null, HttpStatusCode.OK)).AssertSuccess("Foto do perfil removida."); // sem foto: ok

        var trilha = await AuditAsync("user_profile_photos");
        Assert.Equal(["foto_perfil_enviada", "foto_perfil_substituida", "foto_perfil_removida"], trilha.Select(a => a.Action));
        Assert.Equal($$"""{"mime_type":"image/png","size_bytes":{{Png.Length}},"version":"{{version}}"}""", trilha[0].NewValues); // sem a imagem
        Assert.Equal((_seed.Ana, _seed.Ana, (string?)null), (trilha[2].TargetUserId, trilha[2].RecordId, trilha[2].NewValues));
    }

    [Fact]
    public async Task Foto_invalida_responde_no_campo_image()
    {
        async Task Falha(string json, string message) =>
            AssertDetails((await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/photo", json, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", message),
                JsonSerializer.Serialize(new[] { new { field = "image", message } }, Techub.Core.Application.Security.SensitiveDataMasker.RawJsonOptions));

        await Falha("{}", "Envie a imagem da foto.");
        await Falha("""{"image":"https://exemplo.com/foto.png"}""", "Formato não aceito. Envie uma imagem JPG, PNG ou WebP.");
        await Falha(Image("image/webp", Png), "O conteúdo da imagem não corresponde ao tipo informado.");
        await Falha(Image("image/png", PngExif), "A imagem contém metadados (ex.: localização). Envie a imagem recortada pela tela.");
        Assert.Empty(await AuditAsync("user_profile_photos"));
    }

    // ── Preferências de tabela ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Preferencias_de_tabela_por_chave()
    {
        Assert.Equal("{}", (await SendAsync(Ana(), HttpMethod.Get, "/api/auth/me/table-preferences", null, HttpStatusCode.OK)).AssertSuccess("Success").GetRawText());

        var salva = (await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/table-preferences/clientes", """{"hiddenColumns":["cnpj","cnpj","status"],"density":"compact"}""",
            HttpStatusCode.OK)).AssertSuccess("Preferências da tabela salvas.");
        Assert.Equal("""{"hiddenColumns":["cnpj","status"],"density":"compact"}""", salva.GetRawText());
        await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/table-preferences/ativos", """{"hiddenColumns":[]}""", HttpStatusCode.OK);
        await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/table-preferences/clientes", """{"hiddenColumns":["nome"]}""", HttpStatusCode.OK); // substitui
        await factory.WithDbAsync(async db =>
        {
            db.UserTablePreferences.Add(new UserTablePreference { UserId = _seed.Ana, TableKey = "zz-legado", HiddenColumns = "não é json", Density = "mini" });
            db.UserTablePreferences.Add(new UserTablePreference { UserId = _seed.Admin, TableKey = "clientes", HiddenColumns = "[\"x\"]" });
            return await db.SaveChangesAsync(Ct);
        });

        var todas = (await SendAsync(Ana(), HttpMethod.Get, "/api/auth/me/table-preferences", null, HttpStatusCode.OK)).AssertSuccess("Success");
        Assert.Equal("""{"ativos":{"hiddenColumns":[],"density":"comfortable"},"clientes":{"hiddenColumns":["nome"],"density":"comfortable"},"zz-legado":{"hiddenColumns":[],"density":"comfortable"}}""",
            todas.GetRawText());
        Assert.Equal("[\"nome\"]", await factory.WithDbAsync(db =>
            db.UserTablePreferences.Where(p => p.UserId == _seed.Ana && p.TableKey == "clientes").Select(p => p.HiddenColumns).SingleAsync(Ct)));

        var chave = (await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/table-preferences/Clientes", """{"hiddenColumns":[]}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Identificador inválido: use letras minúsculas, números e hífen (até 60).");
        AssertDetails(chave, """[{"field":"tableKey","message":"Identificador inválido: use letras minúsculas, números e hífen (até 60)."}]""");
        AssertDetails((await SendAsync(Ana(), HttpMethod.Put, "/api/auth/me/table-preferences/clientes", """{"hiddenColumns":"cnpj"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Informe a lista de colunas ocultas."), """[{"field":"hiddenColumns","message":"Informe a lista de colunas ocultas."}]""");
    }

    // ── Filtros salvos ───────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<JsonElement> CreateFilterAsync(string json, HttpStatusCode status = HttpStatusCode.Created) =>
        await SendAsync(Ana(), HttpMethod.Post, "/api/auth/me/saved-filters", json, status);

    [Fact]
    public async Task Filtros_salvos_inclusao_padrao_unico_e_nome_unico_por_tela()
    {
        var primeiro = (await CreateFilterAsync("""{"screen":"base-instalada-geral","name":"  Pendentes   SP ","query":"?status=PENDENTE","isDefault":true}"""))
            .AssertSuccess("Filtro salvo.");
        Assert.Equal(["id", "screenKey", "name", "query", "isDefault"], primeiro.Keys());
        Assert.Equal(("base-instalada-geral", "Pendentes SP", "status=PENDENTE", true), (primeiro.GetProperty("screenKey").GetString(),
            primeiro.GetProperty("name").GetString(), primeiro.GetProperty("query").GetString(), primeiro.GetProperty("isDefault").GetBoolean()));
        var segundo = (await CreateFilterAsync("""{"screen":"base-instalada-geral","name":"Ativos","query":"situacao=ATIVO","isDefault":true}""")).AssertSuccess("Filtro salvo.");
        await CreateFilterAsync("""{"screen":"clientes","name":"Pendentes SP"}"""); // mesmo nome em outra tela: ok

        var duplicado = (await CreateFilterAsync("""{"screen":"base-instalada-geral","name":"pendentes sp"}""", HttpStatusCode.Conflict))
            .AssertError("CONFLICT", "Já existe um filtro com este nome nesta tela.");
        AssertDetails(duplicado, """[{"field":"name","message":"Já existe um filtro com este nome nesta tela."}]""");

        var lista = (await SendAsync(Ana(), HttpMethod.Get, "/api/auth/me/saved-filters?screen=base-instalada-geral", null, HttpStatusCode.OK)).AssertSuccess("Success");
        Assert.Equal([("Ativos", true), ("Pendentes SP", false)], lista.EnumerateArray()
            .Select(f => (f.GetProperty("name").GetString(), f.GetProperty("isDefault").GetBoolean()))); // o padrão novo desmarca o anterior
        Assert.Equal(3, (await SendAsync(Ana(), HttpMethod.Get, "/api/auth/me/saved-filters?screen=", null, HttpStatusCode.OK)).AssertSuccess("Success")
            .GetArrayLength());
        Assert.Equal(0, (await SendAsync(factory.ClientFor(_seed.Admin, "admin"), HttpMethod.Get, "/api/auth/me/saved-filters", null, HttpStatusCode.OK))
            .AssertSuccess("Success").GetArrayLength()); // só os da própria conta
        AssertDetails((await SendAsync(Ana(), HttpMethod.Get, "/api/auth/me/saved-filters?screen=Tela", null, HttpStatusCode.BadRequest))
                .AssertError("VALIDATION_ERROR", "Identificador inválido: use letras minúsculas, números e hífen (até 60)."),
            """[{"field":"screen","message":"Identificador inválido: use letras minúsculas, números e hífen (até 60)."}]""");
        (await SendAsync(Ana(), HttpMethod.Get, "/api/auth/me/saved-filters?screen=a&screen=b", null, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Identificador inválido: use letras minúsculas, números e hífen (até 60).");

        // Alteração: renomear (nome único), padrão (desmarca os outros) e consulta.
        var id = primeiro.GetProperty("id").GetInt32();
        var alterado = (await SendAsync(Ana(), HttpMethod.Put, $"/api/auth/me/saved-filters/{id}", """{"isDefault":true,"query":"?x=1"}""", HttpStatusCode.OK))
            .AssertSuccess("Filtro atualizado.");
        Assert.Equal($$"""{"id":{{id}},"screenKey":"base-instalada-geral","name":"Pendentes SP","query":"x=1","isDefault":true}""", alterado.GetRawText());
        Assert.False(await factory.WithDbAsync(db => db.UserSavedFilters.Where(f => f.Id == segundo.GetProperty("id").GetInt32()).Select(f => f.IsDefault).SingleAsync(Ct)));
        (await SendAsync(Ana(), HttpMethod.Put, $"/api/auth/me/saved-filters/{id}", """{"name":"ATIVOS"}""", HttpStatusCode.Conflict))
            .AssertError("CONFLICT", "Já existe um filtro com este nome nesta tela.");
        (await SendAsync(Ana(), HttpMethod.Put, $"/api/auth/me/saved-filters/{id}", """{"name":"Pendentes SP"}""", HttpStatusCode.OK)).AssertSuccess("Filtro atualizado.");

        // 404: id inválido, de outra conta ou inexistente.
        foreach (var url in new[] { "/api/auth/me/saved-filters/abc", "/api/auth/me/saved-filters/0", "/api/auth/me/saved-filters/999999" })
            AssertDetails((await SendAsync(Ana(), HttpMethod.Put, url, "{}", HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Filtro salvo não encontrado."), "[]");
        (await SendAsync(factory.ClientFor(_seed.Admin, "admin"), HttpMethod.Delete, $"/api/auth/me/saved-filters/{id}", null, HttpStatusCode.NotFound))
            .AssertError("NOT_FOUND", "Filtro salvo não encontrado.");

        var excluido = await SendAsync(Ana(), HttpMethod.Delete, $"/api/auth/me/saved-filters/{id}", null, HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, excluido.AssertSuccess("Filtro excluído.").ValueKind);
        (await SendAsync(Ana(), HttpMethod.Delete, $"/api/auth/me/saved-filters/{id}", null, HttpStatusCode.NotFound)).AssertError("NOT_FOUND", "Filtro salvo não encontrado.");
    }

    [Fact]
    public async Task Filtros_salvos_validacao_e_limites()
    {
        AssertDetails((await CreateFilterAsync("""{"name":"x"}""", HttpStatusCode.BadRequest))
                .AssertError("VALIDATION_ERROR", "Identificador inválido: use letras minúsculas, números e hífen (até 60)."),
            """[{"field":"screen","message":"Identificador inválido: use letras minúsculas, números e hífen (até 60)."}]""");
        AssertDetails((await CreateFilterAsync("""{"screen":"clientes","name":" "}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Informe o nome do filtro."), """[{"field":"name","message":"Informe o nome do filtro."}]""");
        AssertDetails((await CreateFilterAsync("""{"screen":"clientes","name":"a","isDefault":"sim"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Valor inválido para \"padrão da tela\"."), """[{"field":"isDefault","message":"Valor inválido para \"padrão da tela\"."}]""");

        await factory.WithDbAsync(async db =>
        {
            for (var i = 0; i < 20; i++)
                db.UserSavedFilters.Add(new UserSavedFilter { UserId = _seed.Ana, ScreenKey = "clientes", Name = $"F{i}", NameKey = $"f{i}" });
            return await db.SaveChangesAsync(Ct);
        });
        AssertDetails((await CreateFilterAsync("""{"screen":"clientes","name":"Mais um"}""", HttpStatusCode.Conflict))
            .AssertError("CONFLICT", "Limite de 20 filtros salvos nesta tela. Exclua algum para salvar outro."), "[]");

        await factory.WithDbAsync(async db =>
        {
            for (var i = 0; i < 180; i++)
                db.UserSavedFilters.Add(new UserSavedFilter { UserId = _seed.Ana, ScreenKey = $"tela-{i % 10}", Name = $"G{i}", NameKey = $"g{i}" });
            return await db.SaveChangesAsync(Ct);
        });
        (await CreateFilterAsync("""{"screen":"nova","name":"Um"}""", HttpStatusCode.Conflict))
            .AssertError("CONFLICT", "Limite de 200 filtros salvos na conta. Exclua algum para salvar outro.");
    }
}
