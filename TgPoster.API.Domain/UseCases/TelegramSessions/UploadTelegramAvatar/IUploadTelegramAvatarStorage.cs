namespace TgPoster.API.Domain.UseCases.TelegramSessions.UploadTelegramAvatar;

public interface IUploadTelegramAvatarStorage
{
	Task<bool> ExistsAsync(Guid userId, Guid sessionId, CancellationToken ct);
}
