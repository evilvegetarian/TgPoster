using Shared.Enums;

namespace Shared.Telegram;

/// <summary>
/// Набор гранулярных прав участника бота в рамках одного расписания
/// </summary>
public sealed record BotSchedulePermissions
{
	public bool CanAddPosts { get; init; }
	public bool RequireModeration { get; init; }
	public bool CanEditPostContent { get; init; }
	public bool CanEditPostTime { get; init; }
	public bool CanDeletePosts { get; init; }
	public bool CanApprovePosts { get; init; }
	public bool CanPublishNow { get; init; }
	public bool CanManageScheduleGrid { get; init; }
	public bool CanManageChannelSettings { get; init; }

	/// <summary>
	/// Только просмотр расписания, сетки и очереди постов
	/// </summary>
	public static BotSchedulePermissions Viewer { get; } = new();

	/// <summary>
	/// Автор с отправкой постов только на модерацию
	/// </summary>
	public static BotSchedulePermissions Contributor { get; } = new()
	{
		CanAddPosts = true,
		RequireModeration = true
	};

	/// <summary>
	/// Автор с добавлением постов напрямую в очередь
	/// </summary>
	public static BotSchedulePermissions Author { get; } = new()
	{
		CanAddPosts = true
	};

	/// <summary>
	/// Редактор постов, времени постов и модерации без изменения сетки и настроек канала
	/// </summary>
	public static BotSchedulePermissions Editor { get; } = new()
	{
		CanAddPosts = true,
		CanEditPostContent = true,
		CanEditPostTime = true,
		CanDeletePosts = true,
		CanApprovePosts = true
	};

	/// <summary>
	/// Полный доступ к расписанию и настройкам канала
	/// </summary>
	public static BotSchedulePermissions Manager { get; } = new()
	{
		CanAddPosts = true,
		CanEditPostContent = true,
		CanEditPostTime = true,
		CanDeletePosts = true,
		CanApprovePosts = true,
		CanPublishNow = true,
		CanManageScheduleGrid = true,
		CanManageChannelSettings = true
	};

	/// <summary>
	/// Полный доступ к расписанию (алиас Manager)
	/// </summary>
	public static BotSchedulePermissions FullAccess => Manager;

	/// <summary>
	/// Приводит флаги к согласованному виду (RequireModeration имеет смысл только при CanAddPosts)
	/// </summary>
	public BotSchedulePermissions Normalize() =>
		CanAddPosts ? this : this with { RequireModeration = false };

	/// <summary>
	/// Возвращает набор флагов для заданного пресета роли
	/// </summary>
	public static BotSchedulePermissions FromPreset(BotScheduleRolePreset preset) => preset switch
	{
		BotScheduleRolePreset.Viewer => Viewer,
		BotScheduleRolePreset.Contributor => Contributor,
		BotScheduleRolePreset.Author => Author,
		BotScheduleRolePreset.Editor => Editor,
		BotScheduleRolePreset.Manager => Manager,
		_ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Пресет не поддерживает автоматическое заполнение")
	};

	/// <summary>
	/// Определяет, какому пресету соответствует текущий набор флагов
	/// </summary>
	public BotScheduleRolePreset DetectPreset()
	{
		var normalized = Normalize();
		if (normalized == Viewer) return BotScheduleRolePreset.Viewer;
		if (normalized == Contributor) return BotScheduleRolePreset.Contributor;
		if (normalized == Author) return BotScheduleRolePreset.Author;
		if (normalized == Editor) return BotScheduleRolePreset.Editor;
		if (normalized == Manager) return BotScheduleRolePreset.Manager;
		return BotScheduleRolePreset.Custom;
	}
}
