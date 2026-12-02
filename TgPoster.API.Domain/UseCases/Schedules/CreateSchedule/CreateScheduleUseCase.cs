using MediatR;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.Telegram;
using Shared.Utilities;
using Telegram.Bot;
using Telegram.Bot.Types;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.Extensions;
using TgPoster.Exceptions.NotFound;
using InvalidTimeZoneException = TgPoster.Exceptions.BadRequest.InvalidTimeZoneException;

namespace TgPoster.API.Domain.UseCases.Schedules.CreateSchedule;

internal sealed class CreateScheduleUseCase(
	TelegramOptions options,
	ICreateScheduleStorage storage,
	IIdentityProvider identity,
	ICryptoAES aes,
	TelegramBotManager botManager
) : IRequestHandler<CreateScheduleCommand, CreateScheduleResponse>
{
	public async Task<CreateScheduleResponse> Handle(CreateScheduleCommand request, CancellationToken ct)
	{
		var timeZoneId = TimeZoneCatalog.DefaultTimeZoneId;
		if (!string.IsNullOrWhiteSpace(request.TimeZoneId)
		    && !TimeZoneCatalog.TryResolveTimeZone(request.TimeZoneId, out _, out timeZoneId))
		{
			throw new InvalidTimeZoneException(request.TimeZoneId);
		}

		var userId = identity.Current.UserId;
		var encryptedToken = await storage.GetApiTokenAsync(request.TelegramBotId, userId, ct);
		if (encryptedToken is null)
		{
			throw new TelegramBotNotFoundException(request.TelegramBotId);
		}

		if (request.YouTubeAccountId is { } youTubeAccountId
		    && !await storage.YouTubeAccountExistsAsync(youTubeAccountId, userId, ct))
		{
			throw new YouTubeAccountNotFoundException(youTubeAccountId);
		}

		var token = aes.Decrypt(options.SecretKey, encryptedToken);

		var bot = botManager.GetClient(token);
		var userNameChat = request.Channel.ConvertToTelegramHandle();
		var channel = await bot.GetChat(userNameChat, ct);
		var botMember = await bot.GetChatMember(userNameChat, bot.BotId, ct);
		if (botMember is not ChatMemberAdministrator botAdminMember || !botAdminMember.CanPostMessages)
		{
			throw new TelegramBotNotPermission();
		}

		var newSchedule = await storage.CreateScheduleAsync(
			request.Name,
			identity.Current.UserId,
			request.TelegramBotId,
			channel.Id,
			userNameChat,
			request.YouTubeAccountId,
			timeZoneId,
			ct);
		return new CreateScheduleResponse
		{
			Id = newSchedule
		};
	}
}