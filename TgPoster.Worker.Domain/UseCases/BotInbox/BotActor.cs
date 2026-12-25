using Shared.Enums;
using Shared.Telegram;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

/// <summary>
/// Авторизованный пользователь Telegram-бота (владелец или приглашённый участник) и его матрица прав
/// </summary>
public sealed record BotActor(
	long ChatId,
	bool IsOwner,
	Guid? MemberId,
	BotRepostPoolAccess RepostPoolAccess,
	IReadOnlyDictionary<Guid, BotSchedulePermissions> SchedulePermissions
)
{
	private static readonly IReadOnlyDictionary<Guid, BotSchedulePermissions> EmptySchedules =
		new Dictionary<Guid, BotSchedulePermissions>();

	public static BotActor Owner(long chatId) =>
		new(chatId, true, null, BotRepostPoolAccess.Manage, EmptySchedules);

	public bool HasAnyScheduleView => IsOwner || SchedulePermissions.Count > 0;

	public bool CanViewRepostPool => IsOwner || RepostPoolAccess != BotRepostPoolAccess.None;

	public bool CanContributeRepostPool =>
		IsOwner || RepostPoolAccess is BotRepostPoolAccess.Contribute or BotRepostPoolAccess.Manage;

	public bool CanManageRepostPool => IsOwner || RepostPoolAccess == BotRepostPoolAccess.Manage;

	public bool HasAnyAddPostPermission =>
		IsOwner || CanContributeRepostPool || SchedulePermissions.Values.Any(p => p.CanAddPosts);

	public bool CanViewSchedule(Guid scheduleId) =>
		IsOwner || SchedulePermissions.ContainsKey(scheduleId);

	public BotSchedulePermissions? GetSchedulePermissions(Guid scheduleId) =>
		IsOwner ? BotSchedulePermissions.Manager : SchedulePermissions.GetValueOrDefault(scheduleId);

	public bool HasSchedulePermission(Guid scheduleId, Func<BotSchedulePermissions, bool> check) =>
		IsOwner || (SchedulePermissions.TryGetValue(scheduleId, out var perms) && check(perms));
}

public enum BotChatAuthStatus
{
	Owner = 0,
	ActiveMember = 1,
	SuspendedMember = 2,
	Unauthorized = 3
}

public sealed record BotChatAuthResult(BotChatAuthStatus Status, BotActor? Actor)
{
	public static BotChatAuthResult Unauthorized { get; } = new(BotChatAuthStatus.Unauthorized, null);
	public static BotChatAuthResult Suspended { get; } = new(BotChatAuthStatus.SuspendedMember, null);
	public static BotChatAuthResult Active(BotActor actor) => new(BotChatAuthStatus.ActiveMember, actor);
}

public enum BotInviteRedeemStatus
{
	Success = 0,
	NotFound = 1,
	Expired = 2,
	Suspended = 3,
	ChatAlreadyBound = 4
}

public sealed record BotInviteRedeemResult(
	BotInviteRedeemStatus Status,
	BotActor? Actor,
	string? MemberDisplayName
)
{
	public static BotInviteRedeemResult NotFound { get; } = new(BotInviteRedeemStatus.NotFound, null, null);
	public static BotInviteRedeemResult Expired { get; } = new(BotInviteRedeemStatus.Expired, null, null);
	public static BotInviteRedeemResult Suspended { get; } = new(BotInviteRedeemStatus.Suspended, null, null);
	public static BotInviteRedeemResult ChatAlreadyBound { get; } = new(BotInviteRedeemStatus.ChatAlreadyBound, null, null);

	public static BotInviteRedeemResult Success(BotActor actor, string displayName) =>
		new(BotInviteRedeemStatus.Success, actor, displayName);
}

public sealed record BotMemberScheduleView(
	Guid MemberScheduleId,
	Guid MemberId,
	string MemberDisplayName,
	Guid ScheduleId,
	string ScheduleName,
	string ChannelName,
	BotSchedulePermissions Permissions
);

public sealed record BotMemberDetails(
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
	IReadOnlyList<BotMemberScheduleView> Schedules
);

public sealed record BotCreateMemberOutcome(bool IsSuccess, Guid? MemberId, bool DuplicateChatId)
{
	public static BotCreateMemberOutcome Success(Guid memberId) => new(true, memberId, false);
	public static BotCreateMemberOutcome Duplicate() => new(false, null, true);
}
