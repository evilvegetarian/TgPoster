using Amazon.S3;
using Hangfire;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shared.Enums;
using Shared.Utilities;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;
using TgPoster.Worker.Domain.ConfigModels;

namespace TgPoster.Worker.Domain.UseCases.RepostPool;

/// <summary>
/// Ежеминутный воркер плавной раздачи креативов из пула медиа по чатам
/// </summary>
internal sealed class RepostPoolWorker(
	IRepostPoolStorage storage,
	ITelegramMessageService tgMessages,
	IAmazonS3 s3,
	S3Options s3Options,
	TimeProvider timeProvider,
	ILogger<RepostPoolWorker> logger,
	IHostApplicationLifetime lifetime
)
{
	private const string SavedMediaMissingError = "SAVED_MEDIA_MISSING";
	private static readonly TimeSpan DailyLimitBackoff = TimeSpan.FromMinutes(30);

	[AutomaticRetry(Attempts = 0)]
	[DisableConcurrentExecution(300)]
	public async Task ProcessAsync()
	{
		var ct = lifetime.ApplicationStopping;
		var now = timeProvider.GetUtcNow();
		var campaigns = await storage.GetDueCampaignsAsync(now, ct);

		foreach (var campaign in campaigns)
		{
			try
			{
				await ProcessCampaignAsync(campaign, now, ct);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex)
			{
				logger.LogError(ex, "Ошибка обработки пула медиа кампании {RepostSettingsId}", campaign.RepostSettingsId);
			}
		}
	}

	internal async Task ProcessCampaignAsync(RepostPoolCampaignDto campaign, DateTimeOffset now, CancellationToken ct)
	{
		if (!IsWithinActiveHours(now, campaign.ActiveHoursStart, campaign.ActiveHoursEnd, campaign.TimeZoneId))
		{
			return;
		}

		if (campaign.MaxSessionPostsPerDay.HasValue
		    && campaign.SessionPostsToday >= campaign.MaxSessionPostsPerDay.Value)
		{
			logger.LogDebug("Кампания {RepostSettingsId}: достигнут дневной лимит {Limit}",
				campaign.RepostSettingsId, campaign.MaxSessionPostsPerDay);
			await storage.UpdateNextPoolSendAtAsync(campaign.RepostSettingsId, now.Add(DailyLimitBackoff), ct);
			return;
		}

		if (campaign.PromoItems.Count == 0 || campaign.Destinations.Count == 0)
		{
			return;
		}

		var activeItems = campaign.PromoItems;
		if (campaign.PoolRepeatMode == RepostPoolRepeatMode.OnceGlobal)
		{
			foreach (var spent in activeItems.Where(p => p.HasSentSinceReset))
			{
				await storage.MarkPromoItemExhaustedAsync(spent.Id, ct);
			}

			activeItems = activeItems.Where(p => !p.HasSentSinceReset).ToList();
			if (activeItems.Count == 0)
			{
				return;
			}
		}

		var emptyExcluded = new HashSet<Guid>();
		var hasEligiblePair = campaign.Destinations.Any(d =>
		{
			if (d.IsAccountBanned || (d.MaxRepostsPerDay.HasValue && d.RepostsToday >= d.MaxRepostsPerDay.Value))
			{
				return false;
			}

			var candidatesForDest = d.CanSendMedia == false
				? activeItems.Where(p => p.Files.Count == 0).ToList()
				: activeItems;

			return PickPromoItem(
				campaign.PoolRepeatMode,
				campaign.PoolRepeatCooldownDays,
				now.UtcDateTime,
				campaign.LastSentByPair,
				d.Id,
				candidatesForDest,
				emptyExcluded) is not null;
		});

		if (!hasEligiblePair)
		{
			return;
		}

		var membershipResult = await tgMessages.GetChatMembershipAsync(campaign.TelegramSessionId, ct, true);
		if (!membershipResult.IsSuccess)
		{
			logger.LogWarning("Кампания {RepostSettingsId}: не удалось получить чаты сессии ({Status} {Error})",
				campaign.RepostSettingsId, membershipResult.Status, membershipResult.ErrorMessage);
			await ScheduleNextSendAsync(campaign, now, ct);
			return;
		}

		var membership = membershipResult.Value!;
		var hasTextOnlyPromo = activeItems.Any(p => p.Files.Count == 0 && p.CaptionVariants.Length > 0);
		var orderedDestinations = campaign.Destinations
			.OrderBy(d => d.LastRepostAt.HasValue)
			.ThenBy(d => d.LastRepostAt)
			.ToList();

		foreach (var dest in orderedDestinations)
		{
			if (dest.IsAccountBanned)
			{
				await storage.DeactivateDestinationAsync(dest.Id, ct);
				continue;
			}

			if (membership.ForbiddenChatIds.Contains(dest.ChatId))
			{
				await storage.MarkAccountBannedAsync(campaign.TelegramSessionId, dest.ChatId, "CHANNEL_FORBIDDEN", ct);
				continue;
			}

			if (!membership.Chats.TryGetValue(dest.ChatId, out var chatInfo))
			{
				await storage.UpdateDestinationStatusAsync(dest.Id, ChatStatus.Left, false, ct);
				continue;
			}

			if (chatInfo.IsAccountRestricted)
			{
				await storage.MarkAccountBannedAsync(campaign.TelegramSessionId, dest.ChatId,
					"Аккаунт ограничен в чате администратором", ct);
				continue;
			}

			if (dest.MaxRepostsPerDay.HasValue && dest.RepostsToday >= dest.MaxRepostsPerDay.Value)
			{
				continue;
			}

			if (dest.SkipProbability > 0 && Random.Shared.Next(100) < dest.SkipProbability)
			{
				continue;
			}

			var candidateItems = dest.CanSendMedia == false
				? activeItems.Where(p => p.Files.Count == 0).ToList()
				: activeItems;

			if (candidateItems.Count == 0)
			{
				continue;
			}

			var sent = await TrySendBestPromoAsync(campaign, dest, chatInfo.Peer, candidateItems, hasTextOnlyPromo, now.UtcDateTime, ct);
			if (sent)
			{
				break;
			}
		}

		await ScheduleNextSendAsync(campaign, now, ct);
	}

	private async Task<bool> TrySendBestPromoAsync(
		RepostPoolCampaignDto campaign,
		RepostPoolDestinationDto dest,
		TelegramPeer peer,
		IReadOnlyList<RepostPoolPromoItemDto> candidates,
		bool hasTextOnlyPromo,
		DateTime nowUtc,
		CancellationToken ct
	)
	{
		var triedIds = new HashSet<Guid>();
		while (triedIds.Count < candidates.Count)
		{
			var item = PickPromoItem(
				campaign.PoolRepeatMode,
				campaign.PoolRepeatCooldownDays,
				nowUtc,
				campaign.LastSentByPair,
				dest.Id,
				candidates,
				triedIds);
			if (item is null)
			{
				return false;
			}

			triedIds.Add(item.Id);

			var htmlText = BuildCaption(item, dest);
			if (item.Files.Count == 0 && string.IsNullOrWhiteSpace(htmlText))
			{
				await storage.CreateLogAsync(
					item.Id,
					dest.Id,
					RepostStatus.Skipped,
					RepostLogReason.EmptyAfterFilters,
					null,
					"После очистки ссылок не осталось текста для отправки",
					ct);
				continue;
			}

			var sendResult = await SendWithSavedMediaCacheAsync(campaign.TelegramSessionId, peer, item, htmlText, ct);
			if (sendResult.IsSuccess)
			{
				await storage.CreateLogAsync(
					item.Id,
					dest.Id,
					RepostStatus.Success,
					RepostLogReason.None,
					sendResult.Value,
					null,
					ct);

				if (campaign.PoolRepeatMode == RepostPoolRepeatMode.OnceGlobal)
				{
					await storage.MarkPromoItemExhaustedAsync(item.Id, ct);
				}

				return true;
			}

			if (sendResult.Status == TelegramOperationStatus.ChannelBanned)
			{
				await storage.MarkAccountBannedAsync(
					campaign.TelegramSessionId,
					dest.ChatId,
					sendResult.ErrorMessage ?? sendResult.Status.ToString(),
					ct);
				await storage.CreateLogAsync(
					item.Id,
					dest.Id,
					RepostStatus.Failed,
					RepostLogReason.Banned,
					null,
					sendResult.ErrorMessage ?? sendResult.Status.ToString(),
					ct);
				return false;
			}

			if (sendResult.Status == TelegramOperationStatus.NoWritePermission)
			{
				await storage.RecordChatRestrictionAsync(dest.Id, false, null, true, ct);
				await storage.CreateLogAsync(
					item.Id,
					dest.Id,
					RepostStatus.Failed,
					RepostLogReason.NoWritePermission,
					null,
					sendResult.ErrorMessage ?? sendResult.Status.ToString(),
					ct);
				return false;
			}

			if (sendResult.Status == TelegramOperationStatus.NoMediaPermission)
			{
				// Если в пуле есть текстовые креативы, оставляем чат активным, но фиксируем запрет медиа
				await storage.RecordChatRestrictionAsync(dest.Id, null, false, !hasTextOnlyPromo, ct);
				await storage.CreateLogAsync(
					item.Id,
					dest.Id,
					RepostStatus.Failed,
					RepostLogReason.NoMediaPermission,
					null,
					sendResult.ErrorMessage ?? sendResult.Status.ToString(),
					ct);
				return false;
			}

			var reason = sendResult.Status == TelegramOperationStatus.TopicClosed
				? RepostLogReason.TopicClosed
				: RepostLogReason.ForwardFailed;
			await storage.CreateLogAsync(
				item.Id,
				dest.Id,
				RepostStatus.Failed,
				reason,
				null,
				sendResult.ErrorMessage ?? sendResult.Status.ToString(),
				ct);
			return false;
		}

		return false;
	}

	private async Task<TelegramOperationResult<int?>> SendWithSavedMediaCacheAsync(
		Guid sessionId,
		TelegramPeer peer,
		RepostPoolPromoItemDto item,
		string? htmlText,
		CancellationToken ct
	)
	{
		if (item.Files.Count == 0)
		{
			return await tgMessages.SendNativeFromSavedMessagesAsync(sessionId, peer, htmlText, [], ct);
		}

		var savedIds = await EnsureSavedMediaAsync(sessionId, item.Files, false, ct);
		if (savedIds is null)
		{
			return TelegramOperationResult<int?>.Failed(
				TelegramOperationStatus.UnknownError,
				"Не удалось загрузить медиа из S3 в Saved Messages сессии");
		}

		var sendResult = await tgMessages.SendNativeFromSavedMessagesAsync(sessionId, peer, htmlText, savedIds, ct);
		if (!sendResult.IsSuccess && string.Equals(sendResult.ErrorMessage, SavedMediaMissingError, StringComparison.Ordinal))
		{
			var fileIds = item.Files.Select(f => f.Id).ToList();
			await storage.RemoveMediaCacheAsync(fileIds, sessionId, ct);

			savedIds = await EnsureSavedMediaAsync(sessionId, item.Files, true, ct);
			if (savedIds is null)
			{
				return TelegramOperationResult<int?>.Failed(
					TelegramOperationStatus.UnknownError,
					"Не удалось повторно загрузить медиа в Saved Messages сессии");
			}

			sendResult = await tgMessages.SendNativeFromSavedMessagesAsync(sessionId, peer, htmlText, savedIds, ct);
		}

		return sendResult;
	}

	private async Task<List<int>?> EnsureSavedMediaAsync(
		Guid sessionId,
		IReadOnlyList<RepostPoolPromoFileDto> files,
		bool forceReupload,
		CancellationToken ct
	)
	{
		List<int> savedIds = [];
		foreach (var file in files.OrderBy(f => f.Order))
		{
			if (!forceReupload && file.CachedSavedMessageId is { } cachedId)
			{
				savedIds.Add(cachedId);
				continue;
			}

			using var s3Response = await s3.GetObjectAsync(s3Options.BucketName, file.S3Key, ct);
			await using var buffer = new MemoryStream();
			await s3Response.ResponseStream.CopyToAsync(buffer, ct);
			buffer.Position = 0;

			var uploadResult = await tgMessages.CacheMediaInSavedMessagesAsync(
				sessionId,
				buffer,
				file.FileName,
				file.ContentType,
				file.IsVideo,
				ct);

			if (!uploadResult.IsSuccess || uploadResult.Value is null)
			{
				logger.LogWarning("Не удалось загрузить файл {FileId} ({S3Key}) в Saved Messages: {Status} {Error}",
					file.Id, file.S3Key, uploadResult.Status, uploadResult.ErrorMessage);
				return null;
			}

			await storage.UpsertMediaCacheAsync(file.Id, sessionId, uploadResult.Value.Value, ct);
			savedIds.Add(uploadResult.Value.Value);
		}

		return savedIds;
	}

	internal static RepostPoolPromoItemDto? PickPromoItem(
		RepostPoolRepeatMode repeatMode,
		int repeatCooldownDays,
		DateTime nowUtc,
		IReadOnlyDictionary<(Guid DestinationId, Guid PromoItemId), DateTime> lastSentByPair,
		Guid destinationId,
		IReadOnlyList<RepostPoolPromoItemDto> candidates,
		IReadOnlySet<Guid> excludedIds
	)
	{
		var available = candidates.Where(c => !excludedIds.Contains(c.Id)).ToList();
		if (available.Count == 0)
		{
			return null;
		}

		if (repeatMode == RepostPoolRepeatMode.OnceGlobal)
		{
			var unsentGlobal = available.Where(c => !c.HasSentSinceReset).ToList();
			return unsentGlobal.Count == 0 ? null : unsentGlobal[Random.Shared.Next(unsentGlobal.Count)];
		}

		var neverSent = available
			.Where(c => !lastSentByPair.ContainsKey((destinationId, c.Id)))
			.ToList();

		if (neverSent.Count > 0)
		{
			return neverSent[Random.Shared.Next(neverSent.Count)];
		}

		if (repeatMode == RepostPoolRepeatMode.OncePerChat)
		{
			return null;
		}

		if (repeatMode == RepostPoolRepeatMode.CooldownDays)
		{
			var threshold = nowUtc.AddDays(-Math.Max(1, repeatCooldownDays));
			available = available
				.Where(c => lastSentByPair[(destinationId, c.Id)] <= threshold)
				.ToList();
			if (available.Count == 0)
			{
				return null;
			}
		}

		var oldest = available.Min(c => lastSentByPair[(destinationId, c.Id)]);
		var tiedOldest = available
			.Where(c => lastSentByPair[(destinationId, c.Id)] == oldest)
			.ToList();

		return tiedOldest[Random.Shared.Next(tiedOldest.Count)];
	}

	internal static bool IsWithinActiveHours(
		DateTimeOffset nowUtc,
		TimeOnly start,
		TimeOnly end,
		string timeZoneId
	)
	{
		var tz = TimeZoneCatalog.ResolveOrUtc(timeZoneId);
		var localTime = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(nowUtc, tz).DateTime);

		if (start == end)
		{
			return true;
		}

		return start < end
			? localTime >= start && localTime <= end
			: localTime >= start || localTime <= end;
	}

	private static string? BuildCaption(RepostPoolPromoItemDto item, RepostPoolDestinationDto dest)
	{
		if (dest.DropMediaCaptions && item.Files.Count > 0)
		{
			return null;
		}

		var variants = item.CaptionVariants
			.Where(v => !string.IsNullOrWhiteSpace(v))
			.ToList();

		if (variants.Count == 0)
		{
			return null;
		}

		var picked = variants[Random.Shared.Next(variants.Count)];
		return TelegramHtmlLinkCleaner.Clean(picked, dest.RemoveLinks);
	}

	private Task ScheduleNextSendAsync(RepostPoolCampaignDto campaign, DateTimeOffset now, CancellationToken ct)
	{
		var min = Math.Max(1, campaign.PoolIntervalMinMinutes);
		var max = Math.Max(min, campaign.PoolIntervalMaxMinutes);
		var delayMinutes = Random.Shared.Next(min, max + 1);
		return storage.UpdateNextPoolSendAtAsync(campaign.RepostSettingsId, now.AddMinutes(delayMinutes), ct);
	}
}
