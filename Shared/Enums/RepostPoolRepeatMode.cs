namespace Shared.Enums;

/// <summary>
/// Режим контроля повторов при раздаче креативов из пула медиа
/// </summary>
public enum RepostPoolRepeatMode
{
	/// <summary>
	/// По кругу: приоритет у новых, затем у самых давно отправленных в чат
	/// </summary>
	CycleLeastRecent = 0,

	/// <summary>
	/// Не больше одного раза в каждый чат кампании
	/// </summary>
	OncePerChat = 1,

	/// <summary>
	/// Одноразовые креативы: одна успешная отправка на всю кампанию, затем выключение
	/// </summary>
	OnceGlobal = 2,

	/// <summary>
	/// Повтор в тот же чат не чаще чем через заданное количество дней
	/// </summary>
	CooldownDays = 3
}
