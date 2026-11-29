namespace TgPoster.Worker.Domain.UseCases.BotInbox;

public interface IBotInboxStorage
{
	/// <summary>
	///     Возвращает список ботов для приёма сообщений
	/// </summary>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<BotPollingTarget>> GetActiveBotsAsync(CancellationToken ct);

	/// <summary>
	///     Возвращает активные расписания, привязанные к указанному боту
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<BotInboxScheduleItem>> GetActiveSchedulesAsync(Guid botId, CancellationToken ct);

	/// <summary>
	///     Возвращает активное расписание бота по идентификатору
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotInboxScheduleItem?> GetActiveScheduleAsync(Guid botId, Guid scheduleId, CancellationToken ct);

	/// <summary>
	///     Возвращает настройки приёма постов для бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotInboxSettingsDto> GetSettingsAsync(Guid botId, CancellationToken ct);

	/// <summary>
	///     Сохраняет настройки приёма постов для бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="settings"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotInboxSettingsDto> SaveSettingsAsync(Guid botId, BotInboxSettingsDto settings, CancellationToken ct);

	/// <summary>
	///     Выполняет операцию под транзакционной блокировкой расписания для безопасного выделения слота
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="action"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<T> ExecuteInScheduleLockAsync<T>(
		Guid scheduleId,
		Func<CancellationToken, Task<T>> action,
		CancellationToken ct
	);

	/// <summary>
	///     Возвращает сетку времени публикаций расписания по дням недели
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<Dictionary<DayOfWeek, List<TimeOnly>>> GetScheduleTimeAsync(Guid scheduleId, CancellationToken ct);

	/// <summary>
	///     Возвращает занятые времена публикаций расписания после указанного момента
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="from"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<DateTimeOffset>> GetOccupiedTimesAsync(Guid scheduleId, DateTimeOffset from, CancellationToken ct);

	/// <summary>
	///     Создаёт подтверждённый пост в расписании
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="text"></param>
	/// <param name="timePosting"></param>
	/// <param name="media"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<Guid> CreateMessageAsync(
		Guid scheduleId,
		string? text,
		DateTimeOffset timePosting,
		IReadOnlyList<BotInboxMediaItem> media,
		CancellationToken ct
	);

	/// <summary>
	///     Удаляет ещё не отправленный пост из очереди, если он принадлежит боту и находится в статусе Register
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> DeletePendingMessageAsync(Guid botId, Guid messageId, CancellationToken ct);
}
