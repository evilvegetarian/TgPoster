namespace TgPoster.Storage.Data.Entities;

/// <summary>
/// Кэш медиафайла креатива в Saved Messages конкретной Telegram-сессии для отправки без перезаливки
/// </summary>
public sealed class RepostPromoMediaCache : BaseEntity
{
	/// <summary>
	/// Файл креатива
	/// </summary>
	public required Guid RepostPromoFileId { get; set; }

	/// <summary>
	/// Сессия, в Saved Messages которой сохранён файл
	/// </summary>
	public required Guid TelegramSessionId { get; set; }

	/// <summary>
	/// ID сообщения с медиа в Saved Messages сессии
	/// </summary>
	public required int SavedMessageId { get; set; }

	#region Navigation Properties

	/// <summary>
	/// Файл креатива
	/// </summary>
	public RepostPromoFile PromoFile { get; set; } = null!;

	/// <summary>
	/// Telegram сессия
	/// </summary>
	public TelegramSession TelegramSession { get; set; } = null!;

	#endregion
}
