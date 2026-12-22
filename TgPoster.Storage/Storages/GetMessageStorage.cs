using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.UseCases.Messages.GetMessageById;
using TgPoster.API.Domain.UseCases.Messages.ListMessage;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Enum;

namespace TgPoster.Storage.Storages;

internal class GetMessageStorage(PosterContext context) : IGetMessageStorage
{
	public Task<MessageDto?> GetMessagesAsync(Guid id, Guid userId, CancellationToken ct)
	{
		return context.Messages
			.Where(sch => sch.Schedule.UserId == userId)
			.Where(mess => mess.Id == id)
			.Select(message => new MessageDto
			{
				Id = message.Id,
				TextMessage = message.TextMessage,
				TranslationLanguage = message.TranslationLanguage,
				TranslationSeparator = message.TranslationSeparator,
				TranslatedText = message.TranslatedText,
				TranslationStatus = message.TranslationStatus,
				Signature = message.Schedule.SignatureEnabled ? message.Schedule.SignatureFooter : null,
				ScheduleId = message.ScheduleId,
				TimePosting = message.TimePosting,
				IsSent = message.Status == Data.Enum.MessageStatus.Send,
				DeliveryStatus = message.Status == Data.Enum.MessageStatus.Register ? MessageDeliveryStatus.Planned
					: message.Status == Data.Enum.MessageStatus.InHandle || message.Status == Data.Enum.MessageStatus.Sending ? MessageDeliveryStatus.Sending
					: message.Status == Data.Enum.MessageStatus.Send ? MessageDeliveryStatus.Sent
					: message.Status == Data.Enum.MessageStatus.Error ? MessageDeliveryStatus.Failed
					: MessageDeliveryStatus.Cancelled,
				SendError = message.SendError,
				HasTelegramTextMessage = message.TelegramTextMessageId != null,
				HasTelegramMessageIds = message.TelegramMessageIds != null && message.TelegramMessageIds.Length > 0,
				HasYouTubeAccount = message.Schedule.YouTubeAccountId.HasValue,
				CrossPostEnabled = message.CrossPostEnabled,
				CrossPostFormat = message.CrossPostFormat,
				CrossPosts = message.CrossPosts
					.OrderBy(cp => cp.Created)
					.Select(cp => new CrossPostStatusResponse
					{
						Id = cp.Id,
						Platform = cp.Platform,
						AccountName = cp.AccountName,
						Status = cp.Status,
						ExternalUrl = cp.ExternalUrl,
						Error = cp.Error,
						PublishedAt = cp.PublishedAt
					}).ToList(),
				Files = message.MessageFiles
					.Where(file => file.ParentFileId == null)
					.OrderBy(file => file.Order)
					.Select(file => new FileDto
					{
						Id = file.Id,
						ContentType = file.ContentType,
						TgFileId = file.TgFileId,
						IsInS3 = file.IsInS3,
						Duration = file.Duration,
						Previews = file.Thumbnails
							.Where(x => x.FileType != FileTypes.VideoClip)
							.Select(x => new PreviewDto
							{
								Id = x.Id,
								TgFileId = x.TgFileId,
								IsInS3 = x.IsInS3
							}).ToList(),
						VideoClip = file.Thumbnails
							.Where(x => x.FileType == FileTypes.VideoClip)
							.Select(x => new PreviewDto
							{
								Id = x.Id,
								TgFileId = x.TgFileId,
								IsInS3 = x.IsInS3
							}).FirstOrDefault()
					}).ToList()
			}).FirstOrDefaultAsync(ct);
	}
}
