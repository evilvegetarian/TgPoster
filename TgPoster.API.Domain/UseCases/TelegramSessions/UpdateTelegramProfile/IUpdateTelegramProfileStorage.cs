namespace TgPoster.API.Domain.UseCases.TelegramSessions.UpdateTelegramProfile;

public interface IUpdateTelegramProfileStorage
{
	Task<bool> ExistsAsync(Guid userId, Guid sessionId, CancellationToken ct);
}
