namespace Shared.AiContent;

/// <summary>
/// Набор AI-инструкций расписания: общая тема/стиль и профильные промпты по типу контента
/// </summary>
/// <param name="Topic"></param>
/// <param name="TextPrompt"></param>
/// <param name="PhotoPrompt"></param>
/// <param name="VideoPrompt"></param>
public sealed record AiPromptProfile(
	string? Topic,
	string? TextPrompt,
	string? PhotoPrompt,
	string? VideoPrompt
)
{
	public static AiPromptProfile Empty { get; } = new(null, null, null, null);

	public bool HasAnyInstruction =>
		!string.IsNullOrWhiteSpace(Topic)
		|| !string.IsNullOrWhiteSpace(TextPrompt)
		|| !string.IsNullOrWhiteSpace(PhotoPrompt)
		|| !string.IsNullOrWhiteSpace(VideoPrompt);
}
