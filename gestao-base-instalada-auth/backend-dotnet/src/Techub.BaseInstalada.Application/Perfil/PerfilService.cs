using System.Text.Json;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Perfil;

/// <summary>
/// Preferências de interface e foto do perfil da própria conta (UserPreferencesService e ProfilePhotoService do Node). O usuário
/// vem sempre do token, nunca do corpo. A trilha leva o usuário como autor e alvo, sem BU (as rotas /auth/me não validam BU).
/// A foto fica no banco (<c>user_profile_photos.content</c>), como no Node.
/// </summary>
public sealed class PerfilService(IPerfilRepository repository, IUnitOfWork unitOfWork, IAuditTrail audit, IClock clock)
{
    // ── Preferências de interface ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// PUT /api/auth/me/preferences: grava só os campos informados sobre as preferências atuais (ou o padrão) e devolve as
    /// preferências completas; trilha <c>preferencias_interface_atualizadas</c> com o antes e o depois.
    /// </summary>
    public async Task<Result<InterfacePreferencesDto>> UpdatePreferencesAsync(int userId, JsonElement? body, CancellationToken cancellationToken = default)
    {
        var change = InterfacePreferencesRules.Parse(body);
        if (change.IsFailure) return change.Error!;

        var row = await repository.GetPreferencesAsync(userId, cancellationToken);
        var before = row is null ? InterfacePreferencesDto.Default : InterfacePreferencesDto.From(row.MenuLayout, row.Theme, row.MenuColor);
        var next = new InterfacePreferencesDto(
            change.Value.GetValueOrDefault("menuLayout", before.MenuLayout),
            change.Value.GetValueOrDefault("theme", before.Theme),
            change.Value.GetValueOrDefault("menuColor", before.MenuColor));

        if (row is null)
        {
            row = new UserPreference { UserId = userId };
            repository.Add(row);
        }
        row.MenuLayout = next.MenuLayout;
        row.Theme = next.Theme;
        row.MenuColor = next.MenuColor;
        row.UpdatedAt = clock.Now; // `merge({ ..., updated_at: db.fn.now() })`
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.LogAsync(new AuditEntry("preferencias_interface_atualizadas", "user_preferences", AuditResult.Success)
        {
            ActorUserId = userId,
            TargetUserId = userId,
            RecordId = userId,
            OldValues = before,
            NewValues = next,
        }, cancellationToken);
        return next;
    }

    // ── Foto do perfil ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/auth/me/photo: a imagem gravada, ou nulo (404 "Sem foto do perfil.").</summary>
    public async Task<StoredPhoto?> GetPhotoAsync(int userId, CancellationToken cancellationToken = default) =>
        await repository.GetPhotoAsync(userId, cancellationToken) is { } photo ? new StoredPhoto(photo.MimeType, photo.Content, photo.Version) : null;

    /// <summary>
    /// PUT /api/auth/me/photo (<c>{ image: "data:image/webp;base64,..." }</c>): valida a imagem, grava com uma versão nova e registra
    /// <c>foto_perfil_enviada</c> ou <c>foto_perfil_substituida</c> (sem a imagem na trilha). Devolve <c>{ version }</c>.
    /// </summary>
    public async Task<Result<PhotoVersionDto>> SavePhotoAsync(int userId, JsonElement? image, CancellationToken cancellationToken = default)
    {
        var parsed = ProfilePhotoRules.Parse(image);
        if (parsed.IsFailure) return parsed.Error!;
        var photo = parsed.Value;
        var version = ProfilePhotoRules.Version(photo.Content, new DateTimeOffset(DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc)).ToUnixTimeMilliseconds());

        var row = await repository.GetPhotoAsync(userId, cancellationToken);
        var replaced = row is not null;
        if (row is null)
        {
            row = new UserProfilePhoto { UserId = userId };
            repository.Add(row);
        }
        row.MimeType = photo.MimeType;
        row.Content = photo.Content;
        row.SizeBytes = photo.Content.Length;
        row.Version = version;
        row.UpdatedAt = clock.Now;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.LogAsync(new AuditEntry(replaced ? "foto_perfil_substituida" : "foto_perfil_enviada", "user_profile_photos", AuditResult.Success)
        {
            ActorUserId = userId,
            TargetUserId = userId,
            RecordId = userId,
            NewValues = new AuditValues { ["mime_type"] = photo.MimeType, ["size_bytes"] = photo.Content.Length, ["version"] = version },
        }, cancellationToken);
        return new PhotoVersionDto(version);
    }

    /// <summary>DELETE /api/auth/me/photo: remove a foto (sem foto, nada a fazer e sem trilha); trilha <c>foto_perfil_removida</c>.</summary>
    public async Task RemovePhotoAsync(int userId, CancellationToken cancellationToken = default)
    {
        var row = await repository.GetPhotoAsync(userId, cancellationToken);
        if (row is null) return;
        repository.Remove(row);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.LogAsync(new AuditEntry("foto_perfil_removida", "user_profile_photos", AuditResult.Success)
        {
            ActorUserId = userId,
            TargetUserId = userId,
            RecordId = userId,
        }, cancellationToken);
    }
}
