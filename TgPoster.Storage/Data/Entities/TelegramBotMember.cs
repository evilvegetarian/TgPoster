using Shared.Enums;

namespace TgPoster.Storage.Data.Entities;

/// <summary>
/// Участник Telegram-бота с индивидуальным набором прав доступа
/// </summary>
public sealed class TelegramBotMember : BaseEntity
{
	public required Guid TelegramBotId { get; set; }
	public required string DisplayName { get; set; }
	public long? ChatId { get; set; }
	public string? TelegramUsername { get; set; }
	public string? TelegramFirstName { get; set; }
	public string? InviteToken { get; set; }
	public DateTimeOffset? InviteExpiresAt { get; set; }
	public DateTimeOffset? ActivatedAt { get; set; }
	public bool IsActive { get; set; } = true;
	public BotRepostPoolAccess RepostPoolAccess { get; set; } = BotRepostPoolAccess.None;

	public TelegramBot TelegramBot { get; set; } = null!;
	public ICollection<TelegramBotMemberSchedule> Schedules { get; set; } = [];
}
