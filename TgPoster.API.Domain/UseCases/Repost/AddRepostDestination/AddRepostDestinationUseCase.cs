using MediatR;
using Security.IdentityServices;
using Shared.Enums;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;

namespace TgPoster.API.Domain.UseCases.Repost.AddRepostDestination;

internal sealed class AddRepostDestinationUseCase(
	IAddRepostDestinationStorage storage,
	ITelegramChatService chatService,
	IIdentityProvider identity)
	: IRequestHandler<AddRepostDestinationCommand, AddRepostDestinationResponse>
{
	public async Task<AddRepostDestinationResponse> Handle(AddRepostDestinationCommand request, CancellationToken ct)
	{
		var settingsInfo = await storage.GetSettingsInfoAsync(request.RepostSettingsId, identity.Current.UserId, ct);
		if (settingsInfo == null)
		{
			throw new RepostSettingsNotFoundException(request.RepostSettingsId);
		}

		var info = await chatService.GetChatInfoAsync(settingsInfo.TelegramSessionId, request.ChatIdentifier);
		var fullInfo = await chatService.GetFullChannelInfoAsync(settingsInfo.TelegramSessionId, info);

		var chatType = info.IsChannel ? ChatType.Channel
			: info.IsGroup ? ChatType.Group
			: ChatType.Unknown;

		// Фиксируем в Discover статусы прав ДО валидации — чтобы Discover знал и о каналах,
		// куда постить нельзя. Туда идут только общие права участника: личное ограничение аккаунта
		// другие аккаунты не касается и пишется в реестр банов этой сессии
		var discoveredChannelId = await storage.UpsertDiscoveredChannelAsync(
			info.Id,
			fullInfo.Title,
			fullInfo.Username,
			fullInfo.MemberCount,
			chatType,
			info.MembersCanSendMessages,
			info.MembersCanSendMedia,
			ct);

		if (info.IsAccountRestricted)
		{
			await storage.AddAccountBanAsync(
				settingsInfo.TelegramSessionId,
				info.Id,
				"Аккаунт ограничен в чате администратором",
				ct);
		}

		if (await storage.DestinationExistsAsync(request.RepostSettingsId, info.Id, ct))
		{
			throw new RepostDestinationAlreadyExistsException(fullInfo.Title ?? request.ChatIdentifier);
		}

		// Репост пересылает контент с медиа/видео, поэтому требуем права и на сообщения, и на медиа.
		// Иначе пересылка упадёт в рантайме с CHAT_SEND_*_FORBIDDEN
		if (!info.CanSendMessages)
		{
			throw new TelegramChatNoWritePermissionException(info.Title);
		}

		if (!info.CanSendMedia)
		{
			throw new TelegramChatNoMediaPermissionException(info.Title);
		}

		var avatarBase64 = fullInfo.AvatarThumbnail != null
			? "data:image/jpeg;base64," + Convert.ToBase64String(fullInfo.AvatarThumbnail)
			: null;

		// Новый канал наследует общие настройки RepostSettings, дальше настраивается индивидуально
		var destinationId = await storage.AddDestinationAsync(
			request.RepostSettingsId,
			info.Id,
			fullInfo.Title,
			fullInfo.Username,
			fullInfo.MemberCount,
			chatType,
			ChatStatus.Active,
			avatarBase64,
			discoveredChannelId,
			settingsInfo.DefaultDelayMinSeconds,
			settingsInfo.DefaultDelayMaxSeconds,
			settingsInfo.DefaultRepostEveryNth,
			settingsInfo.DefaultSkipProbability,
			settingsInfo.DefaultMaxRepostsPerDay,
			settingsInfo.DefaultDropAuthor,
			settingsInfo.DefaultDropMediaCaptions,
			settingsInfo.DefaultRemoveSignature,
			settingsInfo.DefaultRemoveLinks,
			settingsInfo.DefaultSourceModeOverride,
			ct);

		// Аккаунт только что открыл чат и проверил права: прежний бан больше не повод отключать направление
		await storage.RemoveAccountBanAsync(settingsInfo.TelegramSessionId, info.Id, ct);

		return new AddRepostDestinationResponse
		{
			Id = destinationId,
			DiscoveredChannelId = discoveredChannelId
		};
	}
}