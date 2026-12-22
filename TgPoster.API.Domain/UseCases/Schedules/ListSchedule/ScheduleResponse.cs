using System.ComponentModel.DataAnnotations;
using Shared.Enums;
using Shared.Utilities;

namespace TgPoster.API.Domain.UseCases.Schedules.ListSchedule;

public sealed record ScheduleResponse
{
	/// <summary>
	///     Id расписания
	/// </summary>
	public required Guid Id { get; init; }

	/// <summary>
	///     Название расписание
	/// </summary>
	public required string Name { get; init; }

	/// <summary>
	///     Активность расписания
	/// </summary>
	public required bool IsActive { get; init; }

	/// <summary>
	///     Канал для которого расписание
	/// </summary>
	public required string ChannelName { get; init; }

	/// <summary>
	///     Название телеграмм бота
	/// </summary>
	public required string BotName { get; init; }

	/// <summary>
	///     Идентификатор телеграмм бота
	/// </summary>
	public required Guid TelegramBotId { get; init; }

	/// <summary>
	///     Id настройки подключения к open router
	/// </summary>
	public Guid? OpenRouterId { get; init; }

	/// <summary>
	///     Id промтов
	/// </summary>
	public Guid? PromptId { get; init; }

	/// <summary>
	///     Id YouTube аккаунта
	/// </summary>
	public Guid? YouTubeAccountId { get; init; }

	/// <summary>
	///     Количество постов в этом расписании
	/// </summary>
	public required int PostCount { get; init; }

	/// <summary>
	///     Количество постов, которые ещё только будут запощены
	/// </summary>
	public required int PendingPostCount { get; init; }

	/// <summary>
	///     Дата последнего запланированного поста
	/// </summary>
	public DateTimeOffset? LastPostDate { get; init; }

	/// <summary>
	///     Общая подпись, приклеиваемая снизу к каждому посту расписания
	/// </summary>
	public string? SignatureFooter { get; init; }

	/// <summary>
	///     Признак того, что подпись добавляется к постам
	/// </summary>
	public required bool SignatureEnabled { get; init; }

	public string? TranslationLanguage { get; init; }

	[Required(AllowEmptyStrings = true)]
	public string TranslationSeparator { get; init; } = PostSignatureComposer.DefaultTranslationSeparator;

	/// <summary>
	///     Случайный разброс времени публикации в минутах (±N минут вокруг слота, 0 — выключен)
	/// </summary>
	public required int TimeJitterMinutes { get; init; }

	/// <summary>
	///     Идентификатор часового пояса расписания в формате IANA (например, Europe/Moscow)
	/// </summary>
	public required string TimeZoneId { get; init; }

	/// <summary>
	///     Режим автоматической постановки реакций бота при публикации
	/// </summary>
	[Required]
	public ScheduleReactionMode ReactionMode { get; init; } = ScheduleReactionMode.Off;

	/// <summary>
	///     Выбранные эмодзи-реакции расписания
	/// </summary>
	[Required]
	public List<string> ReactionEmojis { get; init; } = [];
}

public sealed record ScheduleListResponse
{
	public required List<ScheduleResponse> Items { get; init; }
}