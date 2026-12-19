using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Storage.Data.Enum;
using TgPoster.Worker.Domain.UseCases.RepostPool;

namespace TgPoster.Storage.Storages.Repost;

internal sealed class RepostPoolStorage(PosterContext context, GuidFactory guidFactory) : IRepostPoolStorage
{
	private const int MaxErrorLength = 2000;

	public async Task<List<RepostPoolCampaignDto>> GetDueCampaignsAsync(DateTimeOffset now, CancellationToken ct)
	{
		var todayUtc = now.UtcDateTime.Date;

		var campaigns = await context.Set<RepostSettings>()
			.AsNoTracking()
			.Where(rs => rs.IsActive
			             && (rs.NextPoolSendAt == null || rs.NextPoolSendAt <= now)
			             && rs.PromoItems.Any(p => p.IsActive)
			             && rs.Destinations.Any(d => d.IsActive
			                                         && (d.SourceModeOverride ?? rs.SourceMode) != RepostSourceMode.ScheduleOnly))
			.Select(rs => new RepostPoolCampaignDto
			{
				RepostSettingsId = rs.Id,
				TelegramSessionId = rs.TelegramSessionId,
				PoolIntervalMinMinutes = rs.PoolIntervalMinMinutes,
				PoolIntervalMaxMinutes = rs.PoolIntervalMaxMinutes,
				ActiveHoursStart = rs.ActiveHoursStart,
				ActiveHoursEnd = rs.ActiveHoursEnd,
				TimeZoneId = rs.TimeZoneId,
				MaxSessionPostsPerDay = rs.MaxSessionPostsPerDay,
				PoolRepeatMode = rs.PoolRepeatMode,
				PoolRepeatCooldownDays = rs.PoolRepeatCooldownDays,
				SessionPostsToday = context.Set<RepostLog>()
					.Count(l => l.RepostDestination.RepostSettingsId == rs.Id
					            && l.Status == RepostStatus.Success
					            && l.RepostedAt != null
					            && l.RepostedAt.Value >= todayUtc),
				Destinations = rs.Destinations
					.Where(d => d.IsActive
					            && (d.SourceModeOverride ?? rs.SourceMode) != RepostSourceMode.ScheduleOnly)
					.Select(d => new RepostPoolDestinationDto
					{
						Id = d.Id,
						ChatId = d.ChatId,
						SkipProbability = d.SkipProbability,
						MaxRepostsPerDay = d.MaxRepostsPerDay,
						RepostsToday = d.RepostLogs.Count(l => l.Status == RepostStatus.Success
						                                       && l.RepostedAt != null
						                                       && l.RepostedAt.Value >= todayUtc),
						DropMediaCaptions = d.DropMediaCaptions,
						RemoveLinks = d.RemoveLinks,
						IsAccountBanned = context.TelegramSessionChatBans
							.Any(b => b.TelegramSessionId == rs.TelegramSessionId && b.ChatId == d.ChatId),
						CanSendMedia = d.DiscoveredChannel != null
							? d.DiscoveredChannel.CanSendMedia
							: context.DiscoveredChannels
								.Where(c => c.TelegramId == d.ChatId)
								.Select(c => c.CanSendMedia)
								.FirstOrDefault(),
						LastRepostAt = d.RepostLogs
							.Where(l => l.Status == RepostStatus.Success)
							.Max(l => l.RepostedAt)
					})
					.ToList(),
				PromoItems = rs.PromoItems
					.Where(p => p.IsActive)
					.OrderBy(p => p.Created)
					.Select(p => new RepostPoolPromoItemDto
					{
						Id = p.Id,
						CaptionVariants = p.CaptionVariants,
						HasSentSinceReset = p.RepostLogs.Any(l =>
							l.Status == RepostStatus.Success
							&& l.RepostedAt != null
							&& (p.HistoryResetAt == null || l.RepostedAt >= p.HistoryResetAt)),
						Files = p.Files
							.OrderBy(f => f.Order)
							.Select(f => new RepostPoolPromoFileDto
							{
								Id = f.Id,
								ContentType = f.ContentType,
								FileName = f.FileName,
								S3Key = f.S3Key,
								IsVideo = f.FileType == FileTypes.Video,
								Order = f.Order,
								CachedSavedMessageId = f.MediaCaches
									.Where(c => c.TelegramSessionId == rs.TelegramSessionId)
									.Select(c => (int?)c.SavedMessageId)
									.FirstOrDefault()
							})
							.ToList()
					})
					.ToList()
			})
			.ToListAsync(ct);

		if (campaigns.Count == 0)
		{
			return campaigns;
		}

		var settingsIds = campaigns.Select(c => c.RepostSettingsId).ToList();
		var pairLogs = await context.Set<RepostLog>()
			.AsNoTracking()
			.Where(l => l.Status == RepostStatus.Success
			            && l.RepostPromoItemId != null
			            && l.RepostedAt != null
			            && settingsIds.Contains(l.RepostDestination.RepostSettingsId)
			            && (l.RepostPromoItem!.HistoryResetAt == null || l.RepostedAt >= l.RepostPromoItem.HistoryResetAt))
			.GroupBy(l => new
			{
				l.RepostDestination.RepostSettingsId,
				l.RepostDestinationId,
				PromoItemId = l.RepostPromoItemId!.Value
			})
			.Select(g => new
			{
				g.Key.RepostSettingsId,
				g.Key.RepostDestinationId,
				g.Key.PromoItemId,
				LastSentAt = g.Max(x => x.RepostedAt!.Value)
			})
			.ToListAsync(ct);

		var bySettings = pairLogs
			.GroupBy(x => x.RepostSettingsId)
			.ToDictionary(
				g => g.Key,
				g => g.ToDictionary(x => (x.RepostDestinationId, x.PromoItemId), x => x.LastSentAt));

		foreach (var campaign in campaigns)
		{
			if (bySettings.TryGetValue(campaign.RepostSettingsId, out var map))
			{
				foreach (var (key, value) in map)
				{
					campaign.LastSentByPair[key] = value;
				}
			}
		}

		return campaigns;
	}

