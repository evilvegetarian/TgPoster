using Shared.Enums;

namespace TgPoster.Storage.Data.Entities;

/// <summary>
///     Журнал выполненных репостов.
/// </summary>
public sealed class RepostLog : BaseEntity
{
	/// <summary>
	/// ID сообщения из расписания, которое было репостнуто (null для отправок из пула медиа)
	/// </summary>
	public Guid? MessageId { get; set; }

	/// <summary>
	/// ID креатива из пула медиа, который был отправлен (null для репостов из расписания)
	/// </summary>
	public Guid? RepostPromoItemId { get; set; }

	/// <summary>
	///     Целевой канал, в который был сделан репост.
	/// </summary>
	public required Guid RepostDestinationId { get; set; }

	/// <summary>
	///     Статус репоста.
	/// </summary>
	public RepostStatus Status { get; set; }

	/// <summary>
	///     Детальная причина статуса: почему репост пропущен или чем именно завершился неудачей.
	/// </summary>
	public RepostLogReason Reason { get; set; }

	/// <summary>
	///     ID сообщения в Telegram целевого канала.
	/// </summary>
	public int? TelegramMessageId { get; set; }

	/// <summary>
	///     Дата и время выполнения репоста.
	/// </summary>
	public DateTime? RepostedAt { get; set; }

	/// <summary>
	///     Текст ошибки, если репост не удался.
	/// </summary>
	public string? Error { get; set; }

	#region Navigation Properties

	/// <summary>
	/// Сообщение из расписания, которое было репостнуто
	/// </summary>
	public Message? Message { get; set; }

	/// <summary>
	/// Креатив из пула медиа, который был отправлен
	/// </summary>
	public RepostPromoItem? RepostPromoItem { get; set; }

	/// <summary>
	///     Целевой канал репоста.
	/// </summary>
	public RepostDestination RepostDestination { get; set; } = null!;

	#endregion
}
