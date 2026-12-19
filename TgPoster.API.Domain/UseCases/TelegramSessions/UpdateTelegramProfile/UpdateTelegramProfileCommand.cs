using MediatR;
using TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;

namespace TgPoster.API.Domain.UseCases.TelegramSessions.UpdateTelegramProfile;

public sealed record UpdateTelegramProfileCommand(
	Guid SessionId,
	string FirstName,
	string? LastName,
	string? Bio,
	long? PersonalChannelId
) : IRequest<TelegramProfileResponse>;
