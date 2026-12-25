using MediatR;
using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.CreateTelegramBotMember;

public sealed record CreateTelegramBotMemberCommand(
	Guid BotId,
	string DisplayName,
	long? ChatId,
	BotRepostPoolAccess RepostPoolAccess,
	List<TelegramBotMemberScheduleInput> Schedules
) : IRequest<TelegramBotMemberResponse>;
