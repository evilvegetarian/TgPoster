using MediatR;
using Security.IdentityServices;
using Shared.Enums;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;

namespace TgPoster.API.Domain.UseCases.Repost.CreateRepostSettings;

internal sealed class CreateRepostSettingsUseCase(
	ICreateRepostSettingsStorage storage,
	ITelegramChatService chatService,
	IIdentityProvider identity)
	: IRequestHandler<CreateRepostSettingsCommand, CreateRepostSettingsResponse>
{
	public async Task<CreateRepostSettingsResponse> Handle(CreateRepostSettingsCommand request, CancellationToken ct)
	{
		var userId = identity.Current.UserId;
		var name = string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim();

		if (request.ScheduleId is null)
		{
			if (name is null)
			{
				throw new InvalidRepostSettingsException("Для кампании без расписания необходимо указать название");
			}

			if (request.SourceMode != RepostSourceMode.MediaPoolOnly)
			{
				throw new InvalidRepostSettingsException("Для кампании без расписания доступен только режим MediaPoolOnly");
			}
		}
		else if (!await storage.ScheduleExistsAsync(request.ScheduleId.Value, userId, ct))
		{
			throw new ScheduleNotFoundException(request.ScheduleId.Value);
		}

		if (!await storage.TelegramSessionExistsAndActiveAsync(request.TelegramSessionId, userId, ct))
		{
			throw new TelegramSessionEntityNotFoundException(request.TelegramSessionId);
		}

		var chats = new List<long>();
		foreach (var destination in request.Destinations)
		{
			try
			{
				var info = await chatService.GetChatInfoAsync(request.TelegramSessionId, destination);
				chats.Add(info.Id);
			}
			catch (TelegramChatNotFoundException)
			{
				throw new TelegramChannelNotFoundException(destination);
			}
			catch (Exception ex) when (ex is not TelegramChannelNotFoundException)
			{
				throw new TelegramChannelAccessException(destination, ex.Message);
			}
		}

		var settingsId = await storage.CreateRepostSettingsAsync(
			userId,
			request.ScheduleId,
			name,
			request.TelegramSessionId,
			request.SourceMode,
			chats,
			ct);

		return new CreateRepostSettingsResponse { Id = settingsId };
	}
}