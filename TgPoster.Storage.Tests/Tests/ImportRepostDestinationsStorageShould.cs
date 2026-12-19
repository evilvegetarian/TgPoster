using Bogus;
using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using Shouldly;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Storage.Data.Enum;
using TgPoster.Storage.Storages.Repost;
using TgPoster.Storage.Tests.Builders;

namespace TgPoster.Storage.Tests.Tests;

public sealed class ImportRepostDestinationsStorageShould(StorageTestFixture fixture)
	: IClassFixture<StorageTestFixture>
{
	private static readonly Faker faker = FakerProvider.Instance;
	private readonly PosterContext context = fixture.GetDbContext();
	private readonly ImportRepostDestinationsStorage sut = new(fixture.GetDbContext(), new GuidFactory());

	[Fact]
	public async Task GetJobAsync_ShouldReturnSettingsAndSessionState()
	{
		var user = await new UserBuilder(context).CreateAsync();
		var schedule = await new ScheduleBuilder(context).WithUserId(user.Id).CreateAsync();
		var session = await new TelegramSessionBuilder(context).CreateAsync();
		var settings = await new RepostSettingsBuilder(context)
			.WithScheduleId(schedule.Id)
			.WithTelegramSessionId(session.Id)
			.WithDefaultSettings(15, 120, 3, 40, 7, dropAuthor: true, dropMediaCaptions: true)
			.CreateAsync();
		var job = await CreateJobAsync(settings.Id, autoJoin: false);

		var result = await sut.GetJobAsync(job.Id, CancellationToken.None);

		result.ShouldNotBeNull();
		result.RepostSettingsId.ShouldBe(settings.Id);
		result.TelegramSessionId.ShouldBe(session.Id);
		result.SourceChannelId.ShouldBe(schedule.ChannelId);
		result.AutoJoin.ShouldBeFalse();
		result.Status.ShouldBe(RepostImportStatus.Pending);
		result.DefaultDelayMinSeconds.ShouldBe(15);
		result.DefaultDelayMaxSeconds.ShouldBe(120);
		result.DefaultRepostEveryNth.ShouldBe(3);
		result.DefaultSkipProbability.ShouldBe(40);
		result.DefaultMaxRepostsPerDay.ShouldBe(7);
		result.DefaultDropAuthor.ShouldBeTrue();
		result.DefaultDropMediaCaptions.ShouldBeTrue();
	}

	[Fact]
	public async Task GetPendingItemsAsync_ShouldReturnOnlyPendingWithFreshDiscoverData()
	{
		var settings = await new RepostSettingsBuilder(context).CreateAsync();
		var job = await CreateJobAsync(settings.Id);
		var pendingChannel = await CreateDiscoveredChannelAsync(canSendMessages: false);
		var doneChannel = await CreateDiscoveredChannelAsync();

		await CreateItemAsync(job.Id, pendingChannel.Id, 0, AddDestinationOutcome.Pending);
		await CreateItemAsync(job.Id, doneChannel.Id, 1, AddDestinationOutcome.Added);

		var result = await sut.GetPendingItemsAsync(job.Id, CancellationToken.None);

		result.Count.ShouldBe(1);
		result[0].DiscoveredChannelId.ShouldBe(pendingChannel.Id);
		result[0].Username.ShouldBe(pendingChannel.Username);
		result[0].CanSendMessages.ShouldBe(false);
	}

	[Fact]
	public async Task GetPendingItemsAsync_ShouldPreserveQueueOrder()
	{
		var settings = await new RepostSettingsBuilder(context).CreateAsync();
		var job = await CreateJobAsync(settings.Id);
		var first = await CreateDiscoveredChannelAsync();
		var second = await CreateDiscoveredChannelAsync();

		await CreateItemAsync(job.Id, second.Id, 1, AddDestinationOutcome.Pending);
		await CreateItemAsync(job.Id, first.Id, 0, AddDestinationOutcome.Pending);

		var result = await sut.GetPendingItemsAsync(job.Id, CancellationToken.None);

		result.Select(x => x.DiscoveredChannelId).ShouldBe([first.Id, second.Id]);
	}

	[Fact]
	public async Task UpdateItemAsync_ShouldStoreOutcomeAndProcessedAt()
	{
		var settings = await new RepostSettingsBuilder(context).CreateAsync();
		var job = await CreateJobAsync(settings.Id);
		var channel = await CreateDiscoveredChannelAsync();
		var item = await CreateItemAsync(job.Id, channel.Id, 0, AddDestinationOutcome.Pending);
		var destinationId = Guid.NewGuid();

		await sut.UpdateItemAsync(item.Id, AddDestinationOutcome.Added, destinationId, null, CancellationToken.None);

		var updated = await context.RepostImportJobItems.AsNoTracking().FirstAsync(x => x.Id == item.Id);
		updated.Outcome.ShouldBe(AddDestinationOutcome.Added);
		updated.RepostDestinationId.ShouldBe(destinationId);
		updated.ProcessedAt.ShouldNotBeNull();
	}

	[Fact]
	public async Task UpdateItemAsync_ShouldTruncateTooLongError()
	{
		var settings = await new RepostSettingsBuilder(context).CreateAsync();
		var job = await CreateJobAsync(settings.Id);
		var channel = await CreateDiscoveredChannelAsync();
		var item = await CreateItemAsync(job.Id, channel.Id, 0, AddDestinationOutcome.Pending);

		await sut.UpdateItemAsync(item.Id, AddDestinationOutcome.NotResolved, null, new string('x', 5000),
			CancellationToken.None);

		var updated = await context.RepostImportJobItems.AsNoTracking().FirstAsync(x => x.Id == item.Id);
		updated.Error!.Length.ShouldBe(1000);
	}

	[Fact]
	public async Task MarkPendingItemsNotProcessedAsync_ShouldTouchOnlyPendingItemsOfJob()
	{
		var settings = await new RepostSettingsBuilder(context).CreateAsync();
		var job = await CreateJobAsync(settings.Id);
		var otherJob = await CreateJobAsync(settings.Id);
		var pending = await CreateItemAsync(job.Id, (await CreateDiscoveredChannelAsync()).Id, 0,
			AddDestinationOutcome.Pending);
		var added = await CreateItemAsync(job.Id, (await CreateDiscoveredChannelAsync()).Id, 1,
			AddDestinationOutcome.Added);
		var otherPending = await CreateItemAsync(otherJob.Id, (await CreateDiscoveredChannelAsync()).Id, 0,
			AddDestinationOutcome.Pending);

		await sut.MarkPendingItemsNotProcessedAsync(job.Id, "лимит каналов", CancellationToken.None);

		var items = await context.RepostImportJobItems
			.AsNoTracking()
			.Where(x => x.Id == pending.Id || x.Id == added.Id || x.Id == otherPending.Id)
			.ToDictionaryAsync(x => x.Id);
		items[pending.Id].Outcome.ShouldBe(AddDestinationOutcome.NotProcessed);
		items[pending.Id].Error.ShouldBe("лимит каналов");
		items[pending.Id].ProcessedAt.ShouldNotBeNull();
		items[added.Id].Outcome.ShouldBe(AddDestinationOutcome.Added);
		items[otherPending.Id].Outcome.ShouldBe(AddDestinationOutcome.Pending);
	}

	[Fact]
	public async Task SetJobStatusAsync_ShouldStampStartedAndCompleted()
	{
		var settings = await new RepostSettingsBuilder(context).CreateAsync();
		var job = await CreateJobAsync(settings.Id);

		await sut.SetJobStatusAsync(job.Id, RepostImportStatus.InProgress, null, CancellationToken.None);
		await sut.SetJobStatusAsync(job.Id, RepostImportStatus.Completed, null, CancellationToken.None);

		var updated = await context.RepostImportJobs.AsNoTracking().FirstAsync(x => x.Id == job.Id);
		updated.Status.ShouldBe(RepostImportStatus.Completed);
		updated.StartedAt.ShouldNotBeNull();
		updated.CompletedAt.ShouldNotBeNull();
	}

	[Fact]
	public async Task SetSessionFloodWaitAsync_ShouldRememberCooldown()
	{
		var session = await new TelegramSessionBuilder(context).CreateAsync();
		var floodWaitUntil = DateTimeOffset.UtcNow.AddMinutes(30);

		await sut.SetSessionFloodWaitAsync(session.Id, floodWaitUntil, CancellationToken.None);

		var updated = await context.TelegramSessions.AsNoTracking().FirstAsync(x => x.Id == session.Id);
		updated.FloodWaitUntil.ShouldNotBeNull();
	}

	[Fact]
	public async Task UpdateDiscoveredChannelAsync_ShouldRefreshInfoAndPermissions()
	{
		var channel = await CreateDiscoveredChannelAsync();
		var telegramId = faker.Random.Long(1_000_000_000, 9_000_000_000);

		await sut.UpdateDiscoveredChannelAsync(
			channel.Id,
			telegramId,
			"Свежее название",
			channel.Username,
			ChatType.Channel,
			true,
			false,
			CancellationToken.None);

		var refreshed = await context.DiscoveredChannels
			.IgnoreQueryFilters()
			.AsNoTracking()
			.FirstAsync(x => x.Id == channel.Id);

		refreshed.TelegramId.ShouldBe(telegramId);
		refreshed.Title.ShouldBe("Свежее название");
		refreshed.PeerType.ShouldBe("channel");
		refreshed.CanSendMessages.ShouldBe(true);
		refreshed.CanSendMedia.ShouldBe(false);
	}

	[Fact]
	public async Task UpdateDiscoveredChannelAsync_ShouldTakeFreeUsername()
	{
		var channel = await CreateDiscoveredChannelAsync();
		var newUsername = "renamed" + faker.Random.Number(10000, 99999);

		await sut.UpdateDiscoveredChannelAsync(
			channel.Id,
			channel.TelegramId!.Value,
			channel.Title,
			newUsername,
			ChatType.Channel,
			true,
			true,
			CancellationToken.None);

		var refreshed = await context.DiscoveredChannels
			.IgnoreQueryFilters()
			.AsNoTracking()
			.FirstAsync(x => x.Id == channel.Id);

		refreshed.Username.ShouldBe(newUsername);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task UpdateDiscoveredChannelAsync_ShouldKeepUsernameWhenTakenByAnotherChannel(bool ownerBanned)
	{
		var channel = await CreateDiscoveredChannelAsync();
		var owner = await CreateDiscoveredChannelAsync(isBanned: ownerBanned);
		var telegramId = faker.Random.Long(1_000_000_000, 9_000_000_000);

		await sut.UpdateDiscoveredChannelAsync(
			channel.Id,
			telegramId,
			"Свежее название",
			owner.Username,
			ChatType.Channel,
			true,
			false,
			CancellationToken.None);

		var refreshed = await context.DiscoveredChannels
			.IgnoreQueryFilters()
			.AsNoTracking()
			.FirstAsync(x => x.Id == channel.Id);

		refreshed.Username.ShouldBe(channel.Username);
		refreshed.TelegramId.ShouldBe(telegramId);
		refreshed.Title.ShouldBe("Свежее название");
		refreshed.CanSendMessages.ShouldBe(true);
		refreshed.CanSendMedia.ShouldBe(false);
	}

	[Fact]
	public async Task AddDestinationAsync_ShouldCreateActiveDestinationLinkedToDiscover()
	{
		var settings = await new RepostSettingsBuilder(context).CreateAsync();
		var channel = await CreateDiscoveredChannelAsync();
		var chatId = faker.Random.Long(1_000_000_000, 9_000_000_000);

		var destinationId = await sut.AddDestinationAsync(
			settings.Id,
			chatId,
			"Целевой канал",
			"targetchan",
			1000,
			ChatType.Channel,
			channel.Id,
			15,
			120,
			3,
			40,
			7,
			true,
			true,
			false,
			false,
			null,
			CancellationToken.None);

		var destination = await context.RepostDestinations.FirstOrDefaultAsync(x => x.Id == destinationId);

		destination.ShouldNotBeNull();
		destination.RepostSettingsId.ShouldBe(settings.Id);
		destination.ChatId.ShouldBe(chatId);
		destination.IsActive.ShouldBeTrue();
		destination.ChatStatus.ShouldBe(ChatStatus.Active);
		destination.ChatType.ShouldBe(ChatType.Channel);
		destination.DiscoveredChannelId.ShouldBe(channel.Id);
		destination.MemberCount.ShouldBe(1000);
		destination.DelayMinSeconds.ShouldBe(15);
		destination.DelayMaxSeconds.ShouldBe(120);
		destination.RepostEveryNth.ShouldBe(3);
		destination.SkipProbability.ShouldBe(40);
		destination.MaxRepostsPerDay.ShouldBe(7);
		destination.DropAuthor.ShouldBeTrue();
		destination.DropMediaCaptions.ShouldBeTrue();
	}

	[Fact]
	public async Task GetPendingItemsAsync_ShouldMarkChannelsWhereJobSessionIsBanned()
	{
		var session = await new TelegramSessionBuilder(context).CreateAsync();
		var settings = await new RepostSettingsBuilder(context).WithTelegramSessionId(session.Id).CreateAsync();
		var job = await CreateJobAsync(settings.Id);
		var banned = await CreateDiscoveredChannelAsync();
		var bannedForOther = await CreateDiscoveredChannelAsync();
		await CreateItemAsync(job.Id, banned.Id, 0, AddDestinationOutcome.Pending);
		await CreateItemAsync(job.Id, bannedForOther.Id, 1, AddDestinationOutcome.Pending);
		await new TelegramSessionChatBanBuilder(context)
			.WithTelegramSessionId(session.Id)
			.WithChatId(banned.TelegramId!.Value)
			.CreateAsync();
		await new TelegramSessionChatBanBuilder(context).WithChatId(bannedForOther.TelegramId!.Value).CreateAsync();

		var result = await sut.GetPendingItemsAsync(job.Id, CancellationToken.None);

		result.Single(x => x.DiscoveredChannelId == banned.Id).IsAccountBanned.ShouldBeTrue();
		result.Single(x => x.DiscoveredChannelId == bannedForOther.Id).IsAccountBanned.ShouldBeFalse();
	}

	[Fact]
	public async Task AddAccountBanAsync_ShouldRecordBanOfSessionInChat()
	{
		var session = await new TelegramSessionBuilder(context).CreateAsync();

		await sut.AddAccountBanAsync(session.Id, 4242, "CHANNEL_PRIVATE", CancellationToken.None);

		var ban = await context.TelegramSessionChatBans
			.AsNoTracking()
			.SingleAsync(x => x.TelegramSessionId == session.Id);
		ban.ChatId.ShouldBe(4242);
		ban.Error.ShouldBe("CHANNEL_PRIVATE");
	}

	private async Task<RepostImportJob> CreateJobAsync(Guid repostSettingsId, bool autoJoin = true)
	{
		var job = new RepostImportJob
		{
			Id = Guid.NewGuid(),
			RepostSettingsId = repostSettingsId,
			AutoJoin = autoJoin,
			Status = RepostImportStatus.Pending
		};

		await context.RepostImportJobs.AddAsync(job);
		await context.SaveChangesAsync();

		return job;
	}

	private async Task<RepostImportJobItem> CreateItemAsync(
		Guid jobId,
		Guid discoveredChannelId,
		int order,
		AddDestinationOutcome outcome
	)
	{
		var item = new RepostImportJobItem
		{
			Id = Guid.NewGuid(),
			RepostImportJobId = jobId,
			DiscoveredChannelId = discoveredChannelId,
			Title = faker.Company.CompanyName(),
			Order = order,
			Outcome = outcome
		};

		await context.RepostImportJobItems.AddAsync(item);
		await context.SaveChangesAsync();

		return item;
	}

	private async Task<DiscoveredChannel> CreateDiscoveredChannelAsync(
		bool? canSendMessages = null,
		bool isBanned = false
	)
	{
		var channel = new DiscoveredChannel
		{
			Id = Guid.NewGuid(),
			TelegramId = faker.Random.Long(1_000_000_000, 9_000_000_000),
			Username = "discovered" + faker.Random.Number(10000, 99999),
			Title = faker.Company.CompanyName(),
			InviteHash = faker.Random.AlphaNumeric(16),
			ParticipantsCount = faker.Random.Number(100, 10000),
			Status = DiscoveryStatus.Completed,
			CanSendMessages = canSendMessages,
			IsBanned = isBanned
		};

		await context.DiscoveredChannels.AddAsync(channel);
		await context.SaveChangesAsync();

		return channel;
	}
}
