using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.UseCases.Schedules.GetSchedule;
using TgPoster.API.Domain.UseCases.Schedules.ListSchedule;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Enum;

namespace TgPoster.Storage.Storages;

internal sealed class GetScheduleStorage(PosterContext context) : IGetScheduleStorage
{
	public Task<ScheduleResponse?> GetScheduleAsync(Guid id, Guid userId, CancellationToken ct)
	{
		return context.Schedules
			.Where(x => x.Id == id && x.UserId == userId)
			.Select(x => new ScheduleResponse
			{
				Id = x.Id,
				Name = x.Name,
				ChannelName = x.ChannelName,
				IsActive = x.IsActive,
				BotName = x.TelegramBot.Name,
				TelegramBotId = x.TelegramBotId,
				PostCount = x.Messages.Count,
				PendingPostCount =
					x.Messages.Count(m => m.Status == MessageStatus.Register && m.TimePosting > DateTime.Now),
				SignatureFooter = x.SignatureFooter,
				SignatureEnabled = x.SignatureEnabled,
				TranslationLanguage = x.TranslationLanguage,
				TranslationSeparator = x.TranslationSeparator,
				TimeJitterMinutes = x.TimeJitterMinutes,
				TimeZoneId = x.TimeZoneId,
				ReactionMode = x.ReactionMode,
				ReactionEmojis = x.ReactionEmojis.ToList()
			})
			.FirstOrDefaultAsync(ct);
	}
}