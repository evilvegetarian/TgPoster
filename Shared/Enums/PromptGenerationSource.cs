namespace Shared.Enums;

/// <summary>
/// Источник данных для автоматической генерации промптов расписания
/// </summary>
public enum PromptGenerationSource
{
	TopicOnly,
	TelegramChannel,
	ScheduleMessages
}
