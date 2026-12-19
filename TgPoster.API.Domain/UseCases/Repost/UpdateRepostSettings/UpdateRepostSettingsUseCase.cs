using MediatR;
using Security.IdentityServices;
using Shared.Enums;
using Shared.Utilities;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Repost.UpdateRepostSettings;

internal sealed class UpdateRepostSettingsUseCase(
	IUpdateRepostSettingsStorage storage,
	IIdentityProvider identity)
	: IRequestHandler<UpdateRepostSettingsCommand>
{
	public async Task Handle(UpdateRepostSettingsCommand request, CancellationToken ct)
	{
		var userId = identity.Current.UserId;
		if (!await storage.SettingsExistsAsync(request.Id, userId, ct))
		{
			throw new RepostSettingsNotFoundException(request.Id);
		}

		var name = string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim();

		if (request.ScheduleId is null)
		{
			if (name is null)
			{
				throw new InvalidRepostSettingsException("Для кампании без расписания необходимо указать название");
			}

			if (request.SourceMode != RepostSourceMode.MediaPoolOnly)
			{
				throw new InvalidRepostSettingsException("Для кампании без расписания доступен только режим MediaPoolOnly");
			}
		}
		else if (!await storage.ScheduleExistsAsync(request.ScheduleId.Value, userId, ct))
		{
			throw new ScheduleNotFoundException(request.ScheduleId.Value);
		}

		if (request.PoolIntervalMinMinutes < 1)
		{
			throw new InvalidRepostSettingsException("Минимальный интервал пула должен быть не меньше 1 минуты");
		}

		if (request.PoolIntervalMaxMinutes < request.PoolIntervalMinMinutes)
		{
			throw new InvalidRepostSettingsException("Максимальный интервал пула не может быть меньше минимального");
		}

		if (request.PoolRepeatCooldownDays is < 1 or > 365)
		{
			throw new InvalidRepostSettingsException("Пауза перед повтором должна быть от 1 до 365 дней");
		}

		if (!TimeZoneCatalog.TryResolveTimeZone(request.TimeZoneId, out _, out var canonicalTimeZoneId))
		{
			throw new InvalidRepostSettingsException($"Неизвестный часовой пояс: {request.TimeZoneId}");
		}

		if (request.MaxSessionPostsPerDay is < 1)
		{
			throw new InvalidRepostSettingsException("Дневной лимит кампании должен быть не меньше 1");
		}

		if (request.DefaultDropMediaCaptions && !request.DefaultDropAuthor)
		{
			throw new InvalidRepostSettingsException("Подпись к медиа можно убрать, только если не указывать исходный канал");
		}

		var removeSignature = request.DefaultDropAuthor && !request.DefaultDropMediaCaptions && request.DefaultRemoveSignature;
		var removeLinks = request.DefaultDropAuthor && !request.DefaultDropMediaCaptions && request.DefaultRemoveLinks;

		await storage.UpdateSettingsAsync(
			request.Id,
			request.IsActive,
			name,
			request.ScheduleId,
			request.SourceMode,
			request.PoolIntervalMinMinutes,
			request.PoolIntervalMaxMinutes,
			request.PoolRepeatMode,
			request.PoolRepeatCooldownDays,
			request.ActiveHoursStart,
			request.ActiveHoursEnd,
			canonicalTimeZoneId,
			request.MaxSessionPostsPerDay,
			request.DefaultDelayMinSeconds,
			request.DefaultDelayMaxSeconds,
			request.DefaultRepostEveryNth,
			request.DefaultSkipProbability,
			request.DefaultMaxRepostsPerDay,
			request.DefaultDropAuthor,
			request.DefaultDropMediaCaptions,
			removeSignature,
			removeLinks,
			request.DefaultSourceModeOverride,
			ct);
	}
}
