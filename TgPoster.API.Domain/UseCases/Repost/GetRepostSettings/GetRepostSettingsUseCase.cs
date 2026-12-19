using MediatR;
using Security.IdentityServices;
using TgPoster.API.Domain.Services;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;

internal sealed class GetRepostSettingsUseCase(
	IGetRepostSettingsStorage storage,
	IIdentityProvider identity,
	FileAccessTokenService fileAccess)
	: IRequestHandler<GetRepostSettingsQuery, RepostSettingsResponse>
{
	public async Task<RepostSettingsResponse> Handle(GetRepostSettingsQuery request, CancellationToken ct)
	{
		var response = await storage.GetAsync(request.Id, identity.Current.UserId, ct);
		if (response is null)
		{
			throw new RepostSettingsNotFoundException(request.Id);
		}

		var promoItemsWithTokens = response.PromoItems
			.Select(item => item with
			{
				Files = item.Files
					.Select(file => file with { AccessToken = fileAccess.Create(file.Id) })
					.ToList()
			})
			.ToList();

		return response with { PromoItems = promoItemsWithTokens };
	}
}