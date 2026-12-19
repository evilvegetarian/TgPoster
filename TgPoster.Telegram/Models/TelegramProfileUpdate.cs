namespace TgPoster.Telegram.Models;

/// <summary>
/// Данные для обновления профиля Telegram-аккаунта
/// </summary>
/// <param name="FirstName"></param>
/// <param name="LastName"></param>
/// <param name="Bio"></param>
/// <param name="PersonalChannelId"></param>
public sealed record TelegramProfileUpdate(
	string FirstName,
	string? LastName,
	string? Bio,
	long? PersonalChannelId
);
