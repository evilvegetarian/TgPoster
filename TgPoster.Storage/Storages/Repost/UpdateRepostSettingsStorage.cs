using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using TgPoster.API.Domain.UseCases.Repost.UpdateRepostSettings;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Storages.Repost;

internal sealed class UpdateRepostSettingsStorage(PosterContext context) : IUpdateRepostSettingsStorage
{
	public Task<bool> SettingsExistsAsync(Guid id, Guid userId, CancellationToken ct)
	{
		return context.Set<RepostSettings>()
			.AnyAsync(x => x.Id == id && x.UserId == userId, ct);
	}

	public Task<bool> ScheduleExistsAsync(Guid scheduleId, Guid userId, CancellationToken ct)
	{
		return context.Schedules.AnyAsync(x => x.Id == scheduleId && x.UserId == userId, ct);
	}

	public async Task UpdateSettingsAsync(
		Guid id,
		bool isActive,
		string? name,
		Guid? scheduleId,
		RepostSourceMode sourceMode,
		int poolIntervalMinMinutes,
		int poolIntervalMaxMinutes,
		RepostPoolRepeatMode poolRepeatMode,
		int poolRepeatCooldownDays,
		TimeOnly activeHoursStart,
		TimeOnly activeHoursEnd,
		string timeZoneId,
		int? maxSessionPostsPerDay,
		int defaultDelayMinSeconds,
		int defaultDelayMaxSeconds,
		int defaultRepostEveryNth,
		int defaultSkipProbability,
		int? defaultMaxRepostsPerDay,
		bool defaultDropAuthor,
		bool defaultDropMediaCaptions,
		bool defaultRemoveSignature,
		bool defaultRemoveLinks,
		RepostSourceMode? defaultSourceModeOverride,
		CancellationToken ct
	)
	{
		var settings = await context.Set<RepostSettings>()
			.FirstAsync(x => x.Id == id, ct);

		settings.IsActive = isActive;
		settings.Name = name;
		settings.ScheduleId = scheduleId;
		settings.SourceMode = sourceMode;
		settings.PoolIntervalMinMinutes = poolIntervalMinMinutes;
		settings.PoolIntervalMaxMinutes = poolIntervalMaxMinutes;
		settings.PoolRepeatMode = poolRepeatMode;
		settings.PoolRepeatCooldownDays = poolRepeatCooldownDays;
		settings.ActiveHoursStart = activeHoursStart;
		settings.ActiveHoursEnd = activeHoursEnd;
		settings.TimeZoneId = timeZoneId;
		settings.MaxSessionPostsPerDay = maxSessionPostsPerDay;
		settings.DefaultDelayMinSeconds = defaultDelayMinSeconds;
		settings.DefaultDelayMaxSeconds = defaultDelayMaxSeconds;
		settings.DefaultRepostEveryNth = defaultRepostEveryNth;
		settings.DefaultSkipProbability = defaultSkipProbability;
		settings.DefaultMaxRepostsPerDay = defaultMaxRepostsPerDay;
		settings.DefaultDropAuthor = defaultDropAuthor;
		settings.DefaultDropMediaCaptions = defaultDropMediaCaptions;
		settings.DefaultRemoveSignature = defaultRemoveSignature;
		settings.DefaultRemoveLinks = defaultRemoveLinks;
		settings.DefaultSourceModeOverride = defaultSourceModeOverride;

		await context.SaveChangesAsync(ct);
	}
}