using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using Shouldly;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Storage.Storages.Repost;
using TgPoster.Storage.Tests.Builders;

namespace TgPoster.Storage.Tests.Tests;

public sealed class UpdateRepostSettingsStorageShould : IClassFixture<StorageTestFixture>
{
	private readonly PosterContext context;
	private readonly UpdateRepostSettingsStorage sut;

	public UpdateRepostSettingsStorageShould(StorageTestFixture fixture)
	{
		context = fixture.GetDbContext();
		sut = new UpdateRepostSettingsStorage(context);
	}

	[Fact]
	public async Task SettingsExistsAsync_WithExistingSettingsOfUser_ShouldReturnTrue()
	{
		var user = await new UserBuilder(context).CreateAsync();
		var schedule = await new ScheduleBuilder(context).WithUserId(user.Id).CreateAsync();
		var settings = await new RepostSettingsBuilder(context)
			.WithScheduleId(schedule.Id)
			.CreateAsync();

		var result = await sut.SettingsExistsAsync(settings.Id, user.Id, CancellationToken.None);

		result.ShouldBeTrue();
	}

	[Fact]
	public async Task SettingsExistsAsync_WithForeignUser_ShouldReturnFalse()
	{
		var settings = await new RepostSettingsBuilder(context).CreateAsync();

		var result = await sut.SettingsExistsAsync(settings.Id, Guid.NewGuid(), CancellationToken.None);

		result.ShouldBeFalse();
	}

	[Fact]
	public async Task UpdateSettingsAsync_ShouldUpdateActivityAndDefaultSettings()
	{
		var settings = await new RepostSettingsBuilder(context).CreateAsync();

		await sut.UpdateSettingsAsync(
			settings.Id, false, "Обновлённая", settings.ScheduleId, RepostSourceMode.Mixed,
			20, 60, RepostPoolRepeatMode.CooldownDays, 14, new TimeOnly(8, 0), new TimeOnly(21, 0), "Europe/Moscow", 15,
			20, 90, 2, 25, 10, true, true, true, true, RepostSourceMode.MediaPoolOnly, CancellationToken.None);

		var updated = await context.Set<RepostSettings>()
			.AsNoTracking()
			.FirstAsync(x => x.Id == settings.Id);
		updated.IsActive.ShouldBeFalse();
		updated.Name.ShouldBe("Обновлённая");
		updated.SourceMode.ShouldBe(RepostSourceMode.Mixed);
		updated.PoolIntervalMinMinutes.ShouldBe(20);
		updated.PoolIntervalMaxMinutes.ShouldBe(60);
		updated.PoolRepeatMode.ShouldBe(RepostPoolRepeatMode.CooldownDays);
		updated.PoolRepeatCooldownDays.ShouldBe(14);
		updated.ActiveHoursStart.ShouldBe(new TimeOnly(8, 0));
		updated.ActiveHoursEnd.ShouldBe(new TimeOnly(21, 0));
		updated.TimeZoneId.ShouldBe("Europe/Moscow");
		updated.MaxSessionPostsPerDay.ShouldBe(15);
		updated.DefaultDelayMinSeconds.ShouldBe(20);
		updated.DefaultDelayMaxSeconds.ShouldBe(90);
		updated.DefaultRepostEveryNth.ShouldBe(2);
		updated.DefaultSkipProbability.ShouldBe(25);
		updated.DefaultMaxRepostsPerDay.ShouldBe(10);
		updated.DefaultDropAuthor.ShouldBeTrue();
		updated.DefaultDropMediaCaptions.ShouldBeTrue();
		updated.DefaultRemoveSignature.ShouldBeTrue();
		updated.DefaultRemoveLinks.ShouldBeTrue();
		updated.DefaultSourceModeOverride.ShouldBe(RepostSourceMode.MediaPoolOnly);
	}

	[Fact]
	public async Task UpdateSettingsAsync_ShouldResetMaxRepostsPerDay_WhenNullPassed()
	{
		var settings = await new RepostSettingsBuilder(context)
			.WithDefaultSettings(1, 2, 1, 0, 5)
			.CreateAsync();

		await sut.UpdateSettingsAsync(
			settings.Id, true, null, settings.ScheduleId, RepostSourceMode.ScheduleOnly,
			15, 45, RepostPoolRepeatMode.CycleLeastRecent, 7, new TimeOnly(9, 0), new TimeOnly(22, 0), "UTC", null,
			1, 2, 1, 0, null, false, false, false, false, null, CancellationToken.None);

		var updated = await context.Set<RepostSettings>()
			.AsNoTracking()
			.FirstAsync(x => x.Id == settings.Id);
		updated.DefaultMaxRepostsPerDay.ShouldBeNull();
	}
}
