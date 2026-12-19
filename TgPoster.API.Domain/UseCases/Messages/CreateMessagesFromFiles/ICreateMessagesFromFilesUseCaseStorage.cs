using TgPoster.API.Domain.Services;

namespace TgPoster.API.Domain.UseCases.Messages.CreateMessagesFromFiles;

public interface ICreateMessagesFromFilesUseCaseStorage
{
	Task<TelegramBotDto?> GetTelegramBotAsync(Guid scheduleId, Guid userId, CancellationToken ct);
	Task<List<DateTimeOffset>> GetExistMessageTimePostingAsync(Guid scheduleId, CancellationToken ct);

	Task<Dictionary<DayOfWeek, List<TimeOnly>>> GetScheduleTimeAsync(
		Guid scheduleId,
		CancellationToken ct
	);

	Task<int> GetTimeJitterMinutesAsync(Guid scheduleId, CancellationToken ct);

	Task<List<Guid>> CreateMessagesAsync(
		Guid requestScheduleId,
		List<MediaFileResult> files,
		List<DateTimeOffset> postingTime,
		CancellationToken ct
	);

	/// <summary>
	/// Проверить, настроены ли у расписания OpenRouter и хотя бы одна AI-инструкция
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> HasAiGenerationConfiguredAsync(Guid scheduleId, CancellationToken ct);
}