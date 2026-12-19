using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using TgPoster.API.Domain.UseCases.Repost.ListRepostSettings;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Storages.Repost;

internal sealed class ListRepostSettingsStorage(PosterContext context) : IListRepostSettingsStorage
{
	public Task<List<RepostSettingsItemDto>> GetListAsync(Guid userId, CancellationToken ct)
	{
		return context.Set<RepostSettings>()
			.Where(x => x.UserId == userId)
			.Select(x => new RepostSettingsItemDto
			{
				Id = x.Id,
				Name = x.Name ?? (x.Schedule != null ? x.Schedule.Name : "Посев"),
				ScheduleId = x.ScheduleId,
				ScheduleName = x.Schedule != null ? x.Schedule.Name : null,
				SourceMode = x.SourceMode,
				TelegramSessionId = x.TelegramSessionId,
				IsActive = x.IsActive,
				DestinationsCount = x.Destinations.Count,
				ActiveDestinationsCount = x.Destinations.Count(d => d.IsActive),
				// Бан берётся из реестра банов аккаунта: в направлении хранится только членство в чате
				ProblemDestinationsCount = x.Destinations.Count(d =>
					d.ChatStatus == ChatStatus.Left
					|| context.TelegramSessionChatBans
						.Any(b => b.TelegramSessionId == x.TelegramSessionId && b.ChatId == d.ChatId)),
				PromoItemsCount = x.PromoItems.Count,
				ActivePromoItemsCount = x.PromoItems.Count(p => p.IsActive)
			})
			.ToListAsync(ct);
	}
}