using MediatR;
using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.Schedules.UpdateSchedule;

public sealed record UpdateScheduleCommand(
	Guid Id,
	string? Name,
	Guid? YouTubeAccountId,
	Guid? TelegramBotId,
	string? SignatureFooter,
	bool? SignatureEnabled,
	int? TimeJitterMinutes = null,
	string? TimeZoneId = null,
	ScheduleReactionMode? ReactionMode = null,
	IReadOnlyList<string>? ReactionEmojis = null,
	string? TranslationLanguage = null,
	string? TranslationSeparator = null
) : IRequest;