namespace TgPoster.Storage.Data.Entities;

/// <summary>
/// Права участника Telegram-бота на конкретное расписание
/// </summary>
public sealed class TelegramBotMemberSchedule : BaseEntity
{
	public required Guid TelegramBotMemberId { get; set; }
	public required Guid ScheduleId { get; set; }
	public bool CanAddPosts { get; set; }
	public bool RequireModeration { get; set; }
	public bool CanEditPostContent { get; set; }
	public bool CanEditPostTime { get; set; }
	public bool CanDeletePosts { get; set; }
	public bool CanApprovePosts { get; set; }
	public bool CanPublishNow { get; set; }
	public bool CanManageScheduleGrid { get; set; }
	public bool CanManageChannelSettings { get; set; }

	public TelegramBotMember TelegramBotMember { get; set; } = null!;
	public Schedule Schedule { get; set; } = null!;
}
