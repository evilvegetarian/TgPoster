using System.ComponentModel.DataAnnotations;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;

/// <summary>
/// Публичный канал, доступный для закрепления в профиле Telegram-аккаунта
/// </summary>
public sealed record TelegramPersonalChannelResponse
{
	/// <summary>
	/// Telegram ID канала (без префикса -100)
	/// </summary>
	[Required]
	public required long Id { get; init; }

	/// <summary>
	/// Название канала
	/// </summary>
	[Required]
	public required string Title { get; init; }

	/// <summary>
	/// Username канала без @
	/// </summary>
	[Required]
	public required string Username { get; init; }
}

/// <summary>
/// Профиль Telegram-аккаунта
/// </summary>
public sealed record TelegramProfileResponse
{
	/// <summary>
	/// Имя аккаунта
	/// </summary>
	[Required]
	public required string FirstName { get; init; }

	/// <summary>
	/// Фамилия аккаунта
	/// </summary>
	public string? LastName { get; init; }

	/// <summary>
	/// Username аккаунта без @
	/// </summary>
	public string? Username { get; init; }

	/// <summary>
	/// Описание «О себе» (Bio)
	/// </summary>
	public string? Bio { get; init; }

	/// <summary>
	/// Есть ли у аккаунта Telegram Premium
	/// </summary>
	[Required]
	public required bool IsPremium { get; init; }

	/// <summary>
	/// Максимальная длина описания «О себе» (70 для обычного, 140 для Premium)
	/// </summary>
	[Required]
	public required int BioMaxLength { get; init; }

	/// <summary>
	/// Установлена ли аватарка профиля
	/// </summary>
	[Required]
	public required bool HasAvatar { get; init; }

	/// <summary>
	/// Превью текущей аватарки в формате data URL
	/// </summary>
	public string? AvatarUrl { get; init; }

	/// <summary>
	/// ID закреплённого личного канала (без префикса -100)
	/// </summary>
	public long? PersonalChannelId { get; init; }

	/// <summary>
	/// Публичные каналы, где аккаунт является владельцем и может закрепить канал в профиле
	/// </summary>
	[Required]
	public required List<TelegramPersonalChannelResponse> AvailablePersonalChannels { get; init; }

	internal static TelegramProfileResponse FromModel(TelegramAccountProfile model) => new()
	{
		FirstName = model.FirstName,
		LastName = model.LastName,
		Username = model.Username,
		Bio = model.Bio,
		IsPremium = model.IsPremium,
		BioMaxLength = model.BioMaxLength,
		HasAvatar = model.HasAvatar,
		AvatarUrl = model.AvatarUrl,
		PersonalChannelId = model.PersonalChannelId,
		AvailablePersonalChannels = model.AvailablePersonalChannels
			.Select(ch => new TelegramPersonalChannelResponse
			{
				Id = ch.Id,
				Title = ch.Title,
				Username = ch.Username
			})
			.ToList()
	};
}
