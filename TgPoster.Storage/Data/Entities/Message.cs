using Shared.Enums;
using TgPoster.Storage.Data.Enum;

namespace TgPoster.Storage.Data.Entities;

public sealed class Message : BaseEntity
{
	/// <summary>
	///     Id расписания
	/// </summary>
	public required Guid ScheduleId { get; set; }

	/// <summary>
	///     Время поста
	/// </summary>
	public required DateTimeOffset TimePosting { get; set; }

	/// <summary>
	///     Текстовое сообщение
	/// </summary>
	public string? TextMessage { get; set; }

	/// <summary>
	/// Язык и разделитель фиксируются при добавлении поста в очередь
	/// </summary>
	public string? TranslationLanguage { get; set; }
	public string? TranslationSeparator { get; set; }
	public string? TranslatedText { get; set; }
	public MessageTranslationStatus? TranslationStatus { get; set; }

	public void ResetTranslation()
	{
		TranslatedText = null;
		TranslationStatus = TranslationLanguage is not null && !string.IsNullOrWhiteSpace(TextMessage)
			? MessageTranslationStatus.Pending
			: null;
	}

	/// <summary>
	///     Если в TextMessage больше 1024 символов, в нем не могут быть файлы,
	///     Если меньше или равно 1024 то, текст становится caption к первому файлу.
	/// </summary>
	public required bool IsTextMessage { get; set; }

	/// <summary>
	///     Статус сообщения
	/// </summary>
	public MessageStatus Status { get; set; }

	/// <summary>
	///     Сообщение верифицировано
	///     Дефолтно ставится true
	/// </summary>
	public bool IsVerified { get; set; } = true;

	/// <summary>
	///     ID сообщения в Telegram после отправки.
	/// </summary>
	public int? TelegramMessageId { get; set; }

	/// <summary>
	/// Id всех сообщений поста в канале: альбом и отдельное текстовое сообщение. Null — пост опубликован до их сохранения
	/// </summary>
	public int[]? TelegramMessageIds { get; set; }

	/// <summary>
	/// Id сообщения в канале, в котором лежит текст поста: подпись альбома, отдельное текстовое сообщение или сам текстовый пост
	/// </summary>
	public int? TelegramTextMessageId { get; set; }

	/// <summary>
	/// Причина последней неудачной отправки, null после успешной отправки
	/// </summary>
	public string? SendError { get; set; }

	/// <summary>
	///     Id настройки парсинга канала (null если сообщение создано вручную)
	/// </summary>
	public Guid? ChannelParsingSettingId { get; set; }

	/// <summary>
	/// Id сообщения в канале-источнике, из которого спарсен пост (для альбома — первое сообщение).
	/// По нему отсекаются повторные посты из того же сообщения, null у ручных и старых постов
	/// </summary>
	public int? SourceMessageId { get; set; }

	/// <summary>
	///     Участвует ли сообщение в кросс-постинге
	/// </summary>
	public bool CrossPostEnabled { get; set; } = true;

	/// <summary>
	///     Переопределение формата кросс-поста, null — как в связке
	/// </summary>
	public CrossPostFormat? CrossPostFormat { get; set; }

	#region Navigtion

	/// <summary>
	///     Расписание
	/// </summary>
	public Schedule Schedule { get; set; } = null!;

	/// <summary>
	///     Файлы сообщения
	/// </summary>
	public ICollection<MessageFile> MessageFiles { get; set; } = [];

	/// <summary>
	///     Настройка парсинга канала
	/// </summary>
	public ChannelParsingSetting? ChannelParsingSetting { get; set; }

	/// <summary>
	///     Журналы репостов этого сообщения
	/// </summary>
	public ICollection<RepostLog> RepostLogs { get; set; } = [];

	/// <summary>
	///     Кросс-посты этого сообщения
	/// </summary>
	public ICollection<CrossPost> CrossPosts { get; set; } = [];

	#endregion
}

public static class MessageExtenstion
{
	public static bool IsTextMessage(this string? text) => text?.Length >= 1024;
}