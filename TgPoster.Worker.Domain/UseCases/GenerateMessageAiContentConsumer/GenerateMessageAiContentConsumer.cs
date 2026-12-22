using MassTransit;
using Microsoft.Extensions.Logging;
using Security.Cryptography;
using Shared.AiContent;
using Shared.Enums;
using Shared.OpenRouter;
using Shared.Telegram;
using Shared.Video;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;
using Telegram.Bot;
using TgPoster.Worker.Domain.ConfigModels;

namespace TgPoster.Worker.Domain.UseCases.GenerateMessageAiContentConsumer;

internal sealed class GenerateMessageAiContentConsumer(
	IGenerateMessageAiContentConsumerStorage storage,
	IOpenRouterClient openRouterClient,
	ICryptoAES cryptoAes,
	TelegramOptions telegramOptions,
	OpenRouterOptions openRouterOptions,
	TelegramBotManager botManager,
	VideoService videoService,
	ILogger<GenerateMessageAiContentConsumer> logger
) : IConsumer<GenerateMessageAiContentContract>, IConsumer<TranslateMessageContract>
{
	private const int MaxImageSize = 768;
	private const int JpegQuality = 82;
	private const int MaxVideoPreviews = 3;
	private const int VideoPreviewWidth = 512;
	private const long MaxVideoDownloadBytes = 20 * 1024 * 1024;

	public async Task Consume(ConsumeContext<GenerateMessageAiContentContract> context)
	{
		var ct = context.CancellationToken;
		var messageId = context.Message.MessageId;
		var messageContext = await storage.GetMessageContextAsync(messageId, ct);
		if (messageContext is null)
			return;

		if (messageContext.IsPending)
			await GenerateAsync(messageContext, ct);

		if (messageContext.TranslationLanguage is not null)
			await TranslateAsync(messageId, ct);
	}

	public Task Consume(ConsumeContext<TranslateMessageContract> context) =>
		TranslateAsync(context.Message.MessageId, context.CancellationToken);

	private async Task TranslateAsync(Guid messageId, CancellationToken ct)
	{
		var source = await storage.GetPendingTranslationAsync(messageId, ct);
		if (source is null)
			return;

		var status = MessageTranslationStatus.Failed;
		string? translated = null;
		if (!string.IsNullOrWhiteSpace(source.Model) && !string.IsNullOrWhiteSpace(source.EncryptedToken)
		    && !string.IsNullOrWhiteSpace(openRouterOptions.SecretKey))
		{
			try
			{
				var key = cryptoAes.Decrypt(openRouterOptions.SecretKey, source.EncryptedToken);
				var messages = AiPostPromptComposer.BuildTranslationMessages(source.Text, source.Language);
				var response = await openRouterClient.SendMessageRawAsync(key, source.Model, messages, ct);
				var choice = response.Choices.FirstOrDefault();
				if (choice?.FinishReason == "stop")
				{
					translated = AiPostPromptComposer.ReadTranslation(source.Text, choice.Message.Content?.ToString());
					status = translated is null ? MessageTranslationStatus.Skipped : MessageTranslationStatus.Ready;
				}
			}
			catch (Exception ex) when (!ct.IsCancellationRequested)
			{
				logger.LogWarning(ex, "Не удалось перевести сообщение {MessageId}", messageId);
			}
		}

		await storage.SaveTranslationIfUnchangedAsync(source, translated, status, ct);
	}

	private async Task GenerateAsync(MessageAiGenerationContextDto messageContext, CancellationToken ct)
	{
		var messageId = messageContext.MessageId;

		if (string.IsNullOrWhiteSpace(openRouterOptions.SecretKey))
		{
			logger.LogWarning(
				"Ключ OpenRouterOptions:SecretKey не задан, пропускаем фоновую генерацию текста для сообщения {MessageId}",
				messageId);
			return;
		}

		if (string.IsNullOrWhiteSpace(messageContext.EncryptedOpenRouterToken)
		    || string.IsNullOrWhiteSpace(messageContext.OpenRouterModel))
		{
			return;
		}

		if (!messageContext.Profile.HasAnyInstruction && !messageContext.UseAiForPosts)
		{
			return;
		}

		try
		{
			var botToken = cryptoAes.Decrypt(telegramOptions.SecretKey, messageContext.EncryptedBotToken);
			var openRouterApiKey = cryptoAes.Decrypt(
				openRouterOptions.SecretKey,
				messageContext.EncryptedOpenRouterToken);
			var bot = botManager.GetClient(botToken);

			var (attachments, hasVideoWithoutPreviews) = await LoadAttachmentsAsync(
				bot, messageContext.Files, ct);
			var hasAnyMedia = messageContext.Files.Count > 0;

			var messages = AiPostPromptComposer.BuildMessages(new AiPostGenerationInput(
				messageContext.Profile,
				messageContext.TextMessage,
				null,
				attachments,
				hasVideoWithoutPreviews));

			var response = await openRouterClient.SendMessageRawAsync(
				openRouterApiKey,
				messageContext.OpenRouterModel,
				messages,
				ct);
			var rawContent = string.Join(' ', response.Choices.Select(x => x.Message.Content));
			var generated = AiPostPromptComposer.SanitizeOutput(rawContent, hasAnyMedia);
			if (string.IsNullOrWhiteSpace(generated))
			{
				logger.LogWarning("AI вернул пустой ответ для сообщения {MessageId}", messageId);
				return;
			}

			var saved = await storage.SaveGeneratedTextIfUnchangedAsync(
				messageId,
				messageContext.TextMessage,
				generated,
				ct);
			if (!saved)
			{
				logger.LogInformation(
					"Сгенерированный текст для сообщения {MessageId} не применён: пост уже изменён или отправлен",
					messageId);
			}
		}
		catch (Exception ex) when (!ct.IsCancellationRequested)
		{
			logger.LogError(ex, "Ошибка фоновой AI-генерации текста для сообщения {MessageId}", messageId);
		}
	}

	private async Task<(List<AiMediaAttachment> Attachments, bool HasVideoWithoutPreviews)> LoadAttachmentsAsync(
		TelegramBotClient bot,
		IReadOnlyList<MessageAiMediaFileDto> files,
		CancellationToken ct
	)
	{
		List<AiMediaAttachment> attachments = [];
		var videoIndex = 1;
		var hasVideoWithoutPreviews = false;

		foreach (var file in files)
		{
			if (file.IsVideo)
			{
				var addedForVideo = false;
				if (file.ThumbnailTgFileIds.Count > 0)
				{
					foreach (var thumbId in file.ThumbnailTgFileIds.Take(MaxVideoPreviews))
					{
						var dataUrl = await DownloadAndResizeImageAsync(bot, thumbId, ct);
						if (dataUrl is not null)
						{
							attachments.Add(new AiMediaAttachment(true, videoIndex, dataUrl));
							addedForVideo = true;
						}
					}
				}
				else
				{
					var extracted = await TryExtractVideoPreviewsAsync(bot, file.TgFileId, ct);
					foreach (var dataUrl in extracted)
					{
						attachments.Add(new AiMediaAttachment(true, videoIndex, dataUrl));
						addedForVideo = true;
					}
				}

				if (!addedForVideo)
				{
					hasVideoWithoutPreviews = true;
				}

				videoIndex++;
			}
			else
			{
				var dataUrl = await DownloadAndResizeImageAsync(bot, file.TgFileId, ct);
				if (dataUrl is not null)
				{
					attachments.Add(new AiMediaAttachment(false, 0, dataUrl));
				}
			}
		}

		return (attachments, hasVideoWithoutPreviews);
	}

	private async Task<string?> DownloadAndResizeImageAsync(
		TelegramBotClient bot,
		string tgFileId,
		CancellationToken ct
	)
	{
		await using var rawStream = new MemoryStream();
		await bot.GetInfoAndDownloadFile(tgFileId, rawStream, ct);
		if (rawStream.Length == 0)
		{
			return null;
		}

		rawStream.Position = 0;
		using var image = await Image.LoadAsync(rawStream, ct);
		image.Mutate(x => x.Resize(new ResizeOptions
		{
			Size = new Size(MaxImageSize, MaxImageSize),
			Mode = ResizeMode.Max
		}));

		await using var outStream = new MemoryStream();
		await image.SaveAsJpegAsync(outStream, new JpegEncoder { Quality = JpegQuality }, ct);
		return openRouterClient.ToLocalImageDataUrl(outStream.ToArray());
	}

	private async Task<List<string>> TryExtractVideoPreviewsAsync(
		TelegramBotClient bot,
		string tgFileId,
		CancellationToken ct
	)
	{
		var tgFile = await bot.GetFile(tgFileId, ct);
		if (tgFile.FileSize is null or <= 0 or > MaxVideoDownloadBytes || string.IsNullOrEmpty(tgFile.FilePath))
		{
			return [];
		}

		await using var videoStream = new MemoryStream();
		await bot.DownloadFile(tgFile.FilePath, videoStream, ct);
		var screenshots = await videoService.ExtractScreenshotsAsync(
			videoStream, MaxVideoPreviews, VideoPreviewWidth);
		try
		{
			return screenshots
				.Select(s => openRouterClient.ToLocalImageDataUrl(s.ToArray()))
				.ToList();
		}
		finally
		{
			foreach (var screenshot in screenshots)
			{
				await screenshot.DisposeAsync();
			}
		}
	}
}
