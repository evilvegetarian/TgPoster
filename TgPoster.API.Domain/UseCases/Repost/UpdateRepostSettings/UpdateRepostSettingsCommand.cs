using MediatR;
using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.Repost.UpdateRepostSettings;

public sealed record UpdateRepostSettingsCommand(
	Guid Id,
	bool IsActive,
	string? Name,
	Guid? ScheduleId,
	RepostSourceMode SourceMode,
	int PoolIntervalMinMinutes,
	int PoolIntervalMaxMinutes,
	RepostPoolRepeatMode PoolRepeatMode,
	int PoolRepeatCooldownDays,
	TimeOnly ActiveHoursStart,
	TimeOnly ActiveHoursEnd,
	string TimeZoneId,
	int? MaxSessionPostsPerDay,
	int DefaultDelayMinSeconds,
	int DefaultDelayMaxSeconds,
	int DefaultRepostEveryNth,
	int DefaultSkipProbability,
	int? DefaultMaxRepostsPerDay,
	bool DefaultDropAuthor,
	bool DefaultDropMediaCaptions,
	bool DefaultRemoveSignature,
	bool DefaultRemoveLinks,
	RepostSourceMode? DefaultSourceModeOverride) : IRequest;
