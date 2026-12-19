using System.ComponentModel.DataAnnotations;

namespace TgPoster.API.Models;

/// <summary>
/// Запрос на обновление креатива в пуле медиа
/// </summary>
public sealed class UpdateRepostPromoItemRequest
{
	/// <summary>
	/// Участвует ли креатив в рассылке
	/// </summary>
	[Required]
	public required bool IsActive { get; set; }

	/// <summary>
	/// Варианты HTML-подписи
	/// </summary>
	public List<string> CaptionVariants { get; set; } = [];

	/// <summary>
	/// Сбросить историю повторов креатива и снять статус «Отработан»
	/// </summary>
	public bool ResetRepeatHistory { get; set; }
}
