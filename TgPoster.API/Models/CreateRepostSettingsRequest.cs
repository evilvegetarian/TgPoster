using System.ComponentModel.DataAnnotations;
using Shared.Enums;

namespace TgPoster.API.Models;

/// <summary>
/// Создание настроек репоста/посева
/// </summary>
public sealed class CreateRepostSettingsRequest : IValidatableObject
{
	/// <summary>
	/// ID расписания (null — кампания только от пула медиа)
	/// </summary>
	public Guid? ScheduleId { get; set; }

	/// <summary>
	/// Название кампании (обязательно, если не указано расписание)
	/// </summary>
	[MaxLength(200)]
	public string? Name { get; set; }

	/// <summary>
	/// Режим источника контента кампании
	/// </summary>
	public RepostSourceMode SourceMode { get; set; } = RepostSourceMode.ScheduleOnly;

	/// <summary>
	/// ID Telegram сессии для выполнения репостов
	/// </summary>
	[Required]
	public required Guid TelegramSessionId { get; set; }

	/// <summary>
	/// Список целевых каналов/чатов для репоста (ID или @username)
	/// </summary>
	public List<string> Destinations { get; set; } = [];

	/// <summary>
	/// Валидация запроса
	/// </summary>
	/// <param name="validationContext"></param>
	/// <returns></returns>
	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
	{
		if (ScheduleId == Guid.Empty)
		{
			yield return new ValidationResult("Некорректный ScheduleId", [nameof(ScheduleId)]);
		}

		if (ScheduleId is null && string.IsNullOrWhiteSpace(Name))
		{
			yield return new ValidationResult("Необходимо указать Name для кампании без расписания", [nameof(Name)]);
		}

		if (ScheduleId is null && SourceMode != RepostSourceMode.MediaPoolOnly)
		{
			yield return new ValidationResult("Без расписания доступен только режим MediaPoolOnly", [nameof(SourceMode)]);
		}

		if (TelegramSessionId == Guid.Empty)
		{
			yield return new ValidationResult("Необходимо указать TelegramSessionId", [nameof(TelegramSessionId)]);
		}
	}
}