using MediatR;
using Security.IdentityServices;
using Shared.Telegram;
using TgPoster.API.Domain.Services;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.CreateTelegramBotMember;

internal sealed class CreateTelegramBotMemberUseCase(
	ITelegramBotMemberStorage storage,
	IIdentityProvider identity,
	TelegramTokenService tokenService,
	TelegramBotManager botManager,
	TimeProvider timeProvider
) : IRequestHandler<CreateTelegramBotMemberCommand, TelegramBotMemberResponse>
{
	public async Task<TelegramBotMemberResponse> Handle(CreateTelegramBotMemberCommand request, CancellationToken ct)
	{
		var userId = identity.Current.UserId;
		var bot = await storage.GetBotOwnerInfoAsync(request.BotId, userId, ct)
		          ?? throw new TelegramBotNotFoundException(request.BotId);

		var displayName = request.DisplayName.Trim();
		if (string.IsNullOrWhiteSpace(displayName))
		{
			throw new InvalidTelegramBotMemberException("Имя участника не может быть пустым");
		}

		if (request.ChatId.HasValue)
		{
			if (request.ChatId.Value <= 0)
			{
				throw new InvalidTelegramBotMemberException("Telegram ID должен быть положительным числом");
			}

			if (request.ChatId.Value == bot.OwnerChatId)
			{
				throw new InvalidTelegramBotMemberException("Нельзя добавить владельца бота как участника");
			}

			if (await storage.MemberChatExistsAsync(request.BotId, request.ChatId.Value, ct))
			{
				throw new TelegramBotMemberAlreadyExistsException(request.ChatId.Value);
			}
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

		var now = timeProvider.GetUtcNow();
		string? inviteToken = null;
		DateTimeOffset? inviteExpiresAt = null;
		var username = bot.Username;

		if (!request.ChatId.HasValue)
		{
			inviteToken = BotInviteLinkHelper.GenerateToken();
			inviteExpiresAt = now.Add(BotInviteLinkHelper.DefaultInviteTtl);
			username = await TelegramBotUsernameHelper.EnsureUsernameAsync(storage, tokenService, botManager, bot, ct);
		}

		var normalizedSchedules = request.Schedules
			.Select(s => (s.ScheduleId, s.ToPermissions()))
			.ToList();

		var memberId = await storage.CreateMemberAsync(
			new CreateTelegramBotMemberData(
				request.BotId,
				displayName,
				request.ChatId,
				inviteToken,
				inviteExpiresAt,
				request.RepostPoolAccess,
				normalizedSchedules),
			ct);

		var created = await storage.GetMemberAsync(request.BotId, memberId, ct)
		              ?? throw new TelegramBotMemberNotFoundException(memberId);

		return TelegramBotMemberMapper.ToResponse(created, username, now);
	}
}
