using TgPoster.Storage.Data.Enum;

namespace TgPoster.Storage.Data.Entities;

/// <summary>
/// Медиафайл креатива из пула посева, хранимый в S3
/// </summary>
public sealed class RepostPromoFile : BaseEntity
{
	/// <summary>
	/// Креатив, которому принадлежит файл
	/// </summary>
	public required Guid RepostPromoItemId { get; set; }

	/// <summary>
	/// Тип файла (Photo, Video)
	/// </summary>
	public required FileTypes FileType { get; set; }

	/// <summary>
	/// MIME-тип файла
	/// </summary>
	public required string ContentType { get; set; }

	/// <summary>
	/// Исходное имя файла
	/// </summary>
	public required string FileName { get; set; }

	/// <summary>
	/// Ключ объекта в S3 (с префиксом repost-media/)
	/// </summary>
	public required string S3Key { get; set; }

	/// <summary>
	/// Порядок файла в альбоме
	/// </summary>
	public int Order { get; set; }

	#region Navigation Properties

	/// <summary>
	/// Креатив пула
	/// </summary>
	public RepostPromoItem PromoItem { get; set; } = null!;

	/// <summary>
	/// Кэши загруженного файла в Saved Messages Telegram-сессий
	/// </summary>
	public ICollection<RepostPromoMediaCache> MediaCaches { get; set; } = [];

	#endregion
}
