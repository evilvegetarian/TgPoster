using Shared.Enums;
using Shared.Utilities;
using Telegram.Bot.Types;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

public sealed record BotPollingTarget(Guid BotId, string EncryptedToken, long OwnerChatId, string Name);

public sealed record BotInboxScheduleItem(
	Guid Id,
	string Name,
	string ChannelName,
	int TimeJitterMinutes = 0,
	string TimeZoneId = TimeZoneCatalog.DefaultTimeZoneId
);

public sealed record BotScheduleDetails(
	Guid Id,
	string Name,
	string ChannelName,
	bool IsActive,
	string? SignatureFooter,
	bool SignatureEnabled,
	int TimeJitterMinutes = 0,
	string TimeZoneId = TimeZoneCatalog.DefaultTimeZoneId,
	ScheduleReactionMode ReactionMode = ScheduleReactionMode.Off,
	IReadOnlyList<string>? ReactionEmojis = null
);

public sealed record BotScheduleShuffleSlot(
	Guid Id,
	DateTimeOffset TimePosting,
	bool HasVideo,
	bool HasPhoto,
	Guid? ChannelParsingSettingId
);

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

public sealed record BotScheduleQueueStats(
	Guid ScheduleId,
	int PlannedCount,
	DateTimeOffset? NextPlannedAtUtc,
	DateTimeOffset? LastPlannedAtUtc,
	int ErrorCount,
	int AwaitingApprovalCount
)
{
	public static BotScheduleQueueStats Empty(Guid scheduleId) => new(scheduleId, 0, null, null, 0, 0);
}
