using MediatR;
using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.Repost.CreateRepostSettings;

public sealed record CreateRepostSettingsCommand(
	Guid? ScheduleId,
	string? Name,
	Guid TelegramSessionId,
	RepostSourceMode SourceMode,
	List<string> Destinations) : IRequest<CreateRepostSettingsResponse>;