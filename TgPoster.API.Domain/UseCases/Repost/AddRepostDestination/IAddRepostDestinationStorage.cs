using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.Repost.AddRepostDestination;

public interface IAddRepostDestinationStorage
{
	/// <summary>
	///     Получает сессию и общие настройки RepostSettings, копируемые на новый канал.
	/// </summary>
	/// <param name="repostSettingsId">Id настроек репоста.</param>
	/// <param name="userId">Id текущего пользователя.</param>
	/// <param name="ct">Токен отмены.</param>
	/// <returns>Информация о настройках репоста или null, если настройки не найдены или принадлежат другому пользователю.</returns>
	Task<RepostSettingsInfo?> GetSettingsInfoAsync(Guid repostSettingsId, Guid userId, CancellationToken ct);

	/// <summary>
	///     Проверяет существует ли уже destination с таким ChatIdentifier для данного RepostSettings.
	/// </summary>
	Task<bool> DestinationExistsAsync(Guid repostSettingsId, long chatIdentifier, CancellationToken ct);

	/// <summary>
	///     Создаёт или обновляет запись в Discover для канала и фиксирует статусы прав на отправку.
	///     Сохраняется независимо (до валидации прав), чтобы Discover знал и о недоступных для постинга каналах.
	/// </summary>
	/// <param name="chatId">Id чата/канала в Telegram.</param>
	/// <param name="title">Название канала/чата.</param>
	/// <param name="username">Username канала (без @).</param>
	/// <param name="memberCount">Количество участников/подписчиков.</param>
	/// <param name="chatType">Тип чата (канал/группа).</param>
	/// <param name="canSendMessages">Может ли рядовой участник писать в чат (общее право, без личных ограничений аккаунта).</param>
	/// <param name="canSendMedia">Может ли рядовой участник слать медиа в чат (общее право, без личных ограничений аккаунта).</param>
	/// <param name="ct">Токен отмены.</param>
	/// <returns>Id записи Discover.</returns>
	Task<Guid> UpsertDiscoveredChannelAsync(
		long chatId,
		string? title,
		string? username,
		int? memberCount,
		ChatType chatType,
		bool canSendMessages,
		bool canSendMedia,
		CancellationToken ct
	);

	/// <summary>
	///     Добавляет новый destination с расширенной информацией о канале, связывая его с записью Discover.
	/// </summary>
	/// <param name="repostSettingsId">Id настроек репоста.</param>
	/// <param name="chatId">Id чата/канала в Telegram.</param>
	/// <param name="title">Название канала/чата.</param>
	/// <param name="username">Username канала (без @).</param>
	/// <param name="memberCount">Количество участников/подписчиков.</param>
	/// <param name="chatType">Тип чата (канал/группа).</param>
	/// <param name="chatStatus">Статус доступа к чату.</param>
	/// <param name="avatarBase64">Аватарка в формате base64 data URI.</param>
	/// <param name="discoveredChannelId">Id связанной записи Discover.</param>
	/// <param name="delayMinSeconds">Минимальная задержка перед репостом (секунды).</param>
	/// <param name="delayMaxSeconds">Максимальная задержка перед репостом (секунды).</param>
	/// <param name="repostEveryNth">Репостить каждое N-е сообщение (1 = каждое).</param>
	/// <param name="skipProbability">Вероятность пропуска репоста (0-100%).</param>
	/// <param name="maxRepostsPerDay">Максимальное количество репостов в день (null = без лимита).</param>
	/// <param name="dropAuthor">Пересылать без указания исходного канала</param>
	/// <param name="dropMediaCaptions">Убирать подпись у медиа</param>
	/// <param name="ct">Токен отмены.</param>
	/// <returns>Id созданного destination.</returns>
	Task<Guid> AddDestinationAsync(
		Guid repostSettingsId,
		long chatId,
		string? title,
		string? username,
		int? memberCount,
		ChatType chatType,
		ChatStatus chatStatus,
		string? avatarBase64,
		Guid discoveredChannelId,
		int delayMinSeconds,
		int delayMaxSeconds,
		int repostEveryNth,
		int skipProbability,
		int? maxRepostsPerDay,
		bool dropAuthor,
		bool dropMediaCaptions,
		bool removeSignature,
		bool removeLinks,
		RepostSourceMode? sourceModeOverride,
		CancellationToken ct
	);

	/// <summary>
	/// Фиксирует бан аккаунта сессии в чате: автоматика больше не будет пробовать туда пересылать
	/// </summary>
	/// <param name="telegramSessionId"></param>
	/// <param name="chatId"></param>
	/// <param name="error"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task AddAccountBanAsync(Guid telegramSessionId, long chatId, string? error, CancellationToken ct);

	/// <summary>
	/// Снимает зафиксированный бан аккаунта сессии в чате: доступ только что проверен
	/// </summary>
	/// <param name="telegramSessionId"></param>
	/// <param name="chatId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task RemoveAccountBanAsync(Guid telegramSessionId, long chatId, CancellationToken ct);
}