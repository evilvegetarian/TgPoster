using MediatR;
using Security.IdentityServices;
using TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;

namespace TgPoster.API.Domain.UseCases.TelegramSessions.DeleteTelegramAvatar;

internal sealed class DeleteTelegramAvatarUseCase(
	IDeleteTelegramAvatarStorage storage,
	ITelegramProfileService profileService,
	IIdentityProvider identityProvider
) : IRequestHandler<DeleteTelegramAvatarCommand, TelegramProfileResponse>
{
	public async Task<TelegramProfileResponse> Handle(DeleteTelegramAvatarCommand request, CancellationToken ct)
	{
		var exists = await storage.ExistsAsync(identityProvider.Current.UserId, request.SessionId, ct);
		if (!exists)
		{
			throw new TelegramSessionEntityNotFoundException(request.SessionId);
		}

		var profile = await profileService.DeleteAvatarAsync(request.SessionId, ct);
		return TelegramProfileResponse.FromModel(profile);
	}
}
