using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Worker.Domain.UseCases.RepostMessageConsumer;

namespace TgPoster.Storage.Storages.Repost;

internal sealed class RepostMessageConsumerStorage(PosterContext context, GuidFactory guidFactory)
	: IRepostMessageConsumerStorage
{
	private const int MaxErrorLength = 2000;

	public async Task<RepostDataDto?> GetRepostDataAsync(Guid messageId, Guid repostSettingsId, CancellationToken ct)
	{
		var todayUtc = DateTime.UtcNow.Date;
		var data = await context.Set<RepostSettings>()
			.Where(rs => rs.Id == repostSettingsId && rs.IsActive && rs.Schedule != null)
			.Select(rs => new RepostDataDto
			{
				TelegramMessageId = rs.Schedule!.Messages
					.Where(m => m.Id == messageId)
					.Select(m => m.TelegramMessageId)
					.FirstOrDefault(),
				TelegramMessageIds = rs.Schedule.Messages
					.Where(m => m.Id == messageId)
					.Select(m => m.TelegramMessageIds)
					.FirstOrDefault(),
				TelegramTextMessageId = rs.Schedule.Messages
					.Where(m => m.Id == messageId)
					.Select(m => m.TelegramTextMessageId)
					.FirstOrDefault(),
				TextMessage = rs.Schedule.Messages
					.Where(m => m.Id == messageId)
					.Select(m => m.TextMessage)
					.FirstOrDefault(),
				TranslatedText = rs.Schedule.Messages
					.Where(m => m.Id == messageId && m.TranslationStatus == MessageTranslationStatus.Ready)
					.Select(m => m.TranslatedText)
					.FirstOrDefault(),
				TranslationSeparator = rs.Schedule.Messages
					.Where(m => m.Id == messageId)
					.Select(m => m.TranslationSeparator)
					.FirstOrDefault(),
				ScheduleSignature = rs.Schedule.SignatureEnabled ? rs.Schedule.SignatureFooter : null,
				HasMediaFiles = rs.Schedule.Messages
					.Where(m => m.Id == messageId)
					.Select(m => m.MessageFiles.Any(f => f.ParentFileId == null))
					.FirstOrDefault(),
				SourceMode = rs.SourceMode,
				MaxSessionPostsPerDay = rs.MaxSessionPostsPerDay,
				TodaySessionRepostCount = context.Set<RepostLog>()
					.Count(l => l.RepostDestination.RepostSettingsId == rs.Id
					            && l.Status == RepostStatus.Success
					            && l.RepostedAt != null
					            && l.RepostedAt.Value >= todayUtc),
				TelegramSessionId = rs.TelegramSessionId,
				SourceChannelIdentifier = rs.Schedule.ChannelName,
				Destinations = rs.Destinations
					.Where(d => d.IsActive)
					.Select(d => new RepostDestinationDataDto
					{
						Id = d.Id,
						ChatIdentifier = d.ChatId,
						DelayMinSeconds = d.DelayMinSeconds,
						DelayMaxSeconds = d.DelayMaxSeconds,
						RepostEveryNth = d.RepostEveryNth,
						SkipProbability = d.SkipProbability,
						MaxRepostsPerDay = d.MaxRepostsPerDay,
						DropAuthor = d.DropAuthor,
						DropMediaCaptions = d.DropMediaCaptions,
						RemoveSignature = d.RemoveSignature,
						RemoveLinks = d.RemoveLinks,
						SourceModeOverride = d.SourceModeOverride,
						IsAccountBanned = context.TelegramSessionChatBans
							.Any(b => b.TelegramSessionId == rs.TelegramSessionId && b.ChatId == d.ChatId)
					}).ToList()
			})
			.FirstOrDefaultAsync(ct);

		return data;
	}

	public async Task CreateRepostLogsAsync(IReadOnlyCollection<RepostLogEntry> entries, CancellationToken ct)
	{
		if (entries.Count == 0)
		{
			return;
		}

		var logs = entries.Select(entry => new RepostLog
		{
			Id = guidFactory.New(),
			MessageId = entry.MessageId,
			RepostPromoItemId = entry.RepostPromoItemId,
			RepostDestinationId = entry.RepostDestinationId,
			TelegramMessageId = entry.TelegramMessageId,
			Status = entry.Status,
			Reason = entry.Reason,
			RepostedAt = entry.Status == RepostStatus.Success ? DateTime.UtcNow : null,
			Error = Truncate(entry.Error)
		});

		await context.Set<RepostLog>().AddRangeAsync(logs, ct);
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

	public async Task MarkAccountBannedAsync(Guid telegramSessionId, long chatId, string? error, CancellationToken ct)
	{
		await context.AddOrUpdateChatBanAsync(guidFactory, telegramSessionId, chatId, error, ct);

		var destinations = await context.Set<RepostDestination>()
			.Where(x => x.RepostSettings.TelegramSessionId == telegramSessionId && x.ChatId == chatId)
			.ToListAsync(ct);

		// Статус членства не трогаем: бан хранится только в реестре, «забанен» в интерфейсе вычисляется оттуда
		var now = DateTimeOffset.UtcNow;
		foreach (var destination in destinations)
		{
			destination.IsActive = false;
			destination.InfoUpdatedAt = now;
		}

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

	public async Task DisableForChatRestrictionAsync(
		Guid destinationId,
		bool? canSendMessages,
		bool? canSendMedia,
		CancellationToken ct
	)
	{
		var destination = await context.Set<RepostDestination>()
			.FirstAsync(x => x.Id == destinationId, ct);

		destination.IsActive = false;
		destination.InfoUpdatedAt = DateTimeOffset.UtcNow;

		// Направления, добавленные до связки с Discover, ищем по id чата
		var channels = context.DiscoveredChannels.IgnoreQueryFilters();
		var discovered = destination.DiscoveredChannelId is { } discoveredChannelId
			? await channels.FirstOrDefaultAsync(x => x.Id == discoveredChannelId, ct)
			: await channels.FirstOrDefaultAsync(x => x.TelegramId == destination.ChatId, ct);

		if (discovered != null)
		{
			discovered.CanSendMessages = canSendMessages ?? discovered.CanSendMessages;
			discovered.CanSendMedia = canSendMedia ?? discovered.CanSendMedia;
		}

		await context.SaveChangesAsync(ct);
	}

	public async Task<int> IncrementRepostCounterAsync(Guid destinationId, CancellationToken ct)
	{
		var destination = await context.Set<RepostDestination>()
			.FirstAsync(x => x.Id == destinationId, ct);

		destination.RepostCounter++;
		await context.SaveChangesAsync(ct);

		return destination.RepostCounter;
	}

	public Task<int> GetTodayRepostCountAsync(Guid destinationId, CancellationToken ct)
	{
		var todayUtc = DateTime.UtcNow.Date;

		return context.Set<RepostLog>()
			.Where(l => l.RepostDestinationId == destinationId
			            && l.Status == RepostStatus.Success
			            && l.RepostedAt != null
			            && l.RepostedAt.Value >= todayUtc)
			.CountAsync(ct);
	}

	public Task<int> GetTodaySessionRepostCountAsync(Guid repostSettingsId, CancellationToken ct)
	{
		var todayUtc = DateTime.UtcNow.Date;

		return context.Set<RepostLog>()
			.Where(l => l.RepostDestination.RepostSettingsId == repostSettingsId
			            && l.Status == RepostStatus.Success
			            && l.RepostedAt != null
			            && l.RepostedAt.Value >= todayUtc)
			.CountAsync(ct);
	}

	private static string? Truncate(string? error) =>
		error is { Length: > MaxErrorLength } ? error[..MaxErrorLength] : error;
}
