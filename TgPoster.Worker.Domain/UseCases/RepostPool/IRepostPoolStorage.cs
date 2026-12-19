using Shared.Enums;

namespace TgPoster.Worker.Domain.UseCases.RepostPool;

public interface IRepostPoolStorage
{
	/// <summary>
	/// Возвращает активные кампании, у которых есть креативы пула, подходящие чаты и наступило время отправки
	/// </summary>
	/// <param name="now"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<RepostPoolCampaignDto>> GetDueCampaignsAsync(DateTimeOffset now, CancellationToken ct);

	/// <summary>
	/// Сохраняет ID сообщения в Saved Messages сессии для повторной отправки медиа без перезаливки
	/// </summary>
	/// <param name="promoFileId"></param>
	/// <param name="telegramSessionId"></param>
	/// <param name="savedMessageId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpsertMediaCacheAsync(Guid promoFileId, Guid telegramSessionId, int savedMessageId, CancellationToken ct);

	/// <summary>
	/// Удаляет устаревший кэш медиафайла для указанной сессии
	/// </summary>
	/// <param name="promoFileIds"></param>
	/// <param name="telegramSessionId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task RemoveMediaCacheAsync(IReadOnlyCollection<Guid> promoFileIds, Guid telegramSessionId, CancellationToken ct);

	/// <summary>
	/// Записывает результат отправки из пула в журнал репостов
	/// </summary>
	/// <param name="promoItemId"></param>
	/// <param name="destinationId"></param>
	/// <param name="status"></param>
	/// <param name="reason"></param>
	/// <param name="telegramMessageId"></param>
	/// <param name="error"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task CreateLogAsync(
		Guid promoItemId,
		Guid destinationId,
		RepostStatus status,
		RepostLogReason reason,
		int? telegramMessageId,
		string? error,
		CancellationToken ct
	);

	/// <summary>
	/// Сохраняет время следующей разрешённой отправки из пула медиа
	/// </summary>
	/// <param name="repostSettingsId"></param>
	/// <param name="nextSendAt"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpdateNextPoolSendAtAsync(Guid repostSettingsId, DateTimeOffset nextSendAt, CancellationToken ct);

	/// <summary>
	/// Обновляет статус членства и активность направления
	/// </summary>
	/// <param name="destinationId"></param>
	/// <param name="chatStatus"></param>
	/// <param name="isActive"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpdateDestinationStatusAsync(Guid destinationId, ChatStatus chatStatus, bool isActive, CancellationToken ct);

	/// <summary>
	/// Отключает направление без смены статуса членства
	/// </summary>
	/// <param name="destinationId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task DeactivateDestinationAsync(Guid destinationId, CancellationToken ct);

	/// <summary>
	/// Фиксирует бан аккаунта в чате и отключает все направления этой сессии в чат
	/// </summary>
	/// <param name="telegramSessionId"></param>
	/// <param name="chatId"></param>
	/// <param name="error"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task MarkAccountBannedAsync(Guid telegramSessionId, long chatId, string? error, CancellationToken ct);

	/// <summary>
	/// Записывает общее ограничение чата в Discover и при необходимости выключает направление
	/// </summary>
	/// <param name="destinationId"></param>
	/// <param name="canSendMessages"></param>
	/// <param name="canSendMedia"></param>
	/// <param name="deactivateDestination"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task RecordChatRestrictionAsync(
		Guid destinationId,
		bool? canSendMessages,
		bool? canSendMedia,
		bool deactivateDestination,
		CancellationToken ct
	);

	/// <summary>
	/// Помечает одноразовый креатив отработанным и выключает его без удаления файлов
	/// </summary>
	/// <param name="promoItemId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task MarkPromoItemExhaustedAsync(Guid promoItemId, CancellationToken ct);
}

public sealed class RepostPoolCampaignDto
{
	public required Guid RepostSettingsId { get; init; }
	public required Guid TelegramSessionId { get; init; }
	public required int PoolIntervalMinMinutes { get; init; }
	public required int PoolIntervalMaxMinutes { get; init; }
	public required TimeOnly ActiveHoursStart { get; init; }
	public required TimeOnly ActiveHoursEnd { get; init; }
	public required string TimeZoneId { get; init; }
	public int? MaxSessionPostsPerDay { get; init; }
	public int SessionPostsToday { get; init; }
	public RepostPoolRepeatMode PoolRepeatMode { get; init; } = RepostPoolRepeatMode.CycleLeastRecent;
	public int PoolRepeatCooldownDays { get; init; } = 7;
	public List<RepostPoolDestinationDto> Destinations { get; init; } = [];
	public List<RepostPoolPromoItemDto> PromoItems { get; init; } = [];
	public Dictionary<(Guid DestinationId, Guid PromoItemId), DateTime> LastSentByPair { get; init; } = [];
}

public sealed class RepostPoolDestinationDto
{
	public required Guid Id { get; init; }
	public required long ChatId { get; init; }
	public int SkipProbability { get; init; }
	public int? MaxRepostsPerDay { get; init; }
	public int RepostsToday { get; init; }
	public bool DropMediaCaptions { get; init; }
	public bool RemoveLinks { get; init; }
	public bool IsAccountBanned { get; init; }
	public bool? CanSendMedia { get; init; }
	public DateTime? LastRepostAt { get; init; }
}

public sealed class RepostPoolPromoItemDto
{
	public required Guid Id { get; init; }
	public string[] CaptionVariants { get; init; } = [];
	public bool HasSentSinceReset { get; init; }
	public List<RepostPoolPromoFileDto> Files { get; init; } = [];
}

public sealed class RepostPoolPromoFileDto
{
	public required Guid Id { get; init; }
	public required string ContentType { get; init; }
	public required string FileName { get; init; }
	public required string S3Key { get; init; }
	public required bool IsVideo { get; init; }
	public required int Order { get; init; }
	public int? CachedSavedMessageId { get; init; }
}
