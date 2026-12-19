namespace TgPoster.API.Domain.UseCases.TelegramSessions.DeleteTelegramAvatar;

public interface IDeleteTelegramAvatarStorage
{
	Task<bool> ExistsAsync(Guid userId, Guid sessionId, CancellationToken ct);
}
