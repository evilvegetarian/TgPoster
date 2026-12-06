using MediatR;
using Security.IdentityServices;
using Shared.Classification;

namespace TgPoster.API.Domain.UseCases.Discover.GetClassifierSettings;

internal sealed class GetClassifierSettingsUseCase(
	IGetClassifierSettingsStorage storage,
	IIdentityProvider identityProvider
) : IRequestHandler<GetClassifierSettingsQuery, ClassifierSettingsResponse>
{
	public async Task<ClassifierSettingsResponse> Handle(GetClassifierSettingsQuery request, CancellationToken ct)
	{
		// Пока воркер не засеял запись, а в интерфейсе ничего не сохраняли, показываем стандартные значения
		var userId = identityProvider.Current.UserId;
		var saved = await storage.GetClassifierSettingsAsync(ct);
		var sessions = await storage.GetClassifierSessionsAsync(userId, ct);
		var isOwnAlertBot = saved?.BalanceAlertBotId is not null && saved.BalanceAlertBotOwnerId == userId;
		var isForeignAlertBot = saved?.BalanceAlertBotId is not null && saved.BalanceAlertBotOwnerId != userId;

		return new ClassifierSettingsResponse
		{
			IsEnabled = saved?.IsEnabled ?? ClassifierDefaults.IsEnabled,
			Model = saved?.Model ?? ClassifierDefaults.Model,
			BatchSize = saved?.BatchSize ?? ClassifierDefaults.BatchSize,
			IntervalMinutes = saved?.IntervalMinutes ?? ClassifierDefaults.IntervalMinutes,
			MessageSampleCount = saved?.MessageSampleCount ?? ClassifierDefaults.MessageSampleCount,
			PhotoCount = saved?.PhotoCount ?? ClassifierDefaults.PhotoCount,
			ReclassifyAfterDays = saved?.ReclassifyAfterDays,
			Categories = saved?.Categories ?? ClassifierDefaults.Categories,
			SystemPrompt = saved?.SystemPrompt ?? ClassifierDefaults.SystemPrompt,
			CategoriesPlaceholder = ClassifierDefaults.CategoriesPlaceholder,
			DefaultSystemPrompt = ClassifierDefaults.SystemPrompt,
			DefaultCategories = ClassifierDefaults.Categories,
			Sessions = sessions,
			BalanceAlertBotId = isOwnAlertBot ? saved!.BalanceAlertBotId : null,
			BalanceAlertThresholdUsd = saved?.BalanceAlertThresholdUsd,
			IsBalanceAlertConfiguredByOtherUser = isForeignAlertBot,
			UpdatedAt = saved?.UpdatedAt
		};
	}
}
