using Microsoft.EntityFrameworkCore;
using Shouldly;
using TgPoster.Storage.Data;
using TgPoster.Storage.Storages;
using TgPoster.Storage.Tests.Builders;

namespace TgPoster.Storage.Tests.Tests;

public class CreateScheduleStorageShould(StorageTestFixture fixture) : IClassFixture<StorageTestFixture>
{
	private readonly PosterContext context = fixture.GetDbContext();
	private readonly CreateScheduleStorage sut = new(fixture.GetDbContext(), new GuidFactory());

	[Fact]
	public async Task CreateScheduleAsync_WithValidData_ShouldCreateSchedule()
	{
		var user = await new UserBuilder(context).CreateAsync();
		var telegramBot = await new TelegramBotBuilder(context).WithOwnerId(user.Id).CreateAsync();
		var name = "Test Schedule";
		var channelId = -1001234567890L;
		var channelName = "Test Channel";

		var scheduleId = await sut.CreateScheduleAsync(
			name,
			user.Id,
			telegramBot.Id,
			channelId,
			channelName,
			null,
			"Europe/Moscow",
			CancellationToken.None);

		scheduleId.ShouldNotBe(Guid.Empty);

		var createdSchedule = await context.Schedules
			.FirstOrDefaultAsync(x => x.Id == scheduleId);

		createdSchedule.ShouldNotBeNull();
		createdSchedule.Name.ShouldBe(name);
		createdSchedule.UserId.ShouldBe(user.Id);
		createdSchedule.TelegramBotId.ShouldBe(telegramBot.Id);
		createdSchedule.ChannelId.ShouldBe(channelId);
		createdSchedule.ChannelName.ShouldBe(channelName);
		createdSchedule.TimeZoneId.ShouldBe("Europe/Moscow");
	}

	[Fact]
	public async Task GetApiTokenAsync_WithExistingTelegramBot_ShouldReturnApiToken()
	{
		var user = await new UserBuilder(context).CreateAsync();
		var telegramBot = await new TelegramBotBuilder(context).WithOwnerId(user.Id).CreateAsync();

		var result = await sut.GetApiTokenAsync(telegramBot.Id, user.Id, CancellationToken.None);

		result.ShouldNotBeNull();
		result.ShouldBe(telegramBot.ApiTelegram);
	}

	[Fact]
	public async Task GetApiTokenAsync_WithNonExistingTelegramBot_ShouldReturnNull()
	{
		var user = await new UserBuilder(context).CreateAsync();
		var nonExistingBotId = Guid.NewGuid();

		var result = await sut.GetApiTokenAsync(nonExistingBotId, user.Id, CancellationToken.None);

		result.ShouldBeNull();
	}

	[Fact]
	public async Task GetApiTokenAsync_WithWrongUserId_ShouldReturnNull()
	{
		var user = await new UserBuilder(context).CreateAsync();
		var telegramBot = await new TelegramBotBuilder(context).WithOwnerId(user.Id).CreateAsync();
		var wrongUserId = Guid.NewGuid();

		var result = await sut.GetApiTokenAsync(telegramBot.Id, wrongUserId, CancellationToken.None);

		result.ShouldBeNull();
	}
}