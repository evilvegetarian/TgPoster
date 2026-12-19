using TgPoster.API.Domain.UseCases.Messages.GenerateAiContent;
using TgPoster.API.Domain.UseCases.Messages.ListMessage;

namespace TgPoster.API.Domain.UseCases.Messages.PreviewAiContent;

public interface IPreviewAiContentStorage
{
	Task<bool> ExistScheduleAsync(Guid scheduleId, Guid userId, CancellationToken ct);

	Task<OpenRouterDto?> GetOpenRouterByScheduleAsync(Guid scheduleId, Guid userId, CancellationToken ct);

	Task<GenerateAiContentPromptSettingDto?> GetPromptSettingByScheduleAsync(Guid scheduleId, CancellationToken ct);

	Task<List<FileDto>> GetMessageFilesAsync(
		Guid messageId,
		Guid scheduleId,
		Guid userId,
		IReadOnlyCollection<Guid> fileIds,
		CancellationToken ct
	);
}
