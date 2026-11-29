using System.Collections.Concurrent;
using Telegram.Bot.Types;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal sealed class PendingBotPostStore(TimeProvider timeProvider)
{
	private static readonly TimeSpan PostTtl = TimeSpan.FromHours(24);
	private readonly ConcurrentDictionary<string, PendingBotPost> posts = [];

	/// <summary>
	///     Сохраняет ожидающий выбора расписания пост и возвращает созданную запись
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="chatId"></param>
	/// <param name="replyToMessageId"></param>
	/// <param name="rawText"></param>
	/// <param name="entities"></param>
	/// <param name="media"></param>
	/// <returns></returns>
	public PendingBotPost Add(
		Guid botId,
		long chatId,
		int replyToMessageId,
		string? rawText,
		IReadOnlyList<MessageEntity>? entities,
		IReadOnlyList<BotInboxMediaItem> media
	)
	{
		var now = timeProvider.GetUtcNow();
		CleanupExpired(now);

		var id = Guid.NewGuid().ToString("N")[..8];
		var post = new PendingBotPost(id, botId, chatId, replyToMessageId, rawText, entities, media, now);
		posts[id] = post;
		return post;
	}

	/// <summary>
	///     Атомарно извлекает пост по идентификатору, если он принадлежит боту и не просрочен
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="id"></param>
	/// <param name="post"></param>
	/// <returns></returns>
	public bool TryTake(Guid botId, string id, out PendingBotPost? post)
	{
		post = null;
		if (!posts.TryGetValue(id, out var existing))
		{
			return false;
		}

		if (existing.BotId != botId)
		{
			return false;
		}

		if (!posts.TryRemove(id, out var removed))
		{
			return false;
		}

		if (timeProvider.GetUtcNow() - removed.CreatedAtUtc > PostTtl)
		{
			return false;
		}

		post = removed;
		return true;
	}

	private void CleanupExpired(DateTimeOffset now)
	{
		foreach (var (key, value) in posts)
		{
			if (now - value.CreatedAtUtc > PostTtl)
			{
				posts.TryRemove(key, out _);
			}
		}
	}
}
