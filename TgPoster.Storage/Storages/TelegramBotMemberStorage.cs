using Microsoft.EntityFrameworkCore;
using Shared.Telegram;
using TgPoster.API.Domain.UseCases.TelegramBotMembers;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Storages;

internal sealed class TelegramBotMemberStorage(PosterContext context, GuidFactory guidFactory)
	: ITelegramBotMemberStorage
{
	public Task<TelegramBotOwnerInfo?> GetBotOwnerInfoAsync(Guid botId, Guid userId, CancellationToken ct)
	{
		return context.TelegramBots
			.AsNoTracking()
			.Where(x => x.Id == botId && x.OwnerId == userId)
			.Select(x => new TelegramBotOwnerInfo(x.Id, x.ChatId, x.Username))
			.FirstOrDefaultAsync(ct);
	}

	public async Task UpdateBotUsernameAsync(Guid botId, string username, CancellationToken ct)
	{
		var bot = await context.TelegramBots.FirstAsync(x => x.Id == botId, ct);
		bot.Username = username.TrimStart('@');
		await context.SaveChangesAsync(ct);
	}

	public Task<List<TelegramBotMemberData>> GetMembersAsync(Guid botId, CancellationToken ct)
	{
		return context.TelegramBotMembers
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId)
			.OrderBy(x => x.Created)
			.ThenBy(x => x.DisplayName)
			.Select(x => new TelegramBotMemberData(
				x.Id,
				x.DisplayName,
				x.IsActive,
				x.ChatId,
				x.TelegramUsername,
				x.TelegramFirstName,
				x.InviteToken,
				x.InviteExpiresAt,
				x.ActivatedAt,
				x.RepostPoolAccess,
				x.Schedules
					.Where(s => s.Schedule.Deleted == null)
					.Select(s => new TelegramBotMemberScheduleData(
						s.ScheduleId,
						s.Schedule.Name,
						s.Schedule.ChannelName,
						new BotSchedulePermissions
						{
							CanAddPosts = s.CanAddPosts,
							RequireModeration = s.RequireModeration,
							CanEditPostContent = s.CanEditPostContent,
							CanEditPostTime = s.CanEditPostTime,
							CanDeletePosts = s.CanDeletePosts,
							CanApprovePosts = s.CanApprovePosts,
							CanPublishNow = s.CanPublishNow,
							CanManageScheduleGrid = s.CanManageScheduleGrid,
							CanManageChannelSettings = s.CanManageChannelSettings
						}))
					.ToList()))
			.ToListAsync(ct);
	}

	public Task<TelegramBotMemberData?> GetMemberAsync(Guid botId, Guid memberId, CancellationToken ct)
	{
		return context.TelegramBotMembers
			.AsNoTracking()
			.Where(x => x.Id == memberId && x.TelegramBotId == botId)
			.Select(x => new TelegramBotMemberData(
				x.Id,
				x.DisplayName,
				x.IsActive,
				x.ChatId,
				x.TelegramUsername,
				x.TelegramFirstName,
				x.InviteToken,
				x.InviteExpiresAt,
				x.ActivatedAt,
				x.RepostPoolAccess,
				x.Schedules
					.Where(s => s.Schedule.Deleted == null)
					.Select(s => new TelegramBotMemberScheduleData(
						s.ScheduleId,
						s.Schedule.Name,
						s.Schedule.ChannelName,
						new BotSchedulePermissions
						{
							CanAddPosts = s.CanAddPosts,
							RequireModeration = s.RequireModeration,
							CanEditPostContent = s.CanEditPostContent,
							CanEditPostTime = s.CanEditPostTime,
							CanDeletePosts = s.CanDeletePosts,
							CanApprovePosts = s.CanApprovePosts,
							CanPublishNow = s.CanPublishNow,
							CanManageScheduleGrid = s.CanManageScheduleGrid,
							CanManageChannelSettings = s.CanManageChannelSettings
						}))
					.ToList()))
			.FirstOrDefaultAsync(ct);
	}

	public Task<bool> MemberChatExistsAsync(Guid botId, long chatId, CancellationToken ct)
	{
		return context.TelegramBotMembers
			.AsNoTracking()
			.AnyAsync(x => x.TelegramBotId == botId && x.ChatId == chatId, ct);
	}

	public async Task<bool> AllSchedulesBelongToBotAsync(
		Guid botId,
		Guid userId,
		IReadOnlyCollection<Guid> scheduleIds,
		CancellationToken ct
	)
	{
		if (scheduleIds.Count == 0)
		{
			return true;
		}

		var count = await context.Schedules
			.AsNoTracking()
			.CountAsync(x => x.TelegramBotId == botId && x.UserId == userId && scheduleIds.Contains(x.Id), ct);

		return count == scheduleIds.Count;
	}

	public async Task<Guid> CreateMemberAsync(CreateTelegramBotMemberData data, CancellationToken ct)
	{
		var memberId = guidFactory.New();
		var member = new TelegramBotMember
		{
			Id = memberId,
			TelegramBotId = data.TelegramBotId,
			DisplayName = data.DisplayName,
			ChatId = data.ChatId,
			InviteToken = data.InviteToken,
			InviteExpiresAt = data.InviteExpiresAt,
			IsActive = true,
			RepostPoolAccess = data.RepostPoolAccess,
			Schedules = data.Schedules
				.Select(s => CreateScheduleEntity(memberId, s.ScheduleId, s.Permissions))
				.ToList()
		};

		await context.TelegramBotMembers.AddAsync(member, ct);
		await context.SaveChangesAsync(ct);
		return memberId;
	}

	public async Task UpdateMemberAsync(UpdateTelegramBotMemberData data, CancellationToken ct)
	{
		var member = await context.TelegramBotMembers
			.Include(x => x.Schedules)
			.FirstAsync(x => x.Id == data.MemberId, ct);

		member.DisplayName = data.DisplayName;
		member.IsActive = data.IsActive;
		member.RepostPoolAccess = data.RepostPoolAccess;

		var incomingBySchedule = data.Schedules.ToDictionary(s => s.ScheduleId, s => s.Permissions);
		var existingBySchedule = member.Schedules.ToDictionary(s => s.ScheduleId);

		foreach (var existing in member.Schedules.ToList())
		{
			if (!incomingBySchedule.ContainsKey(existing.ScheduleId))
			{
				context.TelegramBotMemberSchedules.Remove(existing);
			}
		}

		foreach (var (scheduleId, perms) in incomingBySchedule)
		{
			if (existingBySchedule.TryGetValue(scheduleId, out var current))
			{
				ApplyPermissions(current, perms);
			}
			else
			{
				await context.TelegramBotMemberSchedules.AddAsync(
					CreateScheduleEntity(member.Id, scheduleId, perms),
					ct);
			}
		}

		await context.SaveChangesAsync(ct);
	}

	public async Task RegenerateInviteAsync(
		Guid memberId,
		string inviteToken,
		DateTimeOffset inviteExpiresAt,
		bool resetTelegramBinding,
		CancellationToken ct
	)
	{
		var member = await context.TelegramBotMembers.FirstAsync(x => x.Id == memberId, ct);
		if (resetTelegramBinding)
		{
			member.ChatId = null;
			member.TelegramUsername = null;
			member.TelegramFirstName = null;
			member.ActivatedAt = null;
		}

		member.InviteToken = inviteToken;
		member.InviteExpiresAt = inviteExpiresAt;
		await context.SaveChangesAsync(ct);
	}

	public async Task DeleteMemberAsync(Guid memberId, CancellationToken ct)
	{
		var member = await context.TelegramBotMembers
			.Include(x => x.Schedules)
			.FirstAsync(x => x.Id == memberId, ct);

		if (member.Schedules.Count > 0)
		{
			context.TelegramBotMemberSchedules.RemoveRange(member.Schedules);
		}

		context.TelegramBotMembers.Remove(member);
		await context.SaveChangesAsync(ct);
	}

	private TelegramBotMemberSchedule CreateScheduleEntity(
		Guid memberId,
		Guid scheduleId,
		BotSchedulePermissions permissions
	)
	{
		var entity = new TelegramBotMemberSchedule
		{
			Id = guidFactory.New(),
			TelegramBotMemberId = memberId,
			ScheduleId = scheduleId
		};
		ApplyPermissions(entity, permissions);
		return entity;
	}

	private static void ApplyPermissions(TelegramBotMemberSchedule entity, BotSchedulePermissions permissions)
	{
		var normalized = permissions.Normalize();
		entity.CanAddPosts = normalized.CanAddPosts;
		entity.RequireModeration = normalized.RequireModeration;
		entity.CanEditPostContent = normalized.CanEditPostContent;
		entity.CanEditPostTime = normalized.CanEditPostTime;
		entity.CanDeletePosts = normalized.CanDeletePosts;
		entity.CanApprovePosts = normalized.CanApprovePosts;
		entity.CanPublishNow = normalized.CanPublishNow;
		entity.CanManageScheduleGrid = normalized.CanManageScheduleGrid;
		entity.CanManageChannelSettings = normalized.CanManageChannelSettings;
	}
}
