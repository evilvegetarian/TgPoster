using Microsoft.EntityFrameworkCore;
using Shared.Enums;
using Shouldly;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Enum;
using TgPoster.Storage.Storages;
using TgPoster.Storage.Tests.Builders;
using TgPoster.Worker.Domain.UseCases.BotInbox;

namespace TgPoster.Storage.Tests.Tests;

public sealed class BotInboxStorageShould : IClassFixture<StorageTestFixture>
{
	private readonly PosterContext context;
	private readonly CancellationToken ct = CancellationToken.None;
	private readonly BotInboxStorage sut;

	public BotInboxStorageShould(StorageTestFixture fixture)
	{
		context = fixture.GetDbContext();
		sut = new BotInboxStorage(context, new GuidFactory());
	}

	[Fact]
	public async Task GetAndUpsertSettings_WhenCalledForBot()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var schedule = await new ScheduleBuilder(context).WithTelegramBot(bot).CreateAsync(ct);

		var initial = await sut.GetSettingsAsync(bot.Id, ct);
		initial.ShouldBe(BotInboxSettingsDto.Default);

		var updated = new BotInboxSettingsDto(
			schedule.Id,
			RemoveText: false,
			RemoveLinks: true,
			RemoveMentions: true,
			RemoveHashtags: false,
			RemoveMedia: false,
			StripFormatting: true);
		await sut.SaveSettingsAsync(bot.Id, updated, ct);

		var stored = await sut.GetSettingsAsync(bot.Id, ct);
		stored.ShouldBe(updated);

		var reset = BotInboxSettingsDto.Default with { ActiveScheduleId = null };
		await sut.SaveSettingsAsync(bot.Id, reset, ct);

