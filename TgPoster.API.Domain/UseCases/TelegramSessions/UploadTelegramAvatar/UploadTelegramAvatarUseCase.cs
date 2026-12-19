using MediatR;
using Security.IdentityServices;
using TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;

namespace TgPoster.API.Domain.UseCases.TelegramSessions.UploadTelegramAvatar;

internal sealed class UploadTelegramAvatarUseCase(
	IUploadTelegramAvatarStorage storage,
	ITelegramProfileService profileService,
	IIdentityProvider identityProvider
) : IRequestHandler<UploadTelegramAvatarCommand, TelegramProfileResponse>
{
	private const long MaxFileSizeBytes = 10 * 1024 * 1024;
	private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
	{
		".jpg",
		".jpeg",
		".png",
		".webp"
	};

	private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"image/jpeg",
		"image/png",
		"image/webp"
	};

	public async Task<TelegramProfileResponse> Handle(UploadTelegramAvatarCommand request, CancellationToken ct)
	{
		var exists = await storage.ExistsAsync(identityProvider.Current.UserId, request.SessionId, ct);
		if (!exists)
		{
			throw new TelegramSessionEntityNotFoundException(request.SessionId);
		}

		if (request.File.Length <= 0)
		{
			throw new TelegramProfileException("Файл аватарки пустой");
		}

		if (request.File.Length > MaxFileSizeBytes)
		{
			throw new TelegramProfileException("Размер файла аватарки не должен превышать 10 МБ");
		}

		var extension = Path.GetExtension(request.File.FileName);
		var contentType = request.File.ContentType?.Trim() ?? string.Empty;
		if (!AllowedExtensions.Contains(extension) || !AllowedContentTypes.Contains(contentType))
		{
			throw new TelegramProfileException("Поддерживаются только изображения JPG, PNG и WebP");
		}

		await using var stream = request.File.OpenReadStream();
		var profile = await profileService.UploadAvatarAsync(request.SessionId, stream, request.File.FileName, ct);

		return TelegramProfileResponse.FromModel(profile);
	}
}
