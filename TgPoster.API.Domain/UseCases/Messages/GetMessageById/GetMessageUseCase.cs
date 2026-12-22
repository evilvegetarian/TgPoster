using MediatR;
using Security.IdentityServices;
using Shared.Utilities;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Messages.DeletePublishedMessage;
using TgPoster.API.Domain.UseCases.Messages.ListMessage;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Messages.GetMessageById;

internal sealed class GetMessageUseCase(
	IGetMessageStorage storage,
	IIdentityProvider identity,
	S3Options s3Options,
	TimeProvider timeProvider,
	FileAccessTokenService fileAccess
) : IRequestHandler<GetMessageQuery, MessageResponse>
{
	public async Task<MessageResponse> Handle(GetMessageQuery request, CancellationToken ct)
	{
		var userId = identity.Current.UserId;
		var message = await storage.GetMessagesAsync(request.Id, userId, ct);

		if (message is null)
		{
			throw new MessageNotFoundException(request.Id);
		}

		return new MessageResponse
		{
			Id = message.Id,
			TextMessage = message.TextMessage,
			TranslationLanguage = message.TranslationLanguage,
			TranslationSeparator = message.TranslationSeparator,
			TranslatedText = message.TranslatedText,
			TranslationStatus = message.DisplayTranslationStatus,
			ScheduleId = message.ScheduleId,
			TimePosting = message.TimePosting,
			CanApprove = true,
			NeedApprove = !message.IsVerified,
			IsSent = message.IsSent,
			DeliveryStatus = message.DeliveryStatus,
			SendError = message.SendError,
			CanEditPublishedText = message.IsSent && message.HasTelegramTextMessage,
			CanDeleteFromChannel = message.IsSent
			                       && message.HasTelegramMessageIds
			                       && PublishedMessageDeleteWindow.IsOpen(message.TimePosting, timeProvider.GetUtcNow()),
			DeleteFromChannelUntil = message.HasTelegramMessageIds
				? PublishedMessageDeleteWindow.GetDeadline(message.TimePosting)
				: null,
			HasYouTubeAccount = message.HasYouTubeAccount,
			CrossPostEnabled = message.CrossPostEnabled,
			CrossPostFormat = message.CrossPostFormat,
			CrossPosts = message.CrossPosts,
			HasVideo = message.Files.Any(f => f.ContentType.GetFileType() == FileTypes.Video),
			Files = message.Files.Select(file => new FileResponse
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
		};

		string Url(bool isCached, Guid fileId)
		{
			return isCached
				? $"{s3Options.ServiceUrl}/{s3Options.BucketName}/{fileId}"
				: $"/api/v1/file/{fileId}/upload-s3?token={Uri.EscapeDataString(fileAccess.Create(fileId))}";
		}
	}
}
