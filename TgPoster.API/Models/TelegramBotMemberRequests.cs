using System.ComponentModel.DataAnnotations;
using Shared.Enums;
using TgPoster.API.Domain.UseCases.TelegramBotMembers;

namespace TgPoster.API.Models;

/// <summary>
/// Права участника бота для одного расписания
/// </summary>
public sealed class TelegramBotMemberScheduleRequest
{
	/// <summary>
	/// Идентификатор расписания
	/// </summary>
	[Required]
	public Guid ScheduleId { get; init; }

	/// <summary>
	/// Разрешено добавлять новые посты
	/// </summary>
	public bool CanAddPosts { get; init; }

	/// <summary>
	/// Новые посты участника отправляются только на модерацию
	/// </summary>
	public bool RequireModeration { get; init; }

	/// <summary>
	/// Разрешено редактировать текст и медиа постов
	/// </summary>
	public bool CanEditPostContent { get; init; }

	/// <summary>
	/// Разрешено менять время постов, пересчитывать и перемешивать очередь
	/// </summary>
	public bool CanEditPostTime { get; init; }

	/// <summary>
	/// Разрешено удалять посты из очереди
	/// </summary>
	public bool CanDeletePosts { get; init; }

	/// <summary>
	/// Разрешено одобрять посты на модерации
	/// </summary>
	public bool CanApprovePosts { get; init; }

	/// <summary>
	/// Разрешено публиковать посты немедленно вне расписания
	/// </summary>
	public bool CanPublishNow { get; init; }

	/// <summary>
	/// Разрешено изменять сетку расписания (дни, время, часовой пояс, сдвиг)
	/// </summary>
	public bool CanManageScheduleGrid { get; init; }

	/// <summary>
	/// Разрешено менять статус паузы, подпись и реакции канала
	/// </summary>
	public bool CanManageChannelSettings { get; init; }

	/// <summary>
	/// Преобразует модель запроса во входную модель домена
	/// </summary>
	public TelegramBotMemberScheduleInput ToInput() => new(
		ScheduleId,
		CanAddPosts,
		RequireModeration,
		CanEditPostContent,
		CanEditPostTime,
		CanDeletePosts,
		CanApprovePosts,
		CanPublishNow,
		CanManageScheduleGrid,
		CanManageChannelSettings);
}

/// <summary>
/// Запрос на добавление участника Telegram-бота
/// </summary>
public sealed class CreateTelegramBotMemberRequest
{
	/// <summary>
	/// Отображаемое имя или заметка об участнике
	/// </summary>
	[Required]
	[StringLength(100, MinimumLength = 1)]
	public required string DisplayName { get; init; }

	/// <summary>
	/// Числовой Telegram ID пользователя; null — создать одноразовую ссылку-приглашение
	/// </summary>
	[Range(1, long.MaxValue)]
	public long? ChatId { get; init; }

	/// <summary>
	/// Уровень доступа к разделу «Посев»
	/// </summary>
	[Required]
	public BotRepostPoolAccess RepostPoolAccess { get; init; } = BotRepostPoolAccess.None;

	/// <summary>
	/// Набор расписаний и прав участника по каждому из них
	/// </summary>
	[Required]
	public List<TelegramBotMemberScheduleRequest> Schedules { get; init; } = [];
}

/// <summary>
/// Запрос на обновление участника Telegram-бота и его прав
/// </summary>
public sealed class UpdateTelegramBotMemberRequest
{
	/// <summary>
	/// Отображаемое имя или заметка об участнике
	/// </summary>
	[Required]
	[StringLength(100, MinimumLength = 1)]
	public required string DisplayName { get; init; }

	/// <summary>
	/// Признак активности доступа участника
	/// </summary>
	[Required]
	public bool IsActive { get; init; } = true;

	/// <summary>
	/// Уровень доступа к разделу «Посев»
	/// </summary>
	[Required]
	public BotRepostPoolAccess RepostPoolAccess { get; init; } = BotRepostPoolAccess.None;

	/// <summary>
	/// Актуальный список расписаний и прав участника
	/// </summary>
	[Required]
	public List<TelegramBotMemberScheduleRequest> Schedules { get; init; } = [];
}

/// <summary>
/// Запрос на перевыпуск одноразовой инвайт-ссылки участника
/// </summary>
public sealed class RegenerateTelegramBotMemberInviteRequest
{
	/// <summary>
	/// Сбросить текущую привязку Telegram-аккаунта перед выпуском новой ссылки
	/// </summary>
	public bool ResetTelegramBinding { get; init; }
}
