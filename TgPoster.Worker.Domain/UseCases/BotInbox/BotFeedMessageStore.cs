using System.Collections.Concurrent;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal sealed record BotFeedSession(
	int CardMessageId,
	IReadOnlyList<int> CompanionMediaMessageIds,
	DateTimeOffset CreatedAtUtc
)
{
	public IEnumerable<int> GetAllMessageIds()
	{
		foreach (var id in CompanionMediaMessageIds)
		{
			yield return id;
		}

		yield return CardMessageId;
	}
}

internal sealed class BotFeedMessageStore(TimeProvider timeProvider)
{
	private static readonly TimeSpan SessionTtl = TimeSpan.FromHours(48);
	private readonly ConcurrentDictionary<(Guid BotId, long ChatId), BotFeedSession> sessions = [];

	/// <summary>
	///     Сохраняет идентификаторы сообщений текущей карточки и сопутствующих медиа ленты
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="chatId"></param>
	/// <param name="cardMessageId"></param>
	/// <param name="companionMediaMessageIds"></param>
	public void Set(
		Guid botId,
		long chatId,
		int cardMessageId,
		IReadOnlyList<int> companionMediaMessageIds
	)
	{
		sessions[(botId, chatId)] = new BotFeedSession(
			cardMessageId,
			companionMediaMessageIds,
			timeProvider.GetUtcNow());
	}

	/// <summary>
	///     Извлекает и удаляет активную сессию ленты, если она не истекла по времени жизни
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="chatId"></param>
	/// <param name="session"></param>
	/// <returns></returns>
	public bool TryTake(Guid botId, long chatId, out BotFeedSession? session)
	{
		session = null;
		if (!sessions.TryRemove((botId, chatId), out var existing))
		{
			return false;
		}

		if (timeProvider.GetUtcNow() - existing.CreatedAtUtc > SessionTtl)
		{
			return false;
		}

		session = existing;
		return true;
	}

	/// <summary>
	///     Удаляет активную сессию ленты для указанного чата
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="chatId"></param>
	public void Clear(Guid botId, long chatId) => sessions.TryRemove((botId, chatId), out _);
}
