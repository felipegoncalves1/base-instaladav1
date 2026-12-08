using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Anexos;
using Techub.BaseInstalada.Domain.Anexos;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Anexos (AttachmentsService do Node). Leitura e gravação pelos filtros globais (BU ativa, sem excluídos); a listagem junta o nome de
/// quem enviou sem olhar a exclusão lógica do usuário (o <c>leftJoin users</c> do Node) — por isso ignora os filtros e confere BU e
/// <c>deleted_at</c> do anexo à mão (ADR-017).
/// </summary>
public sealed class AttachmentRepository(BaseInstaladaDbContext context) : IAttachmentRepository
{
    public Task<AttachmentCiclo?> FindCicloAsync(int cicloId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.AsNoTracking().Where(c => c.Id == cicloId)
            .Select(c => new AttachmentCiclo(c.Id, c.ProjetoId)).FirstOrDefaultAsync(cancellationToken);

    public Task<Attachment?> GetForCicloAsync(int id, int cicloId, CancellationToken cancellationToken = default) =>
        context.Attachments.FirstOrDefaultAsync(a => a.Id == id && a.EntityType == AttachmentRules.EntityCiclo && a.EntityId == cicloId,
            cancellationToken);

    public async Task<IReadOnlyList<AttachmentListItemDto>> ListAsync(int businessUnitId, string entityType, int entityId, string? category,
        CancellationToken cancellationToken = default)
    {
        var query = context.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.EntityType == entityType && a.EntityId == entityId && a.BusinessUnitId == businessUnitId && a.DeletedAt == null);
        if (category is not null) query = query.Where(a => a.Category == category);
        return await (
                from a in query
                join u in context.Users.IgnoreQueryFilters() on a.UploadedBy equals u.Id into users
                from u in users.DefaultIfEmpty()
                orderby a.UploadedAt descending, a.Id descending
                select new AttachmentListItemDto(a.Id, a.Category, a.OriginalFileName, a.MimeType, a.SizeBytes, a.UploadedAt, a.Checksum,
                    u == null ? null : u.Name))
            .ToListAsync(cancellationToken);
    }

    public void Add(Attachment attachment) => context.Attachments.Add(attachment);
}
