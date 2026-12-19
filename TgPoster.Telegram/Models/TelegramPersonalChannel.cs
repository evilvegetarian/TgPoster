namespace TgPoster.Telegram.Models;

/// <summary>
/// Публичный канал, доступный для закрепления в профиле Telegram-аккаунта
/// </summary>
/// <param name="Id"></param>
/// <param name="Title"></param>
/// <param name="Username"></param>
public sealed record TelegramPersonalChannel(long Id, string Title, string Username);
