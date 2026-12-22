using System.ComponentModel.DataAnnotations;
using Shared.Enums;
using Shared.Services;
using Shared.Utilities;

namespace TgPoster.API.Models;

/// <summary>
///     Запрос на обновление расписания
/// </summary>
public sealed class UpdateScheduleRequest
{
	/// <summary>
	///     Название расписания (опционально)
	/// </summary>
	[MaxLength(100)]
	public string? Name { get; init; }

	/// <summary>
	///     Идентификатор YouTube аккаунта (опционально)
	/// </summary>
	public Guid? YouTubeAccountId { get; init; }

	/// <summary>
	///     Идентификатор Telegram бота (опционально)
	/// </summary>
	public Guid? TelegramBotId { get; init; }

	/// <summary>
	///     Общая подпись, приклеиваемая снизу к каждому посту расписания.
	///     Поддерживает HTML-разметку Telegram. Пустая строка очищает подпись, null оставляет её без изменений
	/// </summary>
	[MaxLength(1024)]
	public string? SignatureFooter { get; init; }

	/// <summary>
	///     Признак того, что подпись добавляется к постам (опционально)
	/// </summary>
	public bool? SignatureEnabled { get; init; }

	/// <summary>
	/// Двухбуквенный код языка, пустая строка выключает перевод
	/// </summary>
	[RegularExpression("^([a-z]{2})?$")]
	public string? TranslationLanguage { get; init; }

	/// <summary>
	/// Разделитель без HTML, пустая строка оставляет только отступ
	/// </summary>
	[MaxLength(100)]
	public string? TranslationSeparator { get; init; }

	/// <summary>
	///     Случайный разброс времени публикации в минутах (±N минут вокруг слота, 0 — выключен)
	/// </summary>
	[Range(0, TimePostingService.MaxTimeJitterMinutes)]
	public int? TimeJitterMinutes { get; init; }

	/// <summary>
	///     Часовой пояс расписания в формате IANA (опционально)
	/// </summary>
	[MaxLength(TimeZoneCatalog.MaxTimeZoneIdLength)]
	public string? TimeZoneId { get; init; }

	/// <summary>
	///     Режим автоматической постановки реакций бота (опционально)
	/// </summary>
	public ScheduleReactionMode? ReactionMode { get; init; }

	/// <summary>
	///     Список выбранных эмодзи-реакций (опционально)
	/// </summary>
	public List<string>? ReactionEmojis { get; init; }
}