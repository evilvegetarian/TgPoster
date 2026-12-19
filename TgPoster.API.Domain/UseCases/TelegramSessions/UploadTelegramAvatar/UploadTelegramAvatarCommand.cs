using MediatR;
using Microsoft.AspNetCore.Http;
using TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;

namespace TgPoster.API.Domain.UseCases.TelegramSessions.UploadTelegramAvatar;

public sealed record UploadTelegramAvatarCommand(Guid SessionId, IFormFile File) : IRequest<TelegramProfileResponse>;
