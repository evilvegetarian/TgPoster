using MediatR;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.RegenerateTelegramBotMemberInvite;

public sealed record RegenerateTelegramBotMemberInviteCommand(
	Guid BotId,
	Guid MemberId,
	bool ResetTelegramBinding
) : IRequest<TelegramBotMemberResponse>;
