using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Security.Cryptography;
using Shared.Telegram;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TgPoster.Worker.Domain.ConfigModels;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal sealed class TelegramBotPollingService(
	IServiceScopeFactory scopeFactory,
	ICryptoAES cryptoAes,
	TelegramOptions telegramOptions,
	TelegramBotManager botManager,
	BotMediaGroupBuffer mediaGroupBuffer,
	TimeProvider timeProvider,
	ILogger<TelegramBotPollingService> logger
) : BackgroundService
{
	private static readonly TimeSpan SyncInterval = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan OldMessageGracePeriod = TimeSpan.FromMinutes(2);
	private static readonly TimeSpan ConflictOrAuthRetryDelay = TimeSpan.FromSeconds(60);
	private static readonly UpdateType[] AllowedUpdates = [UpdateType.Message, UpdateType.CallbackQuery];

	private static readonly BotCommand[] BotCommands =
	[
		new() { Command = "menu", Description = "Открыть главный пульт" },
		new() { Command = "channels", Description = "Каналы и расписания" },
		new() { Command = "inbox", Description = "Приём постов и фильтры" },
		new() { Command = "cancel", Description = "Отменить текущий ввод" },
		new() { Command = "start", Description = "Перезапустить меню и кнопки" }
	];

	private readonly Dictionary<Guid, RunningBotWorker> runningBots = [];

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		try
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				try
				{
					await SyncBotsAsync(stoppingToken);
				}
				catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
				{
					break;
				}
				catch (Exception ex)
				{
					logger.LogError(ex, "Ошибка синхронизации списка ботов для polling");
				}

				await Task.Delay(SyncInterval, stoppingToken);
			}
		}
		catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
		{
		}
		finally
		{
			await StopAllBotsAsync();
		}
	}

	private async Task SyncBotsAsync(CancellationToken ct)
	{
		List<BotPollingTarget> targets;
		using (var scope = scopeFactory.CreateScope())
		{
			var storage = scope.ServiceProvider.GetRequiredService<IBotInboxStorage>();
			targets = await storage.GetActiveBotsAsync(ct);
		}

		var desired = new Dictionary<Guid, (BotPollingTarget Target, string Token)>();
		var seenTokens = new HashSet<string>(StringComparer.Ordinal);

		foreach (var target in targets)
		{
			string decryptedToken;
			try
			{
				decryptedToken = cryptoAes.Decrypt(telegramOptions.SecretKey, target.EncryptedToken);
			}
			catch (Exception ex)
			{
				logger.LogWarning(ex, "Не удалось расшифровать токен бота {BotId} ({BotName})", target.BotId,
					target.Name);
				continue;
			}

			if (!seenTokens.Add(decryptedToken))
			{
				logger.LogWarning("Дублирующийся токен Telegram у бота {BotId} ({BotName}), polling пропущен",
					target.BotId, target.Name);
				continue;
			}

			desired[target.BotId] = (target, decryptedToken);
		}

		var toStop = runningBots
			.Where(kv => !desired.TryGetValue(kv.Key, out var next) || !kv.Value.Matches(next.Target, next.Token))
			.Select(kv => kv.Key)
			.ToList();

		foreach (var botId in toStop)
		{
			if (runningBots.Remove(botId, out var worker))
			{
				await worker.StopAsync();
			}
		}

		foreach (var (botId, (target, token)) in desired)
		{
			if (runningBots.ContainsKey(botId))
			{
				continue;
			}

			var botCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			var task = RunBotPollingLoopAsync(target, token, botCts.Token);
			runningBots[botId] = new RunningBotWorker(target, token, botCts, task);
		}
	}

	private async Task RunBotPollingLoopAsync(
		BotPollingTarget target,
		string decryptedToken,
		CancellationToken botCt
	)
	{
		var botClient = botManager.GetClient(decryptedToken);
		await TryRegisterCommandsAsync(botClient, target, botCt);

		var startedAtUtc = timeProvider.GetUtcNow();
		int? offset = null;
		var retrySeconds = 2;

		while (!botCt.IsCancellationRequested)
		{
			try
			{
				var updates = await botClient.GetUpdates(
					offset: offset,
					limit: 100,
					timeout: 30,
					allowedUpdates: AllowedUpdates,
					cancellationToken: botCt);

				retrySeconds = 2;

				var isInitialSync = offset is null;
				foreach (var update in updates)
				{
					offset = update.Id + 1;

					if (isInitialSync
					    && update.Message is { } initialMsg
					    && initialMsg.Date < startedAtUtc.UtcDateTime - OldMessageGracePeriod)
					{
						continue;
					}

					await DispatchUpdateAsync(botClient, target, update, botCt);
				}
			}
			catch (OperationCanceledException) when (botCt.IsCancellationRequested)
			{
				break;
			}
			catch (ApiRequestException ex) when (ex.ErrorCode is 401 or 409)
			{
				logger.LogWarning(ex,
					"Ошибка Telegram API ({ErrorCode}) при polling бота {BotId} ({BotName}), повтор через 60 сек",
					ex.ErrorCode, target.BotId, target.Name);
				await Task.Delay(ConflictOrAuthRetryDelay, botCt);
			}
			catch (Exception ex)
			{
				logger.LogWarning(ex,
					"Ошибка при polling бота {BotId} ({BotName}), повтор через {DelaySeconds} сек",
					target.BotId, target.Name, retrySeconds);
				await Task.Delay(TimeSpan.FromSeconds(retrySeconds), botCt);
				retrySeconds = Math.Min(retrySeconds * 2, 60);
			}
		}
	}

	private async Task DispatchUpdateAsync(
		ITelegramBotClient botClient,
		BotPollingTarget target,
		Update update,
		CancellationToken botCt
	)
	{
		if (update.Message is { MediaGroupId: not null } groupMessage
		    && groupMessage.Chat.Type == ChatType.Private)
		{
			var isAuthorized = groupMessage.Chat.Id == target.OwnerChatId;
			if (!isAuthorized)
			{
				await using var authScope = scopeFactory.CreateAsyncScope();
				var storage = authScope.ServiceProvider.GetRequiredService<IBotInboxStorage>();
				isAuthorized = await storage.IsAuthorizedChatAsync(target.BotId, groupMessage.Chat.Id, botCt);
			}

			if (isAuthorized)
			{
				mediaGroupBuffer.Add(
					target.BotId,
					groupMessage,
					async (messages, ct) =>
					{
						await using var scope = scopeFactory.CreateAsyncScope();
						var handler = scope.ServiceProvider.GetRequiredService<BotInboxUpdateHandler>();
						await handler.HandlePostGroupAsync(botClient, target, messages, ct);
					},
					botCt);
				return;
			}
		}

		try
		{
			await using var scope = scopeFactory.CreateAsyncScope();
			var handler = scope.ServiceProvider.GetRequiredService<BotInboxUpdateHandler>();
			await handler.HandleUpdateAsync(botClient, target, update, botCt);
		}
		catch (OperationCanceledException) when (botCt.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Ошибка обработки update {UpdateId} для бота {BotId}", update.Id, target.BotId);
		}
	}

	private async Task TryRegisterCommandsAsync(
		ITelegramBotClient botClient,
		BotPollingTarget target,
		CancellationToken ct
	)
	{
		try
		{
			await botClient.SetMyCommands(BotCommands, cancellationToken: ct);
			var me = await botClient.GetMe(ct);
			if (!string.IsNullOrWhiteSpace(me.Username)
			    && !string.Equals(target.Username, me.Username, StringComparison.Ordinal))
			{
				await using var scope = scopeFactory.CreateAsyncScope();
				var storage = scope.ServiceProvider.GetRequiredService<IBotInboxStorage>();
				await storage.UpdateBotUsernameAsync(target.BotId, me.Username, ct);
			}
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogDebug(ex, "Не удалось обновить команды бота {BotId} ({BotName})", target.BotId, target.Name);
		}
	}

	private async Task StopAllBotsAsync()
	{
		var workers = runningBots.Values.ToList();
		runningBots.Clear();

		foreach (var worker in workers)
		{
			await worker.StopAsync();
		}
	}

	private sealed class RunningBotWorker(
		BotPollingTarget target,
		string decryptedToken,
		CancellationTokenSource cts,
		Task loopTask
	)
	{
		public bool Matches(BotPollingTarget otherTarget, string otherToken) =>
			target.OwnerChatId == otherTarget.OwnerChatId
			&& string.Equals(target.Username, otherTarget.Username, StringComparison.Ordinal)
			&& string.Equals(decryptedToken, otherToken, StringComparison.Ordinal);

		public async Task StopAsync()
		{
			await cts.CancelAsync();
			try
			{
				await loopTask;
			}
			catch (OperationCanceledException)
			{
			}
			finally
			{
				cts.Dispose();
			}
		}
	}
}
