using MediatR;
using Security.IdentityServices;
using TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.UseCases.TelegramSessions.UpdateTelegramProfile;

internal sealed class UpdateTelegramProfileUseCase(
	IUpdateTelegramProfileStorage storage,
	ITelegramProfileService profileService,
	IIdentityProvider identityProvider
) : IRequestHandler<UpdateTelegramProfileCommand, TelegramProfileResponse>
{
	private const int NameMaxLength = 64;
	private const int MaxPossibleBioLength = 140;

	public async Task<TelegramProfileResponse> Handle(UpdateTelegramProfileCommand request, CancellationToken ct)
	{
		var exists = await storage.ExistsAsync(identityProvider.Current.UserId, request.SessionId, ct);
		if (!exists)
		{
			throw new TelegramSessionEntityNotFoundException(request.SessionId);
		}

		var firstName = request.FirstName?.Trim() ?? string.Empty;
		var lastName = request.LastName?.Trim();
		var bio = request.Bio?.Trim();

		if (string.IsNullOrEmpty(firstName))
		{
			throw new TelegramProfileException("Имя профиля не может быть пустым");
		}

		if (firstName.Length > NameMaxLength)
		{
			throw new TelegramProfileException($"Имя не может быть длиннее {NameMaxLength} символов");
		}

		if (lastName is { Length: > NameMaxLength })
		{
			throw new TelegramProfileException($"Фамилия не может быть длиннее {NameMaxLength} символов");
		}

		if (bio is { Length: > MaxPossibleBioLength })
		{
			throw new TelegramProfileException($"Описание «О себе» не может быть длиннее {MaxPossibleBioLength} символов");
		}

		var profile = await profileService.UpdateProfileAsync(
			request.SessionId,
			new TelegramProfileUpdate(firstName, lastName, bio, request.PersonalChannelId),
			ct);

		return TelegramProfileResponse.FromModel(profile);
	}
}
