using System.Globalization;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Security.Cryptography;
using Shared.OpenRouter;
using Shared.OpenRouter.Models.Response;
using Shared.Telegram;
using Telegram.Bot;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Worker.Domain.ConfigModels;

namespace TgPoster.Worker.Domain.UseCases.ClassifierBalanceCheck;

/// <summary>
/// Проверяет лимит ключа OpenRouter классификатора, сохраняет снимок в БД и отправляет оповещение при проблемах
/// </summary>
internal sealed class ClassifierBalanceCheckWorker(
	IOpenRouterClient openRouterClient,
	IClassifierBalanceCheckStorage storage,
	ICryptoAES crypto,
	TelegramOptions telegramOptions,
	OpenRouterOptions openRouterOptions,
	TelegramBotManager botManager,
	TimeProvider timeProvider,
	ILogger<ClassifierBalanceCheckWorker> logger,
	IHostApplicationLifetime lifetime)
{
	private const int ErrorDetailsMaxLength = 500;

	/// <summary>
	/// Обновить снимок баланса в БД без отправки оповещения в бота
	/// </summary>
	public Task RefreshSnapshotAsync() => RunCheckAsync(sendAlerts: false);

	/// <summary>
	/// Проверить баланс ключа OpenRouter, сохранить снимок и при проблемах уведомить в Telegram-бота
	/// </summary>
	public Task CheckAndNotifyAsync() => RunCheckAsync(sendAlerts: true);

	private async Task RunCheckAsync(bool sendAlerts)
	{
		var ct = lifetime.ApplicationStopping;
		var now = timeProvider.GetUtcNow();

		var checkResult = await FetchKeyStateAsync(now, ct);
		await storage.SaveSnapshotAsync(checkResult.Snapshot, ct);

		if (!sendAlerts)
		{
			return;
		}

		var alertConfig = await storage.GetAlertConfigAsync(ct);
		if (alertConfig is null)
		{
			return;
		}

		var problem = EvaluateProblem(checkResult.Problem, checkResult.KeyInfo, alertConfig.ThresholdUsd);
		if (problem is null)
		{
			return;
		}

		var message = BuildMessage(problem.Value, checkResult.KeyInfo, alertConfig.ThresholdUsd, checkResult.ErrorMessage);

		try
		{
			var token = crypto.Decrypt(telegramOptions.SecretKey, alertConfig.EncryptedBotToken);
			var bot = botManager.GetClient(token);
			await bot.SendMessage(alertConfig.OwnerChatId, message, cancellationToken: ct);
			logger.LogInformation("Отправлено оповещение о балансе OpenRouter классификатора: {Problem}", problem);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			// Сбой доставки оповещения не должен ронять фоновую задачу
			logger.LogError(ex, "Не удалось отправить оповещение о балансе OpenRouter ({Problem})", problem);
		}
	}

	private async Task<FetchResult> FetchKeyStateAsync(DateTimeOffset now, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(openRouterOptions.SecretKey))
		{
			const string error = "Не задан ключ OpenRouter (OpenRouterOptions:SecretKey в конфиге воркера)";
			logger.LogWarning("Пропущена проверка баланса OpenRouter: ключ не задан");
			return new FetchResult(
				new ClassifierBalanceSnapshot { CheckedAt = now, LastError = error },
				null,
				BalanceProblem.KeyNotConfigured,
				error);
		}

		try
		{
			var keyInfo = await openRouterClient.GetKeyInfoAsync(openRouterOptions.SecretKey, ct);
			var snapshot = new ClassifierBalanceSnapshot
			{
				CheckedAt = now,
				Label = keyInfo.Label,
				LimitUsd = keyInfo.Limit,
				LimitRemainingUsd = keyInfo.LimitRemaining,
				LimitReset = keyInfo.LimitReset,
				UsageUsd = keyInfo.Usage,
				UsageDailyUsd = keyInfo.UsageDaily,
				UsageWeeklyUsd = keyInfo.UsageWeekly,
				UsageMonthlyUsd = keyInfo.UsageMonthly,
				IsDisabled = keyInfo.Disabled,
				IsFreeTier = keyInfo.IsFreeTier,
				LastError = null
			};
			return new FetchResult(snapshot, keyInfo, null, null);
		}
		catch (OpenRouterNotAuthorizedException ex)
		{
			logger.LogWarning(ex, "Ключ OpenRouter классификатора не прошёл авторизацию (401)");
			return new FetchResult(
				new ClassifierBalanceSnapshot { CheckedAt = now, LastError = ex.Message },
				null,
				BalanceProblem.KeyUnauthorized,
				ex.Message);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogWarning(ex, "Не удалось получить информацию о ключе OpenRouter классификатора");
			return new FetchResult(
				new ClassifierBalanceSnapshot { CheckedAt = now, LastError = ex.Message },
				null,
				BalanceProblem.CheckFailed,
				ex.Message);
		}
	}

	private static BalanceProblem? EvaluateProblem(
		BalanceProblem? fetchProblem,
		OpenRouterKeyInfo? keyInfo,
		decimal? thresholdUsd
	)
	{
		if (fetchProblem is not null)
		{
			return fetchProblem;
		}

		if (keyInfo is null)
		{
			return BalanceProblem.CheckFailed;
		}

		if (keyInfo.Disabled)
		{
			return BalanceProblem.KeyDisabled;
		}

		if (keyInfo.Limit is null || keyInfo.LimitRemaining is null)
		{
			return BalanceProblem.LimitNotSet;
		}

		if (keyInfo.LimitRemaining.Value <= 0m)
		{
			return BalanceProblem.BalanceExhausted;
		}

		if (thresholdUsd.HasValue && keyInfo.LimitRemaining.Value <= thresholdUsd.Value)
		{
			return BalanceProblem.BalanceLow;
		}

		return null;
	}

	internal static string BuildMessage(
		BalanceProblem problem,
		OpenRouterKeyInfo? keyInfo,
		decimal? thresholdUsd,
		string? errorDetails
	)
	{
		var sb = new StringBuilder();
		sb.AppendLine("⚠️ Классификация каналов — OpenRouter");

		switch (problem)
		{
			case BalanceProblem.BalanceExhausted:
				sb.AppendLine("Лимит API-ключа OpenRouter исчерпан — классификация каналов может остановиться, пора пополнить баланс");
				break;
			case BalanceProblem.BalanceLow:
				sb.AppendLine($"Остаток на ключе OpenRouter ниже порога ({FormatUsd(thresholdUsd ?? 0m)}) — пора пополнить баланс");
				break;
			case BalanceProblem.KeyNotConfigured:
				sb.AppendLine("Ключ OpenRouter не задан в конфиге воркера (OpenRouterOptions:SecretKey)");
				break;
			case BalanceProblem.KeyUnauthorized:
				sb.AppendLine("Ключ OpenRouter отклонён (401 Unauthorized) — проверьте или замените ключ");
				break;
			case BalanceProblem.KeyDisabled:
				sb.AppendLine("API-ключ OpenRouter отключён в личном кабинете — классификация не сможет работать");
				break;
			case BalanceProblem.LimitNotSet:
				sb.AppendLine("На ключе OpenRouter не задан Credit Limit — невозможно отследить остаток баланса");
				break;
			case BalanceProblem.CheckFailed:
				sb.AppendLine("Не удалось проверить баланс ключа OpenRouter");
				break;
		}

		if (keyInfo is not null)
		{
			if (!string.IsNullOrWhiteSpace(keyInfo.Label))
			{
				sb.AppendLine($"Ключ: {keyInfo.Label}");
			}

			if (keyInfo.LimitRemaining.HasValue && keyInfo.Limit.HasValue)
			{
				sb.AppendLine($"Остаток: {FormatUsd(keyInfo.LimitRemaining.Value)} из {FormatUsd(keyInfo.Limit.Value)}");
			}

			var dailyLine = $"Расход за сутки: {FormatUsd(keyInfo.UsageDaily)}";
			if (keyInfo.UsageDaily > 0m && keyInfo.LimitRemaining is > 0m)
			{
				var daysLeft = keyInfo.LimitRemaining.Value / keyInfo.UsageDaily;
				var estimate = daysLeft < 1m
					? "< 1 дн."
					: $"≈ {(int)Math.Floor(daysLeft)} дн.";
				dailyLine = $"{dailyLine} (хватит {estimate})";
			}

			sb.AppendLine(dailyLine);
		}
		else if (!string.IsNullOrWhiteSpace(errorDetails))
		{
			sb.AppendLine($"Подробности: {Truncate(errorDetails, ErrorDetailsMaxLength)}");
		}

		return sb.ToString().TrimEnd();
	}

	private static string Truncate(string text, int maxLength)
	{
		if (text.Length <= maxLength)
		{
			return text;
		}

		var length = maxLength - 1;
		if (length > 0 && char.IsHighSurrogate(text[length - 1]))
		{
			length--;
		}

		return string.Concat(text.AsSpan(0, length), "…");
	}

	internal static string FormatUsd(decimal value)
	{
		if (value == 0m || Math.Abs(value) >= 0.01m)
		{
			return $"${value.ToString("0.00", CultureInfo.InvariantCulture)}";
		}

		return $"${value.ToString("0.00##", CultureInfo.InvariantCulture)}";
	}

	private sealed record FetchResult(
		ClassifierBalanceSnapshot Snapshot,
		OpenRouterKeyInfo? KeyInfo,
		BalanceProblem? Problem,
		string? ErrorMessage
	);

	internal enum BalanceProblem
	{
		KeyNotConfigured,
		KeyUnauthorized,
		CheckFailed,
		KeyDisabled,
		LimitNotSet,
		BalanceExhausted,
		BalanceLow
	}
}
