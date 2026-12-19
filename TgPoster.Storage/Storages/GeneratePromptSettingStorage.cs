using Microsoft.EntityFrameworkCore;
using Shared.AiContent;
using TgPoster.API.Domain.UseCases.PromptSetting.GeneratePromptSetting;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Enum;

namespace TgPoster.Storage.Storages;

internal sealed class GeneratePromptSettingStorage(PosterContext context) : IGeneratePromptSettingStorage
{
	public Task<bool> ExistScheduleAsync(Guid scheduleId, Guid userId, CancellationToken ct) =>
		context.Schedules.AnyAsync(x => x.Id == scheduleId && x.UserId == userId, ct);

	public Task<PromptOpenRouterCredentialsDto?> GetOpenRouterAsync(
		Guid scheduleId,
		Guid? openRouterSettingId,
		Guid userId,
		CancellationToken ct
	)
	{
		var query = openRouterSettingId.HasValue
			? context.OpenRouterSettings.Where(x => x.Id == openRouterSettingId.Value && x.UserId == userId)
			: context.OpenRouterSettings.Where(x => x.ScheduleId == scheduleId && x.UserId == userId);

		return query
			.Select(x => new PromptOpenRouterCredentialsDto(x.Model, x.TokenHash))
			.FirstOrDefaultAsync(ct);
	}

	public Task<bool> IsTelegramSessionAuthorizedAsync(Guid sessionId, Guid userId, CancellationToken ct) =>
		context.TelegramSessions.AnyAsync(
			x => x.Id == sessionId
			     && x.UserId == userId
			     && x.IsActive
			     && x.Status == TelegramSessionStatus.Authorized,
			ct);

	public Task<List<PromptSamplePost>> GetRecentSchedulePostsAsync(Guid scheduleId, int limit, CancellationToken ct) =>
		context.Messages
			.AsNoTracking()
			.Where(x => x.ScheduleId == scheduleId && x.TextMessage != null && x.TextMessage != "")
			.OrderByDescending(x => x.Status == MessageStatus.Send)
			.ThenByDescending(x => x.Created)
			.Take(limit)
			.Select(x => new PromptSamplePost(
				x.TextMessage!,
				x.MessageFiles.Any(f => f.ParentFileId == null && f.FileType == FileTypes.Photo),
				x.MessageFiles.Any(f => f.ParentFileId == null
				                        && (f.FileType == FileTypes.Video || f.FileType == FileTypes.VideoClip))))
			.ToListAsync(ct);
}
