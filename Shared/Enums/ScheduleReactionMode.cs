namespace Shared.Enums;

/// <summary>
/// Режим автоматической постановки реакций бота при публикации поста
/// </summary>
public enum ScheduleReactionMode
{
	/// <summary>
	/// Авто-реакции выключены
	/// </summary>
	Off = 0,

	/// <summary>
	/// Фиксированная реакция или случайная из выбранного списка
	/// </summary>
	Selected = 1,

	/// <summary>
	/// Случайная реакция из всех стандартных реакций Telegram
	/// </summary>
	Random = 2
}
