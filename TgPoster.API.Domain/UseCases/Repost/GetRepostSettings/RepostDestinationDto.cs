using Shared.Enums;

namespace TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;

/// <summary>
///     Информация о канале для репоста.
/// </summary>
public sealed record RepostDestinationDto
{
	/// <summary>
	///     Id назначения репоста.
	/// </summary>
	public required Guid Id { get; init; }

	/// <summary>
	///     Id чата в Telegram.
	/// </summary>
	public required long ChatId { get; init; }

	/// <summary>
	///     Активность канала для репоста.
	/// </summary>
	public required bool IsActive { get; init; }

	/// <summary>
	///     Название канала/чата.
	/// </summary>
	public string? Title { get; init; }

	/// <summary>
	///     Username (без @).
	/// </summary>
	public string? Username { get; init; }

	/// <summary>
	///     Количество подписчиков.
	/// </summary>
	public int? MemberCount { get; init; }

	/// <summary>
	///     Тип чата.
	/// </summary>
	public ChatType ChatType { get; init; }

	/// <summary>
	///     Статус доступа к чату.
	/// </summary>
	public ChatStatus ChatStatus { get; init; }

	/// <summary>
	///     Аватарка в формате base64 data URI.
	/// </summary>
	public string? AvatarBase64 { get; init; }

	/// <summary>
	///     Дата последнего обновления информации.
	/// </summary>
	public DateTimeOffset? InfoUpdatedAt { get; init; }

	/// <summary>
	///     Id связанной записи в Discover (null для каналов, добавленных до связывания).
	/// </summary>
	public Guid? DiscoveredChannelId { get; init; }

	/// <summary>
	///     Минимальная задержка перед репостом (секунды).
	/// </summary>
	public int DelayMinSeconds { get; init; }

	/// <summary>
	///     Максимальная задержка перед репостом (секунды).
	/// </summary>
	public int DelayMaxSeconds { get; init; }

	/// <summary>
	///     Репостить каждое N-е сообщение (1 = каждое).
	/// </summary>
	public int RepostEveryNth { get; init; }

	/// <summary>
	///     Вероятность пропуска репоста (0-100%).
	/// </summary>
	public int SkipProbability { get; init; }

	/// <summary>
	///     Максимальное количество репостов в день (null = без лимита).
	/// </summary>
	public int? MaxRepostsPerDay { get; init; }

	/// <summary>
	///     Пересылать без указания исходного канала
	/// </summary>
	public bool DropAuthor { get; init; }

	/// <summary>
	/// Убирать подпись у медиа (действует только при DropAuthor = true)
	/// </summary>
	public bool DropMediaCaptions { get; init; }

	/// <summary>
	/// Убирать подпись канала при отправке от лица аккаунта (действует только при DropAuthor = true)
	/// </summary>
	public bool RemoveSignature { get; init; }

	/// <summary>
	/// Удалять ссылки и @упоминания при отправке от лица аккаунта (действует только при DropAuthor = true)
	/// </summary>
	public bool RemoveLinks { get; init; }

	/// <summary>
	/// Индивидуальный режим источника контента для этого чата (null — как в кампании)
	/// </summary>
	public RepostSourceMode? SourceModeOverride { get; init; }

	/// <summary>
	/// Время последнего успешного репоста в канал, null если репостов ещё не было
	/// </summary>
	public required DateTime? LastRepostAt { get; init; }

	/// <summary>
	/// Успешные репосты за текущие сутки по UTC — с ними сравнивается дневной лимит
	/// </summary>
	public required int RepostsToday { get; init; }

	/// <summary>
	/// Ошибка Telegram, с которой аккаунт получил бан в чате; null, если бана нет
	/// </summary>
	public string? BanError { get; init; }

	/// <summary>
	/// Когда записан бан аккаунта в чате
	/// </summary>
	public DateTimeOffset? BannedAt { get; init; }

	/// <summary>
	/// Когда канал удалён из списка; null у неудалённых
	/// </summary>
	public DateTimeOffset? DeletedAt { get; init; }
}