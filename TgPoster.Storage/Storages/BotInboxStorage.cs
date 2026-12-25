using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using Shared.Telegram;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Storage.Data.Enum;
using TgPoster.Worker.Domain.UseCases.BotInbox;

namespace TgPoster.Storage.Storages;

internal sealed class BotInboxStorage(PosterContext context, GuidFactory guidFactory) : IBotInboxStorage
{
	public Task<List<BotPollingTarget>> GetActiveBotsAsync(CancellationToken ct)
	{
		return context.TelegramBots
			.AsNoTracking()
			.OrderBy(x => x.Id)
			.Select(x => new BotPollingTarget(x.Id, x.ApiTelegram, x.ChatId, x.Name, x.Username))
			.ToListAsync(ct);
	}

	public Task<List<BotInboxScheduleItem>> GetActiveSchedulesAsync(Guid botId, CancellationToken ct)
	{
		return context.Schedules
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId && x.IsActive)
			.OrderBy(x => x.Name)
			.Select(x => new BotInboxScheduleItem(x.Id, x.Name, x.ChannelName, x.TimeJitterMinutes, x.TimeZoneId))
			.ToListAsync(ct);
	}

	public Task<List<BotScheduleDetails>> GetAllBotSchedulesAsync(Guid botId, CancellationToken ct)
	{
		return context.Schedules
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId)
			.OrderBy(x => x.Name)
			.Select(x => new BotScheduleDetails(
				x.Id,
				x.Name,
				x.ChannelName,
				x.IsActive,
				x.SignatureFooter,
				x.SignatureEnabled,
				x.TimeJitterMinutes,
				x.TimeZoneId,
				x.ReactionMode,
				x.ReactionEmojis))
			.ToListAsync(ct);
	}

	public Task<BotInboxScheduleItem?> GetActiveScheduleAsync(Guid botId, Guid scheduleId, CancellationToken ct)
	{
		return context.Schedules
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId && x.Id == scheduleId && x.IsActive)
			.Select(x => new BotInboxScheduleItem(x.Id, x.Name, x.ChannelName, x.TimeJitterMinutes, x.TimeZoneId))
			.FirstOrDefaultAsync(ct);
	}

	public Task<BotScheduleDetails?> GetScheduleDetailsAsync(Guid botId, Guid scheduleId, CancellationToken ct)
	{
		return context.Schedules
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId && x.Id == scheduleId)
			.Select(x => new BotScheduleDetails(
				x.Id,
				x.Name,
				x.ChannelName,
				x.IsActive,
				x.SignatureFooter,
				x.SignatureEnabled,
				x.TimeJitterMinutes,
				x.TimeZoneId,
				x.ReactionMode,
				x.ReactionEmojis))
			.FirstOrDefaultAsync(ct);
	}

	public async Task<BotInboxSettingsDto> GetSettingsAsync(Guid botId, long chatId, CancellationToken ct)
	{
		var settings = await context.TelegramBotInboxSettings
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId && x.ChatId == chatId)
			.Select(x => new BotInboxSettingsDto(
				x.ActiveScheduleId,
				x.RemoveText,
				x.RemoveLinks,
				x.RemoveMentions,
				x.RemoveHashtags,
				x.RemoveMedia,
				x.StripFormatting,
				x.ActiveRepostSettingsId))
			.FirstOrDefaultAsync(ct);

		return settings ?? BotInboxSettingsDto.Default;
	}

	public async Task<BotInboxSettingsDto> SaveSettingsAsync(
		Guid botId,
		long chatId,
		BotInboxSettingsDto settings,
		CancellationToken ct
	)
	{
		var entity = await context.TelegramBotInboxSettings
			.FirstOrDefaultAsync(x => x.TelegramBotId == botId && x.ChatId == chatId, ct);

		if (entity is null)
		{
			entity = new TelegramBotInboxSettings
			{
				Id = guidFactory.New(),
				TelegramBotId = botId,
				ChatId = chatId
			};
			await context.TelegramBotInboxSettings.AddAsync(entity, ct);
		}

		entity.ActiveScheduleId = settings.ActiveScheduleId;
		entity.ActiveRepostSettingsId = settings.ActiveRepostSettingsId;
		entity.RemoveText = settings.RemoveText;
		entity.RemoveLinks = settings.RemoveLinks;
		entity.RemoveMentions = settings.RemoveMentions;
		entity.RemoveHashtags = settings.RemoveHashtags;
		entity.RemoveMedia = settings.RemoveMedia;
		entity.StripFormatting = settings.StripFormatting;

		await context.SaveChangesAsync(ct);
		return settings;
	}

	public Task<T> ExecuteInScheduleLockAsync<T>(
		Guid scheduleId,
		Func<CancellationToken, Task<T>> action,
		CancellationToken ct
	)
	{
		return context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
		{
			await using var transaction = await context.Database.BeginTransactionAsync(ct);
			var lockKey = $"bot-inbox-schedule:{scheduleId:D}";
			await context.Database.ExecuteSqlInterpolatedAsync(
				$"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
			var result = await action(ct);
			await transaction.CommitAsync(ct);
			return result;
		});
	}

	public Task<Dictionary<DayOfWeek, List<TimeOnly>>> GetScheduleTimeAsync(Guid scheduleId, CancellationToken ct)
	{
		return context.Days
			.AsNoTracking()
			.Where(x => x.ScheduleId == scheduleId)
			.ToDictionaryAsync(x => x.DayOfWeek, x => x.TimePostings.OrderBy(time => time).ToList(), ct);
	}

	public async Task ReplaceScheduleDaysAsync(
		Guid scheduleId,
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> utcDays,
		CancellationToken ct
	)
	{
		// У Day составной ключ (ScheduleId, DayOfWeek) и soft-delete: восстанавливаем ранее удалённые строки вместо INSERT
		var existing = await context.Days
			.IgnoreQueryFilters()
			.Where(x => x.ScheduleId == scheduleId)
			.ToListAsync(ct);

		var byDay = existing.ToDictionary(x => x.DayOfWeek);

		foreach (var day in Enum.GetValues<DayOfWeek>())
		{
			if (utcDays.TryGetValue(day, out var times) && times.Count > 0)
			{
				var sorted = times.Distinct().Order().ToList();
				if (byDay.TryGetValue(day, out var entity))
				{
					entity.TimePostings = sorted;
					entity.Deleted = null;
					entity.DeletedById = null;
				}
				else
				{
					await context.Days.AddAsync(new Day
					{
						Id = guidFactory.New(),
						ScheduleId = scheduleId,
						DayOfWeek = day,
						TimePostings = sorted
					}, ct);
				}
			}
			else if (byDay.TryGetValue(day, out var entity) && !entity.Deleted.HasValue)
			{
				context.Days.Remove(entity);
			}
		}

		await context.SaveChangesAsync(ct);
	}

	public async Task UpdateScheduleSignatureAsync(
		Guid botId,
		Guid scheduleId,
		string? signatureFooter,
		bool signatureEnabled,
		CancellationToken ct
	)
	{
		var schedule = await context.Schedules
			.FirstOrDefaultAsync(x => x.Id == scheduleId && x.TelegramBotId == botId, ct);
		if (schedule is null)
		{
			return;
		}

		schedule.SignatureFooter = signatureFooter;
		schedule.SignatureEnabled = signatureEnabled;
		await context.SaveChangesAsync(ct);
	}

	public async Task UpdateScheduleTimeJitterAsync(
		Guid botId,
		Guid scheduleId,
		int timeJitterMinutes,
		CancellationToken ct
	)
	{
		var schedule = await context.Schedules
			.FirstOrDefaultAsync(x => x.Id == scheduleId && x.TelegramBotId == botId, ct);
		if (schedule is null)
		{
			return;
		}

		schedule.TimeJitterMinutes = timeJitterMinutes;
		await context.SaveChangesAsync(ct);
	}

	public async Task UpdateScheduleTimeZoneAsync(
		Guid botId,
		Guid scheduleId,
		string timeZoneId,
		CancellationToken ct
	)
	{
		var schedule = await context.Schedules
			.FirstOrDefaultAsync(x => x.Id == scheduleId && x.TelegramBotId == botId, ct);
		if (schedule is null)
		{
			return;
		}

		schedule.TimeZoneId = timeZoneId;
		await context.SaveChangesAsync(ct);
	}

	public async Task UpdateScheduleReactionsAsync(
		Guid botId,
		Guid scheduleId,
		ScheduleReactionMode reactionMode,
		string[] reactionEmojis,
		CancellationToken ct
	)
	{
		var schedule = await context.Schedules
			.FirstOrDefaultAsync(x => x.Id == scheduleId && x.TelegramBotId == botId, ct);
		if (schedule is null)
		{
			return;
		}

		schedule.ReactionMode = reactionMode;
		schedule.ReactionEmojis = reactionEmojis;
		await context.SaveChangesAsync(ct);
	}

	public Task<List<DateTimeOffset>> GetOccupiedTimesAsync(
		Guid scheduleId,
		DateTimeOffset from,
		CancellationToken ct
	)
	{
		return context.Messages
			.AsNoTracking()
			.Where(x => x.ScheduleId == scheduleId)
			.Where(x => x.TimePosting > from)
			.Where(x => x.Status == MessageStatus.Register
			            || x.Status == MessageStatus.InHandle
			            || x.Status == MessageStatus.Sending)
			.Select(x => x.TimePosting)
			.ToListAsync(ct);
	}

	public Task<List<Guid>> GetPlannedMessageIdsAsync(Guid scheduleId, DateTimeOffset from, CancellationToken ct)
	{
		return context.Messages
			.AsNoTracking()
			.Where(x => x.ScheduleId == scheduleId)
			.Where(x => x.TimePosting > from)
			.Where(x => x.Status == MessageStatus.Register)
			.OrderBy(x => x.TimePosting)
			.Select(x => x.Id)
			.ToListAsync(ct);
	}

	public Task<List<BotScheduleShuffleSlot>> GetPlannedShuffleSlotsAsync(
		Guid scheduleId,
		DateTimeOffset from,
		CancellationToken ct
	)
	{
		return context.Messages
			.AsNoTracking()
			.Where(x => x.ScheduleId == scheduleId)
			.Where(x => x.TimePosting > from)
			.Where(x => x.Status == MessageStatus.Register)
			.OrderBy(x => x.TimePosting)
			.Select(x => new BotScheduleShuffleSlot(
				x.Id,
				x.TimePosting,
				x.MessageFiles.Any(f => f.ParentFileId == null && f.FileType == FileTypes.Video),
				x.MessageFiles.Any(f => f.ParentFileId == null && f.FileType == FileTypes.Photo),
				x.ChannelParsingSettingId))
			.ToListAsync(ct);
	}

	public async Task UpdateMessageTimesAsync(
		IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)> updates,
		CancellationToken ct
	)
	{
		if (updates.Count == 0)
		{
			return;
		}

		var ids = updates.Select(u => u.Id).ToList();
		var entities = await context.Messages
			.Where(x => ids.Contains(x.Id))
			.ToListAsync(ct);

		var byId = entities.ToDictionary(x => x.Id);
		foreach (var (id, timePosting) in updates)
		{
			if (byId.TryGetValue(id, out var message))
			{
				message.TimePosting = timePosting;
			}
		}

		await context.SaveChangesAsync(ct);
	}

	public Task<bool> NeedsTranslationAsync(Guid botId, Guid messageId, CancellationToken ct) =>
		context.Messages.AnyAsync(m => m.Id == messageId && m.Schedule.TelegramBotId == botId
			&& m.TranslationStatus == MessageTranslationStatus.Pending, ct);

	public async Task<Guid> CreateMessageAsync(
		Guid scheduleId,
		string? text,
		DateTimeOffset timePosting,
		IReadOnlyList<BotInboxMediaItem> media,
		CancellationToken ct,
		bool isVerified = true
	)
	{
		var messageId = guidFactory.New();
		var messageFiles = BuildMessageFiles(messageId, media);
		var translation = await context.Schedules.Where(s => s.Id == scheduleId)
			.Select(s => new { s.TranslationLanguage, s.TranslationSeparator }).FirstAsync(ct);

		var message = new Message
		{
			Id = messageId,
			ScheduleId = scheduleId,
			TextMessage = text,
			TranslationLanguage = translation.TranslationLanguage,
			TranslationSeparator = translation.TranslationLanguage is null ? null : translation.TranslationSeparator,
			IsTextMessage = text.IsTextMessage(),
			IsVerified = isVerified,
			Status = MessageStatus.Register,
			CrossPostEnabled = true,
			TimePosting = timePosting,
			MessageFiles = messageFiles
		};

		message.ResetTranslation();
		await context.Messages.AddAsync(message, ct);
		await context.SaveChangesAsync(ct);
		return messageId;
	}

	public async Task<bool> DeletePendingMessageAsync(Guid botId, Guid messageId, CancellationToken ct)
	{
		var message = await context.Messages
			.FirstOrDefaultAsync(
				x => x.Id == messageId
				     && x.Schedule.TelegramBotId == botId
				     && x.Status == MessageStatus.Register,
				ct);

		if (message is null)
		{
			return false;
		}

		context.Messages.Remove(message);
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<bool> PrepareMessageForImmediateSendAsync(
		Guid botId,
		Guid messageId,
		DateTimeOffset sendAt,
		CancellationToken ct
	)
	{
		var message = await context.Messages
			.FirstOrDefaultAsync(
				x => x.Id == messageId
				     && x.Schedule.TelegramBotId == botId
				     && x.Status == MessageStatus.Register
				     && x.IsVerified
				     && x.Schedule.IsActive,
				ct);

		if (message is null)
		{
			return false;
		}

		message.TimePosting = sendAt;
		message.Status = MessageStatus.InHandle;
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<Dictionary<Guid, BotScheduleQueueStats>> GetBotQueueStatsAsync(
		Guid botId,
		DateTimeOffset now,
		CancellationToken ct
	)
	{
		var stats = await context.Schedules
			.AsNoTracking()
			.Where(s => s.TelegramBotId == botId)
			.Select(s => new BotScheduleQueueStats(
				s.Id,
				s.Messages.Count(m =>
					(m.Status == MessageStatus.Register || m.Status == MessageStatus.InHandle)
					&& m.IsVerified
					&& m.TimePosting > now),
				s.Messages
					.Where(m => (m.Status == MessageStatus.Register || m.Status == MessageStatus.InHandle)
					            && m.IsVerified
					            && m.TimePosting > now)
					.Min(m => (DateTimeOffset?)m.TimePosting),
				s.Messages
					.Where(m => (m.Status == MessageStatus.Register || m.Status == MessageStatus.InHandle)
					            && m.IsVerified
					            && m.TimePosting > now)
					.Max(m => (DateTimeOffset?)m.TimePosting),
				s.Messages.Count(m => m.Status == MessageStatus.Error),
				s.Messages.Count(m =>
					m.Status == MessageStatus.Register
					&& !m.IsVerified
					&& m.TimePosting > now)))
			.ToListAsync(ct);

		return stats.ToDictionary(x => x.ScheduleId);
	}

	public async Task<BotScheduleQueueStats> GetScheduleQueueStatsAsync(
		Guid botId,
		Guid scheduleId,
		DateTimeOffset now,
		CancellationToken ct
	)
	{
		var stats = await context.Schedules
			.AsNoTracking()
			.Where(s => s.TelegramBotId == botId && s.Id == scheduleId)
			.Select(s => new BotScheduleQueueStats(
				s.Id,
				s.Messages.Count(m =>
					(m.Status == MessageStatus.Register || m.Status == MessageStatus.InHandle)
					&& m.IsVerified
					&& m.TimePosting > now),
				s.Messages
					.Where(m => (m.Status == MessageStatus.Register || m.Status == MessageStatus.InHandle)
					            && m.IsVerified
					            && m.TimePosting > now)
					.Min(m => (DateTimeOffset?)m.TimePosting),
				s.Messages
					.Where(m => (m.Status == MessageStatus.Register || m.Status == MessageStatus.InHandle)
					            && m.IsVerified
					            && m.TimePosting > now)
					.Max(m => (DateTimeOffset?)m.TimePosting),
				s.Messages.Count(m => m.Status == MessageStatus.Error),
				s.Messages.Count(m =>
					m.Status == MessageStatus.Register
					&& !m.IsVerified
					&& m.TimePosting > now)))
			.FirstOrDefaultAsync(ct);

		return stats ?? BotScheduleQueueStats.Empty(scheduleId);
	}

	public async Task<bool?> SetScheduleActiveAsync(
		Guid botId,
		Guid scheduleId,
		bool isActive,
		CancellationToken ct
	)
	{
		var schedule = await context.Schedules
			.FirstOrDefaultAsync(x => x.Id == scheduleId && x.TelegramBotId == botId, ct);
		if (schedule is null)
		{
			return null;
		}

		schedule.IsActive = isActive;
		await context.SaveChangesAsync(ct);
		return isActive;
	}

	public async Task<BotPostListPage> GetSchedulePostsPageAsync(
		Guid botId,
		Guid scheduleId,
		BotPostListCategory category,
		DateTimeOffset now,
		int page,
		int pageSize,
		CancellationToken ct
	)
	{
		var safePageSize = Math.Max(1, pageSize);
		var baseQuery = context.Messages
			.AsNoTracking()
			.Where(x => x.ScheduleId == scheduleId && x.Schedule.TelegramBotId == botId);

		var filtered = category switch
		{
			BotPostListCategory.Planned => baseQuery
				.Where(x => (x.Status == MessageStatus.Register || x.Status == MessageStatus.InHandle)
				            && x.IsVerified
				            && x.TimePosting > now)
				.OrderBy(x => x.TimePosting)
				.ThenBy(x => x.Id),
			BotPostListCategory.Moderation => baseQuery
				.Where(x => x.Status == MessageStatus.Register && !x.IsVerified && x.TimePosting > now)
				.OrderBy(x => x.TimePosting)
				.ThenBy(x => x.Id),
			BotPostListCategory.Error => baseQuery
				.Where(x => x.Status == MessageStatus.Error)
				.OrderByDescending(x => x.TimePosting)
				.ThenByDescending(x => x.Id),
			_ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
		};

		var totalCount = await filtered.CountAsync(ct);
		if (totalCount == 0)
		{
			return new BotPostListPage([], 0, 0, safePageSize);
		}

		var totalPages = (totalCount + safePageSize - 1) / safePageSize;
		var clampedPage = Math.Clamp(page, 0, totalPages - 1);

		var items = await filtered
			.Skip(clampedPage * safePageSize)
			.Take(safePageSize)
			.Select(x => new BotPostListItem(
				x.Id,
				x.TimePosting,
				x.TextMessage,
				x.MessageFiles.Count(f => f.ParentFileId == null && f.FileType == FileTypes.Photo),
				x.MessageFiles.Count(f => f.ParentFileId == null
				                          && (f.FileType == FileTypes.Video || f.FileType == FileTypes.VideoClip)),
				x.SendError,
				x.Status == MessageStatus.InHandle))
			.ToListAsync(ct);

		return new BotPostListPage(items, totalCount, clampedPage, safePageSize);
	}

	public Task<BotPostDetails?> GetPostDetailsAsync(Guid botId, Guid messageId, CancellationToken ct)
	{
		return context.Messages
			.AsNoTracking()
			.Where(x => x.Id == messageId && x.Schedule.TelegramBotId == botId)
			.Select(x => new BotPostDetails(
				x.Id,
				x.ScheduleId,
				x.Schedule.Name,
				x.Schedule.ChannelName,
				x.Schedule.IsActive,
				x.Schedule.TimeZoneId,
				x.Schedule.TimeJitterMinutes,
				x.Schedule.SignatureFooter,
				x.Schedule.SignatureEnabled,
				x.TimePosting,
				x.TextMessage,
				x.Status == MessageStatus.Register && x.IsVerified
					? BotPostState.Planned
					: x.Status == MessageStatus.Register && !x.IsVerified
						? BotPostState.AwaitingApproval
						: x.Status == MessageStatus.InHandle
							? BotPostState.InHandle
							: x.Status == MessageStatus.Error
								? BotPostState.Error
								: x.Status == MessageStatus.Send
									? BotPostState.Sent
									: BotPostState.Other,
				x.SendError,
				x.MessageFiles
					.Where(f => f.ParentFileId == null)
					.OrderBy(f => f.Order)
					.Select(f => new BotPostMediaView(
						f.TgFileId,
						f.ContentType,
						f.FileType == FileTypes.Video || f.FileType == FileTypes.VideoClip))
					.ToList(),
				x.TranslatedText,
				x.TranslationSeparator,
				x.TranslationStatus))
			.FirstOrDefaultAsync(ct);
	}

	public async Task<bool> UpdatePostTextAsync(Guid botId, Guid messageId, string? text, CancellationToken ct)
	{
		var message = await context.Messages
			.FirstOrDefaultAsync(
				x => x.Id == messageId
				     && x.Schedule.TelegramBotId == botId
				     && (x.Status == MessageStatus.Register
				         || x.Status == MessageStatus.InHandle
				         || x.Status == MessageStatus.Error),
				ct);

		if (message is null)
		{
			return false;
		}

		var normalizedText = string.IsNullOrWhiteSpace(text) ? null : text;
		if (normalizedText is null)
		{
			var hasMedia = await context.MessageFiles
				.AnyAsync(f => f.MessageId == messageId && f.ParentFileId == null, ct);
			if (!hasMedia)
			{
				return false;
			}
		}

		if (message.TextMessage == normalizedText)
			return true;

		message.TextMessage = normalizedText;
		message.ResetTranslation();
		if (message.TranslationLanguage is not null)
		{
			context.Entry(message).Property(m => m.TranslatedText).IsModified = true;
			context.Entry(message).Property(m => m.TranslationStatus).IsModified = true;
		}
		message.IsTextMessage = normalizedText.IsTextMessage();
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<bool> UpdatePostTimeAsync(
		Guid botId,
		Guid messageId,
		DateTimeOffset timePosting,
		CancellationToken ct
	)
	{
		var message = await context.Messages
			.FirstOrDefaultAsync(
				x => x.Id == messageId
				     && x.Schedule.TelegramBotId == botId
				     && (x.Status == MessageStatus.Register
				         || x.Status == MessageStatus.InHandle
				         || x.Status == MessageStatus.Error),
				ct);

		if (message is null)
		{
			return false;
		}

		if (message.Status == MessageStatus.InHandle && message.TimePosting != timePosting)
		{
			message.Status = MessageStatus.Register;
		}
		else if (message.Status == MessageStatus.Error)
		{
			message.Status = MessageStatus.Register;
			message.SendError = null;
			message.TelegramMessageId = null;
		}

		message.TimePosting = timePosting;
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<bool> ReplacePostMediaAsync(
		Guid botId,
		Guid messageId,
		IReadOnlyList<BotInboxMediaItem> media,
		CancellationToken ct
	)
	{
		var message = await context.Messages
			.Include(x => x.MessageFiles)
			.FirstOrDefaultAsync(
				x => x.Id == messageId
				     && x.Schedule.TelegramBotId == botId
				     && (x.Status == MessageStatus.Register
				         || x.Status == MessageStatus.InHandle
				         || x.Status == MessageStatus.Error),
				ct);

		if (message is null)
		{
			return false;
		}

		if (media.Count == 0 && string.IsNullOrWhiteSpace(message.TextMessage))
		{
			return false;
		}

		if (message.MessageFiles.Count > 0)
		{
			context.MessageFiles.RemoveRange(message.MessageFiles);
		}

		if (media.Count > 0)
		{
			var newFiles = BuildMessageFiles(message.Id, media);
			await context.MessageFiles.AddRangeAsync(newFiles, ct);
		}

		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<bool> ApprovePostAsync(
		Guid botId,
		Guid messageId,
		DateTimeOffset? newTimePosting,
		CancellationToken ct
	)
	{
		var message = await context.Messages
			.FirstOrDefaultAsync(
				x => x.Id == messageId
				     && x.Schedule.TelegramBotId == botId
				     && x.Status == MessageStatus.Register
				     && !x.IsVerified,
				ct);

		if (message is null)
		{
			return false;
		}

		message.IsVerified = true;
		if (newTimePosting is { } next)
		{
			message.TimePosting = next;
		}

		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<bool> RetryPostAsync(
		Guid botId,
		Guid messageId,
		DateTimeOffset timePosting,
		bool immediate,
		CancellationToken ct
	)
	{
		var message = await context.Messages
			.FirstOrDefaultAsync(
				x => x.Id == messageId
				     && x.Schedule.TelegramBotId == botId
				     && x.Status == MessageStatus.Error
				     && (!immediate || x.Schedule.IsActive),
				ct);

		if (message is null)
		{
			return false;
		}

		message.Status = immediate ? MessageStatus.InHandle : MessageStatus.Register;
		message.TimePosting = timePosting;
		message.SendError = null;
		message.TelegramMessageId = null;

		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<bool> DeleteEditableMessageAsync(Guid botId, Guid messageId, CancellationToken ct)
	{
		var message = await context.Messages
			.FirstOrDefaultAsync(
				x => x.Id == messageId
				     && x.Schedule.TelegramBotId == botId
				     && (x.Status == MessageStatus.Register
				         || x.Status == MessageStatus.InHandle
				         || x.Status == MessageStatus.Error),
				ct);

		if (message is null)
		{
			return false;
		}

		context.Messages.Remove(message);
		await context.SaveChangesAsync(ct);
		return true;
	}

	public Task<bool> HasAiGenerationConfiguredAsync(Guid scheduleId, CancellationToken ct) =>
		context.Schedules.AnyAsync(
			s => s.Id == scheduleId
			     && s.OpenRouterSetting != null
			     && s.PromptSetting != null
			     && (!string.IsNullOrEmpty(s.PromptSetting.Topic)
			         || !string.IsNullOrEmpty(s.PromptSetting.TextPrompt)
			         || !string.IsNullOrEmpty(s.PromptSetting.PicturePrompt)
			         || !string.IsNullOrEmpty(s.PromptSetting.VideoPrompt)),
			ct);

	public Task<List<BotRepostCampaignItem>> GetBotRepostCampaignsAsync(Guid botId, CancellationToken ct)
	{
		return context.Set<RepostSettings>()
			.AsNoTracking()
			.Where(rs => context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == rs.UserId))
			.OrderBy(rs => rs.Created)
			.Select(rs => new BotRepostCampaignItem(
				rs.Id,
				rs.Name ?? (rs.Schedule != null ? rs.Schedule.Name : "Посев"),
				rs.Schedule != null ? rs.Schedule.Name : null,
				rs.SourceMode,
				rs.IsActive,
				rs.Destinations.Count,
				rs.Destinations.Count(d => d.IsActive),
				rs.PromoItems.Count,
				rs.PromoItems.Count(p => p.IsActive),
				rs.PoolRepeatMode,
				rs.PoolRepeatCooldownDays))
			.ToListAsync(ct);
	}

	public Task<BotRepostCampaignItem?> GetBotRepostCampaignAsync(
		Guid botId,
		Guid repostSettingsId,
		CancellationToken ct
	)
	{
		return context.Set<RepostSettings>()
			.AsNoTracking()
			.Where(rs => rs.Id == repostSettingsId
			             && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == rs.UserId))
			.Select(rs => new BotRepostCampaignItem(
				rs.Id,
				rs.Name ?? (rs.Schedule != null ? rs.Schedule.Name : "Посев"),
				rs.Schedule != null ? rs.Schedule.Name : null,
				rs.SourceMode,
				rs.IsActive,
				rs.Destinations.Count,
				rs.Destinations.Count(d => d.IsActive),
				rs.PromoItems.Count,
				rs.PromoItems.Count(p => p.IsActive),
				rs.PoolRepeatMode,
				rs.PoolRepeatCooldownDays))
			.FirstOrDefaultAsync(ct);
	}

	public async Task<bool> SetBotRepostCampaignActiveAsync(
		Guid botId,
		Guid repostSettingsId,
		bool isActive,
		CancellationToken ct
	)
	{
		var settings = await context.Set<RepostSettings>()
			.FirstOrDefaultAsync(
				rs => rs.Id == repostSettingsId
				      && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == rs.UserId),
				ct);

		if (settings is null)
		{
			return false;
		}

		settings.IsActive = isActive;
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<BotPromoItemPage> GetBotPromoItemsAsync(
		Guid botId,
		Guid repostSettingsId,
		int page,
		int pageSize,
		CancellationToken ct
	)
	{
		var query = context.RepostPromoItems
			.AsNoTracking()
			.Where(p => p.RepostSettingsId == repostSettingsId
			            && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == p.RepostSettings.UserId));

		var total = await query.CountAsync(ct);
		var safePageSize = Math.Max(1, pageSize);
		var totalPages = Math.Max(1, (total + safePageSize - 1) / safePageSize);
		var currentPage = Math.Clamp(page, 0, totalPages - 1);

		var items = await query
			.OrderByDescending(p => p.Created)
			.Skip(currentPage * safePageSize)
			.Take(safePageSize)
			.Select(p => new BotPromoItemDetails(
				p.Id,
				p.RepostSettingsId,
				p.RepostSettings.Name ?? (p.RepostSettings.Schedule != null ? p.RepostSettings.Schedule.Name : "Посев"),
				p.IsActive,
				p.CaptionVariants,
				p.RepostLogs.Count(l => l.Status == RepostStatus.Success),
				p.Created ?? DateTimeOffset.UtcNow,
				p.Files
					.OrderBy(f => f.Order)
					.Select(f => new BotPromoFileSummary(
						f.Id,
						f.S3Key,
						f.ContentType,
						f.FileName,
						f.FileType == FileTypes.Video,
						f.Order))
					.ToList(),
				p.IsExhausted))
			.ToListAsync(ct);

		return new BotPromoItemPage(items, total, currentPage, safePageSize);
	}

	public Task<BotPromoItemDetails?> GetBotPromoItemAsync(Guid botId, Guid promoItemId, CancellationToken ct)
	{
		return context.RepostPromoItems
			.AsNoTracking()
			.Where(p => p.Id == promoItemId
			            && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == p.RepostSettings.UserId))
			.Select(p => new BotPromoItemDetails(
				p.Id,
				p.RepostSettingsId,
				p.RepostSettings.Name ?? (p.RepostSettings.Schedule != null ? p.RepostSettings.Schedule.Name : "Посев"),
				p.IsActive,
				p.CaptionVariants,
				p.RepostLogs.Count(l => l.Status == RepostStatus.Success),
				p.Created ?? DateTimeOffset.UtcNow,
				p.Files
					.OrderBy(f => f.Order)
					.Select(f => new BotPromoFileSummary(
						f.Id,
						f.S3Key,
						f.ContentType,
						f.FileName,
						f.FileType == FileTypes.Video,
						f.Order))
					.ToList(),
				p.IsExhausted))
			.FirstOrDefaultAsync(ct);
	}

	public async Task<Guid?> CreateBotPromoItemAsync(
		Guid botId,
		Guid repostSettingsId,
		string[] captionVariants,
		IReadOnlyList<BotSavePromoFileInput> files,
		CancellationToken ct
	)
	{
		var exists = await context.Set<RepostSettings>()
			.AnyAsync(
				rs => rs.Id == repostSettingsId
				      && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == rs.UserId),
				ct);

		if (!exists)
		{
			return null;
		}

		var itemId = guidFactory.New();
		var item = new RepostPromoItem
		{
			Id = itemId,
			RepostSettingsId = repostSettingsId,
			IsActive = true,
			CaptionVariants = captionVariants,
			Files = files
				.Select(f => new RepostPromoFile
				{
					Id = f.Id,
					RepostPromoItemId = itemId,
					FileType = f.IsVideo ? FileTypes.Video : FileTypes.Photo,
					ContentType = f.ContentType,
					FileName = f.FileName,
					S3Key = f.S3Key,
					Order = f.Order
				})
				.ToList()
		};

		await context.RepostPromoItems.AddAsync(item, ct);
		await context.SaveChangesAsync(ct);
		return item.Id;
	}

	public async Task<bool> SetBotPromoItemActiveAsync(Guid botId, Guid promoItemId, bool isActive, CancellationToken ct)
	{
		var item = await context.RepostPromoItems
			.FirstOrDefaultAsync(
				p => p.Id == promoItemId
				     && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == p.RepostSettings.UserId),
				ct);

		if (item is null)
		{
			return false;
		}

		item.IsActive = isActive;
		if (isActive && item.IsExhausted)
		{
			item.IsExhausted = false;
			item.HistoryResetAt = DateTime.UtcNow;
		}

		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<bool> AddBotPromoItemCaptionAsync(Guid botId, Guid promoItemId, string caption, CancellationToken ct)
	{
		var item = await context.RepostPromoItems
			.FirstOrDefaultAsync(
				p => p.Id == promoItemId
				     && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == p.RepostSettings.UserId),
				ct);

		if (item is null)
		{
			return false;
		}

		item.CaptionVariants = [..item.CaptionVariants, caption];
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<bool> ClearBotPromoItemCaptionsAsync(Guid botId, Guid promoItemId, CancellationToken ct)
	{
		var item = await context.RepostPromoItems
			.Include(p => p.Files)
			.FirstOrDefaultAsync(
				p => p.Id == promoItemId
				     && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == p.RepostSettings.UserId),
				ct);

		if (item is null || item.Files.Count == 0)
		{
			return false;
		}

		item.CaptionVariants = [];
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<List<string>?> DeleteBotPromoItemAsync(Guid botId, Guid promoItemId, CancellationToken ct)
	{
		var item = await context.RepostPromoItems
			.Include(p => p.Files)
			.FirstOrDefaultAsync(
				p => p.Id == promoItemId
				     && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == p.RepostSettings.UserId),
				ct);

		if (item is null)
		{
			return null;
		}

		var s3Keys = item.Files.Select(f => f.S3Key).ToList();
		context.RepostPromoItems.Remove(item);
		await context.SaveChangesAsync(ct);
		return s3Keys;
	}

	public async Task<bool> ResetBotPromoItemHistoryAsync(Guid botId, Guid promoItemId, CancellationToken ct)
	{
		var item = await context.RepostPromoItems
			.FirstOrDefaultAsync(
				p => p.Id == promoItemId
				     && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == p.RepostSettings.UserId),
				ct);

		if (item is null)
		{
			return false;
		}

		item.IsActive = true;
		item.IsExhausted = false;
		item.HistoryResetAt = DateTime.UtcNow;
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<bool> SetBotRepostRepeatModeAsync(
		Guid botId,
		Guid repostSettingsId,
		RepostPoolRepeatMode mode,
		int? cooldownDays,
		CancellationToken ct
	)
	{
		var settings = await context.Set<RepostSettings>()
			.FirstOrDefaultAsync(
				rs => rs.Id == repostSettingsId
				      && context.TelegramBots.Any(b => b.Id == botId && b.OwnerId == rs.UserId),
				ct);

		if (settings is null)
		{
			return false;
		}

		settings.PoolRepeatMode = mode;
		if (cooldownDays is >= 1 and <= 365)
		{
			settings.PoolRepeatCooldownDays = cooldownDays.Value;
		}

		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task UpdateBotUsernameAsync(Guid botId, string username, CancellationToken ct)
	{
		var bot = await context.TelegramBots.FirstOrDefaultAsync(x => x.Id == botId, ct);
		if (bot is null)
		{
			return;
		}

		var clean = username.TrimStart('@');
		if (string.Equals(bot.Username, clean, StringComparison.Ordinal))
		{
			return;
		}

		bot.Username = clean;
		await context.SaveChangesAsync(ct);
	}

	public async Task<bool> IsAuthorizedChatAsync(Guid botId, long chatId, CancellationToken ct)
	{
		var isOwner = await context.TelegramBots
			.AsNoTracking()
			.AnyAsync(x => x.Id == botId && x.ChatId == chatId, ct);
		if (isOwner)
		{
			return true;
		}

		return await context.TelegramBotMembers
			.AsNoTracking()
			.AnyAsync(x => x.TelegramBotId == botId && x.ChatId == chatId && x.IsActive, ct);
	}

	public async Task<BotChatAuthResult> ResolveChatActorAsync(
		Guid botId,
		long chatId,
		string? telegramUsername,
		string? telegramFirstName,
		CancellationToken ct
	)
	{
		var member = await context.TelegramBotMembers
			.Include(x => x.Schedules)
			.FirstOrDefaultAsync(x => x.TelegramBotId == botId && x.ChatId == chatId, ct);

		if (member is null)
		{
			return BotChatAuthResult.Unauthorized;
		}

		if (!member.IsActive)
		{
			return BotChatAuthResult.Suspended;
		}

		var profileChanged = false;
		if (!string.IsNullOrWhiteSpace(telegramUsername)
		    && !string.Equals(member.TelegramUsername, telegramUsername, StringComparison.Ordinal))
		{
			member.TelegramUsername = telegramUsername;
			profileChanged = true;
		}

		if (!string.IsNullOrWhiteSpace(telegramFirstName)
		    && !string.Equals(member.TelegramFirstName, telegramFirstName, StringComparison.Ordinal))
		{
			member.TelegramFirstName = telegramFirstName;
			profileChanged = true;
		}

		if (profileChanged)
		{
			await context.SaveChangesAsync(ct);
		}

		return BotChatAuthResult.Active(BuildMemberActor(member, chatId));
	}

	public Task<BotInviteRedeemResult> RedeemInviteAsync(
		Guid botId,
		string inviteToken,
		long chatId,
		string? telegramUsername,
		string? telegramFirstName,
		DateTimeOffset now,
		CancellationToken ct
	)
	{
		return context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
		{
			await using var transaction = await context.Database.BeginTransactionAsync(ct);
			var lockKey = $"bot-invite:{botId:D}:{inviteToken}";
			await context.Database.ExecuteSqlInterpolatedAsync(
				$"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);

			var alreadyBound = await context.TelegramBotMembers
				.AsNoTracking()
				.AnyAsync(x => x.TelegramBotId == botId && x.ChatId == chatId, ct);
			if (alreadyBound)
			{
				await transaction.CommitAsync(ct);
				return BotInviteRedeemResult.ChatAlreadyBound;
			}

			var member = await context.TelegramBotMembers
				.Include(x => x.Schedules)
				.FirstOrDefaultAsync(
					x => x.TelegramBotId == botId
					     && x.InviteToken == inviteToken
					     && x.ChatId == null,
					ct);

			if (member is null)
			{
				await transaction.CommitAsync(ct);
				return BotInviteRedeemResult.NotFound;
			}

			if (!member.IsActive)
			{
				await transaction.CommitAsync(ct);
				return BotInviteRedeemResult.Suspended;
			}

			if (member.InviteExpiresAt.HasValue && member.InviteExpiresAt.Value < now)
			{
				await transaction.CommitAsync(ct);
				return BotInviteRedeemResult.Expired;
			}

			member.ChatId = chatId;
			member.TelegramUsername = string.IsNullOrWhiteSpace(telegramUsername) ? null : telegramUsername;
			member.TelegramFirstName = string.IsNullOrWhiteSpace(telegramFirstName) ? null : telegramFirstName;
			member.InviteToken = null;
			member.InviteExpiresAt = null;
			member.ActivatedAt = now;

			await context.SaveChangesAsync(ct);
			await transaction.CommitAsync(ct);

			return BotInviteRedeemResult.Success(BuildMemberActor(member, chatId), member.DisplayName);
		});
	}

	public Task<int> GetBotMembersCountAsync(Guid botId, CancellationToken ct) =>
		context.TelegramBotMembers
			.AsNoTracking()
			.CountAsync(x => x.TelegramBotId == botId, ct);

	public Task<List<BotMemberDetails>> GetBotMembersAsync(Guid botId, CancellationToken ct)
	{
		return context.TelegramBotMembers
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId)
			.OrderBy(x => x.Created)
			.ThenBy(x => x.DisplayName)
			.Select(x => new BotMemberDetails(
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
					.OrderBy(s => s.Schedule.Name)
					.Select(s => new BotMemberScheduleView(
						s.Id,
						x.Id,
						x.DisplayName,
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

	public Task<BotMemberDetails?> GetBotMemberAsync(Guid botId, Guid memberId, CancellationToken ct)
	{
		return context.TelegramBotMembers
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId && x.Id == memberId)
			.Select(x => new BotMemberDetails(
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
					.OrderBy(s => s.Schedule.Name)
					.Select(s => new BotMemberScheduleView(
						s.Id,
						x.Id,
						x.DisplayName,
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

	public async Task<BotCreateMemberOutcome> CreateBotMemberAsync(
		Guid botId,
		string displayName,
		long? chatId,
		string? inviteToken,
		DateTimeOffset? inviteExpiresAt,
		CancellationToken ct
	)
	{
		if (chatId.HasValue)
		{
			var duplicate = await context.TelegramBotMembers
				.AsNoTracking()
				.AnyAsync(x => x.TelegramBotId == botId && x.ChatId == chatId.Value, ct);
			if (duplicate)
			{
				return BotCreateMemberOutcome.Duplicate();
			}
		}

		var memberId = guidFactory.New();
		var entity = new TelegramBotMember
		{
			Id = memberId,
			TelegramBotId = botId,
			DisplayName = displayName,
			ChatId = chatId,
			InviteToken = inviteToken,
			InviteExpiresAt = inviteExpiresAt,
			IsActive = true,
			RepostPoolAccess = BotRepostPoolAccess.None
		};

		await context.TelegramBotMembers.AddAsync(entity, ct);
		await context.SaveChangesAsync(ct);
		return BotCreateMemberOutcome.Success(memberId);
	}

	public async Task<bool> UpdateBotMemberDisplayNameAsync(
		Guid botId,
		Guid memberId,
		string displayName,
		CancellationToken ct
	)
	{
		var member = await context.TelegramBotMembers
			.FirstOrDefaultAsync(x => x.TelegramBotId == botId && x.Id == memberId, ct);
		if (member is null)
		{
			return false;
		}

		member.DisplayName = displayName;
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<(bool Found, long? ChatId)> SetBotMemberActiveAsync(
		Guid botId,
		Guid memberId,
		bool isActive,
		CancellationToken ct
	)
	{
		var member = await context.TelegramBotMembers
			.FirstOrDefaultAsync(x => x.TelegramBotId == botId && x.Id == memberId, ct);
		if (member is null)
		{
			return (false, null);
		}

		member.IsActive = isActive;
		await context.SaveChangesAsync(ct);
		return (true, member.ChatId);
	}

	public async Task<bool> SetBotMemberRepostPoolAccessAsync(
		Guid botId,
		Guid memberId,
		BotRepostPoolAccess access,
		CancellationToken ct
	)
	{
		var member = await context.TelegramBotMembers
			.FirstOrDefaultAsync(x => x.TelegramBotId == botId && x.Id == memberId, ct);
		if (member is null)
		{
			return false;
		}

		member.RepostPoolAccess = access;
		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<(bool Found, long? PreviousChatId)> RegenerateBotMemberInviteAsync(
		Guid botId,
		Guid memberId,
		string inviteToken,
		DateTimeOffset inviteExpiresAt,
		bool resetBinding,
		CancellationToken ct
	)
	{
		var member = await context.TelegramBotMembers
			.FirstOrDefaultAsync(x => x.TelegramBotId == botId && x.Id == memberId, ct);
		if (member is null)
		{
			return (false, null);
		}

		var previousChatId = member.ChatId;
		if (resetBinding)
		{
			member.ChatId = null;
			member.TelegramUsername = null;
			member.TelegramFirstName = null;
			member.ActivatedAt = null;
		}

		member.InviteToken = inviteToken;
		member.InviteExpiresAt = inviteExpiresAt;
		await context.SaveChangesAsync(ct);
		return (true, resetBinding ? previousChatId : null);
	}

	public async Task<(bool Found, long? ChatId)> DeleteBotMemberAsync(
		Guid botId,
		Guid memberId,
		CancellationToken ct
	)
	{
		var member = await context.TelegramBotMembers
			.Include(x => x.Schedules)
			.FirstOrDefaultAsync(x => x.TelegramBotId == botId && x.Id == memberId, ct);
		if (member is null)
		{
			return (false, null);
		}

		var chatId = member.ChatId;
		if (member.Schedules.Count > 0)
		{
			context.TelegramBotMemberSchedules.RemoveRange(member.Schedules);
		}

		context.TelegramBotMembers.Remove(member);
		await context.SaveChangesAsync(ct);
		return (true, chatId);
	}

	public Task<BotMemberScheduleView?> GetBotMemberScheduleAsync(
		Guid botId,
		Guid memberScheduleId,
		CancellationToken ct
	)
	{
		return context.TelegramBotMemberSchedules
			.AsNoTracking()
			.Where(x => x.Id == memberScheduleId
			            && x.TelegramBotMember.TelegramBotId == botId
			            && x.Schedule.Deleted == null)
			.Select(s => new BotMemberScheduleView(
				s.Id,
				s.TelegramBotMemberId,
				s.TelegramBotMember.DisplayName,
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
			.FirstOrDefaultAsync(ct);
	}

	public async Task<Guid?> GrantBotMemberScheduleAsync(
		Guid botId,
		Guid memberId,
		Guid scheduleId,
		BotSchedulePermissions permissions,
		CancellationToken ct
	)
	{
		var memberExists = await context.TelegramBotMembers
			.AsNoTracking()
			.AnyAsync(x => x.Id == memberId && x.TelegramBotId == botId, ct);
		var scheduleExists = await context.Schedules
			.AsNoTracking()
			.AnyAsync(x => x.Id == scheduleId && x.TelegramBotId == botId, ct);

		if (!memberExists || !scheduleExists)
		{
			return null;
		}

		var existing = await context.TelegramBotMemberSchedules
			.FirstOrDefaultAsync(x => x.TelegramBotMemberId == memberId && x.ScheduleId == scheduleId, ct);
		if (existing is not null)
		{
			return existing.Id;
		}

		var normalized = permissions.Normalize();
		var entity = new TelegramBotMemberSchedule
		{
			Id = guidFactory.New(),
			TelegramBotMemberId = memberId,
			ScheduleId = scheduleId,
			CanAddPosts = normalized.CanAddPosts,
			RequireModeration = normalized.RequireModeration,
			CanEditPostContent = normalized.CanEditPostContent,
			CanEditPostTime = normalized.CanEditPostTime,
			CanDeletePosts = normalized.CanDeletePosts,
			CanApprovePosts = normalized.CanApprovePosts,
			CanPublishNow = normalized.CanPublishNow,
			CanManageScheduleGrid = normalized.CanManageScheduleGrid,
			CanManageChannelSettings = normalized.CanManageChannelSettings
		};

		await context.TelegramBotMemberSchedules.AddAsync(entity, ct);
		await context.SaveChangesAsync(ct);
		return entity.Id;
	}

	public async Task<bool> UpdateBotMemberSchedulePermissionsAsync(
		Guid botId,
		Guid memberScheduleId,
		BotSchedulePermissions permissions,
		CancellationToken ct
	)
	{
		var entity = await context.TelegramBotMemberSchedules
			.FirstOrDefaultAsync(x => x.Id == memberScheduleId && x.TelegramBotMember.TelegramBotId == botId, ct);
		if (entity is null)
		{
			return false;
		}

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

		await context.SaveChangesAsync(ct);
		return true;
	}

	public async Task<Guid?> RevokeBotMemberScheduleAsync(
		Guid botId,
		Guid memberScheduleId,
		CancellationToken ct
	)
	{
		var entity = await context.TelegramBotMemberSchedules
			.FirstOrDefaultAsync(x => x.Id == memberScheduleId && x.TelegramBotMember.TelegramBotId == botId, ct);
		if (entity is null)
		{
			return null;
		}

		var memberId = entity.TelegramBotMemberId;
		context.TelegramBotMemberSchedules.Remove(entity);
		await context.SaveChangesAsync(ct);
		return memberId;
	}

	private static BotActor BuildMemberActor(TelegramBotMember member, long chatId)
	{
		var map = member.Schedules.ToDictionary(
			s => s.ScheduleId,
			s => new BotSchedulePermissions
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
			}.Normalize());

		return new BotActor(chatId, false, member.Id, member.RepostPoolAccess, map);
	}

	private List<MessageFile> BuildMessageFiles(Guid messageId, IReadOnlyList<BotInboxMediaItem> media)
	{
		List<MessageFile> messageFiles = [];
		var order = 0;

		foreach (var item in media)
		{
			var mainFileId = guidFactory.New();
			messageFiles.Add(new MessageFile
			{
				Id = mainFileId,
				MessageId = messageId,
				TgFileId = item.TgFileId,
				ContentType = item.MimeType,
				FileType = item.IsVideo ? FileTypes.Video : FileTypes.Photo,
				ParentFileId = null,
				Order = order++,
				Duration = item.Duration
			});

			if (!string.IsNullOrWhiteSpace(item.ThumbnailTgFileId))
			{
				messageFiles.Add(new MessageFile
				{
					Id = guidFactory.New(),
					MessageId = messageId,
					TgFileId = item.ThumbnailTgFileId,
					ContentType = "image/jpeg",
					FileType = FileTypes.Thumbnail,
					ParentFileId = mainFileId,
					Order = 0
				});
			}
		}

		return messageFiles;
	}
}
