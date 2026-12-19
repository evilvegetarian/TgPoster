using MediatR;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.AiContent;
using Shared.Enums;
using Shared.OpenRouter;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.UseCases.PromptSetting.GeneratePromptSetting;

internal sealed class GeneratePromptSettingUseCase(
	IGeneratePromptSettingStorage storage,
	ITelegramMessageService tgMessages,
	IOpenRouterClient openRouterClient,
	ICryptoAES crypto,
	OpenRouterOptions options,
	IIdentityProvider identity
) : IRequestHandler<GeneratePromptSettingCommand, GeneratePromptSettingResponse>
{
	private const int MinSampleTextLength = 10;
	private const int MaxSampleTextLength = 700;
	private const int MaxHistoryFetchLimit = 80;

	public async Task<GeneratePromptSettingResponse> Handle(
		GeneratePromptSettingCommand request,
		CancellationToken ct
	)
	{
		var userId = identity.Current.UserId;
		if (!await storage.ExistScheduleAsync(request.ScheduleId, userId, ct))
		{
			throw new ScheduleNotFoundException(request.ScheduleId);
		}

		if (request.Source == PromptGenerationSource.TopicOnly && string.IsNullOrWhiteSpace(request.Topic))
		{
			throw new PromptGenerationException("Укажите тему и пожелания к стилю");
		}

		var credentials = await storage.GetOpenRouterAsync(request.ScheduleId, request.OpenRouterSettingId, userId, ct);
		if (credentials is null)
		{
			throw new OpenRouterSettingNotFoundException();
		}

		var sampleCount = Math.Clamp(request.SampleCount, 5, 50);
		string? channelTitle = null;
		string? channelDescription = null;
		List<PromptSamplePost> samples = [];

		switch (request.Source)
		{
			case PromptGenerationSource.TelegramChannel:
				(channelTitle, channelDescription, samples) = await LoadTelegramSamplesAsync(
					request, userId, sampleCount, ct);
				break;
			case PromptGenerationSource.ScheduleMessages:
				samples = await LoadScheduleSamplesAsync(request.ScheduleId, request.Topic, sampleCount, ct);
				break;
			case PromptGenerationSource.TopicOnly:
				break;
			default:
				throw new PromptGenerationException("Неизвестный источник генерации промптов");
		}

		var apiKey = crypto.Decrypt(options.SecretKey, credentials.EncryptedToken);
		var messages = AiPromptGeneratorComposer.BuildMessages(
			request.Topic, channelTitle, channelDescription, samples);
		var response = await openRouterClient.SendMessageRawAsync(apiKey, credentials.Model, messages, ct);
		var rawContent = response.Choices.FirstOrDefault()?.Message.Content?.ToString();

		var generated = AiPromptGeneratorComposer.TryParseResponse(rawContent);
		if (generated is null)
		{
			throw new PromptGenerationException(
				"Модель не смогла сформировать корректные промпты, попробуйте ещё раз или выберите другую модель");
		}

		return new GeneratePromptSettingResponse
		{
			Topic = generated.Topic,
			TextPrompt = generated.TextPrompt,
			PhotoPrompt = generated.PhotoPrompt,
			VideoPrompt = generated.VideoPrompt,
			AnalyzedMessagesCount = samples.Count
		};
	}

	private async Task<(string? Title, string? Description, List<PromptSamplePost> Samples)> LoadTelegramSamplesAsync(
		GeneratePromptSettingCommand request,
		Guid userId,
		int sampleCount,
		CancellationToken ct
	)
	{
		if (request.TelegramSessionId is not { } sessionId || sessionId == Guid.Empty)
		{
			throw new PromptGenerationException("Выберите Telegram-сессию для чтения сообщений канала");
		}

		if (!await storage.IsTelegramSessionAuthorizedAsync(sessionId, userId, ct))
		{
			throw new PromptGenerationException("Выбранная Telegram-сессия не найдена или не авторизована");
		}

		var username = NormalizeChannelUsername(request.Channel);
		if (username is null)
		{
			throw new InvalidTelegramChannelException();
		}

		var resolveResult = await tgMessages.ResolveChannelAsync(sessionId, username, ct, waitOnFloodWait: false);
		if (!resolveResult.IsSuccess || resolveResult.Value is null)
		{
			throw resolveResult.Status switch
			{
				TelegramOperationStatus.FloodWait => new PromptGenerationException(
					$"Telegram временно ограничил запросы (FloodWait: {resolveResult.FloodWaitSeconds ?? 60} с)"),
				TelegramOperationStatus.ChannelBanned => new PromptGenerationException(
					$"Выбранная Telegram-сессия не имеет доступа к каналу @{username}"),
				_ => new TelegramChannelNotFoundException(username)
			};
		}

		var channel = resolveResult.Value;
		var historyLimit = Math.Min(sampleCount * 2, MaxHistoryFetchLimit);
		var historyResult = await tgMessages.GetHistoryAsync(
			sessionId, channel.Peer, historyLimit, ct: ct, waitOnFloodWait: false);
		if (!historyResult.IsSuccess || historyResult.Value is null)
		{
			throw new PromptGenerationException("Не удалось загрузить сообщения канала из Telegram");
		}

		var samples = historyResult.Value.Messages
			.Where(m => !string.IsNullOrWhiteSpace(m.Text) && m.Text.Trim().Length >= MinSampleTextLength)
			.Take(sampleCount)
			.Select(m => new PromptSamplePost(
				Truncate(m.Text!.Trim(), MaxSampleTextLength),
				m.Media?.Type == TelegramMediaType.Photo,
				m.Media?.Type is TelegramMediaType.Video or TelegramMediaType.Document))
			.ToList();

		if (samples.Count == 0 && string.IsNullOrWhiteSpace(request.Topic))
		{
			throw new PromptGenerationException("В указанном канале не найдено текстовых сообщений для анализа стиля");
		}

		return (channel.Title, null, samples);
	}

	private async Task<List<PromptSamplePost>> LoadScheduleSamplesAsync(
		Guid scheduleId,
		string? topic,
		int sampleCount,
		CancellationToken ct
	)
	{
		var rawSamples = await storage.GetRecentSchedulePostsAsync(scheduleId, sampleCount, ct);
		var samples = rawSamples
			.Where(s => !string.IsNullOrWhiteSpace(s.Text))
			.Select(s => s with { Text = Truncate(s.Text.Trim(), MaxSampleTextLength) })
			.ToList();

		if (samples.Count == 0 && string.IsNullOrWhiteSpace(topic))
		{
			throw new PromptGenerationException("В расписании пока нет постов с текстом для анализа стиля");
		}

		return samples;
	}

	private static string? NormalizeChannelUsername(string? rawChannel)
	{
		if (string.IsNullOrWhiteSpace(rawChannel))
		{
			return null;
		}

		var value = rawChannel.Trim();
		string[] prefixes = ["https://t.me/", "http://t.me/", "t.me/"];
		foreach (var prefix in prefixes)
		{
			if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			{
				value = value[prefix.Length..];
				break;
			}
		}

		value = value.Trim().TrimStart('@').TrimEnd('/');
		if (value.StartsWith('+') || value.StartsWith("joinchat/", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}

		var slashIndex = value.IndexOf('/');
		if (slashIndex >= 0)
		{
			value = value[..slashIndex];
		}

		var queryIndex = value.IndexOf('?');
		if (queryIndex >= 0)
		{
			value = value[..queryIndex];
		}

		return string.IsNullOrWhiteSpace(value) ? null : value;
	}

	private static string Truncate(string text, int maxLength) =>
		text.Length <= maxLength ? text : text[..maxLength] + "…";
}
