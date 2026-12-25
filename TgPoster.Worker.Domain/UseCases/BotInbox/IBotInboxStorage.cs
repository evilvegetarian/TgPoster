using Shared.Enums;
using Shared.Telegram;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

public interface IBotInboxStorage
{
	/// <summary>
	///     Возвращает список ботов для приёма сообщений
	/// </summary>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<BotPollingTarget>> GetActiveBotsAsync(CancellationToken ct);

	/// <summary>
	///     Возвращает активные расписания, привязанные к указанному боту
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<BotInboxScheduleItem>> GetActiveSchedulesAsync(Guid botId, CancellationToken ct);

	/// <summary>
	///     Возвращает все расписания бота с параметрами подписи и активности
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<BotScheduleDetails>> GetAllBotSchedulesAsync(Guid botId, CancellationToken ct);

	/// <summary>
	///     Возвращает активное расписание бота по идентификатору
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotInboxScheduleItem?> GetActiveScheduleAsync(Guid botId, Guid scheduleId, CancellationToken ct);

	/// <summary>
	///     Возвращает подробную информацию о расписании бота (включая подпись)
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotScheduleDetails?> GetScheduleDetailsAsync(Guid botId, Guid scheduleId, CancellationToken ct);

	/// <summary>
	/// Возвращает настройки приёма постов для конкретного чата в боте
	/// </summary>
	Task<BotInboxSettingsDto> GetSettingsAsync(Guid botId, long chatId, CancellationToken ct);

	/// <summary>
	/// Сохраняет настройки приёма постов для конкретного чата в боте
	/// </summary>
	Task<BotInboxSettingsDto> SaveSettingsAsync(
		Guid botId,
		long chatId,
		BotInboxSettingsDto settings,
		CancellationToken ct
	);

	/// <summary>
	///     Выполняет операцию под транзакционной блокировкой расписания для безопасного выделения слота
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="action"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<T> ExecuteInScheduleLockAsync<T>(
		Guid scheduleId,
		Func<CancellationToken, Task<T>> action,
		CancellationToken ct
	);

	/// <summary>
	///     Возвращает сетку времени публикаций расписания по дням недели
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<Dictionary<DayOfWeek, List<TimeOnly>>> GetScheduleTimeAsync(Guid scheduleId, CancellationToken ct);

	/// <summary>
	///     Полностью заменяет недельную сетку времени публикаций расписания (в UTC)
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="utcDays"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task ReplaceScheduleDaysAsync(
		Guid scheduleId,
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> utcDays,
		CancellationToken ct
	);

