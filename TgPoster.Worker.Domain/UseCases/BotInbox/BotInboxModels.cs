using Shared.Enums;
using Shared.Utilities;
using Telegram.Bot.Types;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

public sealed record BotPollingTarget(
	Guid BotId,
	string EncryptedToken,
	long OwnerChatId,
	string Name,
	string? Username = null
);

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
	bool StripFormatting,
	Guid? ActiveRepostSettingsId = null
)
{
	public static BotInboxSettingsDto Default { get; } = new(null, false, false, false, false, false, false, null);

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

public enum BotPostListCategory
{
	Planned,
	Moderation,
	Error
}

public enum BotPostState
{
	Planned,
	InHandle,
	AwaitingApproval,
	Error,
	Sent,
	Other
}

public sealed record BotPostListItem(
	Guid Id,
	DateTimeOffset TimePosting,
	string? TextMessage,
	int PhotoCount,
	int VideoCount,
	string? SendError,
	bool IsInHandle
);

public sealed record BotPostListPage(
	IReadOnlyList<BotPostListItem> Items,
	int TotalCount,
	int Page,
	int PageSize
);

public sealed record BotPostMediaView(
	string TgFileId,
	string ContentType,
	bool IsVideo
);

public sealed record BotPostDetails(
	Guid Id,
	Guid ScheduleId,
	string ScheduleName,
	string ChannelName,
	bool ScheduleIsActive,
	string TimeZoneId,
	int TimeJitterMinutes,
	string? SignatureFooter,
	bool SignatureEnabled,
	DateTimeOffset TimePosting,
	string? TextMessage,
	BotPostState State,
	string? SendError,
	IReadOnlyList<BotPostMediaView> Media,
	string? TranslatedText = null,
	string? TranslationSeparator = null,
	MessageTranslationStatus? TranslationStatus = null
)
{
	public bool IsEditable => State is BotPostState.Planned
		or BotPostState.InHandle
		or BotPostState.AwaitingApproval
		or BotPostState.Error;
}

public sealed record BotRepostCampaignItem(
	Guid Id,
	string Name,
	string? ScheduleName,
	RepostSourceMode SourceMode,
	bool IsActive,
	int DestinationsCount,
	int ActiveDestinationsCount,
	int PromoItemsCount,
	int ActivePromoItemsCount,
	RepostPoolRepeatMode PoolRepeatMode = RepostPoolRepeatMode.CycleLeastRecent,
	int PoolRepeatCooldownDays = 7
);

public sealed record BotPromoFileSummary(
	Guid Id,
	string S3Key,
	string ContentType,
	string FileName,
	bool IsVideo,
	int Order
);

public sealed record BotPromoItemDetails(
	Guid Id,
	Guid RepostSettingsId,
	string CampaignName,
	bool IsActive,
	IReadOnlyList<string> CaptionVariants,
	int SentCount,
	DateTimeOffset Created,
	IReadOnlyList<BotPromoFileSummary> Files,
	bool IsExhausted = false
);

public sealed record BotPromoItemPage(
	IReadOnlyList<BotPromoItemDetails> Items,
	int TotalCount,
	int Page,
	int PageSize
);

public sealed record BotSavePromoFileInput(
	Guid Id,
	bool IsVideo,
	string ContentType,
	string FileName,
	string S3Key,
	int Order
);
