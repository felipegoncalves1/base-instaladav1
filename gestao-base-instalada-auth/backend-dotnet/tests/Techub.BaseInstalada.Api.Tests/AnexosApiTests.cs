using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Api.Controllers;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>Anexos do ciclo (upload, listagem, download e remoção), comparados ao AttachmentsController/AttachmentsService/FileStorageService do Node.</summary>
public sealed class AnexosApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _ciclo, _cicloOutraBu, _cicloExcluido;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        _ciclo = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000001", _s.Ativo1, c => c.ProjetoId = _s.Base.ProjetoAtivo);
        _cicloOutraBu = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu2, "BI-2026-000002", _s.Ativo2);
        _cicloExcluido = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000003", _s.Ativo3, c => c.DeletedAt = new DateTime(2026, 1, 1));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private string Url(int? ciclo = null) => $"/api/v1/base-instalada/{ciclo ?? _ciclo}/attachments";

    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4 conteúdo de teste");

    /// <summary>Parte do formulário multipart; <c>Disposition</c> = o resto do Content-Disposition, como o navegador manda (bytes UTF-8).</summary>
    private sealed record Part(string Name, byte[] Content, string? Disposition = null, string? ContentType = null);

    private static Part File(string fileName, string? contentType = "application/pdf", byte[]? content = null, string field = "file") =>
        new(field, content ?? Pdf, $"; filename=\"{fileName}\"", contentType);

    private static Part Field(string name, string value) => new(name, Encoding.UTF8.GetBytes(value));

    private static ByteArrayContent Multipart(params Part[] parts)
    {
        var boundary = $"----techub{Guid.NewGuid():N}";
        using var body = new MemoryStream();
        void Write(string text) => body.Write(Encoding.UTF8.GetBytes(text));
        foreach (var part in parts)
        {
            Write($"--{boundary}\r\nContent-Disposition: form-data; name=\"{part.Name}\"{part.Disposition}\r\n");
            if (part.ContentType is not null) Write($"Content-Type: {part.ContentType}\r\n");
            Write("\r\n");
            body.Write(part.Content);
            Write("\r\n");
        }
        Write($"--{boundary}--\r\n");
        var content = new ByteArrayContent(body.ToArray());
        content.Headers.TryAddWithoutValidation("Content-Type", $"multipart/form-data; boundary={boundary}");
        return content;
    }

    private static readonly JsonSerializerOptions Unescaped = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Formulário cortado no meio do arquivo (sem o delimitador final).</summary>
    private static ByteArrayContent Truncated()
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(
            "--fim\r\nContent-Disposition: form-data; name=\"category\"\r\n\r\nNF_PDF\r\n--fim\r\nContent-Disposition: form-data; name=\"file\"; filename=\"a.pdf\"\r\nContent-Type: application/pdf\r\n\r\n%PDF-1.4"));
        content.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=fim");
        return content;
    }

    /// <summary>multipart que não é form-data (o busboy recusa: "Unsupported content type").</summary>
    private static ByteArrayContent MixedMultipart()
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes("--fim\r\nContent-Type: text/plain\r\n\r\nx\r\n--fim--\r\n"));
        content.Headers.TryAddWithoutValidation("Content-Type", "multipart/mixed; boundary=fim");
        return content;
    }

    private async Task<JsonElement> UploadAsync(HttpContent content, HttpStatusCode status, HttpClient? client = null, int? ciclo = null)
    {
        var response = await (client ?? Admin()).PostAsync(Url(ciclo), content, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    [Fact]
    public async Task Upload_lista_baixa_e_remove_como_o_Node()
    {
        var anexo = (await UploadAsync(Multipart(Field("category", "NF_PDF"), File("NOTA.PDF")), HttpStatusCode.Created))
            .AssertSuccess("Anexo enviado com sucesso.");

        // select * de attachments, na ordem da tabela
        Assert.Equal(["id", "business_unit_id", "entity_type", "entity_id", "category", "file_name", "original_file_name", "mime_type", "size_bytes",
            "storage_path", "file_url", "checksum", "uploaded_by", "uploaded_at", "deleted_at"], anexo.Keys());
        var id = anexo.GetProperty("id").GetInt32();
        var fileName = anexo.GetProperty("file_name").GetString()!;
        Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\\.pdf$", fileName); // uuid + extensão em minúsculas
        Assert.Equal((_s.Base.Bu1, "CICLO", _ciclo, "NF_PDF", "NOTA.PDF", "application/pdf", Pdf.Length, $"ciclo/{_ciclo}/{fileName}"),
            (anexo.GetProperty("business_unit_id").GetInt32(), anexo.GetProperty("entity_type").GetString(), anexo.GetProperty("entity_id").GetInt32(),
                anexo.GetProperty("category").GetString(), anexo.GetProperty("original_file_name").GetString(), anexo.GetProperty("mime_type").GetString(),
                anexo.GetProperty("size_bytes").GetInt32(), anexo.GetProperty("storage_path").GetString()));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Pdf)), anexo.GetProperty("checksum").GetString());
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null, _s.Base.Admin), (anexo.GetProperty("file_url").ValueKind, anexo.GetProperty("deleted_at").ValueKind,
            anexo.GetProperty("uploaded_by").GetInt32()));
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.000Z$", anexo.GetProperty("uploaded_at").GetString()); // NOW(): segundos inteiros

        // O arquivo fica em UPLOAD_DIR/ciclo/<id>/<uuid>.pdf, como o FileStorageService do Node.
        var path = Path.Combine(factory.UploadDirectory, "ciclo", _ciclo.ToString(System.Globalization.CultureInfo.InvariantCulture), fileName);
        Assert.Equal(Pdf, await System.IO.File.ReadAllBytesAsync(path, Ct));

        var trilha = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Entity == "attachments").OrderBy(a => a.Id).ToListAsync(Ct));
        var upload = Assert.Single(trilha);
        Assert.Equal(("upload_anexo", id, _s.Base.Bu1), (upload.Action, upload.RecordId!.Value, upload.BusinessUnitId!.Value));
        Assert.Equal($$"""{"entityType":"CICLO","entityId":{{_ciclo}},"category":"NF_PDF","fileName":"{{fileName}}","originalFileName":"NOTA.PDF","sizeBytes":{{Pdf.Length}}}""",
            upload.NewValues);

        // Listagem: colunas do Node e o nome de quem enviou.
        var lista = (await (await Admin().GetAsync(Url(), Ct)).JsonAsync()).AssertSuccess("Anexos carregados.");
        var item = Assert.Single(lista.EnumerateArray());
        Assert.Equal(["id", "category", "original_file_name", "mime_type", "size_bytes", "uploaded_at", "checksum", "uploaded_by_name"], item.Keys());
        Assert.Equal("Usuário admin", item.GetProperty("uploaded_by_name").GetString());
        Assert.Empty((await (await Admin().GetAsync($"{Url()}?category=CARTA", Ct)).JsonAsync()).AssertSuccess("Anexos carregados.").EnumerateArray());
        Assert.Single((await (await Admin().GetAsync($"{Url()}?category=NF_PDF", Ct)).JsonAsync()).AssertSuccess("Anexos carregados.").EnumerateArray());

        // Download: tipo e nome do anexo (filename ASCII + filename* UTF-8, Node de 30/11); o ciclo da rota precisa ser o do anexo.
        var download = await Admin().GetAsync($"{Url()}/{id}/download", Ct);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment; filename=\"NOTA.PDF\"; filename*=UTF-8''NOTA.PDF", string.Join(",", download.Content.Headers.GetValues("Content-Disposition")));
        Assert.Equal(Pdf, await download.Content.ReadAsByteArrayAsync(Ct));
        var outroCiclo = await Admin().GetAsync($"/api/v1/base-instalada/999999/attachments/{id}/download", Ct);
        Assert.Equal(HttpStatusCode.NotFound, outroCiclo.StatusCode);
        (await outroCiclo.JsonAsync()).AssertError("NOT_FOUND", "Ciclo não encontrado ou sem acesso.");

        // Remoção: exclusão lógica, arquivo apagado, trilha; depois, 404.
        var removido = await Admin().DeleteAsync($"{Url()}/{id}", Ct);
        Assert.Equal(HttpStatusCode.OK, removido.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await removido.JsonAsync()).AssertSuccess("Anexo removido com sucesso.").ValueKind);
        Assert.False(System.IO.File.Exists(path));
        var gravado = await factory.WithDbAsync(db => db.Attachments.IgnoreQueryFilters().SingleAsync(a => a.Id == id, Ct));
        Assert.NotNull(gravado.DeletedAt);
        var remocao = (await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "remocao_anexo").ToListAsync(Ct))).Single();
        Assert.Equal($$"""{"entityType":"CICLO","entityId":{{_ciclo}},"category":"NF_PDF","originalFileName":"NOTA.PDF"}""", remocao.OldValues);

        foreach (var url in new[] { $"{Url()}/{id}/download", $"{Url()}/abc/download" })
        {
            var response = await Admin().GetAsync(url, Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            (await response.JsonAsync()).AssertError("NOT_FOUND", "Anexo não encontrado.");
        }
        var deNovo = await Admin().DeleteAsync($"{Url()}/{id}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, deNovo.StatusCode);
        Assert.Empty((await (await Admin().GetAsync(Url(), Ct)).JsonAsync()).AssertSuccess("Anexos carregados.").EnumerateArray());
    }

    [Fact]
    public async Task Upload_valida_na_ordem_do_Node()
    {
        // Sem arquivo (corpo JSON ou multipart sem file): sendError 400 BAD_REQUEST.
        var semArquivo = await Admin().PostAsync(Url(), Http.Body("""{"category":"NF_PDF"}"""), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, semArquivo.StatusCode);
        Assert.Empty((await semArquivo.JsonAsync()).AssertError("BAD_REQUEST", "Nenhum arquivo enviado.").GetProperty("details").EnumerateArray());
        (await UploadAsync(Multipart(Field("category", "NF_PDF")), HttpStatusCode.BadRequest)).AssertError("BAD_REQUEST", "Nenhum arquivo enviado.");
        var textoPuro = await Admin().PostAsync(Url(), new StringContent("x", Encoding.UTF8, "text/plain"), Ct); // a rota aceita qualquer Content-Type
        Assert.Equal(HttpStatusCode.BadRequest, textoPuro.StatusCode);

        const string categoria = "Categoria inválida. Válidas: NF_XML, NF_PDF, CARTA, COMPROVANTE, OUTRO.";
        (await UploadAsync(Multipart(File("a.pdf")), HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", categoria);
        (await UploadAsync(Multipart(Field("category", "nf_pdf"), File("a.pdf")), HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", categoria);
        (await UploadAsync(Multipart(Field("category", "NF_PDF"), Field("category", "NF_PDF"), File("a.pdf")), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", categoria); // repetida: o multer junta numa lista
        (await UploadAsync(Multipart(Field("category", "NF_XML"), File("a.png", "image/png")), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Tipo de arquivo não permitido para categoria NF_XML.");
        (await UploadAsync(Multipart(Field("category", "NF_PDF"), File("a.pdf", contentType: null)), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Tipo de arquivo não permitido para categoria NF_PDF."); // sem tipo = text/plain (busboy)
        foreach (var ciclo in new[] { _cicloOutraBu, _cicloExcluido, 999999, 0, -1 })
            (await UploadAsync(Multipart(Field("category", "NF_PDF"), File("a.pdf")), HttpStatusCode.NotFound, ciclo: ciclo))
                .AssertError("NOT_FOUND", "Ciclo não encontrado ou sem acesso.");
        foreach (var ciclo in new[] { "abc", "1.5", $"{_ciclo}abc" })
        {
            var invalido = await Admin().PostAsync($"/api/v1/base-instalada/{ciclo}/attachments", Multipart(Field("category", "NF_PDF"), File("a.pdf")), Ct);
            Assert.Equal(HttpStatusCode.NotFound, invalido.StatusCode);
            (await invalido.JsonAsync()).AssertError("NOT_FOUND", "Ciclo não encontrado ou sem acesso.");
        }

        // Erros do multer (uploadMiddleware do Node de 30/11): 400 VALIDATION_ERROR no campo "file" (antes, 500 genérico).
        foreach (var (content, message) in new[]
                 {
                     (Multipart(Field("category", "NF_PDF"), File("a.pdf", field: "arquivo")), "Envie um único arquivo no campo \"file\"."),     // LIMIT_UNEXPECTED_FILE
                     (Multipart(Field("category", "NF_PDF"), File("a.pdf"), File("b.pdf")), "Envie um único arquivo no campo \"file\"."),         // LIMIT_FILE_COUNT
                     (Multipart(Field("category", "NF_PDF"), File("a.pdf", content: new byte[10 * 1024 * 1024 + 1])), "Arquivo excede o tamanho máximo de 10 MB."),
                     (Multipart(Field("category", "NF_PDF"), File("a.pdf", content: new byte[12 * 1024 * 1024])), "Arquivo excede o tamanho máximo de 10 MB."),
                     (Truncated(), "Não foi possível receber o arquivo."),                                                                    // "Unexpected end of form"
                     (MixedMultipart(), "Não foi possível receber o arquivo."),                                                               // busboy: tipo não suportado
                 })
        {
            var error = (await UploadAsync(content, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", message);
            Assert.Equal($$"""[{"field":"file","message":{{JsonSerializer.Serialize(message, Unescaped)}}}]""", error.GetProperty("details").GetRawText());
        }

        Assert.Empty(await factory.WithDbAsync(db => db.Attachments.IgnoreQueryFilters().ToListAsync(Ct)));
        Assert.False(Directory.Exists(Path.Combine(factory.UploadDirectory, "ciclo", _cicloOutraBu.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    [Fact]
    public async Task Upload_aceita_10_MB_e_le_nome_e_tipo_como_o_multer()
    {
        var dezMb = new byte[10 * 1024 * 1024];
        var grande = (await UploadAsync(Multipart(Field("category", "OUTRO"), File("grande.pdf", content: dezMb)), HttpStatusCode.Created))
            .AssertSuccess("Anexo enviado com sucesso.");
        Assert.Equal(dezMb.Length, grande.GetProperty("size_bytes").GetInt32());

        // Tipo do busboy: tipo/subtipo em minúsculas, sem parâmetros. Nome sem pasta e em UTF-8 (originalNameUtf8 do Node de 30/11: o
        // "filename=" que o navegador manda em UTF-8 não sai mais em latin1).
        var utf8 = (await UploadAsync(Multipart(Field("category", "CARTA"), File("docs/Relatório final.JPEG", "Image/JPEG; name=x")), HttpStatusCode.Created))
            .AssertSuccess("Anexo enviado com sucesso.");
        Assert.Equal(("Relatório final.JPEG", "image/jpeg"), (utf8.GetProperty("original_file_name").GetString(), utf8.GetProperty("mime_type").GetString()));
        Assert.EndsWith(".jpeg", utf8.GetProperty("file_name").GetString());
        var download = await Admin().GetAsync($"{Url()}/{utf8.GetProperty("id").GetInt32()}/download", Ct);
        Assert.Equal("attachment; filename=\"Relatorio final.JPEG\"; filename*=UTF-8''Relat%C3%B3rio%20final.JPEG",
            string.Join(",", download.Content.Headers.GetValues("Content-Disposition")));
        Assert.Equal("image/jpeg", download.Content.Headers.ContentType!.ToString());

        // "filename*=" o busboy já decodifica em UTF-8; desde o ajuste do Node de 30/11 (item 19) a conversão latin1 → UTF-8 só vale quando dá um
        // nome válido — o acento fica certo (antes saía com U+FFFD); nome com caractere acima de U+00FF também fica como veio.
        var star = new Part("file", Pdf, "; filename=\"x.pdf\"; filename*=UTF-8''Relat%C3%B3rio%20final.pdf", "application/pdf");
        var estrela = (await UploadAsync(Multipart(Field("category", "NF_PDF"), star), HttpStatusCode.Created)).AssertSuccess("Anexo enviado com sucesso.");
        Assert.Equal("Relatório final.pdf", estrela.GetProperty("original_file_name").GetString());
        var euro = new Part("file", Pdf, "; filename=\"x.pdf\"; filename*=UTF-8''Relat%C3%B3rio%20%E2%80%93%202026%20%E2%82%AC.pdf", "application/pdf");
        Assert.Equal("Relatório – 2026 €.pdf", (await UploadAsync(Multipart(Field("category", "NF_PDF"), euro), HttpStatusCode.Created))
            .AssertSuccess("Anexo enviado com sucesso.").GetProperty("original_file_name").GetString());
        Assert.Equal("Relatório.pdf", MulterSingleFile.OriginalNameUtf8("RelatÃ³rio.pdf")); // o latin1 do multer é convertido
        Assert.Equal(("Ação São João.pdf", "nota.xml"), (MulterSingleFile.OriginalNameUtf8("Ação São João.pdf"), MulterSingleFile.OriginalNameUtf8("nota.xml")));

        var semExtensao = (await UploadAsync(Multipart(Field("category", "NF_XML"), File("nota", "text/xml")), HttpStatusCode.Created))
            .AssertSuccess("Anexo enviado com sucesso.");
        Assert.Matches("^[0-9a-f-]{36}$", semExtensao.GetProperty("file_name").GetString());

        var lista = (await (await Admin().GetAsync(Url(), Ct)).JsonAsync()).AssertSuccess("Anexos carregados.");
        Assert.Equal(5, lista.GetArrayLength());

        // Content-Disposition do Node (30/11): NFD sem diacríticos, fora do ASCII imprimível → "_", aspas e barra invertida → "_".
        Assert.Equal("attachment; filename=\"Relatorio _final_.pdf\"; filename*=UTF-8''Relat%C3%B3rio%20%22final%22.pdf",
            AttachmentsController.ContentDisposition("Relatório \"final\".pdf"));
        Assert.Equal("attachment; filename=\"Cao __ _a_b_.txt\"; filename*=UTF-8''C%C3%A3o%20%F0%9F%98%80%20%C3%9Fa%5Cb%E2%84%A2.txt",
            AttachmentsController.ContentDisposition("Cão 😀 ßa\\b™.txt")); // emoji = 2 unidades UTF-16 (a expressão sem /u)
    }

    [Fact]
    public async Task Anexos_conferem_o_ciclo_da_rota_e_o_escopo_por_projeto()
    {
        var semProjeto = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000009", _s.Ativo2);
        var id = (await UploadAsync(Multipart(Field("category", "NF_PDF"), File("a.pdf")), HttpStatusCode.Created))
            .AssertSuccess("Anexo enviado com sucesso.").GetProperty("id").GetInt32();
        var doSemProjeto = (await UploadAsync(Multipart(Field("category", "NF_PDF"), File("b.pdf")), HttpStatusCode.Created, ciclo: semProjeto))
            .AssertSuccess("Anexo enviado com sucesso.").GetProperty("id").GetInt32();

        // Anexo de outro ciclo pela rota deste: 404 "Anexo não encontrado." (getForCiclo: entity_type CICLO e entity_id da rota).
        foreach (var response in new[]
                 {
                     await Admin().GetAsync($"{Url(semProjeto)}/{id}/download", Ct), await Admin().DeleteAsync($"{Url(semProjeto)}/{id}", Ct),
                     await Admin().GetAsync($"{Url()}/0/download", Ct), await Admin().DeleteAsync($"{Url()}/-1", Ct),
                 })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            (await response.JsonAsync()).AssertError("NOT_FOUND", "Anexo não encontrado.");
        }
        Assert.NotNull(await factory.WithDbAsync(db => db.Attachments.SingleOrDefaultAsync(a => a.Id == id && a.DeletedAt == null, Ct)));

        // Listagem de ciclo inexistente: 404 (antes, lista vazia).
        foreach (var url in new[] { Url(999999), Url(_cicloExcluido), "/api/v1/base-instalada/abc/attachments" })
        {
            var response = await Admin().GetAsync(url, Ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            (await response.JsonAsync()).AssertError("NOT_FOUND", "Ciclo não encontrado ou sem acesso.");
        }

        // Acesso restrito a outro projeto: o ciclo do Projeto Ativo = 403 nas quatro rotas; o ciclo sem projeto passa.
        await factory.GrantAsync("Operador", false, true, true, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoInativo);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        foreach (var response in new[]
                 {
                     await ana.GetAsync(Url(), Ct), await ana.GetAsync($"{Url()}/{id}/download", Ct), await ana.DeleteAsync($"{Url()}/{id}", Ct),
                     await ana.PostAsync(Url(), Multipart(Field("category", "NF_PDF"), File("c.pdf")), Ct),
                 })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            (await response.JsonAsync()).AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão."); // AJ-BI-02 (CTX-03)
        }
        Assert.Single((await (await ana.GetAsync(Url(semProjeto), Ct)).JsonAsync()).AssertSuccess("Anexos carregados.").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync($"{Url(semProjeto)}/{doSemProjeto}/download", Ct)).StatusCode);

        // Restrito sem nenhum projeto liberado: o ciclo sem projeto continua acessível (a regra do detalhe do ciclo).
        await factory.WithDbAsync(async db =>
        {
            db.UserProjectAccesses.RemoveRange(await db.UserProjectAccesses.IgnoreQueryFilters().Where(u => u.UserId == _s.Base.Ana && u.ProjetoId != null).ToListAsync(Ct));
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync(Url(), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync(Url(semProjeto), Ct)).StatusCode);
    }

    [Fact]
    public async Task Anexos_por_BU_e_permissoes_do_Node()
    {
        var id = (await UploadAsync(Multipart(Field("category", "NF_PDF"), File("a.pdf")), HttpStatusCode.Created))
            .AssertSuccess("Anexo enviado com sucesso.").GetProperty("id").GetInt32();

        // Outra BU: o ciclo não é dela — 404 nas quatro rotas (a listagem respondia lista vazia antes do Node de 30/11).
        var bu2 = factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu2);
        await factory.GrantAdminAsync("base_instalada");
        foreach (var response in new[]
                 {
                     await bu2.GetAsync($"{Url()}/{id}/download", Ct), await bu2.GetAsync(Url(), Ct), await bu2.DeleteAsync($"{Url()}/{id}", Ct),
                     await bu2.PostAsync(Url(), Multipart(Field("category", "NF_PDF"), File("b.pdf")), Ct),
                 })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            (await response.JsonAsync()).AssertError("NOT_FOUND", "Ciclo não encontrado ou sem acesso.");
        }

        // Operador só com leitura: lista e baixa; não envia nem remove (base_instalada:update).
        await factory.GrantAsync("Operador", false, true, false, false, "base_instalada");
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync(Url(), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync($"{Url()}/{id}/download", Ct)).StatusCode);
        var envio = await ana.PostAsync(Url(), Multipart(Field("category", "NF_PDF"), File("b.pdf")), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, envio.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.DeleteAsync($"{Url()}/{id}", Ct)).StatusCode);

        // Arquivo sumiu do disco: 404 "Arquivo não encontrado no storage.".
        foreach (var file in Directory.GetFiles(factory.UploadDirectory, "*", SearchOption.AllDirectories)) System.IO.File.Delete(file);
        var sumiu = await Admin().GetAsync($"{Url()}/{id}/download", Ct);
        Assert.Equal(HttpStatusCode.NotFound, sumiu.StatusCode);
        (await sumiu.JsonAsync()).AssertError("NOT_FOUND", "Arquivo não encontrado no storage.");
    }
}
