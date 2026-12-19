using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;

/// <summary>
/// Подробная информация о настройках репоста
/// </summary>
public sealed record RepostSettingsResponse
{
	/// <summary>
	/// Id настроек репоста
	/// </summary>
	public required Guid Id { get; init; }

	/// <summary>
	/// Отображаемое название кампании
	/// </summary>
	public required string Name { get; init; }

	/// <summary>
	/// Id расписания (null для кампании только от пула медиа)
	/// </summary>
	public Guid? ScheduleId { get; init; }

	/// <summary>
	/// Название расписания (null для кампании только от пула медиа)
	/// </summary>
	public string? ScheduleName { get; init; }

	/// <summary>
	/// Режим источника контента кампании
	/// </summary>
	public required RepostSourceMode SourceMode { get; init; }

	/// <summary>
	/// Id телеграм сессии
	/// </summary>
	public required Guid TelegramSessionId { get; init; }

	/// <summary>
	/// Название телеграм сессии
	/// </summary>
	public required string? TelegramSessionName { get; init; }

	/// <summary>
	/// Активность настроек репоста
	/// </summary>
	public required bool IsActive { get; init; }

	/// <summary>
	/// Минимальная пауза между отправками из пула медиа (минуты)
	/// </summary>
	public required int PoolIntervalMinMinutes { get; init; }

	/// <summary>
	/// Максимальная пауза между отправками из пула медиа (минуты)
	/// </summary>
	public required int PoolIntervalMaxMinutes { get; init; }

	/// <summary>
	/// Режим контроля повторов при раздаче креативов из пула медиа
	/// </summary>
	public RepostPoolRepeatMode PoolRepeatMode { get; init; } = RepostPoolRepeatMode.CycleLeastRecent;

	/// <summary>
	/// Минимальная пауза в днях перед повторной отправкой креатива в тот же чат (для режима CooldownDays)
	/// </summary>
	public int PoolRepeatCooldownDays { get; init; } = 7;

	/// <summary>
	/// Начало окна активности пула (локальное время)
	/// </summary>
	public required TimeOnly ActiveHoursStart { get; init; }

	/// <summary>
	/// Конец окна активности пула (локальное время)
	/// </summary>
	public required TimeOnly ActiveHoursEnd { get; init; }

	/// <summary>
	/// Часовой пояс окна активности в формате IANA
	/// </summary>
	public required string TimeZoneId { get; init; }

	/// <summary>
	/// Общий дневной лимит отправок кампании (null = без лимита)
	/// </summary>
	public int? MaxSessionPostsPerDay { get; init; }

	/// <summary>
	/// Успешные отправки кампании за текущие сутки по UTC
	/// </summary>
	public required int SessionPostsToday { get; init; }

	/// <summary>
	/// Время следующей запланированной отправки из пула медиа
	/// </summary>
	public DateTimeOffset? NextPoolSendAt { get; init; }

	/// <summary>
	/// Общая минимальная задержка перед репостом (секунды), копируется на новые каналы
	/// </summary>
	public required int DefaultDelayMinSeconds { get; init; }

	/// <summary>
	/// Общая максимальная задержка перед репостом (секунды), копируется на новые каналы
	/// </summary>
	public required int DefaultDelayMaxSeconds { get; init; }

	/// <summary>
	/// Общая настройка "репостить каждое N-е сообщение" (1 = каждое), копируется на новые каналы
	/// </summary>
	public required int DefaultRepostEveryNth { get; init; }

	/// <summary>
	/// Общая вероятность пропуска репоста (0-100%), копируется на новые каналы
	/// </summary>
	public required int DefaultSkipProbability { get; init; }

	/// <summary>
	/// Общий лимит репостов в день (null = без лимита), копируется на новые каналы
	/// </summary>
	public required int? DefaultMaxRepostsPerDay { get; init; }

	/// <summary>
	/// Пересылать без указания исходного канала по умолчанию, копируется на новые каналы
	/// </summary>
	public required bool DefaultDropAuthor { get; init; }

	/// <summary>
	/// Убирать подпись у медиа по умолчанию (только при DefaultDropAuthor = true), копируется на новые каналы
	/// </summary>
	public required bool DefaultDropMediaCaptions { get; init; }

	/// <summary>
	/// Убирать подпись канала по умолчанию при отправке от лица аккаунта
	/// </summary>
	public required bool DefaultRemoveSignature { get; init; }

	/// <summary>
	/// Удалять ссылки и @упоминания по умолчанию при отправке от лица аккаунта
	/// </summary>
	public required bool DefaultRemoveLinks { get; init; }

	/// <summary>
	/// Переопределение источника контента по умолчанию для новых чатов
	/// </summary>
	public RepostSourceMode? DefaultSourceModeOverride { get; init; }

	/// <summary>
	/// Дата создания
	/// </summary>
	public required DateTimeOffset Created { get; init; }

	/// <summary>
	/// Список каналов для репоста
	/// </summary>
	public required List<RepostDestinationDto> Destinations { get; init; }

	/// <summary>
	/// Удалённые из списка каналы, которые ещё можно вернуть
	/// </summary>
	public required List<RepostDestinationDto> RemovedDestinations { get; init; }

	/// <summary>
	/// Креативы пула отдельных медиа кампании
	/// </summary>
	public required List<RepostPromoItemDto> PromoItems { get; init; }
}