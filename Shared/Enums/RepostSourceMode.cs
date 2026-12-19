namespace Shared.Enums;

/// <summary>
/// Режим источника контента для кампании репоста или отдельного чата
/// </summary>
public enum RepostSourceMode
{
	/// <summary>
	/// Только посты из привязанного расписания
	/// </summary>
	ScheduleOnly = 0,

	/// <summary>
	/// Только отдельные креативы из пула медиа кампании
	/// </summary>
	MediaPoolOnly = 1,

	/// <summary>
	/// И посты из расписания, и креативы из пула медиа
	/// </summary>
	Mixed = 2
}