		var afterReset = await sut.GetSettingsAsync(bot.Id, ct);
		afterReset.ShouldBe(reset);
		var rowCount = await context.TelegramBotInboxSettings.CountAsync(x => x.TelegramBotId == bot.Id, ct);
		rowCount.ShouldBe(1);
	}

	[Fact]
	public async Task GetActiveSchedulesAsync_ShouldReturnOnlyActiveSchedulesOfTargetBot()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var otherBot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var active = await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(true).CreateAsync(ct);
		await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(false).CreateAsync(ct);
		await new ScheduleBuilder(context).WithTelegramBot(otherBot).WithIsActive(true).CreateAsync(ct);

		var result = await sut.GetActiveSchedulesAsync(bot.Id, ct);

		result.Select(x => x.Id).ShouldBe([active.Id]);
	}

	[Fact]
	public async Task CreateMessageAsync_ShouldCreateVerifiedMessageWithMediaAndThumbnails()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync(ct);
		var timePosting = DateTimeOffset.UtcNow.AddHours(3);
		List<BotInboxMediaItem> media =
		[
			new("photo-1", "image/jpeg", false, null, null),
			new("video-1", "video/mp4", true, TimeSpan.FromSeconds(30), "thumb-1")
		];

		var messageId = await sut.CreateMessageAsync(schedule.Id, "<b>Пост</b>", timePosting, media, ct);

		var message = await context.Messages
			.AsNoTracking()
			.Include(x => x.MessageFiles)
			.SingleAsync(x => x.Id == messageId, ct);

		message.ScheduleId.ShouldBe(schedule.Id);
		message.TextMessage.ShouldBe("<b>Пост</b>");
		message.IsVerified.ShouldBeTrue();
		message.Status.ShouldBe(MessageStatus.Register);
		message.CrossPostEnabled.ShouldBeTrue();
		message.TimePosting.ShouldBe(timePosting, TimeSpan.FromMilliseconds(1));

		var mainFiles = message.MessageFiles.Where(f => f.ParentFileId is null).OrderBy(f => f.Order).ToList();
		mainFiles.Count.ShouldBe(2);
		mainFiles[0].TgFileId.ShouldBe("photo-1");
		mainFiles[0].FileType.ShouldBe(FileTypes.Photo);
		mainFiles[1].TgFileId.ShouldBe("video-1");
		mainFiles[1].FileType.ShouldBe(FileTypes.Video);
		mainFiles[1].Duration.ShouldBe(TimeSpan.FromSeconds(30));

		var thumb = message.MessageFiles.Single(f => f.ParentFileId == mainFiles[1].Id);
		thumb.TgFileId.ShouldBe("thumb-1");
		thumb.FileType.ShouldBe(FileTypes.Thumbnail);
	}

	[Fact]
	public async Task GetOccupiedTimesAsync_ShouldIncludeRegisterInHandleSendingAfterFrom()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync(ct);
		var from = DateTimeOffset.UtcNow;
		var reg = await new MessageBuilder(context)
			.WithSchedule(schedule).WithStatus(MessageStatus.Register).WithTimeMessage(from.AddHours(1)).CreateAsync();
		var inHandle = await new MessageBuilder(context)
			.WithSchedule(schedule).WithStatus(MessageStatus.InHandle).WithTimeMessage(from.AddHours(2)).CreateAsync();
		var sending = await new MessageBuilder(context)
			.WithSchedule(schedule).WithStatus(MessageStatus.Sending).WithTimeMessage(from.AddHours(3)).CreateAsync();
		await new MessageBuilder(context)
			.WithSchedule(schedule).WithStatus(MessageStatus.Send).WithTimeMessage(from.AddHours(4)).CreateAsync();
		await new MessageBuilder(context)
			.WithSchedule(schedule).WithStatus(MessageStatus.Cancel).WithTimeMessage(from.AddHours(5)).CreateAsync();

		var result = await sut.GetOccupiedTimesAsync(schedule.Id, from, ct);

		result.Count.ShouldBe(3);
		result.ShouldContain(x => Math.Abs((x - reg.TimePosting).TotalMilliseconds) < 1);
		result.ShouldContain(x => Math.Abs((x - inHandle.TimePosting).TotalMilliseconds) < 1);
		result.ShouldContain(x => Math.Abs((x - sending.TimePosting).TotalMilliseconds) < 1);
	}

	[Fact]
	public async Task DeletePendingMessageAsync_ShouldDeleteOnlyRegisterMessageOwnedByBot()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var otherBot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var schedule = await new ScheduleBuilder(context).WithTelegramBot(bot).CreateAsync(ct);
		var otherSchedule = await new ScheduleBuilder(context).WithTelegramBot(otherBot).CreateAsync(ct);

		var ownRegister = await new MessageBuilder(context)
			.WithSchedule(schedule).WithStatus(MessageStatus.Register).CreateAsync();
		var ownSent = await new MessageBuilder(context)
			.WithSchedule(schedule).WithStatus(MessageStatus.Send).CreateAsync();
		var foreignRegister = await new MessageBuilder(context)
			.WithSchedule(otherSchedule).WithStatus(MessageStatus.Register).CreateAsync();

		(await sut.DeletePendingMessageAsync(bot.Id, ownRegister.Id, ct)).ShouldBeTrue();
		(await sut.DeletePendingMessageAsync(bot.Id, ownSent.Id, ct)).ShouldBeFalse();
		(await sut.DeletePendingMessageAsync(bot.Id, foreignRegister.Id, ct)).ShouldBeFalse();

		(await context.Messages.AnyAsync(x => x.Id == ownRegister.Id, ct)).ShouldBeFalse();
		(await context.Messages.AnyAsync(x => x.Id == ownSent.Id, ct)).ShouldBeTrue();
		(await context.Messages.AnyAsync(x => x.Id == foreignRegister.Id, ct)).ShouldBeTrue();
	}

	[Fact]
	public async Task ReplaceScheduleDaysAsync_ShouldCreateSoftDeleteAndRestoreDays()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync(ct);

		await sut.ReplaceScheduleDaysAsync(schedule.Id, new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Monday] = [new TimeOnly(10, 0), new TimeOnly(18, 0)],
			[DayOfWeek.Tuesday] = [new TimeOnly(12, 0)]
		}, ct);

		var afterFirst = await sut.GetScheduleTimeAsync(schedule.Id, ct);
		afterFirst.Keys.ShouldBe([DayOfWeek.Monday, DayOfWeek.Tuesday], ignoreOrder: true);

		await sut.ReplaceScheduleDaysAsync(schedule.Id, new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Monday] = [new TimeOnly(9, 0)]
		}, ct);

		var afterDelete = await sut.GetScheduleTimeAsync(schedule.Id, ct);
		afterDelete.Keys.ShouldBe([DayOfWeek.Monday]);

		await sut.ReplaceScheduleDaysAsync(schedule.Id, new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Monday] = [new TimeOnly(9, 0)],
			[DayOfWeek.Tuesday] = [new TimeOnly(14, 0)]
		}, ct);

		var afterRestore = await sut.GetScheduleTimeAsync(schedule.Id, ct);
		afterRestore[DayOfWeek.Tuesday].ShouldBe([new TimeOnly(14, 0)]);
	}

	[Fact]
	public async Task UpdateScheduleSignatureAndPrepareImmediateSend()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var activeSchedule = await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(true).CreateAsync(ct);
		var pausedSchedule = await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(false).CreateAsync(ct);

		await sut.UpdateScheduleSignatureAsync(bot.Id, activeSchedule.Id, "<b>Подпись</b>", true, ct);
		var details = await sut.GetScheduleDetailsAsync(bot.Id, activeSchedule.Id, ct);
		details.ShouldNotBeNull();
		details.SignatureFooter.ShouldBe("<b>Подпись</b>");
		details.SignatureEnabled.ShouldBeTrue();

		var activeMsg = await new MessageBuilder(context)
			.WithSchedule(activeSchedule).WithStatus(MessageStatus.Register).WithIsVerified(true).CreateAsync();
		var pausedMsg = await new MessageBuilder(context)
			.WithSchedule(pausedSchedule).WithStatus(MessageStatus.Register).WithIsVerified(true).CreateAsync();
		var sendAt = DateTimeOffset.UtcNow.AddSeconds(-5);

		(await sut.PrepareMessageForImmediateSendAsync(bot.Id, activeMsg.Id, sendAt, ct)).ShouldBeTrue();
		(await sut.PrepareMessageForImmediateSendAsync(bot.Id, pausedMsg.Id, sendAt, ct)).ShouldBeFalse();

		var reloaded = await context.Messages.AsNoTracking().SingleAsync(x => x.Id == activeMsg.Id, ct);
		reloaded.Status.ShouldBe(MessageStatus.InHandle);
		reloaded.TimePosting.ShouldBe(sendAt, TimeSpan.FromMilliseconds(1));
	}

	[Fact]
	public async Task UpdateScheduleTimeJitterAsync_ShouldPersistAndReadInDetailsAndActiveSchedule()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var schedule = await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(true).CreateAsync(ct);

		await sut.UpdateScheduleTimeJitterAsync(bot.Id, schedule.Id, 20, ct);

		var details = await sut.GetScheduleDetailsAsync(bot.Id, schedule.Id, ct);
		details.ShouldNotBeNull();
		details.TimeJitterMinutes.ShouldBe(20);

		var active = await sut.GetActiveScheduleAsync(bot.Id, schedule.Id, ct);
		active.ShouldNotBeNull();
		active.TimeJitterMinutes.ShouldBe(20);
	}

	[Fact]
	public async Task UpdateScheduleTimeZoneAsync_ShouldPersistAndReadInDetailsAndActiveSchedule()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var schedule = await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(true).CreateAsync(ct);

		await sut.UpdateScheduleTimeZoneAsync(bot.Id, schedule.Id, "Europe/Berlin", ct);

		var details = await sut.GetScheduleDetailsAsync(bot.Id, schedule.Id, ct);
		details.ShouldNotBeNull();
		details.TimeZoneId.ShouldBe("Europe/Berlin");

		var active = await sut.GetActiveScheduleAsync(bot.Id, schedule.Id, ct);
		active.ShouldNotBeNull();
		active.TimeZoneId.ShouldBe("Europe/Berlin");
	}

	[Fact]
	public async Task GetBotAndScheduleQueueStatsAsync_ShouldCountPlannedErrorsAndAwaitingApproval()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var otherBot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var scheduleA = await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(true).CreateAsync(ct);
		var scheduleB = await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(false).CreateAsync(ct);
		var foreignSchedule = await new ScheduleBuilder(context).WithTelegramBot(otherBot).CreateAsync(ct);

		var now = DateTimeOffset.UtcNow;
		var nextAt = now.AddHours(2);
		var lastAt = now.AddDays(2);

		await new MessageBuilder(context).WithSchedule(scheduleA).WithStatus(MessageStatus.Register)
			.WithIsVerified(true).WithTimeMessage(nextAt).CreateAsync();
		await new MessageBuilder(context).WithSchedule(scheduleA).WithStatus(MessageStatus.InHandle)
			.WithIsVerified(true).WithTimeMessage(lastAt).CreateAsync();
		await new MessageBuilder(context).WithSchedule(scheduleA).WithStatus(MessageStatus.Register)
			.WithIsVerified(false).WithTimeMessage(now.AddHours(4)).CreateAsync();
		await new MessageBuilder(context).WithSchedule(scheduleA).WithStatus(MessageStatus.Error)
			.WithTimeMessage(now.AddHours(-1)).CreateAsync();
		// Прошлые, отправленные и отменённые посты в запланированные не попадают
		await new MessageBuilder(context).WithSchedule(scheduleA).WithStatus(MessageStatus.Register)
			.WithIsVerified(true).WithTimeMessage(now.AddMinutes(-10)).CreateAsync();
		await new MessageBuilder(context).WithSchedule(scheduleA).WithStatus(MessageStatus.Send)
			.WithIsVerified(true).WithTimeMessage(now.AddHours(6)).CreateAsync();
		await new MessageBuilder(context).WithSchedule(foreignSchedule).WithStatus(MessageStatus.Register)
			.WithIsVerified(true).WithTimeMessage(now.AddHours(3)).CreateAsync();

		var botStats = await sut.GetBotQueueStatsAsync(bot.Id, now, ct);

		botStats.Keys.ShouldBe([scheduleA.Id, scheduleB.Id], ignoreOrder: true);
		var statsA = botStats[scheduleA.Id];
		statsA.PlannedCount.ShouldBe(2);
		statsA.NextPlannedAtUtc!.Value.ShouldBe(nextAt, TimeSpan.FromMilliseconds(1));
		statsA.LastPlannedAtUtc!.Value.ShouldBe(lastAt, TimeSpan.FromMilliseconds(1));
		statsA.ErrorCount.ShouldBe(1);
		statsA.AwaitingApprovalCount.ShouldBe(1);

		botStats[scheduleB.Id].ShouldBe(BotScheduleQueueStats.Empty(scheduleB.Id));

		var singleStats = await sut.GetScheduleQueueStatsAsync(bot.Id, scheduleA.Id, now, ct);
		singleStats.PlannedCount.ShouldBe(2);
		singleStats.ErrorCount.ShouldBe(1);
		singleStats.AwaitingApprovalCount.ShouldBe(1);
	}

	[Fact]
	public async Task SetScheduleActiveAsync_ShouldToggleOwnScheduleAndReturnNullForForeign()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var otherBot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var schedule = await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(true).CreateAsync(ct);
		var foreignSchedule = await new ScheduleBuilder(context).WithTelegramBot(otherBot).WithIsActive(true).CreateAsync(ct);

		var paused = await sut.SetScheduleActiveAsync(bot.Id, schedule.Id, false, ct);
		paused.ShouldBe(false);
		(await sut.GetScheduleDetailsAsync(bot.Id, schedule.Id, ct))!.IsActive.ShouldBeFalse();

		var resumed = await sut.SetScheduleActiveAsync(bot.Id, schedule.Id, true, ct);
		resumed.ShouldBe(true);
		(await sut.GetScheduleDetailsAsync(bot.Id, schedule.Id, ct))!.IsActive.ShouldBeTrue();

		var foreignResult = await sut.SetScheduleActiveAsync(bot.Id, foreignSchedule.Id, false, ct);
		foreignResult.ShouldBeNull();
	}

	[Fact]
	public async Task UpdateScheduleReactionsAsync_ShouldPersistForOwnScheduleOnly()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var otherBot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var schedule = await new ScheduleBuilder(context).WithTelegramBot(bot).CreateAsync(ct);
		var foreignSchedule = await new ScheduleBuilder(context).WithTelegramBot(otherBot).CreateAsync(ct);

		await sut.UpdateScheduleReactionsAsync(bot.Id, schedule.Id, ScheduleReactionMode.Selected, ["👍", "🔥"], ct);
		await sut.UpdateScheduleReactionsAsync(bot.Id, foreignSchedule.Id, ScheduleReactionMode.Random, [], ct);

		var ownDetails = await sut.GetScheduleDetailsAsync(bot.Id, schedule.Id, ct);
		ownDetails.ShouldNotBeNull();
		ownDetails.ReactionMode.ShouldBe(ScheduleReactionMode.Selected);
		ownDetails.ReactionEmojis.ShouldBe(["👍", "🔥"]);

		var foreignDetails = await sut.GetScheduleDetailsAsync(otherBot.Id, foreignSchedule.Id, ct);
		foreignDetails.ShouldNotBeNull();
		foreignDetails.ReactionMode.ShouldBe(ScheduleReactionMode.Off);
		foreignDetails.ReactionEmojis.ShouldBeEmpty();
	}
}
