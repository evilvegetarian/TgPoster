namespace Shared.Telegram;

/// <summary>
/// Контракт MassTransit для фоновой генерации текста или подписи поста через AI
/// </summary>
public sealed class GenerateMessageAiContentContract
{
	/// <summary>
	/// Id сообщения в очереди
	/// </summary>
	public required Guid MessageId { get; init; }
}

public sealed record TranslateMessageContract(Guid MessageId);
