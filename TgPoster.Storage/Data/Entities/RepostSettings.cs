using Shared.Enums;
using Shared.Utilities;

namespace TgPoster.Storage.Data.Entities;

/// <summary>
/// Настройки репостинга сообщений из канала и посева отдельных медиа в чаты
/// </summary>
public sealed class RepostSettings : BaseEntity
{
	/// <summary>
	/// Владелец кампании репоста
	/// </summary>
	public required Guid UserId { get; set; }

	/// <summary>
	/// Расписание, к которому привязаны настройки репоста (null — кампания работает только от пула медиа)
	/// </summary>
	public Guid? ScheduleId { get; set; }

	/// <summary>
	/// Название кампании репоста/посева
	/// </summary>
	public string? Name { get; set; }

	/// <summary>
	/// Режим источника контента кампании
	/// </summary>
	public RepostSourceMode SourceMode { get; set; } = RepostSourceMode.ScheduleOnly;

	/// <summary>
	/// Telegram сессия для выполнения репостов и посева через WTelegram
	/// </summary>
	public required Guid TelegramSessionId { get; set; }

	/// <summary>
	/// Активны ли настройки репоста
	/// </summary>
	public bool IsActive { get; set; } = true;

	/// <summary>
	/// Минимальная пауза между отправками из пула медиа (минуты)
	/// </summary>
	public int PoolIntervalMinMinutes { get; set; } = 15;

	/// <summary>
	/// Максимальная пауза между отправками из пула медиа (минуты)
	/// </summary>
	public int PoolIntervalMaxMinutes { get; set; } = 45;

	/// <summary>
	/// Начало окна активности посева из пула (локальное время)
	/// </summary>
	public TimeOnly ActiveHoursStart { get; set; } = new(9, 0);

	/// <summary>
	/// Конец окна активности посева из пула (локальное время)
	/// </summary>
	public TimeOnly ActiveHoursEnd { get; set; } = new(22, 0);

	/// <summary>
	/// Часовой пояс окна активности в формате IANA
	/// </summary>
	public string TimeZoneId { get; set; } = TimeZoneCatalog.DefaultTimeZoneId;

	/// <summary>
	/// Общий дневной лимит отправок кампании/сессии (null = без лимита)
	/// </summary>
	public int? MaxSessionPostsPerDay { get; set; }

	/// <summary>
	/// Время следующей разрешённой отправки из пула медиа
	/// </summary>
	public DateTimeOffset? NextPoolSendAt { get; set; }

	/// <summary>
	/// Режим контроля повторов при раздаче креативов из пула медиа
	/// </summary>
	public RepostPoolRepeatMode PoolRepeatMode { get; set; } = RepostPoolRepeatMode.CycleLeastRecent;

	/// <summary>
	/// Минимальная пауза в днях перед повторной отправкой креатива в тот же чат (для режима CooldownDays)
	/// </summary>
	public int PoolRepeatCooldownDays { get; set; } = 7;

	/// <summary>
	/// Общая минимальная задержка перед репостом (секунды), копируется на новые каналы
	/// </summary>
	public int DefaultDelayMinSeconds { get; set; }

	/// <summary>
	/// Общая максимальная задержка перед репостом (секунды), копируется на новые каналы
	/// </summary>
	public int DefaultDelayMaxSeconds { get; set; }

	/// <summary>
	/// Общая настройка "репостить каждое N-е сообщение" (1 = каждое), копируется на новые каналы
	/// </summary>
	public int DefaultRepostEveryNth { get; set; } = 1;

	/// <summary>
	/// Общая вероятность пропуска репоста (0-100%), копируется на новые каналы
	/// </summary>
	public int DefaultSkipProbability { get; set; }

	/// <summary>
	/// Общий лимит репостов в день (null = без лимита), копируется на новые каналы
	/// </summary>
	public int? DefaultMaxRepostsPerDay { get; set; }

	/// <summary>
	/// Пересылать без указания исходного канала по умолчанию, копируется на новые каналы
	/// </summary>
	public bool DefaultDropAuthor { get; set; }

	/// <summary>
	/// Убирать подпись у медиа по умолчанию (только при DefaultDropAuthor = true), копируется на новые каналы
	/// </summary>
	public bool DefaultDropMediaCaptions { get; set; }

	/// <summary>
	/// Убирать подпись канала по умолчанию при отправке от лица аккаунта
	/// </summary>
	public bool DefaultRemoveSignature { get; set; }

	/// <summary>
	/// Удалять ссылки и @упоминания по умолчанию при отправке от лица аккаунта
	/// </summary>
	public bool DefaultRemoveLinks { get; set; }

	/// <summary>
	/// Переопределение источника контента по умолчанию для новых чатов
	/// </summary>
	public RepostSourceMode? DefaultSourceModeOverride { get; set; }

	#region Navigation Properties

	/// <summary>
	/// Владелец кампании
	/// </summary>
	public User User { get; set; } = null!;

	/// <summary>
	/// Расписание для репоста
	/// </summary>
	public Schedule? Schedule { get; set; }

	/// <summary>
	/// Telegram сессия для репоста
	/// </summary>
	public TelegramSession TelegramSession { get; set; } = null!;

	/// <summary>
	/// Целевые каналы для репоста
	/// </summary>
	public ICollection<RepostDestination> Destinations { get; set; } = [];

	/// <summary>
	/// Креативы пула отдельных медиа кампании
	/// </summary>
	public ICollection<RepostPromoItem> PromoItems { get; set; } = [];

	#endregion
}