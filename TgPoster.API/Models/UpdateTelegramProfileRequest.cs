using System.ComponentModel.DataAnnotations;

namespace TgPoster.API.Models;

/// <summary>
/// Запрос на обновление профиля Telegram-аккаунта
/// </summary>
public sealed class UpdateTelegramProfileRequest
{
	/// <summary>
	/// Имя аккаунта
	/// </summary>
	[Required]
	[MinLength(1)]
	[MaxLength(64)]
	public required string FirstName { get; set; }

	/// <summary>
	/// Фамилия аккаунта
	/// </summary>
	[MaxLength(64)]
	public string? LastName { get; set; }

	/// <summary>
	/// Описание «О себе» (Bio)
	/// </summary>
	[MaxLength(140)]
	public string? Bio { get; set; }

	/// <summary>
	/// ID личного канала для закрепления в профиле (null — убрать канал из профиля)
	/// </summary>
	public long? PersonalChannelId { get; set; }
}
