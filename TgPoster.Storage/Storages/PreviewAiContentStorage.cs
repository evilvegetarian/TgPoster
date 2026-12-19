using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.UseCases.Messages.GenerateAiContent;
using TgPoster.API.Domain.UseCases.Messages.ListMessage;
using TgPoster.API.Domain.UseCases.Messages.PreviewAiContent;
using TgPoster.Storage.Data;

namespace TgPoster.Storage.Storages;

internal sealed class PreviewAiContentStorage(PosterContext context) : IPreviewAiContentStorage
{
	public Task<bool> ExistScheduleAsync(Guid scheduleId, Guid userId, CancellationToken ct) =>
		context.Schedules.AnyAsync(x => x.Id == scheduleId && x.UserId == userId, ct);

	public Task<OpenRouterDto?> GetOpenRouterByScheduleAsync(Guid scheduleId, Guid userId, CancellationToken ct) =>
		context.Schedules
			.Where(x => x.Id == scheduleId && x.UserId == userId && x.OpenRouterSetting != null)
			.Select(x => new OpenRouterDto
			{
				Model = x.OpenRouterSetting!.Model,
				Token = x.OpenRouterSetting.TokenHash,
				ScheduleId = x.Id
			})
			.FirstOrDefaultAsync(ct);

	public Task<GenerateAiContentPromptSettingDto?> GetPromptSettingByScheduleAsync(
		Guid scheduleId,
		CancellationToken ct
	) =>
		context.PromptSettings
			.Where(x => x.ScheduleId == scheduleId)
			.Select(x => new GenerateAiContentPromptSettingDto
			{
				Topic = x.Topic,
				TextPrompt = x.TextPrompt,
				PhotoPrompt = x.PicturePrompt,
				VideoPrompt = x.VideoPrompt
			})
			.FirstOrDefaultAsync(ct);

	public Task<List<FileDto>> GetMessageFilesAsync(
		Guid messageId,
		Guid scheduleId,
		Guid userId,
		IReadOnlyCollection<Guid> fileIds,
		CancellationToken ct
	) =>
		context.MessageFiles
			.AsNoTracking()
			.Where(file => file.MessageId == messageId
			               && file.Message.ScheduleId == scheduleId
			               && file.Message.Schedule.UserId == userId
			               && file.ParentFileId == null
			               && fileIds.Contains(file.Id))
			.OrderBy(file => file.Order)
			.Select(file => new FileDto
			{
				Id = file.Id,
				ContentType = file.ContentType,
				TgFileId = file.TgFileId,
				Previews = file.Thumbnails.Select(thumbnail => new PreviewDto
				{
					Id = thumbnail.Id,
					TgFileId = thumbnail.TgFileId
				}).ToList()
			})
			.ToListAsync(ct);
}