	public async Task UpsertMediaCacheAsync(Guid promoFileId, Guid telegramSessionId, int savedMessageId, CancellationToken ct)
	{
		var existing = await context.RepostPromoMediaCaches
			.FirstOrDefaultAsync(x => x.RepostPromoFileId == promoFileId && x.TelegramSessionId == telegramSessionId, ct);

		if (existing is not null)
		{
			existing.SavedMessageId = savedMessageId;
		}
		else
		{
			await context.RepostPromoMediaCaches.AddAsync(new RepostPromoMediaCache
			{
				Id = guidFactory.New(),
				RepostPromoFileId = promoFileId,
				TelegramSessionId = telegramSessionId,
				SavedMessageId = savedMessageId
			}, ct);
		}

		await context.SaveChangesAsync(ct);
	}

	public async Task RemoveMediaCacheAsync(
		IReadOnlyCollection<Guid> promoFileIds,
		Guid telegramSessionId,
		CancellationToken ct
	)
	{
		if (promoFileIds.Count == 0)
		{
			return;
		}

		var caches = await context.RepostPromoMediaCaches
			.Where(x => x.TelegramSessionId == telegramSessionId && promoFileIds.Contains(x.RepostPromoFileId))
			.ToListAsync(ct);

		if (caches.Count == 0)
		{
			return;
		}

		context.RepostPromoMediaCaches.RemoveRange(caches);
		await context.SaveChangesAsync(ct);
	}

