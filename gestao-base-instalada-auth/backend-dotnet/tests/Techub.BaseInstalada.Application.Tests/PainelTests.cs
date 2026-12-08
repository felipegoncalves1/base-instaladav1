using System.Text;
using System.Text.Json;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Dashboard;
using Techub.BaseInstalada.Application.Home;
using Techub.BaseInstalada.Application.Perfil;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Regras puras da etapa 6 (painel e preferências do usuário), com os vetores do Node: <c>parsePreferencesChange</c> (zod 3.25,
/// gerados com o próprio schema), ListPreferencesService (list-preferences.test.ts), ProfilePhotoService (profile-photo.test.ts),
/// HomeService (catálogo de ações rápidas) e o <c>Number(x)</c> do JavaScript usado pelo dashboard.
/// </summary>
public sealed class PainelTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    // ── Preferências de interface (zod .strict()) ────────────────────────────────────────────────────────────────────

    [Fact]
    public void Preferencias_validas_e_campos_informados()
    {
        Assert.Equal(new Dictionary<string, string> { ["menuLayout"] = "top" }, InterfacePreferencesRules.Parse(Json("""{"menuLayout":"top"}""")).Value);
        Assert.Equal(new Dictionary<string, string> { ["theme"] = "dark", ["menuColor"] = "azul" },
            InterfacePreferencesRules.Parse(Json("""{"theme":"dark","menuColor":"azul"}""")).Value);
    }

    [Theory]
    [InlineData("{}", "Informe ao menos uma preferência: menuLayout, theme ou menuColor.", "[]")]
    [InlineData("[]", "Expected object, received array", """[{"field":null,"message":"Expected object, received array"}]""")]
    [InlineData("""{"menuLayout":"x"}""", "Posição do menu inválida. Use \"side\" ou \"top\".", """[{"field":"menuLayout","message":"Posição do menu inválida. Use \"side\" ou \"top\"."}]""")]
    [InlineData("""{"menuLayout":null}""", "Posição do menu inválida. Use \"side\" ou \"top\".", """[{"field":"menuLayout","message":"Posição do menu inválida. Use \"side\" ou \"top\"."}]""")]
    [InlineData("""{"menuColor":"AZUL"}""", "Cor do menu inválida. Use verde, grafite, azul, petroleo.", """[{"field":"menuColor","message":"Cor do menu inválida. Use verde, grafite, azul, petroleo."}]""")]
    [InlineData("""{"foo":1}""", "Campo não reconhecido: foo.", """[{"field":null,"message":"Campo não reconhecido: foo."}]""")]
    [InlineData("""{"theme":"x","menuColor":"y","foo":1,"bar":2}""", "Tema inválido. Use \"light\", \"dark\" ou \"system\".",
        """[{"field":"theme","message":"Tema inválido. Use \"light\", \"dark\" ou \"system\"."},{"field":"menuColor","message":"Cor do menu inválida. Use verde, grafite, azul, petroleo."},{"field":null,"message":"Campo não reconhecido: foo, bar."}]""")]
    public void Preferencias_invalidas_como_o_zod(string body, string message, string details)
    {
        var error = InterfacePreferencesRules.Parse(Json(body)).Error!;
        Assert.Equal((400, message), (error.Status, error.Message));
        Assert.Equal(details, JsonSerializer.Serialize(error.DetailsOrEmpty, Core.Application.Security.SensitiveDataMasker.RawJsonOptions));
    }

    // ── Preferências de tabela e filtros salvos ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void Tabela_aceita_colunas_e_densidade_e_remove_repetidas()
    {
        Assert.Equal(new TablePreferenceDto(["cnpj", "status"], "compact"),
            ListPreferences.ParseTablePreference(Json("""{"hiddenColumns":["cnpj","cnpj","status"],"density":"compact"}""")).Value,
            new TablePreferenceComparer());
        Assert.Equal("comfortable", ListPreferences.ParseTablePreference(Json("""{"hiddenColumns":[]}""")).Value.Density);
        // 60 repetidas viram 1 (o limite de 50 é depois de tirar as repetidas).
        Assert.Single(ListPreferences.ParseTablePreference(Json($"{{\"hiddenColumns\":[{string.Join(",", Enumerable.Repeat("\"a\"", 60))}]}}")).Value.HiddenColumns);
    }

    [Theory]
    [InlineData("""{"hiddenColumns":"cnpj"}""", "hiddenColumns", "Informe a lista de colunas ocultas.")]
    [InlineData("[]", "hiddenColumns", "Informe a lista de colunas ocultas.")]
    [InlineData("""{"hiddenColumns":[1]}""", "hiddenColumns", "Lista de colunas ocultas inválida.")]
    [InlineData("""{"hiddenColumns":["a b"]}""", "hiddenColumns", "Lista de colunas ocultas inválida.")]
    [InlineData("""{"hiddenColumns":[],"density":"mini"}""", "density", "Densidade inválida. Use \"comfortable\" ou \"compact\".")]
    [InlineData("""{"hiddenColumns":[],"density":null}""", "density", "Densidade inválida. Use \"comfortable\" ou \"compact\".")]
    public void Tabela_recusa_apontando_o_campo(string body, string field, string message)
    {
        var error = ListPreferences.ParseTablePreference(Json(body)).Error!;
        Assert.Equal((message, field), (error.Message, (string?)error.DetailsOrEmpty[0]["field"]));
        Assert.Equal(PerfilMessages.ColunasInvalidas, ListPreferences.ParseTablePreference(Json(
            $"{{\"hiddenColumns\":[{string.Join(",", Enumerable.Range(1, 51).Select(i => $"\"c{i}\""))}]}}")).Error!.Message);
    }

    [Theory]
    [InlineData("base-instalada-geral", true)]
    [InlineData("a", true)]
    [InlineData("../x", false)]
    [InlineData("Ativos", false)]
    [InlineData("-x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Chave_de_tabela_ou_tela(string? key, bool valid)
    {
        var result = ListPreferences.ParseKey(key, "screen");
        Assert.Equal(valid, result.IsSuccess);
        if (!valid) Assert.Equal(("screen", "Identificador inválido: use letras minúsculas, números e hífen (até 60)."),
            ((string?)result.Error!.DetailsOrEmpty[0]["field"], result.Error.Message));
        Assert.True(ListPreferences.ParseKey(new string('a', 60), "x").IsSuccess);
        Assert.False(ListPreferences.ParseKey(new string('a', 61), "x").IsSuccess);
        Assert.False(ListPreferences.ParseKey("abc\n", "x").IsSuccess); // o $ do JavaScript não aceita a quebra final
    }

    [Fact]
    public void Filtro_salvo_nome_consulta_e_padrao()
    {
        Assert.Equal(new SavedFilterInput("Pendentes SP", "status=PENDENTE", null),
            ListPreferences.ParseSavedFilterInput(Json("""{"name":"  Pendentes   SP ","query":"?status=PENDENTE"}""")).Value);
        Assert.Equal("Informe o nome do filtro.", ListPreferences.ParseSavedFilterInput(Json("""{"name":" ","query":""}""")).Error!.Message);
        Assert.Equal("O nome do filtro deve ter no máximo 60 caracteres.",
            ListPreferences.ParseSavedFilterInput(Json($"{{\"name\":\"{new string('x', 61)}\",\"query\":\"\"}}")).Error!.Message);
        Assert.Equal("Filtro grande demais para salvar.",
            ListPreferences.ParseSavedFilterInput(Json($"{{\"name\":\"a\",\"query\":\"{new string('q', 2001)}\"}}")).Error!.Message);
        Assert.Equal(new SavedFilterInput("a", "", null), ListPreferences.ParseSavedFilterInput(Json("""{"name":"a","query":5}""")).Value);

        // Alteração parcial só valida o que veio; null conta como enviado.
        Assert.Equal(new SavedFilterInput(null, null, true), ListPreferences.ParseSavedFilterInput(Json("""{"isDefault":true}"""), partial: true).Value);
        Assert.Equal("isDefault", (string?)ListPreferences.ParseSavedFilterInput(Json("""{"isDefault":null}"""), partial: true).Error!.DetailsOrEmpty[0]["field"]);
        Assert.Equal("name", (string?)ListPreferences.ParseSavedFilterInput(Json("""{"name":null}"""), partial: true).Error!.DetailsOrEmpty[0]["field"]);
        Assert.Equal(new SavedFilterInput(null, "", null), ListPreferences.ParseSavedFilterInput(Json("""{"query":null}"""), partial: true).Value);
    }

    [Fact]
    public void Nome_comparavel_ignora_acento_caixa_e_espacos()
    {
        Assert.Equal(ListPreferences.NameKey("situacao ativa"), ListPreferences.NameKey("Situação  Ativa"));
        Assert.Equal("situacao ativa", ListPreferences.NameKey(" Situação \t Ativa "));
        Assert.Equal(60, ListPreferences.NameKey(new string('a', 70)).Length);
    }

    [Fact]
    public void Colunas_gravadas_sao_lidas_de_volta()
    {
        Assert.Equal(["a", "b"], ListPreferences.ParseHidden("""["a",1,"b",null]"""));
        Assert.Empty(ListPreferences.ParseHidden("não é json"));
        Assert.Empty(ListPreferences.ParseHidden("""{"a":1}"""));
        Assert.Equal("""["cnpj","status"]""", ListPreferences.SerializeHidden(["cnpj", "status"]));
    }

    private sealed class TablePreferenceComparer : IEqualityComparer<TablePreferenceDto>
    {
        public bool Equals(TablePreferenceDto? x, TablePreferenceDto? y) =>
            x is not null && y is not null && x.Density == y.Density && x.HiddenColumns.SequenceEqual(y.HiddenColumns);

        public int GetHashCode(TablePreferenceDto obj) => obj.Density.GetHashCode(StringComparison.Ordinal);
    }

    // ── Foto do perfil (imagens mínimas do profile-photo.test.ts) ────────────────────────────────────────────────────

    private static byte[] U32Le(int n) => BitConverter.GetBytes(n);
    private static byte[] U32Be(int n) => [.. BitConverter.GetBytes(n).Reverse()];
    private static byte[] U16Be(int n) => [(byte)(n >> 8), (byte)n];
    private static byte[] Ascii(string s) => Encoding.Latin1.GetBytes(s);

    private static byte[] RiffChunk(string fourcc, byte[] data) =>
        [.. Ascii(fourcc), .. U32Le(data.Length), .. data, .. (data.Length % 2 == 1 ? new byte[] { 0 } : [])];

    private static byte[] Webp(params byte[][] chunks)
    {
        byte[] body = [.. Ascii("WEBP"), .. chunks.SelectMany(c => c)];
        return [.. Ascii("RIFF"), .. U32Le(body.Length), .. body];
    }

    private static byte[] JpegSegment(byte marker, byte[] data) => [0xff, marker, .. U16Be(data.Length + 2), .. data];

    private static byte[] PngChunk(string type, byte[] data) => [.. U32Be(data.Length), .. Ascii(type), .. data, 0, 0, 0, 0];

    private static readonly byte[] PngSig = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    internal static readonly byte[] WebpImage = Webp(RiffChunk("VP8 ", [1, 2, 3, 4, 5]));
    private static readonly byte[] WebpExif = Webp(RiffChunk("VP8X", new byte[10]), RiffChunk("VP8 ", [1, 2, 3]), RiffChunk("EXIF", Ascii("dados")));
    private static readonly byte[] WebpExifBytesInData = Webp(RiffChunk("VP8 ", Ascii("xxEXIFxxXMP xx")));
    internal static readonly byte[] JpegImage =
        [0xff, 0xd8, .. JpegSegment(0xe0, Ascii("JFIF\0\x01\x01\0\0\x01\0\x01\0\0")), 0xff, 0xda, 0x00, 0x04, 0x45, 0x78, 0xff, 0xd9];
    internal static readonly byte[] JpegExif = [0xff, 0xd8, .. JpegSegment(0xe1, Ascii("Exif\0\0MM\0*")), 0xff, 0xda, 0x00, 0x02, 0xff, 0xd9];
    private static readonly byte[] JpegXmp = [0xff, 0xd8, .. JpegSegment(0xe1, Ascii("http://ns.adobe.com/xap/1.0/\0<x/>")), 0xff, 0xd9];
    internal static readonly byte[] PngImage = [.. PngSig, .. PngChunk("IHDR", new byte[13]), .. PngChunk("IDAT", [1, 2, 3]), .. PngChunk("IEND", [])];
    private static readonly byte[] PngExif = [.. PngSig, .. PngChunk("IHDR", new byte[13]), .. PngChunk("eXIf", Ascii("MM")), .. PngChunk("IEND", [])];
    private static readonly byte[] PngXmp = [.. PngSig, .. PngChunk("iTXt", Ascii("XML:com.adobe.xmp\0\0\0\0\0<x/>")), .. PngChunk("IEND", [])];

    internal static string DataUrl(string mime, byte[] content) => $"data:{mime};base64,{Convert.ToBase64String(content)}";

    private static JsonElement Text(string value) => JsonSerializer.SerializeToElement(value);

    [Fact]
    public void Tipo_da_imagem_pelo_conteudo()
    {
        Assert.Equal("image/webp", ProfilePhotoRules.DetectImageType(WebpImage));
        Assert.Equal("image/jpeg", ProfilePhotoRules.DetectImageType(JpegImage));
        Assert.Equal("image/png", ProfilePhotoRules.DetectImageType(PngImage));
        Assert.Null(ProfilePhotoRules.DetectImageType(Ascii("GIF89a......")));
        // 'ascii' do Node apaga o bit alto: C5 D8 C9 C6 = "EXIF" (e "RIFF"/"WEBP" com bit alto também casam).
        Assert.Equal("image/webp", ProfilePhotoRules.DetectImageType([.. WebpImage.Select((b, i) => i < 4 ? (byte)(b | 0x80) : b)]));
    }

    [Fact]
    public void Metadados_nos_blocos_de_cada_formato()
    {
        Assert.True(ProfilePhotoRules.HasEmbeddedMetadata(WebpExif, "image/webp"));
        Assert.True(ProfilePhotoRules.HasEmbeddedMetadata(JpegExif, "image/jpeg"));
        Assert.True(ProfilePhotoRules.HasEmbeddedMetadata(JpegXmp, "image/jpeg"));
        Assert.True(ProfilePhotoRules.HasEmbeddedMetadata(PngExif, "image/png"));
        Assert.True(ProfilePhotoRules.HasEmbeddedMetadata(PngXmp, "image/png"));
        Assert.False(ProfilePhotoRules.HasEmbeddedMetadata(WebpImage, "image/webp"));
        Assert.False(ProfilePhotoRules.HasEmbeddedMetadata(JpegImage, "image/jpeg"));
        Assert.False(ProfilePhotoRules.HasEmbeddedMetadata(PngImage, "image/png"));
        Assert.False(ProfilePhotoRules.HasEmbeddedMetadata(WebpExifBytesInData, "image/webp")); // bytes soltos não contam
    }

    [Fact]
    public void Data_url_validada_na_ordem_do_Node()
    {
        var ok = ProfilePhotoRules.Parse(Text(DataUrl("image/webp", WebpImage))).Value;
        Assert.Equal("image/webp", ok.MimeType);
        Assert.Equal(WebpImage, ok.Content);
        Assert.Equal("image/jpeg", ProfilePhotoRules.Parse(Text(DataUrl("image/jpeg", JpegImage))).Value.MimeType);

        void Falha(JsonElement? input, string message)
        {
            var error = ProfilePhotoRules.Parse(input).Error!;
            Assert.Equal((400, message, "image"), (error.Status, error.Message, (string?)error.DetailsOrEmpty[0]["field"]));
        }
        Falha(null, "Envie a imagem da foto.");
        Falha(Text(""), "Envie a imagem da foto.");
        Falha(Json("5"), "Envie a imagem da foto.");
        Falha(Text("https://exemplo.com/foto.png"), "Formato não aceito. Envie uma imagem JPG, PNG ou WebP.");
        Falha(Text(DataUrl("image/gif", Ascii("GIF89a"))), "Formato não aceito. Envie uma imagem JPG, PNG ou WebP.");
        Falha(Text(DataUrl("image/png", PngImage) + "\n"), "Formato não aceito. Envie uma imagem JPG, PNG ou WebP.");
        Falha(Text("data:image/png;base64,QQ==="), "Formato não aceito. Envie uma imagem JPG, PNG ou WebP.");
        Falha(Text("data:image/png;base64,A"), "A imagem está vazia.");
        Falha(Text(DataUrl("image/webp", [.. WebpImage, .. new byte[ProfilePhotoRules.MaxBytes]])), "A imagem deve ter no máximo 200 KB depois do recorte.");
        Falha(Text(DataUrl("image/webp", Encoding.UTF8.GetBytes("não é imagem"))), "O arquivo não é uma imagem JPG, PNG ou WebP válida.");
        Falha(Text(DataUrl("image/png", JpegImage)), "O conteúdo da imagem não corresponde ao tipo informado.");
        Falha(Text(DataUrl("image/jpeg", JpegExif)), "A imagem contém metadados (ex.: localização). Envie a imagem recortada pela tela.");
    }

    [Theory]
    [InlineData("QQ", "41")]
    [InlineData("QQ==", "41")]
    [InlineData("QR==", "41")]
    [InlineData("Q", "")]
    [InlineData("QUJD", "414243")]
    [InlineData("QUJDRA", "41424344")]
    [InlineData("QUJDRAx", "414243440c")]
    [InlineData("QUJDRAxy", "414243440c72")]
    public void Base64_como_o_Buffer_do_Node(string base64, string hex) =>
        Assert.Equal(hex, Convert.ToHexStringLower(ProfilePhotoRules.DecodeBase64(base64)));

    [Fact]
    public void Versao_da_foto_muda_com_o_conteudo_e_o_momento()
    {
        Assert.Equal("rs-ba7816bf8f", ProfilePhotoRules.Version(Encoding.ASCII.GetBytes("abc"), 1000)); // (1000).toString(36) + sha256("abc")
        Assert.StartsWith("mwxvaeeo-", ProfilePhotoRules.Version(WebpImage, 1795716582000));
        Assert.Matches("^[0-9a-z]+-[0-9a-f]{10}$", ProfilePhotoRules.Version(WebpImage, 1000));
        Assert.NotEqual(ProfilePhotoRules.Version(WebpImage, 1000), ProfilePhotoRules.Version(JpegImage, 1000));
    }

    // ── Início e dashboard ───────────────────────────────────────────────────────────────────────────────────────────

    private static EffectivePermissionDto Perm(string module, bool create = false, bool read = false) => new(module, null, create, read, false, false);

    [Fact]
    public void Acoes_rapidas_pela_permissao_do_perfil()
    {
        Assert.Equal(6, HomeService.QuickActionsCatalog.Count);
        Assert.Empty(HomeService.BuildQuickActions([]));
        var acoes = HomeService.BuildQuickActions([Perm("base_instalada", create: true), Perm("ativos", read: true), Perm("aprovacao_usuarios", read: true)]);
        Assert.Equal(["novo_ciclo", "aprovar_usuarios"], acoes.Select(a => a.Key));
        Assert.Equal(("/base-instalada/geral?action=new", "plus-circle"), (acoes[0].Route, acoes[0].Icon));
    }

    [Theory]
    [InlineData(new int[0], 0d)]
    [InlineData(new[] { 1, 2 }, 1.5)]
    [InlineData(new[] { 1, 1, 2 }, 1.3)]
    [InlineData(new[] { 0, 0, 0, 1 }, 0.3)] // 0,25 → 0,3 (metade para longe do zero)
    [InlineData(new[] { -1, -2 }, -1.5)]
    [InlineData(new[] { 10 }, 10d)]
    public void Tempo_medio_como_o_ROUND_AVG_do_MySQL(int[] duracoes, double esperado) =>
        Assert.Equal(esperado, DashboardService.TempoMedio(duracoes));

    [Theory]
    [InlineData("", 0d)]
    [InlineData("  ", 0d)]
    [InlineData(" 5 ", 5d)]
    [InlineData("5abc", double.NaN)]
    [InlineData("1e3", 1000d)]
    [InlineData("0x1f", 31d)]
    [InlineData("1.5", 1.5)]
    [InlineData(".5", 0.5)]
    [InlineData("5.", 5d)]
    [InlineData("+7", 7d)]
    [InlineData("0b101", 5d)]
    [InlineData("0o17", 15d)]
    [InlineData("1e", double.NaN)]
    [InlineData("007", 7d)]
    [InlineData("1_000", double.NaN)]
    [InlineData("0x", double.NaN)]
    [InlineData("Infinity", double.PositiveInfinity)]
    public void Number_do_JavaScript(string value, double expected) => Assert.Equal(expected, NodeCompat.JsNumber(value));

    [Fact]
    public void Filtros_do_dashboard_como_o_controller_do_Node()
    {
        Assert.Null(DashboardService.IdFilter(null));
        Assert.Null(DashboardService.IdFilter("abc")); // NaN é falso
        Assert.Null(DashboardService.IdFilter("0"));
        Assert.Equal(5, DashboardService.IdFilter("5"));
        Assert.Equal(-1, DashboardService.IdFilter("1.5")); // filtra sem casar com nenhum id
        var aplicados = DashboardService.FiltrosAplicados(new DashboardQuery(DataInicio: "2026-01-01", DataFim: "", ClienteId: "abc", ProjetoId: "0",
            AtivoId: "1e3", Situacao: "ATIVO", ModeloId: "1.5"));
        // Só os informados, na ordem do controller; NaN = null.
        Assert.Equal("""{"data_inicio":"2026-01-01","cliente_id":null,"projeto_id":0,"ativo_id":1000,"situacao":"ATIVO","modelo_id":1.5}""",
            aplicados.ToJsonString());
    }
}
