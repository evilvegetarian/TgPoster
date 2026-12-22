using Shared.AiContent;
using Shared.Enums;

namespace TgPoster.Worker.Domain.UseCases.GenerateMessageAiContentConsumer;

public sealed record MessageAiMediaFileDto(
	string TgFileId,
	string ContentType,
	bool IsVideo,
	IReadOnlyList<string> ThumbnailTgFileIds
);

public sealed record MessageAiGenerationContextDto(
	Guid MessageId,
	bool IsPending,
	string? TextMessage,
	bool UseAiForPosts,
	string EncryptedBotToken,
	string? OpenRouterModel,
	string? EncryptedOpenRouterToken,
	AiPromptProfile Profile,
	IReadOnlyList<MessageAiMediaFileDto> Files,
	string? TranslationLanguage = null
);

public sealed record PendingTranslation(
	Guid MessageId,
	Guid ScheduleId,
	string Text,
	string Language,
	string? Model,
	string? EncryptedToken
);

public interface IGenerateMessageAiContentConsumerStorage
{
	Task<MessageAiGenerationContextDto?> GetMessageContextAsync(Guid messageId, CancellationToken ct);

	Task<PendingTranslation?> GetPendingTranslationAsync(Guid messageId, CancellationToken ct);

	Task SaveTranslationIfUnchangedAsync(
		PendingTranslation source, string? translation, MessageTranslationStatus status, CancellationToken ct);

	Task<bool> SaveGeneratedTextIfUnchangedAsync(
		Guid messageId,
		string? expectedOriginalText,
		string generatedText,
		CancellationToken ct
	);
}
