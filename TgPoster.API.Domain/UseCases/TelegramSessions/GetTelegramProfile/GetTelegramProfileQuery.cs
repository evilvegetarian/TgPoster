using MediatR;

namespace TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;

public sealed record GetTelegramProfileQuery(Guid SessionId) : IRequest<TelegramProfileResponse>;
