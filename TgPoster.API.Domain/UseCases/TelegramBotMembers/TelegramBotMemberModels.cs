using Shared.Enums;
using Shared.Telegram;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers;

public sealed record TelegramBotMemberScheduleInput(
	Guid ScheduleId,
	bool CanAddPosts,
	bool RequireModeration,
	bool CanEditPostContent,
	bool CanEditPostTime,
	bool CanDeletePosts,
	bool CanApprovePosts,
	bool CanPublishNow,
	bool CanManageScheduleGrid,
	bool CanManageChannelSettings
)
{
	public BotSchedulePermissions ToPermissions() => new BotSchedulePermissions
	{
		CanAddPosts = CanAddPosts,
		RequireModeration = RequireModeration,
		CanEditPostContent = CanEditPostContent,
		CanEditPostTime = CanEditPostTime,
		CanDeletePosts = CanDeletePosts,
		CanApprovePosts = CanApprovePosts,
		CanPublishNow = CanPublishNow,
		CanManageScheduleGrid = CanManageScheduleGrid,
		CanManageChannelSettings = CanManageChannelSettings
	}.Normalize();
}

public sealed record TelegramBotMemberScheduleResponse
{
	public required Guid ScheduleId { get; init; }
	public required string ScheduleName { get; init; }
	public required string ChannelName { get; init; }
	public required BotScheduleRolePreset Preset { get; init; }
	public required bool CanAddPosts { get; init; }
	public required bool RequireModeration { get; init; }
	public required bool CanEditPostContent { get; init; }
	public required bool CanEditPostTime { get; init; }
	public required bool CanDeletePosts { get; init; }
	public required bool CanApprovePosts { get; init; }
	public required bool CanPublishNow { get; init; }
	public required bool CanManageScheduleGrid { get; init; }
	public required bool CanManageChannelSettings { get; init; }
}

public sealed record TelegramBotMemberResponse
{
	public required Guid Id { get; init; }
	public required string DisplayName { get; init; }
	public required BotMemberStatus Status { get; init; }
	public required bool IsActive { get; init; }
	public long? ChatId { get; init; }
	public string? TelegramUsername { get; init; }
	public string? TelegramFirstName { get; init; }
	public string? InviteUrl { get; init; }
	public DateTimeOffset? InviteExpiresAt { get; init; }
	public DateTimeOffset? ActivatedAt { get; init; }
	public required BotRepostPoolAccess RepostPoolAccess { get; init; }
	public required List<TelegramBotMemberScheduleResponse> Schedules { get; init; }
}

public sealed record TelegramBotMemberListResponse
{
	public required List<TelegramBotMemberResponse> Items { get; init; }
}

public sealed record TelegramBotOwnerInfo(Guid BotId, long OwnerChatId, string? Username);

public sealed record TelegramBotMemberScheduleData(
	Guid ScheduleId,
	string ScheduleName,
	string ChannelName,
	BotSchedulePermissions Permissions
);

public sealed record TelegramBotMemberData(
	Guid Id,
	string DisplayName,
	bool IsActive,
	long? ChatId,
	string? TelegramUsername,
	string? TelegramFirstName,
	string? InviteToken,
	DateTimeOffset? InviteExpiresAt,
	DateTimeOffset? ActivatedAt,
	BotRepostPoolAccess RepostPoolAccess,
	List<TelegramBotMemberScheduleData> Schedules
);

public sealed record CreateTelegramBotMemberData(
	Guid TelegramBotId,
	string DisplayName,
	long? ChatId,
	string? InviteToken,
	DateTimeOffset? InviteExpiresAt,
	BotRepostPoolAccess RepostPoolAccess,
	IReadOnlyList<(Guid ScheduleId, BotSchedulePermissions Permissions)> Schedules
);

public sealed record UpdateTelegramBotMemberData(
	Guid MemberId,
	string DisplayName,
	bool IsActive,
	BotRepostPoolAccess RepostPoolAccess,
	IReadOnlyList<(Guid ScheduleId, BotSchedulePermissions Permissions)> Schedules
);

internal static class TelegramBotMemberMapper
{
	public static TelegramBotMemberResponse ToResponse(
		TelegramBotMemberData data,
		string? botUsername,
		DateTimeOffset now
	)
	{
		var status = ResolveStatus(data, now);
		var inviteUrl = status == BotMemberStatus.PendingInvite
			? BotInviteLinkHelper.BuildInviteUrl(botUsername, data.InviteToken)
			: null;

		return new TelegramBotMemberResponse
		{
			Id = data.Id,
			DisplayName = data.DisplayName,
			Status = status,
			IsActive = data.IsActive,
			ChatId = data.ChatId,
			TelegramUsername = data.TelegramUsername,
			TelegramFirstName = data.TelegramFirstName,
			InviteUrl = inviteUrl,
			InviteExpiresAt = data.ChatId is null ? data.InviteExpiresAt : null,
			ActivatedAt = data.ActivatedAt,
			RepostPoolAccess = data.RepostPoolAccess,
			Schedules = data.Schedules
				.OrderBy(s => s.ScheduleName, StringComparer.OrdinalIgnoreCase)
				.Select(s =>
				{
					var perms = s.Permissions.Normalize();
					return new TelegramBotMemberScheduleResponse
					{
						ScheduleId = s.ScheduleId,
						ScheduleName = s.ScheduleName,
						ChannelName = s.ChannelName,
						Preset = perms.DetectPreset(),
						CanAddPosts = perms.CanAddPosts,
						RequireModeration = perms.RequireModeration,
						CanEditPostContent = perms.CanEditPostContent,
						CanEditPostTime = perms.CanEditPostTime,
						CanDeletePosts = perms.CanDeletePosts,
						CanApprovePosts = perms.CanApprovePosts,
						CanPublishNow = perms.CanPublishNow,
						CanManageScheduleGrid = perms.CanManageScheduleGrid,
						CanManageChannelSettings = perms.CanManageChannelSettings
					};
				})
				.ToList()
		};
	}

	private static BotMemberStatus ResolveStatus(TelegramBotMemberData data, DateTimeOffset now)
	{
		if (!data.IsActive)
		{
			return BotMemberStatus.Suspended;
		}

		if (data.ChatId.HasValue)
		{
			return BotMemberStatus.Active;
		}

		if (!string.IsNullOrWhiteSpace(data.InviteToken)
		    && (!data.InviteExpiresAt.HasValue || data.InviteExpiresAt.Value > now))
		{
			return BotMemberStatus.PendingInvite;
		}

		return BotMemberStatus.InviteExpired;
	}
}
