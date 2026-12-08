using Techub.BaseInstalada.Domain.Anexos;

namespace Techub.BaseInstalada.Application.Anexos;

/// <summary>Mensagens e regras do AttachmentsController/AttachmentsService do Node.</summary>
public static class AttachmentMessages
{
    public const string Enviado = "Anexo enviado com sucesso.";
    public const string Carregados = "Anexos carregados.";
    public const string Removido = "Anexo removido com sucesso.";
    public const string EnviarErro = "Erro ao enviar anexo.";
    public const string ListarErro = "Erro ao listar anexos.";
    public const string BaixarErro = "Erro ao baixar anexo.";
    public const string RemoverErro = "Erro ao remover anexo.";
    public const string NenhumArquivo = "Nenhum arquivo enviado.";
    public const string ArquivoGrande = "Arquivo excede o tamanho máximo de 10 MB.";
    public const string CicloNaoEncontrado = "Ciclo não encontrado ou sem acesso.";
    public const string CicloSemAcesso = "Acesso não autorizado a este ciclo.";
    public const string NaoEncontrado = "Anexo não encontrado.";
    public const string ArquivoNaoEncontrado = "Arquivo não encontrado no storage.";

    public static string CategoriaInvalida => $"Categoria inválida. Válidas: {string.Join(", ", AttachmentRules.Categories)}.";

    public static string TipoNaoPermitido(string? category) => $"Tipo de arquivo não permitido para categoria {category}.";
}

/// <summary>Categorias, tipos permitidos por categoria e limite de tamanho (constantes do AttachmentsService do Node).</summary>
public static class AttachmentRules
{
    /// <summary>Limite do arquivo (10 MB): o do multer e o do service.</summary>
    public const int MaxSizeBytes = 10 * 1024 * 1024;

    /// <summary>Tipo da entidade dos anexos de ciclo (pasta <c>ciclo/&lt;id&gt;</c>).</summary>
    public const string EntityCiclo = "CICLO";

    public static readonly string[] Categories = ["NF_XML", "NF_PDF", "CARTA", "COMPROVANTE", "OUTRO"];

    public static readonly IReadOnlyDictionary<string, string[]> AllowedMimes = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["NF_XML"] = ["application/xml", "text/xml"],
        ["NF_PDF"] = ["application/pdf"],
        ["CARTA"] = ["application/pdf", "image/jpeg", "image/png"],
        ["COMPROVANTE"] = ["application/pdf", "image/jpeg", "image/png"],
        ["OUTRO"] = ["application/pdf", "application/xml", "text/xml", "image/jpeg", "image/png"],
    };

    /// <summary>
    /// <c>path.extname(nome)</c> do Node (POSIX): do último "." do nome até o fim; vazio sem ponto, com ponto só no início
    /// (".pdf") ou para "..".
    /// </summary>
    public static string Extname(string name)
    {
        int startDot = -1, startPart = 0, end = -1, preDotState = 0;
        for (var i = name.Length - 1; i >= 0; i--)
        {
            var c = name[i];
            if (c == '/')
            {
                if (end != -1)
                {
                    startPart = i + 1;
                    break;
                }
                continue;
            }
            if (end == -1) end = i + 1;
            if (c == '.')
            {
                if (startDot == -1) startDot = i;
                else if (preDotState != 1) preDotState = 1;
            }
            else if (startDot != -1)
            {
                preDotState = -1;
            }
        }
        if (startDot == -1 || end == -1 || preDotState == 0 || (preDotState == 1 && startDot == end - 1 && startDot == startPart + 1)) return string.Empty;
        return name[startDot..end];
    }
}

/// <summary>Arquivo recebido no upload (o <c>req.file</c> do multer): nome original, tipo e conteúdo.</summary>
public sealed record AttachmentUpload(string OriginalFileName, string MimeType, byte[] Content);

/// <summary>Anexo inteiro (<c>select *</c> de <c>attachments</c>, colunas na ordem da tabela) — resposta do upload.</summary>
public sealed record AttachmentDto(
    int Id,
    int BusinessUnitId,
    string EntityType,
    int EntityId,
    string Category,
    string FileName,
    string OriginalFileName,
    string MimeType,
    int SizeBytes,
    string StoragePath,
    string? FileUrl,
    string? Checksum,
    int UploadedBy,
    DateTime UploadedAt,
    DateTime? DeletedAt)
{
    public static AttachmentDto From(Attachment a) => new(a.Id, a.BusinessUnitId, a.EntityType, a.EntityId, a.Category, a.FileName,
        a.OriginalFileName, a.MimeType, a.SizeBytes, a.StoragePath, a.FileUrl, a.Checksum, a.UploadedBy, a.UploadedAt, a.DeletedAt);
}

/// <summary>Anexo da listagem: <c>id, category, original_file_name, mime_type, size_bytes, uploaded_at, checksum, uploaded_by_name</c>.</summary>
public sealed record AttachmentListItemDto(
    int Id,
    string Category,
    string OriginalFileName,
    string MimeType,
    int SizeBytes,
    DateTime UploadedAt,
    string? Checksum,
    string? UploadedByName);

/// <summary>Arquivo para download: conteúdo aberto, tipo, nome original e tamanho gravado.</summary>
public sealed record AttachmentDownload(Stream Content, string MimeType, string OriginalFileName, int SizeBytes);

/// <summary>Ciclo dono dos anexos: id e projeto (para o escopo por projeto).</summary>
public sealed record AttachmentCiclo(int Id, int? ProjetoId);

/// <summary>Anexos (tabela <c>attachments</c>; os filtros globais conferem a BU ativa e a exclusão lógica).</summary>
public interface IAttachmentRepository
{
    /// <summary>Ciclo da BU ativa, não excluído (nulo se não existir).</summary>
    Task<AttachmentCiclo?> FindCicloAsync(int cicloId, CancellationToken cancellationToken = default);

    /// <summary>Anexo (rastreado) da BU ativa, não excluído, do ciclo informado (<c>entity_type = 'CICLO'</c> e <c>entity_id</c>).</summary>
    Task<Attachment?> GetForCicloAsync(int id, int cicloId, CancellationToken cancellationToken = default);

    /// <summary>Anexos não excluídos da entidade na BU, com o nome de quem enviou, do mais recente para o mais antigo.</summary>
    Task<IReadOnlyList<AttachmentListItemDto>> ListAsync(int businessUnitId, string entityType, int entityId, string? category,
        CancellationToken cancellationToken = default);

    void Add(Attachment attachment);
}
