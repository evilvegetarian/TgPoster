using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Telegram.Bot.Types;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal sealed class BotMediaGroupBuffer(
	ILogger<BotMediaGroupBuffer> logger,
	TimeSpan? debounceDelay = null
) : IDisposable
{
	private static readonly TimeSpan DefaultDebounceDelay = TimeSpan.FromMilliseconds(1500);
	private readonly TimeSpan delay = debounceDelay ?? DefaultDebounceDelay;
	private readonly ConcurrentDictionary<(Guid BotId, long ChatId, string MediaGroupId), GroupEntry> groups = [];
	private bool disposed;

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}

		disposed = true;
		foreach (var (_, entry) in groups)
		{
			lock (entry.Sync)
			{
				entry.TimerCts?.Cancel();
				entry.TimerCts?.Dispose();
				entry.TimerCts = null;
			}
		}

		groups.Clear();
	}

	/// <summary>
	///     Добавляет сообщение альбома в буфер и запускает отложенную обработку всей группы после паузы
	/// </summary>
	/// <param name="botId"></param>
	/// <param name="message"></param>
	/// <param name="onReady"></param>
	/// <param name="ct"></param>
	public void Add(
		Guid botId,
		Message message,
		Func<IReadOnlyList<Message>, CancellationToken, Task> onReady,
		CancellationToken ct = default
	)
	{
		if (disposed || string.IsNullOrWhiteSpace(message.MediaGroupId))
		{
			return;
		}

		var key = (botId, message.Chat.Id, message.MediaGroupId);
		var entry = groups.GetOrAdd(key, _ => new GroupEntry());

		CancellationTokenSource flushCts;
		lock (entry.Sync)
		{
			if (disposed)
			{
				return;
			}

			entry.Messages.Add(message);
			entry.OnReady = onReady;
			entry.OuterCt = ct;

			entry.TimerCts?.Cancel();
			entry.TimerCts?.Dispose();

			flushCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			entry.TimerCts = flushCts;
		}

		_ = FlushAfterDelayAsync(key, entry, flushCts);
	}

	private async Task FlushAfterDelayAsync(
		(Guid BotId, long ChatId, string MediaGroupId) key,
		GroupEntry entry,
		CancellationTokenSource flushCts
	)
	{
		try
		{
			await Task.Delay(delay, flushCts.Token);
		}
		catch (OperationCanceledException)
		{
			return;
		}

		List<Message> messages;
		Func<IReadOnlyList<Message>, CancellationToken, Task>? callback;
		CancellationToken outerCt;

		lock (entry.Sync)
		{
			if (!ReferenceEquals(entry.TimerCts, flushCts))
			{
				return;
			}

			entry.TimerCts = null;
			messages = [.. entry.Messages.OrderBy(m => m.MessageId)];
			callback = entry.OnReady;
			outerCt = entry.OuterCt;
			groups.TryRemove(key, out _);
		}

		flushCts.Dispose();

		if (callback is null || messages.Count == 0)
		{
			return;
		}

		try
		{
			await callback(messages, outerCt);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Ошибка при обработке альбома {MediaGroupId} для бота {BotId}",
				key.MediaGroupId, key.BotId);
		}
	}

	private sealed class GroupEntry
	{
		public object Sync { get; } = new();
		public List<Message> Messages { get; } = [];
		public CancellationTokenSource? TimerCts { get; set; }
		public Func<IReadOnlyList<Message>, CancellationToken, Task>? OnReady { get; set; }
		public CancellationToken OuterCt { get; set; }
	}
}
