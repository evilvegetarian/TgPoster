using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.Repost.UpdateRepostSettings;

public interface IUpdateRepostSettingsStorage
{
	/// <summary>
	/// Проверяет, существуют ли настройки репоста с указанным ID для текущего пользователя
	/// </summary>
	/// <param name="id"></param>
	/// <param name="userId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> SettingsExistsAsync(Guid id, Guid userId, CancellationToken ct);

	/// <summary>
	/// Проверяет, существует ли расписание и принадлежит ли оно пользователю
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="userId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> ScheduleExistsAsync(Guid scheduleId, Guid userId, CancellationToken ct);

	/// <summary>
	/// Обновляет активность, режим источника, ритм пула и общие настройки репоста
	/// </summary>
	/// <param name="id"></param>
	/// <param name="isActive"></param>
	/// <param name="name"></param>
	/// <param name="scheduleId"></param>
	/// <param name="sourceMode"></param>
	/// <param name="poolIntervalMinMinutes"></param>
	/// <param name="poolIntervalMaxMinutes"></param>
	/// <param name="poolRepeatMode"></param>
	/// <param name="poolRepeatCooldownDays"></param>
	/// <param name="activeHoursStart"></param>
	/// <param name="activeHoursEnd"></param>
	/// <param name="timeZoneId"></param>
	/// <param name="maxSessionPostsPerDay"></param>
	/// <param name="defaultDelayMinSeconds"></param>
	/// <param name="defaultDelayMaxSeconds"></param>
	/// <param name="defaultRepostEveryNth"></param>
	/// <param name="defaultSkipProbability"></param>
	/// <param name="defaultMaxRepostsPerDay"></param>
	/// <param name="defaultDropAuthor"></param>
	/// <param name="defaultDropMediaCaptions"></param>
	/// <param name="defaultRemoveSignature"></param>
	/// <param name="defaultRemoveLinks"></param>
	/// <param name="defaultSourceModeOverride"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpdateSettingsAsync(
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
	);
}
