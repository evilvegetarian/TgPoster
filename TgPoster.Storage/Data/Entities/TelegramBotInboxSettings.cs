namespace TgPoster.Storage.Data.Entities;

public sealed class TelegramBotInboxSettings : BaseEntity
{
	/// <summary>
	///     Id телеграм-бота
	/// </summary>
	public required Guid TelegramBotId { get; set; }

	/// <summary>
	/// Идентификатор приватного Telegram-чата, которому принадлежат настройки приёма
	/// </summary>
	public required long ChatId { get; set; }

	/// <summary>
	/// Активное расписание по умолчанию для мгновенного добавления постов
	/// </summary>
	public Guid? ActiveScheduleId { get; set; }

	/// <summary>
	/// Активная кампания репоста/посева для мгновенного добавления медиа в пул
	/// </summary>
	public Guid? ActiveRepostSettingsId { get; set; }

	/// <summary>
	///     Удалять весь текст сообщения
	/// </summary>
	public bool RemoveText { get; set; }

	/// <summary>
	///     Удалять ссылки из текста
	/// </summary>
	public bool RemoveLinks { get; set; }

	/// <summary>
	///     Удалять упоминания (@username)
	/// </summary>
	public bool RemoveMentions { get; set; }

	/// <summary>
	///     Удалять хэштеги и кэштеги
	/// </summary>
	public bool RemoveHashtags { get; set; }

	/// <summary>
	///     Удалять медиа-вложения
	/// </summary>
	public bool RemoveMedia { get; set; }

	/// <summary>
	///     Убирать HTML-форматирование текста
	/// </summary>
	public bool StripFormatting { get; set; }

	#region Навигация

	/// <summary>
	///     Телеграм-бот
	/// </summary>
	public TelegramBot TelegramBot { get; set; } = null!;

	/// <summary>
	/// Выбранное активное расписание
	/// </summary>
	public Schedule? ActiveSchedule { get; set; }

	/// <summary>
	/// Выбранная активная кампания репоста/посева
	/// </summary>
	public RepostSettings? ActiveRepostSettings { get; set; }

	#endregion
}