	/// <summary>
	///     Обновляет подпись канала и признак её включения у расписания
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="signatureFooter"></param>
	/// <param name="signatureEnabled"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpdateScheduleSignatureAsync(
		Guid botId,
		Guid scheduleId,
		string? signatureFooter,
		bool signatureEnabled,
		CancellationToken ct
	);

	/// <summary>
	///     Обновляет случайный разброс времени публикации расписания в минутах
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="timeJitterMinutes"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpdateScheduleTimeJitterAsync(
		Guid botId,
		Guid scheduleId,
		int timeJitterMinutes,
		CancellationToken ct
	);

	/// <summary>
	///     Обновляет идентификатор часового пояса IANA у расписания
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="timeZoneId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpdateScheduleTimeZoneAsync(
		Guid botId,
		Guid scheduleId,
		string timeZoneId,
		CancellationToken ct
	);

	/// <summary>
	///     Обновляет режим и список реакций у расписания бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="reactionMode"></param>
	/// <param name="reactionEmojis"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpdateScheduleReactionsAsync(
		Guid botId,
		Guid scheduleId,
		ScheduleReactionMode reactionMode,
		string[] reactionEmojis,
		CancellationToken ct
	);

	/// <summary>
	///     Возвращает занятые времена публикаций расписания после указанного момента
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="from"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<DateTimeOffset>> GetOccupiedTimesAsync(Guid scheduleId, DateTimeOffset from, CancellationToken ct);

	/// <summary>
	///     Возвращает идентификаторы запланированных постов в статусе Register после указанного момента, упорядоченные по времени
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="from"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<Guid>> GetPlannedMessageIdsAsync(Guid scheduleId, DateTimeOffset from, CancellationToken ct);

	/// <summary>
	///     Возвращает данные запланированных постов для перемешивания очереди
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="from"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<BotScheduleShuffleSlot>> GetPlannedShuffleSlotsAsync(
		Guid scheduleId,
		DateTimeOffset from,
		CancellationToken ct
	);

	/// <summary>
	///     Обновляет время публикации для указанного списка сообщений
	/// </summary>
	/// <param name="updates"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpdateMessageTimesAsync(
		IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)> updates,
		CancellationToken ct
	);

	Task<bool> NeedsTranslationAsync(Guid botId, Guid messageId, CancellationToken ct);

	/// <summary>
	/// Создаёт пост в расписании (подтверждённый или ожидающий модерации)
	/// </summary>
	Task<Guid> CreateMessageAsync(
		Guid scheduleId,
		string? text,
		DateTimeOffset timePosting,
		IReadOnlyList<BotInboxMediaItem> media,
		CancellationToken ct,
		bool isVerified = true
	);

	/// <summary>
	///     Удаляет ещё не отправленный пост из очереди, если он принадлежит боту и находится в статусе Register
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> DeletePendingMessageAsync(Guid botId, Guid messageId, CancellationToken ct);

	/// <summary>
	///     Переводит ожидающий пост в статус InHandle со временем немедленной отправки
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="sendAt"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> PrepareMessageForImmediateSendAsync(
		Guid botId,
		Guid messageId,
		DateTimeOffset sendAt,
		CancellationToken ct
	);

	/// <summary>
	///     Возвращает статистику очередей по всем расписаниям бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="now"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<Dictionary<Guid, BotScheduleQueueStats>> GetBotQueueStatsAsync(
		Guid botId,
		DateTimeOffset now,
		CancellationToken ct
	);

	/// <summary>
	///     Возвращает статистику очереди указанного расписания бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="now"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotScheduleQueueStats> GetScheduleQueueStatsAsync(
		Guid botId,
		Guid scheduleId,
		DateTimeOffset now,
		CancellationToken ct
	);

	/// <summary>
	///     Изменяет признак активности расписания (пауза или возобновление)
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="isActive"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool?> SetScheduleActiveAsync(
		Guid botId,
		Guid scheduleId,
		bool isActive,
		CancellationToken ct
	);

	/// <summary>
	///     Возвращает страницу постов расписания по выбранной категории
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="scheduleId"></param>
	/// <param name="category"></param>
	/// <param name="now"></param>
	/// <param name="page"></param>
	/// <param name="pageSize"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotPostListPage> GetSchedulePostsPageAsync(
		Guid botId,
		Guid scheduleId,
		BotPostListCategory category,
		DateTimeOffset now,
		int page,
		int pageSize,
		CancellationToken ct
	);

	/// <summary>
	///     Возвращает подробную карточку поста для просмотра и редактирования в боте
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotPostDetails?> GetPostDetailsAsync(Guid botId, Guid messageId, CancellationToken ct);

	/// <summary>
	///     Обновляет текст редактируемого поста (с запретом пустого поста без медиа)
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="text"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> UpdatePostTextAsync(Guid botId, Guid messageId, string? text, CancellationToken ct);

	/// <summary>
	///     Обновляет время публикации редактируемого поста и возвращает его в статус Register при необходимости
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="timePosting"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> UpdatePostTimeAsync(Guid botId, Guid messageId, DateTimeOffset timePosting, CancellationToken ct);

	/// <summary>
	///     Заменяет медиа-вложения редактируемого поста (с запретом пустого поста без текста)
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="media"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> ReplacePostMediaAsync(
		Guid botId,
		Guid messageId,
		IReadOnlyList<BotInboxMediaItem> media,
		CancellationToken ct
	);

	/// <summary>
	///     Одобряет пост на модерации и при необходимости обновляет его время публикации
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="newTimePosting"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> ApprovePostAsync(
		Guid botId,
		Guid messageId,
		DateTimeOffset? newTimePosting,
		CancellationToken ct
	);

	/// <summary>
	///     Повторно ставит упавший с ошибкой пост в очередь или на немедленную отправку
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="timePosting"></param>
	/// <param name="immediate"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> RetryPostAsync(
		Guid botId,
		Guid messageId,
		DateTimeOffset timePosting,
		bool immediate,
		CancellationToken ct
	);

	/// <summary>
	///     Удаляет редактируемый пост (в статусе Register, InHandle или Error), принадлежащий боту
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="messageId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> DeleteEditableMessageAsync(Guid botId, Guid messageId, CancellationToken ct);

	/// <summary>
	/// Проверить, настроены ли у расписания OpenRouter и хотя бы одна AI-инструкция
	/// </summary>
	/// <param name="scheduleId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> HasAiGenerationConfiguredAsync(Guid scheduleId, CancellationToken ct);

	/// <summary>
	/// Возвращает кампании репоста/посева владельца бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<BotRepostCampaignItem>> GetBotRepostCampaignsAsync(Guid botId, CancellationToken ct);

	/// <summary>
	/// Возвращает сведения о кампании репоста/посева владельца бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="repostSettingsId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotRepostCampaignItem?> GetBotRepostCampaignAsync(Guid botId, Guid repostSettingsId, CancellationToken ct);

	/// <summary>
	/// Переключает активность кампании репоста/посева владельца бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="repostSettingsId"></param>
	/// <param name="isActive"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> SetBotRepostCampaignActiveAsync(Guid botId, Guid repostSettingsId, bool isActive, CancellationToken ct);

	/// <summary>
	/// Возвращает страницу креативов пула медиа кампании
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="repostSettingsId"></param>
	/// <param name="page"></param>
	/// <param name="pageSize"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotPromoItemPage> GetBotPromoItemsAsync(
		Guid botId,
		Guid repostSettingsId,
		int page,
		int pageSize,
		CancellationToken ct
	);

	/// <summary>
	/// Возвращает карточку креатива пула медиа
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="promoItemId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<BotPromoItemDetails?> GetBotPromoItemAsync(Guid botId, Guid promoItemId, CancellationToken ct);

	/// <summary>
	/// Создаёт креатив в пуле медиа кампании владельца бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="repostSettingsId"></param>
	/// <param name="captionVariants"></param>
	/// <param name="files"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<Guid?> CreateBotPromoItemAsync(
		Guid botId,
		Guid repostSettingsId,
		string[] captionVariants,
		IReadOnlyList<BotSavePromoFileInput> files,
		CancellationToken ct
	);

	/// <summary>
	/// Переключает активность креатива пула медиа
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="promoItemId"></param>
	/// <param name="isActive"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> SetBotPromoItemActiveAsync(Guid botId, Guid promoItemId, bool isActive, CancellationToken ct);

	/// <summary>
	/// Добавляет новый вариант подписи к креативу пула медиа
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="promoItemId"></param>
	/// <param name="caption"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> AddBotPromoItemCaptionAsync(Guid botId, Guid promoItemId, string caption, CancellationToken ct);

	/// <summary>
	/// Очищает все варианты подписи креатива, если у него есть медиафайлы
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="promoItemId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> ClearBotPromoItemCaptionsAsync(Guid botId, Guid promoItemId, CancellationToken ct);

	/// <summary>
	/// Удаляет креатив пула медиа и возвращает ключи его файлов в S3 для очистки
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="promoItemId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<string>?> DeleteBotPromoItemAsync(Guid botId, Guid promoItemId, CancellationToken ct);

	/// <summary>
	/// Сбрасывает историю повторов креатива, снимает статус отработанного и включает его
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="promoItemId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> ResetBotPromoItemHistoryAsync(Guid botId, Guid promoItemId, CancellationToken ct);

	/// <summary>
	/// Обновляет режим повторов и паузу в днях для пула медиа кампании владельца бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="repostSettingsId"></param>
	/// <param name="mode"></param>
	/// <param name="cooldownDays"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> SetBotRepostRepeatModeAsync(
		Guid botId,
		Guid repostSettingsId,
		RepostPoolRepeatMode mode,
		int? cooldownDays,
		CancellationToken ct
	);

	/// <summary>
	/// Обновляет сохранённый @username бота в БД
	/// </summary>
	Task UpdateBotUsernameAsync(Guid botId, string username, CancellationToken ct);

	/// <summary>
	/// Проверяет, имеет ли приватный чат активный доступ к боту (владелец или активный участник)
	/// </summary>
	Task<bool> IsAuthorizedChatAsync(Guid botId, long chatId, CancellationToken ct);

	/// <summary>
	/// Разрешает приглашённого участника бота по Telegram chatId и обновляет его имя/username при изменении
	/// </summary>
	Task<BotChatAuthResult> ResolveChatActorAsync(
		Guid botId,
		long chatId,
		string? telegramUsername,
		string? telegramFirstName,
		CancellationToken ct
	);

	/// <summary>
	/// Активирует одноразовую ссылку-приглашение и привязывает Telegram chatId участника
	/// </summary>
	Task<BotInviteRedeemResult> RedeemInviteAsync(
		Guid botId,
		string inviteToken,
		long chatId,
		string? telegramUsername,
		string? telegramFirstName,
		DateTimeOffset now,
		CancellationToken ct
	);

	/// <summary>
	/// Возвращает количество участников бота
	/// </summary>
	Task<int> GetBotMembersCountAsync(Guid botId, CancellationToken ct);

	/// <summary>
	/// Возвращает список всех участников бота с их расписаниями и правами
	/// </summary>
	Task<List<BotMemberDetails>> GetBotMembersAsync(Guid botId, CancellationToken ct);

	/// <summary>
	/// Возвращает карточку участника бота с его расписаниями и правами
	/// </summary>
	Task<BotMemberDetails?> GetBotMemberAsync(Guid botId, Guid memberId, CancellationToken ct);

	/// <summary>
	/// Создаёт нового участника бота (по инвайт-токену или числовому Telegram ID)
	/// </summary>
	Task<BotCreateMemberOutcome> CreateBotMemberAsync(
		Guid botId,
		string displayName,
		long? chatId,
		string? inviteToken,
		DateTimeOffset? inviteExpiresAt,
		CancellationToken ct
	);

	/// <summary>
	/// Обновляет отображаемое имя участника бота
	/// </summary>
	Task<bool> UpdateBotMemberDisplayNameAsync(Guid botId, Guid memberId, string displayName, CancellationToken ct);

	/// <summary>
	/// Приостанавливает или возобновляет доступ участника и возвращает его chatId (если привязан)
	/// </summary>
	Task<(bool Found, long? ChatId)> SetBotMemberActiveAsync(
		Guid botId,
		Guid memberId,
		bool isActive,
		CancellationToken ct
	);

	/// <summary>
	/// Обновляет уровень доступа участника к разделу «Посев»
	/// </summary>
	Task<bool> SetBotMemberRepostPoolAccessAsync(
		Guid botId,
		Guid memberId,
		BotRepostPoolAccess access,
		CancellationToken ct
	);

	/// <summary>
	/// Перевыпускает одноразовую инвайт-ссылку участника (с опциональным сбросом текущей привязки Telegram)
	/// </summary>
	Task<(bool Found, long? PreviousChatId)> RegenerateBotMemberInviteAsync(
		Guid botId,
		Guid memberId,
		string inviteToken,
		DateTimeOffset inviteExpiresAt,
		bool resetBinding,
		CancellationToken ct
	);

	/// <summary>
	/// Удаляет участника бота и возвращает его chatId для сброса активной сессии
	/// </summary>
	Task<(bool Found, long? ChatId)> DeleteBotMemberAsync(Guid botId, Guid memberId, CancellationToken ct);

	/// <summary>
	/// Возвращает привязку прав участника к расписанию по идентификатору записи прав
	/// </summary>
	Task<BotMemberScheduleView?> GetBotMemberScheduleAsync(Guid botId, Guid memberScheduleId, CancellationToken ct);

	/// <summary>
	/// Открывает участнику доступ к расписанию с заданными правами (или возвращает существующую запись)
	/// </summary>
	Task<Guid?> GrantBotMemberScheduleAsync(
		Guid botId,
		Guid memberId,
		Guid scheduleId,
		BotSchedulePermissions permissions,
		CancellationToken ct
	);

	/// <summary>
	/// Обновляет права участника на конкретное расписание
	/// </summary>
	Task<bool> UpdateBotMemberSchedulePermissionsAsync(
		Guid botId,
		Guid memberScheduleId,
		BotSchedulePermissions permissions,
		CancellationToken ct
	);

	/// <summary>
	/// Отзывает доступ участника к расписанию и возвращает идентификатор участника
	/// </summary>
	Task<Guid?> RevokeBotMemberScheduleAsync(Guid botId, Guid memberScheduleId, CancellationToken ct);
}
