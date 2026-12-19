using MediatR;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.AiContent;
using Shared.OpenRouter;
using Shared.Telegram;
using Shared.Utilities;
using Shared.Video;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.Extensions;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Messages.GenerateAiContent;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Messages.PreviewAiContent;

internal sealed class PreviewAiContentUseCase(
	IPreviewAiContentStorage storage,
	IOpenRouterClient openRouterClient,
	ICryptoAES crypto,
	ITelegramService telegramService,
	TelegramTokenService tokenService,
	TelegramBotManager botManager,
	VideoService videoService,
	OpenRouterOptions options,
	IIdentityProvider identity
) : IRequestHandler<PreviewAiContentCommand, GenerateAiContentResponse>
{
	private const int VideoPreviewCount = 3;
	private const int VideoPreviewWidth = 512;

	public async Task<GenerateAiContentResponse> Handle(PreviewAiContentCommand request, CancellationToken ct)
	{
		var userId = identity.Current.UserId;
		if (!await storage.ExistScheduleAsync(request.ScheduleId, userId, ct))
		{
			throw new ScheduleNotFoundException(request.ScheduleId);
		}

		var openRouter = await storage.GetOpenRouterByScheduleAsync(request.ScheduleId, userId, ct);
		if (openRouter is null)
		{
			throw new OpenRouterSettingNotFoundException();
		}

		var promptSetting = await storage.GetPromptSettingByScheduleAsync(request.ScheduleId, ct);
		var profile = promptSetting is null
			? AiPromptProfile.Empty
			: new AiPromptProfile(
				promptSetting.Topic,
				promptSetting.TextPrompt,
				promptSetting.PhotoPrompt,
				promptSetting.VideoPrompt);

		if (!profile.HasAnyInstruction
		    && string.IsNullOrWhiteSpace(request.Topic)
		    && string.IsNullOrWhiteSpace(request.TextMessage)
		    && request.ExistingFileIds.Count == 0
		    && request.Files.Count == 0)
		{
			throw new PromptGenerationException("Укажите тему поста, текст, медиафайл или настройте промпты расписания");
		}

		List<AiMediaAttachment> attachments = [];
		var videoIndex = 1;
		var hasVideoWithoutPreviews = false;
		var hasAnyMedia = false;

		if (request.MessageId is { } messageId && request.ExistingFileIds.Count > 0)
		{
			var existingFiles = await storage.GetMessageFilesAsync(
				messageId, request.ScheduleId, userId, request.ExistingFileIds, ct);
			if (existingFiles.Count > 0)
			{
				var (botToken, _) = await tokenService.GetTokenByScheduleIdAsync(request.ScheduleId, ct);
				var bot = botManager.GetClient(botToken);
				foreach (var file in existingFiles)
				{
					hasAnyMedia = true;
					var isVideo = file.ContentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase);
					if (file.Previews.Count > 0)
					{
						foreach (var preview in file.Previews)
						{
							var bytes = await telegramService.GetByteFileAsync(bot, preview.TgFileId, ct);
							attachments.Add(new AiMediaAttachment(
								true, videoIndex, openRouterClient.ToLocalImageDataUrl(bytes)));
						}

						videoIndex++;
					}
					else if (isVideo)
					{
						hasVideoWithoutPreviews = true;
					}
					else
					{
						var bytes = await telegramService.GetByteFileAsync(bot, file.TgFileId, ct);
						attachments.Add(new AiMediaAttachment(
							false, 0, openRouterClient.ToLocalImageDataUrl(bytes, file.ContentType)));
					}
				}
			}
		}

		foreach (var file in request.Files)
		{
			var fileType = file.GetFileType();
			if (fileType == FileTypes.Image)
			{
				hasAnyMedia = true;
				await using var ms = new MemoryStream();
				await file.CopyToAsync(ms, ct);
				attachments.Add(new AiMediaAttachment(
					false, 0, openRouterClient.ToLocalImageDataUrl(ms.ToArray(), file.ContentType)));
			}
			else if (fileType == FileTypes.Video)
			{
				hasAnyMedia = true;
				await using var ms = new MemoryStream();
				await file.CopyToAsync(ms, ct);
				var screenshots = await videoService.ExtractScreenshotsAsync(ms, VideoPreviewCount, VideoPreviewWidth);
				try
				{
					foreach (var screenshot in screenshots)
					{
						attachments.Add(new AiMediaAttachment(
							true, videoIndex, openRouterClient.ToLocalImageDataUrl(screenshot.ToArray())));
					}
				}
				finally
				{
					foreach (var screenshot in screenshots)
					{
						await screenshot.DisposeAsync();
					}
				}

				videoIndex++;
			}
		}

		var apiKey = crypto.Decrypt(options.SecretKey, openRouter.Token);
		var messages = AiPostPromptComposer.BuildMessages(new AiPostGenerationInput(
			profile,
			request.TextMessage,
			request.Topic,
			attachments,
			hasVideoWithoutPreviews));

		var response = await openRouterClient.SendMessageRawAsync(apiKey, openRouter.Model, messages, ct);
		var rawContent = string.Join(' ', response.Choices.Select(x => x.Message.Content));

		return new GenerateAiContentResponse
		{
			Content = AiPostPromptComposer.SanitizeOutput(rawContent, hasAnyMedia)
		};
	}
}
