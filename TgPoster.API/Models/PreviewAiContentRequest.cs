using System.ComponentModel.DataAnnotations;

namespace TgPoster.API.Models;

/// <summary>
/// Запрос генерации текста или подписи поста по теме, черновику и медиафайлам
/// </summary>
public sealed class PreviewAiContentRequest
{
	/// <summary>
	/// Идентификатор расписания
	/// </summary>
	[Required]
	public required Guid ScheduleId { get; init; }

	/// <summary>
	/// Текущий текст поста для переписывания или дополнения
	/// </summary>
	[MaxLength(4096)]
	public string? TextMessage { get; init; }

	/// <summary>
	/// Тема поста или подсказка для модели
	/// </summary>
	[MaxLength(1000)]
	public string? Topic { get; init; }

	/// <summary>
	/// Идентификатор редактируемого сообщения для учёта уже загруженных файлов
	/// </summary>
	public Guid? MessageId { get; init; }

	/// <summary>
	/// Идентификаторы уже загруженных файлов сообщения
	/// </summary>
	public List<Guid>? ExistingFileIds { get; init; }

	/// <summary>
	/// Новые медиафайлы (фото или видео)
	/// </summary>
	public List<IFormFile>? Files { get; init; }
}
