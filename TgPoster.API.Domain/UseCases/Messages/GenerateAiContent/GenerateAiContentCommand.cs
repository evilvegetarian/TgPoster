using MediatR;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.AiContent;
using Shared.OpenRouter;
using Shared.Telegram;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.Services;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Messages.GenerateAiContent;

public record GenerateAiContentCommand(Guid MessageId) : IRequest<GenerateAiContentResponse>;

internal class GenerateAiContentHandler(
	IGenerateAiContentStorage storage,
	IOpenRouterClient client,
	ICryptoAES crypto,
	ITelegramService service,
	TelegramTokenService tokenService,
	TelegramBotManager botManager,
	OpenRouterOptions options,
	IIdentityProvider identity)
	: IRequestHandler<GenerateAiContentCommand, GenerateAiContentResponse>
{
	public async Task<GenerateAiContentResponse> Handle(GenerateAiContentCommand request, CancellationToken ct)
	{
		var userId = identity.Current.UserId;
		var messageDto = await storage.GetMessageAsync(request.MessageId, userId, ct);
		if (messageDto is null)
		{
			throw new MessageNotFoundException(request.MessageId);
		}

		var openApiToken = await storage.GetOpenRouterAsync(request.MessageId, userId, ct);
		if (openApiToken is null)
		{
			throw new OpenRouterSettingNotFoundException();
		}

		var token = crypto.Decrypt(options.SecretKey, openApiToken.Token);
		var tk = await tokenService.GetTokenByScheduleIdAsync(openApiToken.ScheduleId, ct);
		var bot = botManager.GetClient(tk.token);
		var prompt = await storage.GetPromptSettingsAsync(openApiToken.ScheduleId, ct);

		var profile = prompt is null
			? AiPromptProfile.Empty
			: new AiPromptProfile(prompt.Topic, prompt.TextPrompt, prompt.PhotoPrompt, prompt.VideoPrompt);

		List<AiMediaAttachment> attachments = [];
		var videoIndex = 1;
		var hasVideoWithoutPreviews = false;

		foreach (var file in messageDto.Files)
		{
			var isVideo = file.ContentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase);
			if (file.Previews.Count > 0)
			{
				foreach (var preview in file.Previews)
				{
					var bytes = await service.GetByteFileAsync(bot, preview.TgFileId, ct);
					attachments.Add(new AiMediaAttachment(true, videoIndex, client.ToLocalImageDataUrl(bytes)));
				}

				videoIndex++;
			}
			else if (isVideo)
			{
				hasVideoWithoutPreviews = true;
			}
			else
			{
				var bytes = await service.GetByteFileAsync(bot, file.TgFileId, ct);
				attachments.Add(new AiMediaAttachment(false, 0, client.ToLocalImageDataUrl(bytes, file.ContentType)));
			}
		}

		var messages = AiPostPromptComposer.BuildMessages(new AiPostGenerationInput(
			profile,
			messageDto.TextMessage,
			null,
			attachments,
			hasVideoWithoutPreviews));

		var response = await client.SendMessageRawAsync(token, openApiToken.Model, messages, ct);
		var rawContent = string.Join(' ', response.Choices.Select(x => x.Message.Content));
		var hasAnyMedia = messageDto.Files.Count > 0;

		return new GenerateAiContentResponse
		{
			Content = AiPostPromptComposer.SanitizeOutput(rawContent, hasAnyMedia)
		};
	}
}