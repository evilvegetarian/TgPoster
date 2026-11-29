using Microsoft.EntityFrameworkCore;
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
			.Select(x => new BotInboxScheduleItem(x.Id, x.Name, x.ChannelName))
			.ToListAsync(ct);
	}

	public Task<BotInboxScheduleItem?> GetActiveScheduleAsync(Guid botId, Guid scheduleId, CancellationToken ct)
	{
		return context.Schedules
			.AsNoTracking()
			.Where(x => x.TelegramBotId == botId && x.Id == scheduleId && x.IsActive)
			.Select(x => new BotInboxScheduleItem(x.Id, x.Name, x.ChannelName))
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
}
