using Microsoft.EntityFrameworkCore;
using Shared.Enums;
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
			.Select(x => new BotPollingTarget(x.Id, x.ApiTelegram, x.ChatId, x.Name))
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

	public async Task<BotInboxSettingsDto> GetSettingsAsync(Guid botId, CancellationToken ct)
	{
		var settings = await context.TelegramBotInboxSettings
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId)
			.Select(x => new BotInboxSettingsDto(
				x.ActiveScheduleId,
				x.RemoveText,
				x.RemoveLinks,
				x.RemoveMentions,
				x.RemoveHashtags,
				x.RemoveMedia,
				x.StripFormatting))
			.FirstOrDefaultAsync(ct);

		return settings ?? BotInboxSettingsDto.Default;
	}

	public async Task<BotInboxSettingsDto> SaveSettingsAsync(
		Guid botId,
		BotInboxSettingsDto settings,
		CancellationToken ct
	)
	{
		var entity = await context.TelegramBotInboxSettings
			.FirstOrDefaultAsync(x => x.TelegramBotId == botId, ct);

		if (entity is null)
		{
			entity = new TelegramBotInboxSettings
			{
				Id = guidFactory.New(),
				TelegramBotId = botId
			};
			await context.TelegramBotInboxSettings.AddAsync(entity, ct);
		}

		entity.ActiveScheduleId = settings.ActiveScheduleId;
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

	public async Task<Guid> CreateMessageAsync(
		Guid scheduleId,
		string? text,
		DateTimeOffset timePosting,
		IReadOnlyList<BotInboxMediaItem> media,
		CancellationToken ct
	)
	{
		var messageId = guidFactory.New();
		var messageFiles = new List<MessageFile>();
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

		var message = new Message
		{
			Id = messageId,
			ScheduleId = scheduleId,
			TextMessage = text,
			IsTextMessage = text.IsTextMessage(),
			IsVerified = true,
			Status = MessageStatus.Register,
			CrossPostEnabled = true,
			TimePosting = timePosting,
			MessageFiles = messageFiles
		};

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
}
