using System.ComponentModel.DataAnnotations;

namespace TgPoster.API.Domain.UseCases.PromptSetting.GeneratePromptSetting;

public sealed record GeneratePromptSettingResponse
{
	/// <summary>
	/// Тема и общий стиль канала
	/// </summary>
	[Required]
	public required string Topic { get; init; }

	/// <summary>
	/// Промпт для текстовых постов
	/// </summary>
	[Required]
	public required string TextPrompt { get; init; }

	/// <summary>
	/// Промпт для подписей к фото
	/// </summary>
	[Required]
	public required string PhotoPrompt { get; init; }

	/// <summary>
	/// Промпт для подписей к видео
	/// </summary>
	[Required]
	public required string VideoPrompt { get; init; }

	/// <summary>
	/// Количество проанализированных сообщений-образцов
	/// </summary>
	[Required]
	public required int AnalyzedMessagesCount { get; init; }
}
