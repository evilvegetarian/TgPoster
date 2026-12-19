namespace TgPoster.Telegram.Models;

/// <summary>
/// Текущие данные профиля Telegram-аккаунта
/// </summary>
public sealed record TelegramAccountProfile
{
	public required string FirstName { get; init; }
	public string? LastName { get; init; }
	public string? Username { get; init; }
	public string? Bio { get; init; }
	public required bool IsPremium { get; init; }
	public required int BioMaxLength { get; init; }
	public required bool HasAvatar { get; init; }
	public string? AvatarUrl { get; init; }
	public long? PersonalChannelId { get; init; }
	public required IReadOnlyList<TelegramPersonalChannel> AvailablePersonalChannels { get; init; }
}
