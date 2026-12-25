using MediatR;
using Security.IdentityServices;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.UpdateTelegramBotMember;

internal sealed class UpdateTelegramBotMemberUseCase(
	ITelegramBotMemberStorage storage,
	IIdentityProvider identity,
	TimeProvider timeProvider
) : IRequestHandler<UpdateTelegramBotMemberCommand, TelegramBotMemberResponse>
{
	public async Task<TelegramBotMemberResponse> Handle(UpdateTelegramBotMemberCommand request, CancellationToken ct)
	{
		var userId = identity.Current.UserId;
		var bot = await storage.GetBotOwnerInfoAsync(request.BotId, userId, ct)
		          ?? throw new TelegramBotNotFoundException(request.BotId);

		var existing = await storage.GetMemberAsync(request.BotId, request.MemberId, ct)
		               ?? throw new TelegramBotMemberNotFoundException(request.MemberId);

		var displayName = request.DisplayName.Trim();
		if (string.IsNullOrWhiteSpace(displayName))
		{
			throw new InvalidTelegramBotMemberException("Имя участника не может быть пустым");
		}

		var scheduleIds = request.Schedules.Select(s => s.ScheduleId).ToList();
		if (scheduleIds.Count != scheduleIds.Distinct().Count())
		{
			throw new InvalidTelegramBotMemberException("В списке прав указаны повторяющиеся расписания");
		}

		if (scheduleIds.Count > 0 && !await storage.AllSchedulesBelongToBotAsync(request.BotId, userId, scheduleIds, ct))
		{
			throw new InvalidTelegramBotMemberException("Одно или несколько расписаний не принадлежат выбранному боту");
		}

		var normalizedSchedules = request.Schedules
			.Select(s => (s.ScheduleId, s.ToPermissions()))
			.ToList();

		await storage.UpdateMemberAsync(
			new UpdateTelegramBotMemberData(
				existing.Id,
				displayName,
				request.IsActive,
				request.RepostPoolAccess,
				normalizedSchedules),
			ct);

		var updated = await storage.GetMemberAsync(request.BotId, existing.Id, ct)
		              ?? throw new TelegramBotMemberNotFoundException(existing.Id);

		return TelegramBotMemberMapper.ToResponse(updated, bot.Username, timeProvider.GetUtcNow());
	}
}
