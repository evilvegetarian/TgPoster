namespace Shared.AiContent;

/// <summary>
/// Входные данные для сборки промпта генерации поста или подписи к медиа
/// </summary>
/// <param name="Profile"></param>
/// <param name="ExistingText"></param>
/// <param name="PostTopic"></param>
/// <param name="Media"></param>
/// <param name="HasVideoWithoutPreviews"></param>
public sealed record AiPostGenerationInput(
	AiPromptProfile Profile,
	string? ExistingText,
	string? PostTopic,
	IReadOnlyList<AiMediaAttachment> Media,
	bool HasVideoWithoutPreviews = false
);
