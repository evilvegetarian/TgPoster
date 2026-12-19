namespace TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;

public interface IGetTelegramProfileStorage
{
	Task<bool> ExistsAsync(Guid userId, Guid sessionId, CancellationToken ct);
}
