using MediatR;
using Security.IdentityServices;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.TelegramBotMembers.DeleteTelegramBotMember;

internal sealed class DeleteTelegramBotMemberUseCase(
	ITelegramBotMemberStorage storage,
	IIdentityProvider identity
) : IRequestHandler<DeleteTelegramBotMemberCommand>
{
	public async Task Handle(DeleteTelegramBotMemberCommand request, CancellationToken ct)
	{
		var bot = await storage.GetBotOwnerInfoAsync(request.BotId, identity.Current.UserId, ct);
		if (bot is null)
		{
			throw new TelegramBotNotFoundException(request.BotId);
		}

		var existing = await storage.GetMemberAsync(request.BotId, request.MemberId, ct)
		               ?? throw new TelegramBotMemberNotFoundException(request.MemberId);

		await storage.DeleteMemberAsync(existing.Id, ct);
	}
}
