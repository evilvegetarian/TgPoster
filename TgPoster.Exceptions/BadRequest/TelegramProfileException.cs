using TgPoster.Exceptions.Base;

namespace TgPoster.Exceptions.BadRequest;

/// <summary>
/// Ошибка чтения или обновления профиля Telegram-аккаунта
/// </summary>
/// <param name="message"></param>
public sealed class TelegramProfileException(string message) : DomainException(message);
