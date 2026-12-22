using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using TgPoster.API.Domain.UseCases.Schedules.UpdateSchedule;
using TgPoster.Storage.Data;

namespace TgPoster.Storage.Storages;

internal sealed class UpdateScheduleStorage(PosterContext context) : IUpdateScheduleStorage
{
	public async Task UpdateScheduleAsync(
		Guid id,
		Guid userId,
		string? name,
		Guid? youTubeAccountId,
		Guid? telegramBotId,
		string? signatureFooter,
		bool? signatureEnabled,
		int? timeJitterMinutes,
		string? timeZoneId,
		ScheduleReactionMode? reactionMode,
		string[]? reactionEmojis,
		string? translationLanguage,
		string? translationSeparator,
		CancellationToken ct
	)
	{
		var schedule = await context.Schedules
			.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, ct);

		if (schedule is null)
		{
			return;
		}

		if (name is not null)
			schedule.Name = name;

		if (telegramBotId is not null)
			schedule.TelegramBotId = telegramBotId.Value;

		// Фронт отправляет частичные PUT-запросы, поэтому подпись меняется только когда её реально прислали:
		// пустая строка очищает подпись, отсутствие поля оставляет её как есть
		if (signatureFooter is not null)
			schedule.SignatureFooter = signatureFooter.Length == 0 ? null : signatureFooter;

		if (signatureEnabled is not null)
			schedule.SignatureEnabled = signatureEnabled.Value;

		if (translationLanguage is not null)
			schedule.TranslationLanguage = translationLanguage.Length == 0 ? null : translationLanguage;

		if (translationSeparator is not null)
			schedule.TranslationSeparator = translationSeparator;

		if (timeJitterMinutes is not null)
			schedule.TimeJitterMinutes = timeJitterMinutes.Value;

		if (timeZoneId is not null)
			schedule.TimeZoneId = timeZoneId;

		if (reactionMode is not null)
			schedule.ReactionMode = reactionMode.Value;

		if (reactionEmojis is not null)
			schedule.ReactionEmojis = reactionEmojis;

		schedule.YouTubeAccountId = youTubeAccountId;
		await context.SaveChangesAsync(ct);
	}

	public Task<ScheduleReactionSettings?> GetReactionSettingsAsync(
		Guid scheduleId,
		Guid userId,
		CancellationToken ct
	)
	{
		return context.Schedules
			.AsNoTracking()
			.Where(x => x.Id == scheduleId && x.UserId == userId)
			.Select(x => new ScheduleReactionSettings(x.ReactionMode, x.ReactionEmojis))
			.FirstOrDefaultAsync(ct);
	}

	public Task<string?> GetApiTokenAsync(Guid telegramBotId, Guid userId, CancellationToken ct)
	{
		return context.TelegramBots.Where(x => x.Id == telegramBotId)
			.Where(x => x.OwnerId == userId)
			.Select(x => x.ApiTelegram)
			.FirstOrDefaultAsync(ct);
	}

	public Task<string?> GetChannelNameAsync(Guid scheduleId, Guid userId, CancellationToken ct)
	{
		return context.Schedules.Where(x => x.Id == scheduleId && x.UserId == userId)
			.Select(x => x.ChannelName)
			.FirstOrDefaultAsync(ct);
	}

	public Task<bool> YouTubeAccountExistsAsync(Guid youTubeAccountId, Guid userId, CancellationToken ct)
	{
		return context.YouTubeAccounts.AnyAsync(x => x.Id == youTubeAccountId && x.UserId == userId, ct);
	}
}