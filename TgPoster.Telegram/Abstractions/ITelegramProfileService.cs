using TgPoster.Telegram.Models;

namespace TgPoster.Telegram.Abstractions;

/// <summary>
/// Сервис чтения и редактирования профиля Telegram-аккаунта
/// </summary>
public interface ITelegramProfileService
{
	/// <summary>
	/// Получить текущий профиль Telegram-аккаунта
	/// </summary>
	/// <param name="sessionId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<TelegramAccountProfile> GetProfileAsync(Guid sessionId, CancellationToken ct = default);

	/// <summary>
	/// Обновить имя, фамилию, описание «О себе» и личный канал профиля
	/// </summary>
	/// <param name="sessionId"></param>
	/// <param name="update"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<TelegramAccountProfile> UpdateProfileAsync(
		Guid sessionId,
		TelegramProfileUpdate update,
		CancellationToken ct = default
	);

	/// <summary>
	/// Загрузить новое фото профиля Telegram-аккаунта
	/// </summary>
	/// <param name="sessionId"></param>
	/// <param name="fileStream"></param>
	/// <param name="fileName"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<TelegramAccountProfile> UploadAvatarAsync(
		Guid sessionId,
		Stream fileStream,
		string fileName,
		CancellationToken ct = default
	);

	/// <summary>
	/// Удалить текущее фото профиля Telegram-аккаунта
	/// </summary>
	/// <param name="sessionId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<TelegramAccountProfile> DeleteAvatarAsync(Guid sessionId, CancellationToken ct = default);
}
