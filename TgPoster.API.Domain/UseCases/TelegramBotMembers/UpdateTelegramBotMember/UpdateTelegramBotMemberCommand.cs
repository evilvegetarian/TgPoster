using MediatR;
using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.UpdateTelegramBotMember;

public sealed record UpdateTelegramBotMemberCommand(
	Guid BotId,
	Guid MemberId,
	string DisplayName,
	bool IsActive,
	BotRepostPoolAccess RepostPoolAccess,
	List<TelegramBotMemberScheduleInput> Schedules
) : IRequest<TelegramBotMemberResponse>;
