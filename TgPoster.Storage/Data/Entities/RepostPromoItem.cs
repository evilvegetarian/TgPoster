namespace TgPoster.Storage.Data.Entities;

/// <summary>
/// Креатив из пула отдельных медиа кампании репоста/посева
/// </summary>
public sealed class RepostPromoItem : BaseEntity
{
	/// <summary>
	/// Кампания репоста, к которой относится креатив
	/// </summary>
	public required Guid RepostSettingsId { get; set; }

	/// <summary>
	/// Участвует ли креатив в рассылке по чатам
	/// </summary>
	public bool IsActive { get; set; } = true;

	/// <summary>
	/// Автоматически выключен после отработки одноразовой отправки (OnceGlobal)
	/// </summary>
	public bool IsExhausted { get; set; }

	/// <summary>
	/// Дата последнего ручного сброса истории повторов (UTC)
	/// </summary>
	public DateTime? HistoryResetAt { get; set; }

	/// <summary>
	/// Варианты HTML-подписи, из которых случайно выбирается текст при отправке
	/// </summary>
	public string[] CaptionVariants { get; set; } = [];

	#region Navigation Properties

	/// <summary>
	/// Кампания репоста
	/// </summary>
	public RepostSettings RepostSettings { get; set; } = null!;

	/// <summary>
	/// Медиафайлы креатива
	/// </summary>
	public ICollection<RepostPromoFile> Files { get; set; } = [];

	/// <summary>
	/// Записи журнала отправок этого креатива
	/// </summary>
	public ICollection<RepostLog> RepostLogs { get; set; } = [];

	#endregion
}
