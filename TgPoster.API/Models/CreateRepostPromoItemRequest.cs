using Microsoft.AspNetCore.Http;

namespace TgPoster.API.Models;

/// <summary>
/// Запрос на создание креатива в пуле медиа кампании репоста
/// </summary>
public sealed class CreateRepostPromoItemRequest
{
	/// <summary>
	/// Варианты HTML-подписи (выбираются случайно при отправке)
	/// </summary>
	public List<string> CaptionVariants { get; set; } = [];

	/// <summary>
	/// Медиафайлы креатива (фото и/или видео, до 10 штук)
	/// </summary>
	public List<IFormFile> Files { get; set; } = [];
}
