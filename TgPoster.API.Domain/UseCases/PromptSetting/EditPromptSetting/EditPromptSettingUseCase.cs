using MediatR;
using Security.IdentityServices;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.PromptSetting.EditPromptSetting;

public class EditPromptSettingUseCase(IEditPromptSettingStorage storage, IIdentityProvider provider)
	: IRequestHandler<EditPromptSettingCommand>
{
	public async Task Handle(EditPromptSettingCommand request, CancellationToken cancellationToken)
	{
		if (!await storage.ExistPromptAsync(request.Id, provider.Current.UserId, cancellationToken))
		{
			throw new PromptSettingNotFoundException(request.Id);
		}

		await storage.UpdatePromptAsync(request.Id, request.TextPrompt, request.VideoPrompt, request.PhotoPrompt,
			request.Topic, cancellationToken);
	}
}