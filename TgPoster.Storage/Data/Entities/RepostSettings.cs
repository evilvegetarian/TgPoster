namespace TgPoster.Storage.Data.Entities;

/// <summary>
///     Настройки репостинга сообщений из канала в другие каналы/чаты.
/// </summary>
public sealed class RepostSettings : BaseEntity
{
	/// <summary>
	///     Расписание, к которому привязаны настройки репоста.
	///     Из Schedule.ChannelId берется канал-источник для репоста.
	/// </summary>
	public required Guid ScheduleId { get; set; }

	/// <summary>
	///     Telegram сессия для выполнения репостов через WTelegram.
	/// </summary>
	public required Guid TelegramSessionId { get; set; }

	/// <summary>
	///     Активны ли настройки репоста.
	/// </summary>
	public bool IsActive { get; set; } = true;

	/// <summary>
	///     Общая минимальная задержка перед репостом (секунды), копируется на новые каналы
	/// </summary>
	public int DefaultDelayMinSeconds { get; set; }

	/// <summary>
	///     Общая максимальная задержка перед репостом (секунды), копируется на новые каналы
	/// </summary>
	public int DefaultDelayMaxSeconds { get; set; }

	/// <summary>
	///     Общая настройка "репостить каждое N-е сообщение" (1 = каждое), копируется на новые каналы
	/// </summary>
	public int DefaultRepostEveryNth { get; set; } = 1;

	/// <summary>
	///     Общая вероятность пропуска репоста (0-100%), копируется на новые каналы
	/// </summary>
	public int DefaultSkipProbability { get; set; }

	/// <summary>
	///     Общий лимит репостов в день (null = без лимита), копируется на новые каналы
	/// </summary>
	public int? DefaultMaxRepostsPerDay { get; set; }

	/// <summary>
	///     Пересылать без указания исходного канала по умолчанию, копируется на новые каналы
	/// </summary>
	public bool DefaultDropAuthor { get; set; }

	/// <summary>
	///     Убирать подпись у медиа по умолчанию (только при DefaultDropAuthor = true), копируется на новые каналы
	/// </summary>
	public bool DefaultDropMediaCaptions { get; set; }

	#region Navigation Properties

	/// <summary>
	///     Расписание для репоста.
	/// </summary>
	public Schedule Schedule { get; set; } = null!;

	/// <summary>
	///     Telegram сессия для репоста.
	/// </summary>
	public TelegramSession TelegramSession { get; set; } = null!;

	/// <summary>
	///     Целевые каналы для репоста.
	/// </summary>
	public ICollection<RepostDestination> Destinations { get; set; } = [];

	#endregion
}