using Telegram.Bot.Types;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

public sealed record BotPollingTarget(Guid BotId, string EncryptedToken, long OwnerChatId, string Name);

public sealed record BotInboxScheduleItem(Guid Id, string Name, string ChannelName);

public sealed record BotInboxSettingsDto(
	Guid? ActiveScheduleId,
	bool RemoveText,
	bool RemoveLinks,
	bool RemoveMentions,
	bool RemoveHashtags,
	bool RemoveMedia,
	bool StripFormatting
)
{
	public static BotInboxSettingsDto Default { get; } = new(null, false, false, false, false, false, false);

	public bool HasAnyFilter =>
		RemoveText
		|| RemoveLinks
		|| RemoveMentions
		|| RemoveHashtags
		|| RemoveMedia
		|| StripFormatting;
}

public sealed record BotInboxMediaItem(
	string TgFileId,
	string MimeType,
	bool IsVideo,
	TimeSpan? Duration,
	string? ThumbnailTgFileId
);

public sealed record PendingBotPost(
	string Id,
	Guid BotId,
	long ChatId,
	int ReplyToMessageId,
	string? RawText,
	IReadOnlyList<MessageEntity>? Entities,
	IReadOnlyList<BotInboxMediaItem> Media,
	DateTimeOffset CreatedAtUtc
);
