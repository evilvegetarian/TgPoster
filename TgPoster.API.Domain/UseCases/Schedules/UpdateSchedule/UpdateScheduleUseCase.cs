using MediatR;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.Enums;
using Shared.Services;
using Shared.Telegram;
using Shared.Utilities;
using Telegram.Bot;
using Telegram.Bot.Types;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using InvalidTimeZoneException = TgPoster.Exceptions.BadRequest.InvalidTimeZoneException;

namespace TgPoster.API.Domain.UseCases.Schedules.UpdateSchedule;

internal sealed class UpdateScheduleUseCase(
	IUpdateScheduleStorage storage,
	IIdentityProvider provider,
	TelegramOptions options,
	ICryptoAES aes,
	TelegramBotManager botManager
) : IRequestHandler<UpdateScheduleCommand>
{
	public async Task Handle(UpdateScheduleCommand request, CancellationToken ct)
	{
		var userId = provider.Current.UserId;

		if (request.TimeJitterMinutes is < 0 or > TimePostingService.MaxTimeJitterMinutes)
		{
			throw new InvalidTimeJitterException(TimePostingService.MaxTimeJitterMinutes);
		}

		string? normalizedTimeZoneId = null;
		if (request.TimeZoneId is not null
		    && !TimeZoneCatalog.TryResolveTimeZone(request.TimeZoneId, out _, out normalizedTimeZoneId))
		{
			throw new InvalidTimeZoneException(request.TimeZoneId);
		}

		if (!PostSignatureComposer.IsValidTelegramHtml(request.SignatureFooter))
		{
			throw new InvalidSignatureMarkupException();
		}

		if (request.ReactionMode is { } mode && !Enum.IsDefined(mode))
		{
			throw new InvalidReactionSettingsException("Некорректный режим реакций");
		}

		string[]? normalizedEmojis = null;
		if (request.ReactionEmojis is not null
		    && !TelegramReactionCatalog.TryNormalizeList(request.ReactionEmojis, out normalizedEmojis, out var invalidEmoji))
		{
			throw new InvalidReactionSettingsException($"Неподдерживаемая реакция: {invalidEmoji}");
		}

		var effectiveMode = request.ReactionMode;
		if (request.ReactionMode is not null || normalizedEmojis is not null)
		{
			if (request.ReactionMode is null || normalizedEmojis is null)
			{
				var current = await storage.GetReactionSettingsAsync(request.Id, userId, ct);
				var targetEmojis = normalizedEmojis ?? current?.Emojis ?? [];
				if (request.ReactionMode == ScheduleReactionMode.Selected && targetEmojis.Length == 0)
				{
					throw new InvalidReactionSettingsException("Выберите хотя бы одну реакцию для режима «Из выбранных»");
				}

				if (request.ReactionMode is null
				    && normalizedEmojis is { Length: 0 }
				    && current?.Mode == ScheduleReactionMode.Selected)
				{
					effectiveMode = ScheduleReactionMode.Off;
				}
			}
			else if (request.ReactionMode == ScheduleReactionMode.Selected && normalizedEmojis.Length == 0)
			{
				throw new InvalidReactionSettingsException("Выберите хотя бы одну реакцию для режима «Из выбранных»");
			}
		}

		if (request.YouTubeAccountId is { } youTubeAccountId
		    && !await storage.YouTubeAccountExistsAsync(youTubeAccountId, userId, ct))
		{
			throw new YouTubeAccountNotFoundException(youTubeAccountId);
		}

		if (request.TelegramBotId is not null)
		{
			var encryptedToken = await storage.GetApiTokenAsync(request.TelegramBotId.Value, userId, ct);
			if (encryptedToken is null)
				throw new TelegramBotNotFoundException(request.TelegramBotId.Value);

			var channelName = await storage.GetChannelNameAsync(request.Id, userId, ct);
			if (channelName is null)
				throw new ScheduleNotFoundException(request.Id);

			var token = aes.Decrypt(options.SecretKey, encryptedToken);
			var bot = botManager.GetClient(token);
			var botMember = await bot.GetChatMember(channelName, bot.BotId, ct);
			if (botMember is not ChatMemberAdministrator { CanPostMessages: true })
				throw new TelegramBotNotPermission();
		}

		await storage.UpdateScheduleAsync(request.Id, userId, request.Name, request.YouTubeAccountId,
			request.TelegramBotId, request.SignatureFooter, request.SignatureEnabled, request.TimeJitterMinutes,
			normalizedTimeZoneId, effectiveMode, normalizedEmojis, request.TranslationLanguage,
			request.TranslationSeparator?.Trim(), ct);
	}
}