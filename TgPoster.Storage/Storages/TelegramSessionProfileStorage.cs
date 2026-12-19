using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.UseCases.TelegramSessions.DeleteTelegramAvatar;
using TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;
using TgPoster.API.Domain.UseCases.TelegramSessions.UpdateTelegramProfile;
using TgPoster.API.Domain.UseCases.TelegramSessions.UploadTelegramAvatar;
using TgPoster.Storage.Data;

namespace TgPoster.Storage.Storages;

internal sealed class TelegramSessionProfileStorage(PosterContext context)
	: IGetTelegramProfileStorage,
		IUpdateTelegramProfileStorage,
		IUploadTelegramAvatarStorage,
		IDeleteTelegramAvatarStorage
{
	public Task<bool> ExistsAsync(Guid userId, Guid sessionId, CancellationToken ct)
	{
		return context.TelegramSessions
			.AnyAsync(s => s.Id == sessionId && s.UserId == userId, ct);
	}
}
