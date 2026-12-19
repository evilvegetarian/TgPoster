using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Shared.Enums;
using Shared.Utilities;

namespace TgPoster.API.Models;

/// <summary>
/// Обновление настроек репоста и посева
/// </summary>
public sealed class UpdateRepostSettingsRequest : IValidatableObject
{
	/// <summary>
	/// Активность настроек репоста
	/// </summary>
	[Required]
	public required bool IsActive { get; set; }

	/// <summary>
	/// Название кампании (обязательно, если не указано расписание)
	/// </summary>
	[MaxLength(200)]
	public string? Name { get; set; }

	/// <summary>
	/// ID привязанного расписания (null — только пул медиа)
	/// </summary>
	public Guid? ScheduleId { get; set; }

	/// <summary>
	/// Режим источника контента кампании
	/// </summary>
	public RepostSourceMode SourceMode { get; set; } = RepostSourceMode.ScheduleOnly;

	/// <summary>
	/// Минимальная пауза между отправками из пула медиа (минуты)
	/// </summary>
	[Range(1, 10080)]
	[DefaultValue(15)]
	public int PoolIntervalMinMinutes { get; set; } = 15;

	/// <summary>
	/// Максимальная пауза между отправками из пула медиа (минуты)
	/// </summary>
	[Range(1, 10080)]
	[DefaultValue(45)]
	public int PoolIntervalMaxMinutes { get; set; } = 45;

	/// <summary>
	/// Режим контроля повторов при раздаче креативов из пула медиа
	/// </summary>
	public RepostPoolRepeatMode PoolRepeatMode { get; set; } = RepostPoolRepeatMode.CycleLeastRecent;

	/// <summary>
	/// Минимальная пауза в днях перед повторной отправкой креатива в тот же чат (для режима CooldownDays)
	/// </summary>
	[Range(1, 365)]
	[DefaultValue(7)]
	public int PoolRepeatCooldownDays { get; set; } = 7;

	/// <summary>
	/// Начало окна активности пула (локальное время)
	/// </summary>
	public TimeOnly ActiveHoursStart { get; set; } = new(9, 0);

	/// <summary>
	/// Конец окна активности пула (локальное время)
	/// </summary>
	public TimeOnly ActiveHoursEnd { get; set; } = new(22, 0);

	/// <summary>
	/// Часовой пояс окна активности в формате IANA
	/// </summary>
	[MaxLength(TimeZoneCatalog.MaxTimeZoneIdLength)]
	public string TimeZoneId { get; set; } = TimeZoneCatalog.DefaultTimeZoneId;

	/// <summary>
	/// Общий дневной лимит отправок кампании (null = без лимита)
	/// </summary>
	[Range(1, int.MaxValue)]
	public int? MaxSessionPostsPerDay { get; set; }

	/// <summary>
	/// Общая минимальная задержка перед репостом (секунды), копируется на новые каналы
	/// </summary>
	[Range(0, int.MaxValue)]
	public int DefaultDelayMinSeconds { get; set; }

	/// <summary>
	/// Общая максимальная задержка перед репостом (секунды), копируется на новые каналы
	/// </summary>
	[Range(0, int.MaxValue)]
	public int DefaultDelayMaxSeconds { get; set; }

	/// <summary>
	/// Общая настройка "репостить каждое N-е сообщение" (1 = каждое), копируется на новые каналы
	/// </summary>
	[Range(1, int.MaxValue)]
	[DefaultValue(1)]
	public int DefaultRepostEveryNth { get; set; } = 1;

	/// <summary>
	/// Общая вероятность пропуска репоста (0-100%), копируется на новые каналы
	/// </summary>
	[Range(0, 100)]
	public int DefaultSkipProbability { get; set; }

	/// <summary>
	/// Общий лимит репостов в день (null = без лимита), копируется на новые каналы
	/// </summary>
	[Range(1, int.MaxValue)]
	public int? DefaultMaxRepostsPerDay { get; set; }

	/// <summary>
	/// Пересылать без указания исходного канала по умолчанию, копируется на новые каналы
	/// </summary>
	public bool DefaultDropAuthor { get; set; }

	/// <summary>
	/// Убирать подпись у медиа по умолчанию (действует только при DefaultDropAuthor = true), копируется на новые каналы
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

	/// <summary>
	/// Кросс-полевая валидация диапазонов и параметров пересылки
	/// </summary>
	/// <param name="validationContext"></param>
	/// <returns></returns>
	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
	{
		if (ScheduleId == Guid.Empty)
		{
			yield return new ValidationResult("Некорректный ScheduleId", [nameof(ScheduleId)]);
		}

		if (ScheduleId is null && string.IsNullOrWhiteSpace(Name))
		{
			yield return new ValidationResult("Необходимо указать Name для кампании без расписания", [nameof(Name)]);
		}

		if (ScheduleId is null && SourceMode != RepostSourceMode.MediaPoolOnly)
		{
			yield return new ValidationResult("Без расписания доступен только режим MediaPoolOnly", [nameof(SourceMode)]);
		}

		if (PoolIntervalMaxMinutes < PoolIntervalMinMinutes)
		{
			yield return new ValidationResult(
				"PoolIntervalMaxMinutes не может быть меньше PoolIntervalMinMinutes",
				[nameof(PoolIntervalMaxMinutes)]);
		}

		if (DefaultDelayMaxSeconds < DefaultDelayMinSeconds)
		{
			yield return new ValidationResult(
				"DefaultDelayMaxSeconds не может быть меньше DefaultDelayMinSeconds",
				[nameof(DefaultDelayMaxSeconds)]);
		}

		if (DefaultDropMediaCaptions && !DefaultDropAuthor)
		{
			yield return new ValidationResult(
				"Подпись к медиа можно убрать, только если не указывать исходный канал",
				[nameof(DefaultDropMediaCaptions)]);
		}
	}
}
