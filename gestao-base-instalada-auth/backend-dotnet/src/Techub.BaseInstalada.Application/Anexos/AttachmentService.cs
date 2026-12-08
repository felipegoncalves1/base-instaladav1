using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Anexos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;
using Techub.Core.Application.Storage;

namespace Techub.BaseInstalada.Application.Anexos;

/// <summary>
/// Anexos do ciclo (AttachmentsService + FileStorageService do Node). O arquivo vai para o armazenamento em
/// <c>ciclo/&lt;cicloId&gt;/&lt;uuid&gt;&lt;extensão em minúsculas&gt;</c> (relativo à pasta <c>UPLOAD_DIR</c>, como no Node) e o registro para
/// <c>attachments</c> com o SHA-256; trilha <c>upload_anexo</c>/<c>remocao_anexo</c> (sem evento de domínio, como no Node). Desde o Node de
/// 30/11 as quatro rotas conferem o ciclo da rota (<see cref="AssertCicloAccessAsync"/>: existe na BU ativa e está no escopo por projeto)
/// e o download/remoção só acham anexo desse ciclo.
/// </summary>
public sealed class AttachmentService(
    IAttachmentRepository repository,
    IFileStorage storage,
    IUnitOfWork unitOfWork,
    AuditService audit,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentUser currentUser,
    IClock clock,
    ProjetoContextoGuard projetoContexto)
{
    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");

    /// <summary>
    /// <c>assertCicloAccess</c> do Node: id que não é inteiro positivo, ciclo inexistente, excluído ou de outra BU = 404 "Ciclo não
    /// encontrado ou sem acesso."; ciclo de Projeto fora do contexto da sessão (bloco B09, AJ-BI-02: o Projeto ativo ou, com "Todos os Projetos", a
    /// abrangência) = 403 <c>projeto-fora-do-contexto</c>, com a negação na trilha (ciclo sem projeto passa, como o detalhe do ciclo).
    /// </summary>
    public async Task<Error?> AssertCicloAccessAsync(int cicloId, CancellationToken cancellationToken = default)
    {
        if (cicloId <= 0) return Error.NotFound(AttachmentMessages.CicloNaoEncontrado);
        var ciclo = await repository.FindCicloAsync(cicloId, cancellationToken);
        if (ciclo is null) return Error.NotFound(AttachmentMessages.CicloNaoEncontrado);
        return await projetoContexto.VerificarProjetoAtivoAsync(ciclo.ProjetoId, "base_instalada_ciclos", cancellationToken);
    }

    /// <summary>
    /// POST /api/v1/base-instalada/:cicloId/attachments: categoria da lista (400), tipo permitido para a categoria (400), até 10 MB
    /// (400), ciclo acessível (404/403); grava o arquivo e o registro e devolve o anexo inteiro. Se a gravação do registro falhar, o
    /// arquivo já salvo é apagado (melhor esforço) e o erro segue (Node de 30/11). <paramref name="category"/> nula = ausente ou repetida
    /// (o multer junta numa lista).
    /// </summary>
    public async Task<Result<AttachmentDto>> UploadAsync(int cicloId, string? category, AttachmentUpload file, CancellationToken cancellationToken = default)
    {
        if (category is null || !AttachmentRules.Categories.Contains(category, StringComparer.Ordinal))
            return Error.Validation(AttachmentMessages.CategoriaInvalida);
        if (!AttachmentRules.AllowedMimes[category].Contains(file.MimeType, StringComparer.Ordinal))
            return Error.Validation(AttachmentMessages.TipoNaoPermitido(category));
        if (file.Content.Length > AttachmentRules.MaxSizeBytes) return Error.Validation(AttachmentMessages.ArquivoGrande);
        if (await AssertCicloAccessAsync(cicloId, cancellationToken) is { } semAcesso) return semAcesso;

        var fileName = $"{Guid.NewGuid():D}{AttachmentRules.Extname(file.OriginalFileName).ToLowerInvariant()}";
        var stored = await storage.SaveAsync($"{AttachmentRules.EntityCiclo.ToLowerInvariant()}/{cicloId}", fileName, file.Content, cancellationToken);

        var now = clock.Now;
        var attachment = new Attachment
        {
            BusinessUnitId = BusinessUnitId,
            EntityType = AttachmentRules.EntityCiclo,
            EntityId = cicloId,
            Category = category,
            FileName = stored.FileName,
            OriginalFileName = file.OriginalFileName,
            MimeType = file.MimeType,
            SizeBytes = (int)stored.SizeBytes,
            StoragePath = stored.StoragePath,
            Checksum = stored.Checksum,
            UploadedBy = currentUser.Id!.Value,
            UploadedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond)), // NOW() do MySQL: segundos inteiros
        };
        try
        {
            repository.Add(attachment);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Sem o registro, o arquivo gravado ficaria órfão no disco: apaga em melhor esforço e o erro segue (Node de 30/11).
            await storage.DeleteAsync(stored.StoragePath, CancellationToken.None);
            throw;
        }

        await audit.SuccessAsync("upload_anexo", "attachments", attachment.Id, newValues: new AuditValues
        {
            ["entityType"] = AttachmentRules.EntityCiclo,
            ["entityId"] = cicloId,
            ["category"] = category,
            ["fileName"] = fileName,
            ["originalFileName"] = file.OriginalFileName,
            ["sizeBytes"] = stored.SizeBytes,
        }, cancellationToken: cancellationToken);
        return AttachmentDto.From(attachment);
    }

    /// <summary>
    /// GET /api/v1/base-instalada/:cicloId/attachments?category=: confere o ciclo (404/403 — antes do Node de 30/11, ciclo inexistente
    /// respondia lista vazia) e lista os anexos dele na BU ativa.
    /// </summary>
    public async Task<Result<IReadOnlyList<AttachmentListItemDto>>> ListAsync(int cicloId, string? category, CancellationToken cancellationToken = default)
    {
        if (await AssertCicloAccessAsync(cicloId, cancellationToken) is { } semAcesso) return semAcesso;
        return Result<IReadOnlyList<AttachmentListItemDto>>.Success(await repository.ListAsync(BusinessUnitId, AttachmentRules.EntityCiclo, cicloId,
            string.IsNullOrEmpty(category) ? null : category, cancellationToken));
    }

    /// <summary>
    /// GET .../attachments/:id/download: <c>getForCiclo</c> (ciclo acessível; anexo deste ciclo na BU ativa, senão 404 "Anexo não
    /// encontrado.") e o arquivo (404 se sumiu do disco).
    /// </summary>
    public async Task<Result<AttachmentDownload>> DownloadAsync(int cicloId, int id, CancellationToken cancellationToken = default)
    {
        var found = await GetForCicloAsync(cicloId, id, cancellationToken);
        if (found.IsFailure) return found.Error!;
        var attachment = found.Value;
        var content = storage.OpenRead(attachment.StoragePath);
        if (content is null) return Error.NotFound(AttachmentMessages.ArquivoNaoEncontrado);
        return new AttachmentDownload(content, attachment.MimeType, attachment.OriginalFileName, attachment.SizeBytes);
    }

    /// <summary>DELETE .../attachments/:id: <c>getForCiclo</c>, exclusão lógica, apaga o arquivo (melhor esforço) e grava a trilha.</summary>
    public async Task<Result> RemoveAsync(int cicloId, int id, CancellationToken cancellationToken = default)
    {
        var found = await GetForCicloAsync(cicloId, id, cancellationToken);
        if (found.IsFailure) return found.Error!;
        var attachment = found.Value;
        var now = clock.Now;
        attachment.DeletedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await storage.DeleteAsync(attachment.StoragePath, cancellationToken);
        await audit.SuccessAsync("remocao_anexo", "attachments", id, new AuditValues
        {
            ["entityType"] = attachment.EntityType,
            ["entityId"] = attachment.EntityId,
            ["category"] = attachment.Category,
            ["originalFileName"] = attachment.OriginalFileName,
        }, cancellationToken: cancellationToken);
        return Result.Success();
    }

    /// <summary><c>getForCiclo</c> do Node: ciclo acessível; id do anexo inteiro positivo; anexo do tipo CICLO e deste ciclo.</summary>
    private async Task<Result<Attachment>> GetForCicloAsync(int cicloId, int id, CancellationToken cancellationToken)
    {
        if (await AssertCicloAccessAsync(cicloId, cancellationToken) is { } semAcesso) return semAcesso;
        var attachment = id > 0 ? await repository.GetForCicloAsync(id, cicloId, cancellationToken) : null;
        return attachment is null ? Error.NotFound(AttachmentMessages.NaoEncontrado) : attachment;
    }
}
