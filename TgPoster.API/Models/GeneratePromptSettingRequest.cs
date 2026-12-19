using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Shared.Enums;

namespace TgPoster.API.Models;

/// <summary>
/// Запрос автоматической генерации промптов расписания
/// </summary>
public sealed class GeneratePromptSettingRequest : IValidatableObject
{
	/// <summary>
	/// Идентификатор расписания
	/// </summary>
	[Required]
	public required Guid ScheduleId { get; init; }

	/// <summary>
	/// Идентификатор настройки OpenRouter (необязательно, если модель уже привязана к расписанию)
	/// </summary>
	public Guid? OpenRouterSettingId { get; init; }

	/// <summary>
	/// Источник примеров для генерации промптов
	/// </summary>
	[Required]
	public required PromptGenerationSource Source { get; init; }

	/// <summary>
	/// Тема и пожелания к стилю канала
	/// </summary>
	[MaxLength(2000)]
	public string? Topic { get; init; }

	/// <summary>
	/// Username или ссылка на публичный Telegram-канал
	/// </summary>
	[MaxLength(200)]
	public string? Channel { get; init; }

	/// <summary>
	/// Идентификатор Telegram-сессии для чтения сообщений канала
	/// </summary>
	public Guid? TelegramSessionId { get; init; }

	/// <summary>
	/// Количество последних сообщений-образцов для анализа
	/// </summary>
	[Range(5, 50)]
	[DefaultValue(20)]
	public int SampleCount { get; init; } = 20;

	/// <summary>
	/// Проверить согласованность параметров выбранного источника
	/// </summary>
	/// <param name="validationContext"></param>
	/// <returns></returns>
	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
	{
		if (ScheduleId == Guid.Empty)
		{
			yield return new ValidationResult("Необходимо указать ScheduleId", [nameof(ScheduleId)]);
		}

		if (Source == PromptGenerationSource.TopicOnly && string.IsNullOrWhiteSpace(Topic))
		{
			yield return new ValidationResult("Укажите тему и пожелания к стилю", [nameof(Topic)]);
		}

		if (Source == PromptGenerationSource.TelegramChannel)
		{
			if (string.IsNullOrWhiteSpace(Channel))
			{
				yield return new ValidationResult("Укажите username или ссылку на канал", [nameof(Channel)]);
			}

			if (TelegramSessionId is null || TelegramSessionId == Guid.Empty)
			{
				yield return new ValidationResult(
					"Выберите Telegram-сессию для чтения канала",
					[nameof(TelegramSessionId)]);
			}
		}
	}
}
