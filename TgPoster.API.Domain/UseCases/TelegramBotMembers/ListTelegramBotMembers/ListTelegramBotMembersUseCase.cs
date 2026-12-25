using MediatR;
using Security.IdentityServices;
using Shared.Telegram;
using TgPoster.API.Domain.Services;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.ListTelegramBotMembers;

internal sealed class ListTelegramBotMembersUseCase(
	ITelegramBotMemberStorage storage,
	IIdentityProvider identity,
	TelegramTokenService tokenService,
	TelegramBotManager botManager,
	TimeProvider timeProvider
) : IRequestHandler<ListTelegramBotMembersQuery, TelegramBotMemberListResponse>
{
	public async Task<TelegramBotMemberListResponse> Handle(ListTelegramBotMembersQuery request, CancellationToken ct)
	{
		var bot = await storage.GetBotOwnerInfoAsync(request.BotId, identity.Current.UserId, ct)
		          ?? throw new TelegramBotNotFoundException(request.BotId);

		var members = await storage.GetMembersAsync(request.BotId, ct);
		var now = timeProvider.GetUtcNow();
		var username = bot.Username;

		var hasActivePendingInvite = members.Any(m =>
			m.IsActive
			&& m.ChatId is null
			&& !string.IsNullOrWhiteSpace(m.InviteToken)
			&& (!m.InviteExpiresAt.HasValue || m.InviteExpiresAt.Value > now));

		if (hasActivePendingInvite && string.IsNullOrWhiteSpace(username))
		{
			username = await TelegramBotUsernameHelper.EnsureUsernameAsync(storage, tokenService, botManager, bot, ct);
		}

		return new TelegramBotMemberListResponse
		{
			Items = members.Select(m => TelegramBotMemberMapper.ToResponse(m, username, now)).ToList()
		};
	}
}
