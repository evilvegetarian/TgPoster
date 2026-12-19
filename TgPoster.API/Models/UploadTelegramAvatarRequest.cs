using System.ComponentModel.DataAnnotations;

namespace TgPoster.API.Models;

/// <summary>
/// Запрос на загрузку аватарки профиля Telegram-аккаунта
/// </summary>
public sealed class UploadTelegramAvatarRequest
{
	/// <summary>
	/// Файл изображения (JPG, PNG или WebP, до 10 МБ)
	/// </summary>
	[Required]
	public required IFormFile File { get; set; }
}
