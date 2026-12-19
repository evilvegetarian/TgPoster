using MediatR;
using Security.IdentityServices;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;

namespace TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;

internal sealed class GetTelegramProfileUseCase(
	IGetTelegramProfileStorage storage,
	ITelegramProfileService profileService,
	IIdentityProvider identityProvider
) : IRequestHandler<GetTelegramProfileQuery, TelegramProfileResponse>
{
	public async Task<TelegramProfileResponse> Handle(GetTelegramProfileQuery request, CancellationToken ct)
	{
		var exists = await storage.ExistsAsync(identityProvider.Current.UserId, request.SessionId, ct);
		if (!exists)
		{
			throw new TelegramSessionEntityNotFoundException(request.SessionId);
		}

		var profile = await profileService.GetProfileAsync(request.SessionId, ct);
		return TelegramProfileResponse.FromModel(profile);
	}
}
