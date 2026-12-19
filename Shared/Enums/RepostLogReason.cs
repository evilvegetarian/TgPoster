namespace Shared.Enums;

/// <summary>
///     Детальная причина, по которой репост завершился именно так
/// </summary>
public enum RepostLogReason
{
	/// <summary>
	///     Причина не требуется — репост выполнен
	/// </summary>
	None = 0,

	/// <summary>
	///     Пропущено настройкой «репостить каждое N-е сообщение»
	/// </summary>
	EveryNth = 1,

	/// <summary>
	///     Пропущено случайным образом по вероятности пропуска
	/// </summary>
	SkipProbability = 2,

	/// <summary>
	///     Достигнут дневной лимит репостов в этот канал
	/// </summary>
	DailyLimit = 3,

	/// <summary>
	///     Сообщение ещё не опубликовано в канале-источнике, репостить нечего
	/// </summary>
	MessageNotPublished = 4,

	/// <summary>
	///     Не удалось получить список чатов Telegram-сессии
	/// </summary>
	DialogsUnavailable = 5,

	/// <summary>
	///     Канал-источник не найден Telegram-сессией
	/// </summary>
	SourceChannelNotResolved = 6,

	/// <summary>
	/// Аккаунт не состоит в целевом чате, направление отключено
	/// </summary>
	DestinationNotAvailable = 7,

	/// <summary>
	///     Аккаунт заблокирован в целевом канале, направление отключено
	/// </summary>
	Banned = 8,

	/// <summary>
	///     Telegram вернул ошибку при пересылке сообщения
	/// </summary>
	ForwardFailed = 9,

	/// <summary>
	///     Тема форума в целевом чате закрыта — Telegram не принимает пересылку
	/// </summary>
	TopicClosed = 10,

	/// <summary>
	/// В целевом чате нельзя писать рядовым участникам, направление отключено
	/// </summary>
	NoWritePermission = 11,

	/// <summary>
	/// В целевом чате нельзя отправлять медиа, направление отключено
	/// </summary>
	NoMediaPermission = 12,

	/// <summary>
	/// Достигнут общий дневной лимит отправок кампании/сессии
	/// </summary>
	SessionDailyLimit = 13,

	/// <summary>
	/// После очистки текста/ссылок и без медиа отправлять нечего
	/// </summary>
	EmptyAfterFilters = 14
}
