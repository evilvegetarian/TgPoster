namespace TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;

/// <summary>
/// Креатив из пула отдельных медиа кампании репоста
/// </summary>
public sealed record RepostPromoItemDto
{
	/// <summary>
	/// Id креатива
	/// </summary>
	public required Guid Id { get; init; }

	/// <summary>
	/// Участвует ли креатив в рассылке
	/// </summary>
	public required bool IsActive { get; init; }

	/// <summary>
	/// Варианты HTML-подписи
	/// </summary>
	public required List<string> CaptionVariants { get; init; }

	/// <summary>
	/// Количество успешных отправок этого креатива
	/// </summary>
	public required int SentCount { get; init; }

	/// <summary>
	/// Автоматически выключен после отработки одноразовой отправки (OnceGlobal)
	/// </summary>
	public bool IsExhausted { get; init; }

	/// <summary>
	/// Количество активных целевых чатов пула, куда креатив уже ушёл после последнего сброса
	/// </summary>
	public int SentDestinationsCount { get; init; }

	/// <summary>
	/// Общее количество активных целевых чатов пула кампании
	/// </summary>
	public int EligibleDestinationsCount { get; init; }

	/// <summary>
	/// Дата создания креатива
	/// </summary>
	public required DateTimeOffset Created { get; init; }

	/// <summary>
	/// Медиафайлы креатива
	/// </summary>
	public required List<RepostPromoFileDto> Files { get; init; }
}

/// <summary>
/// Медиафайл креатива из пула
/// </summary>
public sealed record RepostPromoFileDto
{
	/// <summary>
	/// Id файла
	/// </summary>
	public required Guid Id { get; init; }

	/// <summary>
	/// Тип файла (Photo, Video)
	/// </summary>
	public required string FileType { get; init; }

	/// <summary>
	/// MIME-тип файла
	/// </summary>
	public required string ContentType { get; init; }

	/// <summary>
	/// Исходное имя файла
	/// </summary>
	public required string FileName { get; init; }

	/// <summary>
	/// Порядок файла в альбоме
	/// </summary>
	public required int Order { get; init; }

	/// <summary>
	/// Подписанный временный токен доступа для предпросмотра в браузере
	/// </summary>
	public string AccessToken { get; init; } = string.Empty;
}
