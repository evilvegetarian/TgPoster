using MediatR;
using Security.IdentityServices;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Repost.UpdateRepostPromoItem;

internal sealed class UpdateRepostPromoItemUseCase(
	IUpdateRepostPromoItemStorage storage,
	IIdentityProvider identity
) : IRequestHandler<UpdateRepostPromoItemCommand>
{
	public async Task Handle(UpdateRepostPromoItemCommand request, CancellationToken ct)
	{
		var state = await storage.GetStateAsync(request.Id, identity.Current.UserId, ct);
		if (state is null)
		{
			throw new RepostPromoItemNotFoundException(request.Id);
		}

		var captions = request.CaptionVariants
			.Select(c => c.Trim())
			.Where(c => !string.IsNullOrWhiteSpace(c))
			.ToArray();

		if (!state.HasFiles && captions.Length == 0)
		{
			throw new InvalidRepostSettingsException("Креатив без медиафайлов должен содержать хотя бы один вариант текста");
		}

		var resetHistory = request.ResetRepeatHistory || (!state.IsActive && request.IsActive && state.IsExhausted);
		await storage.UpdateAsync(request.Id, request.IsActive, captions, resetHistory, ct);
	}
}
