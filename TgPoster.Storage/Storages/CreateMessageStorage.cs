using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Messages.CreateMessage;
using TgPoster.API.Domain.UseCases.Messages.CreateMessagesFromFiles;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Storage.Mapper;

namespace TgPoster.Storage.Storages;

internal sealed class CreateMessageStorage(PosterContext context, GuidFactory guidFactory) : ICreateMessageStorage
{
	public Task<bool> ExistScheduleAsync(Guid userId, Guid scheduleId, CancellationToken ct)
	{
		return context.Schedules.AnyAsync(x => x.UserId == userId && x.Id == scheduleId, ct);
	}

	public Task<bool> NeedsTranslationAsync(Guid messageId, Guid userId, CancellationToken ct) =>
		context.Messages.AnyAsync(m => m.Id == messageId && m.Schedule.UserId == userId
			&& m.TranslationStatus == MessageTranslationStatus.Pending, ct);

	public Task<TelegramBotDto?> GetTelegramBotAsync(Guid scheduleId, Guid userId, CancellationToken ct)
	{
		return context.Schedules
			.Include(x => x.TelegramBot)
			.Where(x => x.UserId == userId && x.Id == scheduleId)
			.Select(x => new TelegramBotDto
			{
				ApiTelegram = x.TelegramBot.ApiTelegram,
				ChatId = x.TelegramBot.ChatId
			}).FirstOrDefaultAsync(ct);
	}

	public async Task<Guid> CreateMessagesAsync(
		Guid scheduleId,
		string? text,
		DateTimeOffset time,
		List<MediaFileResult> files,
		bool crossPostEnabled,
		CrossPostFormat? crossPostFormat,
		CancellationToken ct
	)
	{
		var messageId = guidFactory.New();
		var translation = await context.Schedules.Where(s => s.Id == scheduleId)
			.Select(s => new { s.TranslationLanguage, s.TranslationSeparator }).FirstAsync(ct);

		var message = new Message
		{
			Id = messageId,
			ScheduleId = scheduleId,
			TimePosting = time,
			TextMessage = text,
			TranslationLanguage = translation.TranslationLanguage,
			TranslationSeparator = translation.TranslationLanguage is null ? null : translation.TranslationSeparator,
			IsTextMessage = text.IsTextMessage(),
			CrossPostEnabled = crossPostEnabled,
			CrossPostFormat = crossPostFormat
		};
		message.ResetTranslation();
		var messageFiles = files.SelectMany((file, index) => file.ToEntity(messageId, index)).ToList();
		await context.Messages.AddAsync(message, ct);
		await context.MessageFiles.AddRangeAsync(messageFiles, ct);
		await context.SaveChangesAsync(ct);
		return messageId;
	}
}