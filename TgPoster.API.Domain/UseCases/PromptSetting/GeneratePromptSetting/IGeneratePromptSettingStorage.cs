using Shared.AiContent;

namespace TgPoster.API.Domain.UseCases.PromptSetting.GeneratePromptSetting;

/// <summary>
/// Учётные данные OpenRouter для генерации промптов
/// </summary>
/// <param name="Model"></param>
/// <param name="EncryptedToken"></param>
public sealed record PromptOpenRouterCredentialsDto(string Model, string EncryptedToken);

public interface IGeneratePromptSettingStorage
{
	Task<bool> ExistScheduleAsync(Guid scheduleId, Guid userId, CancellationToken ct);

	Task<PromptOpenRouterCredentialsDto?> GetOpenRouterAsync(
		Guid scheduleId,
		Guid? openRouterSettingId,
		Guid userId,
		CancellationToken ct
	);

	Task<bool> IsTelegramSessionAuthorizedAsync(Guid sessionId, Guid userId, CancellationToken ct);

	Task<List<PromptSamplePost>> GetRecentSchedulePostsAsync(Guid scheduleId, int limit, CancellationToken ct);
}
