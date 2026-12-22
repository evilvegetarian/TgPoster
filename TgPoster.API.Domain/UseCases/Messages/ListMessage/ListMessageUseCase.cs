using MediatR;
using Security.IdentityServices;
using Shared.Utilities;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Messages.DeletePublishedMessage;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Messages.ListMessage;

internal sealed class ListMessageUseCase(
	IListMessageStorage storage,
	IIdentityProvider provider,
	S3Options s3Options,
	TimeProvider timeProvider,
	FileAccessTokenService fileAccess
) : IRequestHandler<ListMessageQuery, PagedResponse<MessageResponse>>
{
	public async Task<PagedResponse<MessageResponse>> Handle(ListMessageQuery request, CancellationToken ct)
	{
		if (!await storage.ExistScheduleAsync(request.ScheduleId, provider.Current.UserId, ct))
		{
			throw new ScheduleNotFoundException(request.ScheduleId);
		}

		var pagedMessages = await storage.GetMessagesAsync(request, ct);
		var now = timeProvider.GetUtcNow();

		var messageResponses = pagedMessages.Items.Select(m => new MessageResponse
		{
			Id = m.Id,
			TextMessage = m.TextMessage,
			TranslationLanguage = m.TranslationLanguage,
			TranslationSeparator = m.TranslationSeparator,
			TranslatedText = m.TranslatedText,
			TranslationStatus = m.DisplayTranslationStatus,
			ScheduleId = m.ScheduleId,
			TimePosting = m.TimePosting,
			NeedApprove = !m.IsVerified,
			CanApprove = true,
			IsSent = m.IsSent,
			DeliveryStatus = m.DeliveryStatus,
			SendError = m.SendError,
			CanEditPublishedText = m.IsSent && m.HasTelegramTextMessage,
			CanDeleteFromChannel = m.IsSent
			                       && m.HasTelegramMessageIds
			                       && PublishedMessageDeleteWindow.IsOpen(m.TimePosting, now),
			DeleteFromChannelUntil = m.HasTelegramMessageIds
				? PublishedMessageDeleteWindow.GetDeadline(m.TimePosting)
				: null,
			HasVideo = m.Files.Any(f => f.ContentType.GetFileType() == FileTypes.Video),
			HasYouTubeAccount = m.HasYouTubeAccount,
			CrossPostEnabled = m.CrossPostEnabled,
			CrossPostFormat = m.CrossPostFormat,
			CrossPosts = m.CrossPosts,
			Files = m.Files.Select(file => new FileResponse
			{
				Id = file.Id,
				FileType = file.ContentType.GetFileType(),
				Url = file.ContentType.GetFileType() == FileTypes.Video
					? null
					: Url(file.IsInS3, file.Id),
				VideoUrl = file.ContentType.GetFileType() == FileTypes.Video
					? file.VideoClip is not null
						? Url(file.VideoClip.IsInS3, file.VideoClip.Id)
						: Url(file.IsInS3, file.Id)
					: null,
				DurationSeconds = file.Duration?.TotalSeconds,
				PreviewFiles = file.Previews.Select(pr => new PreviewFileResponse
				{
					Url = Url(pr.IsInS3, pr.Id)
				}).ToList()
			}).ToList()
		}).ToList();

		return new PagedResponse<MessageResponse>(
			messageResponses,
			pagedMessages.TotalCount,
			request.PageNumber,
			request.PageSize
		);

		string Url(bool isCached, Guid fileId)
		{
			return isCached
				? $"{s3Options.ServiceUrl}/{s3Options.BucketName}/{fileId}"
				: $"/api/v1/file/{fileId}/upload-s3?token={Uri.EscapeDataString(fileAccess.Create(fileId))}";
		}
	}
}
