using Shared.Enums;
using Shared.Utilities;

namespace TgPoster.API.Domain.UseCases.Messages.ListMessage;

public sealed class MessageDto
{
	public required Guid Id { get; set; }
	public required Guid ScheduleId { get; set; }
	public required DateTimeOffset TimePosting { get; set; }
	public string? TextMessage { get; set; }
	public string? TranslationLanguage { get; set; }
	public string? TranslationSeparator { get; set; }
	public string? TranslatedText { get; set; }
	public MessageTranslationStatus? TranslationStatus { get; set; }
	public string? Signature { get; set; }
	public MessageTranslationStatus? DisplayTranslationStatus =>
		!IsSent && TranslationStatus == MessageTranslationStatus.Ready
		&& PostSignatureComposer.TextLength(PostSignatureComposer.ComposeTranslated(
			TextMessage, TranslatedText, TranslationSeparator, Signature)) > TelegramLimits.MessageLength
			? MessageTranslationStatus.TooLong
			: TranslationStatus;
	public bool IsVerified { get; set; }
	public List<FileDto> Files { get; set; } = [];
	public DateTimeOffset? Created { get; set; }
	public bool IsSent { get; set; }
	public required MessageDeliveryStatus DeliveryStatus { get; set; }
	public string? SendError { get; set; }
	public bool HasTelegramTextMessage { get; set; }
	public bool HasTelegramMessageIds { get; set; }
	public bool HasYouTubeAccount { get; set; }
	public bool CrossPostEnabled { get; set; }
	public CrossPostFormat? CrossPostFormat { get; set; }
	public List<CrossPostStatusResponse> CrossPosts { get; set; } = [];
}