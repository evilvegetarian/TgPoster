using System.Collections.Concurrent;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal enum BotInputKind
{
	DayTimes,
	SignatureText,
	TimeZoneOffset,
	TimeJitter
}

internal sealed record BotConversationState(
	BotInputKind Kind,
	Guid? ScheduleId,
	IReadOnlyList<DayOfWeek>? TargetDays,
	string? TargetLabel,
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
	/// <param name="kind"></param>
	/// <param name="scheduleId"></param>
	/// <param name="targetDays"></param>
	/// <param name="targetLabel"></param>
	public void Set(
		Guid botId,
		long chatId,
		BotInputKind kind,
		Guid? scheduleId = null,
		IReadOnlyList<DayOfWeek>? targetDays = null,
		string? targetLabel = null
	)
	{
		states[(botId, chatId)] = new BotConversationState(
			kind,
			scheduleId,
			targetDays,
			targetLabel,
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
	///     Сбрасывает состояние ожидания ввода для чата владельца бота
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="chatId"></param>
	/// <returns></returns>
	public bool Clear(Guid botId, long chatId) => states.TryRemove((botId, chatId), out _);
}
