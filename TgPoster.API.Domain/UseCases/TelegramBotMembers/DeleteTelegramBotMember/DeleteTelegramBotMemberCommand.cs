using MediatR;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.DeleteTelegramBotMember;

public sealed record DeleteTelegramBotMemberCommand(Guid BotId, Guid MemberId) : IRequest;
