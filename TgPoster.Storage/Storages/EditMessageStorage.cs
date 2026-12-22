using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Messages.EditMessage;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Enum;
using TgPoster.Storage.Mapper;

namespace TgPoster.Storage.Storages;

internal sealed class EditMessageStorage(PosterContext context) : IEditMessageStorage
{
	public Task<EditMessageInfo?> GetMessageAsync(Guid messageId, Guid userId, CancellationToken ct)
	{
		return context.Messages
			.Where(m => m.Id == messageId)
			.Where(x => x.Schedule.UserId == userId)
			.Select(m => new EditMessageInfo
			{
				ScheduleId = m.ScheduleId,
				ChannelId = m.Schedule.ChannelId,
				TimePosting = m.TimePosting,
				IsPublished = m.Status == MessageStatus.Send,
				Text = m.TextMessage,
				TranslationLanguage = m.TranslationLanguage,
				TranslationSeparator = m.TranslationSeparator,
				TranslatedText = m.TranslatedText,
				TranslationStatus = m.TranslationStatus,
				Signature = m.Schedule.SignatureEnabled ? m.Schedule.SignatureFooter : null,
				FileIds = m.MessageFiles
					.Where(f => f.ParentFileId == null)
					.OrderBy(f => f.Order)
					.Select(f => f.Id)
					.ToList(),
				TelegramMessageIds = m.TelegramMessageIds,
				TelegramTextMessageId = m.TelegramTextMessageId
			})
			.FirstOrDefaultAsync(ct);
	}

	public async Task UpdateMessageAsync(
		EditMessageCommand messageDto,
		List<MediaFileResult> newMediaFiles,
		CancellationToken ct
	)
	{
		var message = await context.Messages
			.Include(m => m.MessageFiles)
			.FirstOrDefaultAsync(m => m.Id == messageDto.Id, ct);

		if (message!.Status == MessageStatus.InHandle && message.TimePosting != messageDto.TimePosting)
			message.Status = MessageStatus.Register;

		var changed = message.TextMessage?.ReplaceLineEndings("\n") != messageDto.Text?.ReplaceLineEndings("\n");
		if (changed)
			message.TextMessage = messageDto.Text;

		if (message.TranslationLanguage is not null)
		{
			if (messageDto.TranslatedText is { } translation)
			{
				message.TranslatedText = translation.Length == 0 ? null : translation;
				context.Entry(message).Property(m => m.TranslatedText).IsModified = true;
				message.TranslationStatus = translation.Length == 0
					? MessageTranslationStatus.Skipped
					: MessageTranslationStatus.Ready;
			}
			else if (changed && (message.Status != MessageStatus.Send || string.IsNullOrWhiteSpace(messageDto.Text)))
			{
				message.ResetTranslation();
				context.Entry(message).Property(m => m.TranslatedText).IsModified = true;
				context.Entry(message).Property(m => m.TranslationStatus).IsModified = true;
			}
		}
		message.TimePosting = messageDto.TimePosting;
		message.ScheduleId = messageDto.ScheduleId;

		if (messageDto.CrossPostEnabled is not null)
		{
			message.CrossPostEnabled = messageDto.CrossPostEnabled.Value;
		}

		if (messageDto.CrossPostFormat is not null)
		{
			message.CrossPostFormat = messageDto.CrossPostFormat == MessageCrossPostFormat.Inherit
				? null
				: (CrossPostFormat)(int)messageDto.CrossPostFormat.Value;
		}

		var filesToKeep = message.MessageFiles
			.Where(f => messageDto.Files.Contains(f.Id)
			            || (f.ParentFileId.HasValue && messageDto.Files.Contains(f.ParentFileId.Value)))
			.ToList();

		var filesToRemove = message.MessageFiles.Except(filesToKeep).ToList();
		foreach (var file in filesToRemove)
		{
			context.MessageFiles.Remove(file);
		}

		message.MessageFiles = filesToKeep;

		var existingOrder = filesToKeep.Where(x => x.ParentFileId == null).Max(x => (int?)x.Order) ?? -1;
		var newMediaFilesList = newMediaFiles
			.SelectMany((file, index) => file.ToEntity(messageDto.Id, existingOrder + 1 + index)).ToList();

		foreach (var file in newMediaFilesList)
		{
			message.MessageFiles.Add(file);
		}

		await context.SaveChangesAsync(ct);
	}
}
