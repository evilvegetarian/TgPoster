using MediatR;
using Security.IdentityServices;
using Shared.Telegram;
using TgPoster.API.Domain.Services;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.RegenerateTelegramBotMemberInvite;

internal sealed class RegenerateTelegramBotMemberInviteUseCase(
	ITelegramBotMemberStorage storage,
	IIdentityProvider identity,
	TelegramTokenService tokenService,
	TelegramBotManager botManager,
	TimeProvider timeProvider
) : IRequestHandler<RegenerateTelegramBotMemberInviteCommand, TelegramBotMemberResponse>
{
	public async Task<TelegramBotMemberResponse> Handle(
		RegenerateTelegramBotMemberInviteCommand request,
		CancellationToken ct
	)
	{
		var bot = await storage.GetBotOwnerInfoAsync(request.BotId, identity.Current.UserId, ct)
		          ?? throw new TelegramBotNotFoundException(request.BotId);

		var existing = await storage.GetMemberAsync(request.BotId, request.MemberId, ct)
		               ?? throw new TelegramBotMemberNotFoundException(request.MemberId);

		if (existing.ChatId.HasValue && !request.ResetTelegramBinding)
		{
			throw new InvalidTelegramBotMemberException(
				"Участник уже привязан к Telegram. Для перепривязки включите сброс текущей привязки");
		}

		var now = timeProvider.GetUtcNow();
		var newToken = BotInviteLinkHelper.GenerateToken();
		var expiresAt = now.Add(BotInviteLinkHelper.DefaultInviteTtl);
		var username = await TelegramBotUsernameHelper.EnsureUsernameAsync(storage, tokenService, botManager, bot, ct);

		await storage.RegenerateInviteAsync(existing.Id, newToken, expiresAt, request.ResetTelegramBinding, ct);

		var updated = await storage.GetMemberAsync(request.BotId, existing.Id, ct)
		              ?? throw new TelegramBotMemberNotFoundException(existing.Id);

		return TelegramBotMemberMapper.ToResponse(updated, username, now);
	}
}
