using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.UseCases.Messages.GenerateAiContent;
using TgPoster.API.Domain.UseCases.Messages.ListMessage;
using TgPoster.Storage.Data;

namespace TgPoster.Storage.Storages;

internal sealed class GenerateAiContentStorage(PosterContext context) : IGenerateAiContentStorage
{
	public Task<OpenRouterDto?> GetOpenRouterAsync(Guid messagId, Guid userId, CancellationToken ct)
	{
		return context.Messages
			.Where(m => m.Id == messagId && m.Schedule.OpenRouterSetting != null)
			.Where(m => m.Schedule.UserId == userId)
			.Select(x => new OpenRouterDto
			{
				Model = x.Schedule.OpenRouterSetting!.Model,
				Token = x.Schedule.OpenRouterSetting.TokenHash,
				ScheduleId = x.Schedule.Id
			})
			.FirstOrDefaultAsync(ct);
	}

	public Task<GenerateAiContentPromptSettingDto?> GetPromptSettingsAsync(Guid scheduleId, CancellationToken ct)
	{
		return context.PromptSettings
			.Where(x => x.ScheduleId == scheduleId)
			.Select(x => new GenerateAiContentPromptSettingDto
			{
				Topic = x.Topic,
				TextPrompt = x.TextPrompt,
				PhotoPrompt = x.PicturePrompt,
				VideoPrompt = x.VideoPrompt
			})
			.FirstOrDefaultAsync(ct);
	}

	public Task<GenerateAiContentMessageDto?> GetMessageAsync(Guid messageId, Guid userId, CancellationToken ct)
	{
		return context.Messages
			.Where(m => m.Id == messageId)
			.Where(m => m.Schedule.UserId == userId)
			.Select(x => new GenerateAiContentMessageDto
			{
				Id = x.Id,
				TextMessage = x.TextMessage,
				Files = x.MessageFiles
					.Where(file => file.ParentFileId == null)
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
					.ToList()
			})
			.FirstOrDefaultAsync(ct);
	}
}