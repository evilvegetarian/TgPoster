using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.Repost.CreateRepostSettings;

public interface ICreateRepostSettingsStorage
{
	/// <summary>
	/// Проверяет, что Schedule существует и принадлежит пользователю
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="userId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> ScheduleExistsAsync(Guid scheduleId, Guid userId, CancellationToken ct);

	/// <summary>
	/// Проверяет, что TelegramSession существует, активна и принадлежит пользователю
	/// </summary>
	/// <param name="telegramSessionId"></param>
	/// <param name="userId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> TelegramSessionExistsAndActiveAsync(Guid telegramSessionId, Guid userId, CancellationToken ct);

	/// <summary>
	/// Создает настройки репоста и целевые каналы
	/// </summary>
	/// <param name="userId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="name"></param>
	/// <param name="telegramSessionId"></param>
	/// <param name="sourceMode"></param>
	/// <param name="destinations"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<Guid> CreateRepostSettingsAsync(
		Guid userId,
		Guid? scheduleId,
		string? name,
		Guid telegramSessionId,
		RepostSourceMode sourceMode,
		List<long> destinations,
		CancellationToken ct
	);
}