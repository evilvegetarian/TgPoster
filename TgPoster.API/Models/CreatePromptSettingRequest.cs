using System.ComponentModel.DataAnnotations;

namespace TgPoster.API.Models;

/// <summary>
///     Request создания промптов
/// </summary>
public class CreatePromptSettingRequest
{
	/// <summary>
	///     Id расписания для которого Промпты
	/// </summary>
	[Required]
	public required Guid ScheduleId { get; set; }

	/// <summary>
	/// Тема и общий стиль канала
	/// </summary>
	[MaxLength(2000)]
	public string? Topic { get; set; }

	/// <summary>
	///     Промпт для текста
	/// </summary>
	[MaxLength(5000)]
	public string? TextPrompt { get; set; }

	/// <summary>
	///     Промпт для видео
	/// </summary>
	[MaxLength(5000)]
	public string? VideoPrompt { get; set; }

	/// <summary>
	///     Промпт для фото
	/// </summary>
	[MaxLength(5000)]
	public string? PhotoPrompt { get; set; }
}

/// <summary>
///     Request создания промптов
/// </summary>
public class EditPromptSettingRequest
{
	/// <summary>
	/// Тема и общий стиль канала
	/// </summary>
	[MaxLength(2000)]
	public string? Topic { get; set; }

	/// <summary>
	///     Промпт для текста
	/// </summary>
	[MaxLength(5000)]
	public string? TextPrompt { get; set; }

	/// <summary>
	///     Промпт для видео
	/// </summary>
	[MaxLength(5000)]
	public string? VideoPrompt { get; set; }

	/// <summary>
	///     Промпт для фото
	/// </summary>
	[MaxLength(5000)]
	public string? PhotoPrompt { get; set; }
}