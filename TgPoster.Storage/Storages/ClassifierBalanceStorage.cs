using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.UseCases.Discover.GetClassificationBalance;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Worker.Domain.UseCases.ClassifierBalanceCheck;

namespace TgPoster.Storage.Storages;

internal sealed class ClassifierBalanceStorage(PosterContext context)
	: IClassifierBalanceCheckStorage, IGetClassificationBalanceStorage
{
	public Task<ClassifierBalanceAlertConfig?> GetAlertConfigAsync(CancellationToken ct) =>
		context.ClassifierSettings
			.Where(x => x.Id == ClassifierSettings.SingletonId && x.BalanceAlertBot != null)
			.Select(x => new ClassifierBalanceAlertConfig(
				x.BalanceAlertBot!.ApiTelegram,
				x.BalanceAlertBot.ChatId,
				x.BalanceAlertThresholdUsd))
			.FirstOrDefaultAsync(ct);

	public async Task SaveSnapshotAsync(ClassifierBalanceSnapshot snapshot, CancellationToken ct)
	{
		var entity = await context.ClassifierBalanceStates
			.FirstOrDefaultAsync(x => x.Id == ClassifierBalanceState.SingletonId, ct);

		if (entity is null)
		{
			entity = new ClassifierBalanceState
			{
				Id = ClassifierBalanceState.SingletonId
			};
			context.ClassifierBalanceStates.Add(entity);
		}

		entity.CheckedAt = snapshot.CheckedAt;
		entity.Label = Truncate(snapshot.Label, 256);
		entity.LimitUsd = snapshot.LimitUsd;
		entity.LimitRemainingUsd = snapshot.LimitRemainingUsd;
		entity.LimitReset = Truncate(snapshot.LimitReset, 64);
		entity.UsageUsd = snapshot.UsageUsd;
		entity.UsageDailyUsd = snapshot.UsageDailyUsd;
		entity.UsageWeeklyUsd = snapshot.UsageWeeklyUsd;
		entity.UsageMonthlyUsd = snapshot.UsageMonthlyUsd;
		entity.IsDisabled = snapshot.IsDisabled;
		entity.IsFreeTier = snapshot.IsFreeTier;
		entity.LastError = Truncate(snapshot.LastError, 1000);

		await context.SaveChangesAsync(ct);
	}

	public async Task<ClassifierBalanceDataDto> GetBalanceAsync(CancellationToken ct)
	{
		var state = await context.ClassifierBalanceStates
			.Where(x => x.Id == ClassifierBalanceState.SingletonId)
			.Select(x => new
			{
				x.CheckedAt,
				x.Label,
				x.LimitUsd,
				x.LimitRemainingUsd,
				x.LimitReset,
				x.UsageUsd,
				x.UsageDailyUsd,
				x.UsageWeeklyUsd,
				x.UsageMonthlyUsd,
				x.IsDisabled,
				x.IsFreeTier,
				x.LastError
			})
			.FirstOrDefaultAsync(ct);

		var alert = await context.ClassifierSettings
			.Where(x => x.Id == ClassifierSettings.SingletonId)
			.Select(x => new
			{
				IsAlertEnabled = x.BalanceAlertBot != null,
				x.BalanceAlertThresholdUsd
			})
			.FirstOrDefaultAsync(ct);

		return new ClassifierBalanceDataDto
		{
			CheckedAt = state?.CheckedAt,
			Label = state?.Label,
			LimitUsd = state?.LimitUsd,
			LimitRemainingUsd = state?.LimitRemainingUsd,
			LimitReset = state?.LimitReset,
			UsageUsd = state?.UsageUsd,
			UsageDailyUsd = state?.UsageDailyUsd,
			UsageWeeklyUsd = state?.UsageWeeklyUsd,
			UsageMonthlyUsd = state?.UsageMonthlyUsd,
			IsDisabled = state?.IsDisabled ?? false,
			IsFreeTier = state?.IsFreeTier ?? false,
			LastError = state?.LastError,
			IsAlertEnabled = alert?.IsAlertEnabled ?? false,
			AlertThresholdUsd = alert?.IsAlertEnabled == true ? alert.BalanceAlertThresholdUsd : null
		};
	}

	private static string? Truncate(string? value, int maxLength) =>
		value?.Length > maxLength ? value[..maxLength] : value;
}