	public async Task CreateLogAsync(
		Guid promoItemId,
		Guid destinationId,
		RepostStatus status,
		RepostLogReason reason,
		int? telegramMessageId,
		string? error,
		CancellationToken ct
	)
	{
		await context.Set<RepostLog>().AddAsync(new RepostLog
		{
			Id = guidFactory.New(),
			MessageId = null,
			RepostPromoItemId = promoItemId,
			RepostDestinationId = destinationId,
			Status = status,
			Reason = reason,
			TelegramMessageId = telegramMessageId,
			RepostedAt = status == RepostStatus.Success ? DateTime.UtcNow : null,
			Error = Truncate(error)
		}, ct);

		await context.SaveChangesAsync(ct);
	}

	public async Task UpdateNextPoolSendAtAsync(Guid repostSettingsId, DateTimeOffset nextSendAt, CancellationToken ct)
	{
		var settings = await context.Set<RepostSettings>()
			.FirstAsync(x => x.Id == repostSettingsId, ct);

		settings.NextPoolSendAt = nextSendAt;
		await context.SaveChangesAsync(ct);
	}

	public async Task UpdateDestinationStatusAsync(
		Guid destinationId,
		ChatStatus chatStatus,
		bool isActive,
		CancellationToken ct
	)
	{
		var destination = await context.Set<RepostDestination>()
			.FirstAsync(x => x.Id == destinationId, ct);

		destination.ChatStatus = chatStatus;
		destination.IsActive = isActive;
		destination.InfoUpdatedAt = DateTimeOffset.UtcNow;
		await context.SaveChangesAsync(ct);
	}

	public async Task DeactivateDestinationAsync(Guid destinationId, CancellationToken ct)
	{
		var destination = await context.Set<RepostDestination>()
			.FirstAsync(x => x.Id == destinationId, ct);

		destination.IsActive = false;
		destination.InfoUpdatedAt = DateTimeOffset.UtcNow;
		await context.SaveChangesAsync(ct);
	}

	public async Task MarkAccountBannedAsync(Guid telegramSessionId, long chatId, string? error, CancellationToken ct)
	{
		await context.AddOrUpdateChatBanAsync(guidFactory, telegramSessionId, chatId, error, ct);

		var destinations = await context.Set<RepostDestination>()
			.Where(x => x.RepostSettings.TelegramSessionId == telegramSessionId && x.ChatId == chatId)
			.ToListAsync(ct);

		var now = DateTimeOffset.UtcNow;
		foreach (var destination in destinations)
		{
			destination.IsActive = false;
			destination.InfoUpdatedAt = now;
		}

		await context.SaveChangesAsync(ct);
	}

	public async Task RecordChatRestrictionAsync(
		Guid destinationId,
		bool? canSendMessages,
		bool? canSendMedia,
		bool deactivateDestination,
		CancellationToken ct
	)
	{
		var destination = await context.Set<RepostDestination>()
			.FirstAsync(x => x.Id == destinationId, ct);

		if (deactivateDestination)
		{
			destination.IsActive = false;
		}

		destination.InfoUpdatedAt = DateTimeOffset.UtcNow;

		var channels = context.DiscoveredChannels.IgnoreQueryFilters();
		var discovered = destination.DiscoveredChannelId is { } discoveredChannelId
			? await channels.FirstOrDefaultAsync(x => x.Id == discoveredChannelId, ct)
			: await channels.FirstOrDefaultAsync(x => x.TelegramId == destination.ChatId, ct);

		if (discovered is not null)
		{
			discovered.CanSendMessages = canSendMessages ?? discovered.CanSendMessages;
			discovered.CanSendMedia = canSendMedia ?? discovered.CanSendMedia;
		}

		await context.SaveChangesAsync(ct);
	}

	public async Task MarkPromoItemExhaustedAsync(Guid promoItemId, CancellationToken ct)
	{
		var item = await context.RepostPromoItems
			.FirstOrDefaultAsync(x => x.Id == promoItemId, ct);

		if (item is null)
		{
			return;
		}

		item.IsActive = false;
		item.IsExhausted = true;
		await context.SaveChangesAsync(ct);
	}

	private static string? Truncate(string? error) =>
		error is { Length: > MaxErrorLength } ? error[..MaxErrorLength] : error;
}
