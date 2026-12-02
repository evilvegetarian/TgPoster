using System.Collections.Concurrent;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal sealed record BotConversationState(
	string InputKey,
	Guid? ScheduleId,
	int? PromptMessageId,
	string? ReturnCallbackData,
	object? Payload,
	DateTimeOffset CreatedAtUtc
);

internal sealed class BotConversationStateStore(TimeProvider timeProvider)
{
	private static readonly TimeSpan StateTtl = TimeSpan.FromMinutes(15);
	private readonly ConcurrentDictionary<(Guid BotId, long ChatId), BotConversationState> states = [];

	/// <summary>
	///     Сохраняет состояние ожидания текстового ввода для чата владельца бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="chatId"></param>
	/// <param name="inputKey"></param>
	/// <param name="scheduleId"></param>
	/// <param name="promptMessageId"></param>
	/// <param name="returnCallbackData"></param>
	/// <param name="payload"></param>
	public void Set(
		Guid botId,
		long chatId,
		string inputKey,
		Guid? scheduleId = null,
		int? promptMessageId = null,
		string? returnCallbackData = null,
		object? payload = null
	)
	{
		states[(botId, chatId)] = new BotConversationState(
			inputKey,
			scheduleId,
			promptMessageId,
			returnCallbackData,
			payload,
			timeProvider.GetUtcNow());
	}

	/// <summary>
	///     Возвращает актуальное состояние ожидания ввода, если оно существует и не истекло
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="chatId"></param>
	/// <param name="state"></param>
	/// <returns></returns>
	public bool TryGet(Guid botId, long chatId, out BotConversationState? state)
	{
		state = null;
		var key = (botId, chatId);
		if (!states.TryGetValue(key, out var existing))
		{
			return false;
		}

		if (timeProvider.GetUtcNow() - existing.CreatedAtUtc > StateTtl)
		{
			states.TryRemove(key, out _);
			return false;
		}

		state = existing;
		return true;
	}

	/// <summary>
	///     Сбрасывает состояние ожидания ввода и возвращает сброшенное состояние, если оно было
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="chatId"></param>
	/// <param name="cleared"></param>
	/// <returns></returns>
	public bool Clear(Guid botId, long chatId, out BotConversationState? cleared) =>
		states.TryRemove((botId, chatId), out cleared);

	/// <summary>
	///     Сбрасывает состояние ожидания ввода для чата владельца бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="chatId"></param>
	/// <returns></returns>
	public bool Clear(Guid botId, long chatId) => states.TryRemove((botId, chatId), out _);
}
