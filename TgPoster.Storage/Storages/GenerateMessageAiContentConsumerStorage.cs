using Microsoft.EntityFrameworkCore;
using Shared.AiContent;
using Shared.Enums;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Storage.Data.Enum;
using TgPoster.Worker.Domain.UseCases.GenerateMessageAiContentConsumer;

namespace TgPoster.Storage.Storages;

internal sealed class GenerateMessageAiContentConsumerStorage(PosterContext context)
	: IGenerateMessageAiContentConsumerStorage
{
	public Task<MessageAiGenerationContextDto?> GetMessageContextAsync(Guid messageId, CancellationToken ct) =>
		context.Messages
			.AsNoTracking()
			.Where(m => m.Id == messageId)
			.Select(m => new MessageAiGenerationContextDto(
				m.Id,
				m.Status == MessageStatus.Register,
				m.TextMessage,
				m.ChannelParsingSetting != null && m.ChannelParsingSetting.UseAiForPosts,
				m.Schedule.TelegramBot.ApiTelegram,
				m.Schedule.OpenRouterSetting != null ? m.Schedule.OpenRouterSetting.Model : null,
				m.Schedule.OpenRouterSetting != null ? m.Schedule.OpenRouterSetting.TokenHash : null,
				m.Schedule.PromptSetting != null
					? new AiPromptProfile(
						m.Schedule.PromptSetting.Topic,
						m.Schedule.PromptSetting.TextPrompt,
						m.Schedule.PromptSetting.PicturePrompt,
						m.Schedule.PromptSetting.VideoPrompt)
					: AiPromptProfile.Empty,
				m.MessageFiles
					.Where(f => f.ParentFileId == null)
					.OrderBy(f => f.Order)
					.Select(f => new MessageAiMediaFileDto(
						f.TgFileId,
						f.ContentType,
						f.FileType == FileTypes.Video || f.FileType == FileTypes.VideoClip,
						f.Thumbnails.Select(t => t.TgFileId).ToList()))
					.ToList(),
				m.TranslationLanguage))
			.FirstOrDefaultAsync(ct);

	public Task<PendingTranslation?> GetPendingTranslationAsync(Guid messageId, CancellationToken ct) =>
		context.Messages
			.Where(m => m.Id == messageId && m.TranslationStatus == MessageTranslationStatus.Pending
			            && m.TextMessage != null && m.TranslationLanguage != null
			            && (m.Status == MessageStatus.Register || m.Status == MessageStatus.InHandle
			                || m.Status == MessageStatus.Error))
			.Select(m => new PendingTranslation(
				m.Id, m.ScheduleId, m.TextMessage!, m.TranslationLanguage!,
				m.Schedule.OpenRouterSetting != null ? m.Schedule.OpenRouterSetting.Model : null,
				m.Schedule.OpenRouterSetting != null ? m.Schedule.OpenRouterSetting.TokenHash : null))
			.FirstOrDefaultAsync(ct);

	public Task SaveTranslationIfUnchangedAsync(
		PendingTranslation source, string? translation, MessageTranslationStatus status, CancellationToken ct)
	{
		return context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
		{
			await using var transaction = await context.Database.BeginTransactionAsync(ct);
			var message = await context.Messages
				.FromSql($"SELECT * FROM \"Messages\" WHERE \"Id\" = {source.MessageId} FOR UPDATE")
				.FirstOrDefaultAsync(m => m.ScheduleId == source.ScheduleId && m.TextMessage == source.Text
					&& m.TranslationLanguage == source.Language && m.TranslationStatus == MessageTranslationStatus.Pending
					&& (m.Status == MessageStatus.Register || m.Status == MessageStatus.InHandle
						|| m.Status == MessageStatus.Error), ct);
			if (message is null)
				return;

			message.TranslatedText = translation;
			message.TranslationStatus = status;
			await context.SaveChangesAsync(ct);
			await transaction.CommitAsync(ct);
		});
	}

	public async Task<bool> SaveGeneratedTextIfUnchangedAsync(
		Guid messageId,
		string? expectedOriginalText,
		string generatedText,
		CancellationToken ct
	)
	{
		var message = await context.Messages.FirstOrDefaultAsync(x => x.Id == messageId, ct);
		if (message is null
		    || message.Status != MessageStatus.Register
		    || message.TranslationStatus is MessageTranslationStatus.Ready or MessageTranslationStatus.Skipped
		    || !string.Equals(message.TextMessage, expectedOriginalText, StringComparison.Ordinal))
		{
			return false;
		}

		message.TextMessage = generatedText;
		message.ResetTranslation();
		message.IsTextMessage = generatedText.IsTextMessage();
		await context.SaveChangesAsync(ct);
		return true;
	}
}
