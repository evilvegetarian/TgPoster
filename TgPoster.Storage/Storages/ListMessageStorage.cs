using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.Models;
using TgPoster.API.Domain.UseCases.Messages.ListMessage;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Enum;
using FileDto = TgPoster.API.Domain.UseCases.Messages.ListMessage.FileDto;
using MessageDto = TgPoster.API.Domain.UseCases.Messages.ListMessage.MessageDto;
using MessageStatus = TgPoster.API.Domain.UseCases.Messages.ListMessage.MessageStatus;

namespace TgPoster.Storage.Storages;

internal sealed class ListMessageStorage(PosterContext context) : IListMessageStorage
{
	public Task<bool> ExistScheduleAsync(Guid scheduleId, Guid userId, CancellationToken ct)
	{
		return context.Schedules.AnyAsync(x => x.Id == scheduleId && x.UserId == userId, ct);
	}

	public Task<string?> GetApiTokenAsync(Guid scheduleId, CancellationToken ct)
	{
		return context.Schedules
			.Where(x => x.Id == scheduleId)
			.Select(x => x.TelegramBot.ApiTelegram)
			.FirstOrDefaultAsync(ct);
	}

	public async Task<PagedList<MessageDto>> GetMessagesAsync(ListMessageQuery request, CancellationToken ct)
	{
		var query = context.Messages
			.Where(message => message.ScheduleId == request.ScheduleId);

		switch (request.Status)
		{
			case MessageStatus.All:
				break;
			case MessageStatus.Planed:
				query = query.Where(message => message.IsVerified
				                               && message.TimePosting > DateTimeOffset.UtcNow
				                               && message.Status != Data.Enum.MessageStatus.Send);
				break;
			case MessageStatus.NotApproved:
				// Просроченные тоже показываем: неподтверждённый пост не уходит, а при подтверждении встаёт в свободный слот
				query = query.Where(message => !message.IsVerified
				                               && message.Status == Data.Enum.MessageStatus.Register);
				break;
			case MessageStatus.Delivered:
				query = query.Where(message => message.Status == Data.Enum.MessageStatus.Send);
				break;

			case MessageStatus.NotDelivered:
				query = query.Where(message =>
					message.Status != Data.Enum.MessageStatus.Send && message.TimePosting < DateTimeOffset.UtcNow);
				break;
			default:
				throw new ArgumentOutOfRangeException();
		}

		switch (request.SortBy)
		{
			case MessageSortBy.CreatedAt:
				query = request.SortDirection == SortDirection.Asc
					? query.OrderBy(m => m.Created)
					: query.OrderByDescending(m => m.Created);
				break;
			case MessageSortBy.SentAt:
				query = request.SortDirection == SortDirection.Asc
					? query.OrderBy(m => m.TimePosting)
					: query.OrderByDescending(m => m.TimePosting);
				break;
			default:
				throw new ArgumentOutOfRangeException();
		}

		if (!string.IsNullOrEmpty(request.SearchText))
		{
			var pattern = $"%{request.SearchText.Trim()}%";
			query = query.Where(message =>
				message.TextMessage != null && EF.Functions.ILike(message.TextMessage, pattern));
		}

		var totalCount = await query.CountAsync(ct);

		var messages = await query
			.Skip((request.PageNumber - 1) * request.PageSize)
			.Take(request.PageSize)
			.Include(message => message.MessageFiles)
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
				IsVerified = message.IsVerified,
				Created = message.Created,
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
			}).ToListAsync(ct);
		return new PagedList<MessageDto>(messages, totalCount);
	}
}
