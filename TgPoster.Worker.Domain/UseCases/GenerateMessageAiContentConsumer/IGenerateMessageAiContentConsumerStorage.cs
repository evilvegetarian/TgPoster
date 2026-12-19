using Shared.AiContent;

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
	IReadOnlyList<MessageAiMediaFileDto> Files
);

public interface IGenerateMessageAiContentConsumerStorage
{
	Task<MessageAiGenerationContextDto?> GetMessageContextAsync(Guid messageId, CancellationToken ct);

	Task<bool> SaveGeneratedTextIfUnchangedAsync(
		Guid messageId,
		string? expectedOriginalText,
		string generatedText,
		CancellationToken ct
	);
}
