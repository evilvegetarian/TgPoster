using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Messages.CreateMessagesFromFiles;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Storage.Data.Enum;
using TgPoster.Storage.Mapper;

namespace TgPoster.Storage.Storages;

internal sealed class CreateMessagesFromFilesUseCaseStorage(PosterContext context, GuidFactory guidFactory)
	: ICreateMessagesFromFilesUseCaseStorage
{
	public Task<TelegramBotDto?> GetTelegramBotAsync(Guid scheduleId, Guid userId, CancellationToken ct)
	{
		return context.Schedules
			.Include(x => x.TelegramBot)
			.Where(x => x.Id == scheduleId)
			.Where(x => x.TelegramBot.OwnerId == userId)
			.Select(x => new TelegramBotDto
			{
				ApiTelegram = x.TelegramBot.ApiTelegram,
				ChatId = x.TelegramBot.ChatId
			}).FirstOrDefaultAsync(ct);
	}

	public Task<List<DateTimeOffset>> GetExistMessageTimePostingAsync(Guid scheduleId, CancellationToken ct)
	{
		return context.Messages
			.Where(x => x.ScheduleId == scheduleId)
			.Where(x => x.TimePosting > DateTimeOffset.UtcNow)
			.Where(x => x.Status == MessageStatus.Register)
			.Select(x => x.TimePosting)
			.ToListAsync(ct);
	}

	public Task<Dictionary<DayOfWeek, List<TimeOnly>>> GetScheduleTimeAsync(Guid scheduleId, CancellationToken ct)
	{
		return context.Days
			.Where(x => x.ScheduleId == scheduleId)
			.ToDictionaryAsync(x => x.DayOfWeek, x => x.TimePostings.ToList(), ct);
	}

	public Task<int> GetTimeJitterMinutesAsync(Guid scheduleId, CancellationToken ct)
	{
		return context.Schedules
			.Where(x => x.Id == scheduleId)
			.Select(x => x.TimeJitterMinutes)
			.FirstOrDefaultAsync(ct);
	}

	public async Task<List<Guid>> CreateMessagesAsync(
		Guid scheduleId,
		List<MediaFileResult> files,
		List<DateTimeOffset> postingTime,
		CancellationToken ct
	)
	{
		List<Guid> createdIds = [];
		var translation = await context.Schedules.Where(s => s.Id == scheduleId)
			.Select(s => new { s.TranslationLanguage, s.TranslationSeparator }).FirstAsync(ct);
		for (var i = 0; i < files.Count; i++)
		{
			var messageId = guidFactory.New();
			var file = files[i];

			var messageFiles = file.ToEntity(messageId, 0);
			var message = new Message
			{
				Id = messageId,
				ScheduleId = scheduleId,
				TranslationLanguage = translation.TranslationLanguage,
				TranslationSeparator = translation.TranslationLanguage is null ? null : translation.TranslationSeparator,
				Status = MessageStatus.Register,
				TimePosting = postingTime[i],
				IsTextMessage = false,
				MessageFiles = messageFiles
			};

			await context.Messages.AddAsync(message, ct);
			createdIds.Add(messageId);
		}

		await context.SaveChangesAsync(ct);
		return createdIds;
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
}