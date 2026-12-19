using MediatR;
using TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;

namespace TgPoster.API.Domain.UseCases.TelegramSessions.DeleteTelegramAvatar;

public sealed record DeleteTelegramAvatarCommand(Guid SessionId) : IRequest<TelegramProfileResponse>;
