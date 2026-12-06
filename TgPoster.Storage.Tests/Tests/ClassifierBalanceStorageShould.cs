using Microsoft.EntityFrameworkCore;
using Shouldly;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Storage.Storages;
using TgPoster.Storage.Tests.Builders;
using TgPoster.Worker.Domain.UseCases.ClassifierBalanceCheck;

namespace TgPoster.Storage.Tests.Tests;

public sealed class ClassifierBalanceStorageShould(StorageTestFixture fixture)
	: IClassFixture<StorageTestFixture>
{
	private readonly PosterContext context = fixture.GetDbContext();
	private readonly ClassifierBalanceStorage sut = new(fixture.GetDbContext());

	[Fact]
	public async Task SaveSnapshotAsync_ShouldCreateAndUpdateSingletonRecord()
	{
		var firstTime = new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);
		var secondTime = new DateTimeOffset(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

		await sut.SaveSnapshotAsync(new ClassifierBalanceSnapshot
		{
			CheckedAt = firstTime,
			Label = "key-1",
			LimitUsd = 10m,
			LimitRemainingUsd = 8.5m,
			UsageUsd = 1.5m,
			UsageDailyUsd = 0.5m,
			UsageWeeklyUsd = 1.0m,
			UsageMonthlyUsd = 1.5m,
			IsDisabled = false,
			IsFreeTier = false
		}, CancellationToken.None);

		await sut.SaveSnapshotAsync(new ClassifierBalanceSnapshot
		{
			CheckedAt = secondTime,
			Label = "key-1",
			LimitUsd = 10m,
			LimitRemainingUsd = 7.25m,
			UsageUsd = 2.75m,
			UsageDailyUsd = 1.25m,
			UsageWeeklyUsd = 2.25m,
			UsageMonthlyUsd = 2.75m,
			IsDisabled = false,
			IsFreeTier = true,
			LastError = null
		}, CancellationToken.None);

		var balance = await sut.GetBalanceAsync(CancellationToken.None);

		(await context.ClassifierBalanceStates.CountAsync(CancellationToken.None)).ShouldBe(1);
		balance.CheckedAt.ShouldBe(secondTime);
		balance.LimitUsd.ShouldBe(10m);
		balance.LimitRemainingUsd.ShouldBe(7.25m);
		balance.UsageDailyUsd.ShouldBe(1.25m);
		balance.IsFreeTier.ShouldBeTrue();
		balance.LastError.ShouldBeNull();
	}

	[Fact]
	public async Task GetAlertConfigAsync_ShouldReturnNull_WhenBotSoftDeleted()
	{
		var bot = new TelegramBotBuilder(context).WithApiTelegram("enc-token").WithChatId(777).Create();
		var settings = await context.ClassifierSettings
			.FirstOrDefaultAsync(x => x.Id == ClassifierSettings.SingletonId, CancellationToken.None);
		if (settings is null)
		{
			settings = new ClassifierSettings
			{
				Id = ClassifierSettings.SingletonId,
				IsEnabled = true,
				Model = "test/model",
				BatchSize = 2,
				IntervalMinutes = 20,
				MessageSampleCount = 25,
				PhotoCount = 6,
				Categories = ["Технологии"],
				SystemPrompt = "Промпт {categories}"
			};
			context.ClassifierSettings.Add(settings);
		}

		settings.BalanceAlertBotId = bot.Id;
		settings.BalanceAlertThresholdUsd = 1.5m;
		await context.SaveChangesAsync(CancellationToken.None);

		var activeConfig = await sut.GetAlertConfigAsync(CancellationToken.None);
		activeConfig.ShouldNotBeNull();
		activeConfig.EncryptedBotToken.ShouldBe("enc-token");
		activeConfig.OwnerChatId.ShouldBe(777);
		activeConfig.ThresholdUsd.ShouldBe(1.5m);

		context.TelegramBots.Remove(bot);
		await context.SaveChangesAsync(CancellationToken.None);

		var afterDeleteConfig = await sut.GetAlertConfigAsync(CancellationToken.None);
		afterDeleteConfig.ShouldBeNull();

		var balance = await sut.GetBalanceAsync(CancellationToken.None);
		balance.IsAlertEnabled.ShouldBeFalse();
		balance.AlertThresholdUsd.ShouldBeNull();
	}
}
