using MediatR;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.ListTelegramBotMembers;

public sealed record ListTelegramBotMembersQuery(Guid BotId) : IRequest<TelegramBotMemberListResponse>;
