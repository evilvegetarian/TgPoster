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
	public async Task GetAndUpsertSettings_IsolatedPerChatIdForSameBot()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var scheduleA = await new ScheduleBuilder(context).WithTelegramBot(bot).CreateAsync(ct);
		var scheduleB = await new ScheduleBuilder(context).WithTelegramBot(bot).CreateAsync(ct);
		var memberChatId = bot.ChatId + 99;

		var initial = await sut.GetSettingsAsync(bot.Id, bot.ChatId, ct);
		initial.ShouldBe(BotInboxSettingsDto.Default);

		var ownerSettings = new BotInboxSettingsDto(
			scheduleA.Id,
			RemoveText: false,
			RemoveLinks: true,
			RemoveMentions: true,
			RemoveHashtags: false,
			RemoveMedia: false,
			StripFormatting: true);
		await sut.SaveSettingsAsync(bot.Id, bot.ChatId, ownerSettings, ct);

		var memberSettings = new BotInboxSettingsDto(
			scheduleB.Id,
			RemoveText: true,
			RemoveLinks: false,
			RemoveMentions: false,
			RemoveHashtags: true,
			RemoveMedia: false,
			StripFormatting: false);
		await sut.SaveSettingsAsync(bot.Id, memberChatId, memberSettings, ct);

		(await sut.GetSettingsAsync(bot.Id, bot.ChatId, ct)).ShouldBe(ownerSettings);
		(await sut.GetSettingsAsync(bot.Id, memberChatId, ct)).ShouldBe(memberSettings);

		var reset = BotInboxSettingsDto.Default with { ActiveScheduleId = null };
		await sut.SaveSettingsAsync(bot.Id, bot.ChatId, reset, ct);

		(await sut.GetSettingsAsync(bot.Id, bot.ChatId, ct)).ShouldBe(reset);
		(await sut.GetSettingsAsync(bot.Id, memberChatId, ct)).ShouldBe(memberSettings);
		var rowCount = await context.TelegramBotInboxSettings.CountAsync(x => x.TelegramBotId == bot.Id, ct);
		rowCount.ShouldBe(2);
	}

	[Fact]
	public async Task RedeemInviteAndResolveActorLifecycle_InStorage()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var schedule = await new ScheduleBuilder(context).WithTelegramBot(bot).CreateAsync(ct);
		var now = DateTimeOffset.UtcNow;

		var created = await sut.CreateBotMemberAsync(bot.Id, "Аня", null, "tok_valid_123", now.AddDays(7), ct);
		created.IsSuccess.ShouldBeTrue();
		var memberId = created.MemberId!.Value;
		var msId = await sut.GrantBotMemberScheduleAsync(bot.Id, memberId, schedule.Id,
			Shared.Telegram.BotSchedulePermissions.Contributor, ct);
		msId.ShouldNotBeNull();

		var memberChatId = bot.ChatId + 500;
		var redeemed = await sut.RedeemInviteAsync(bot.Id, "tok_valid_123", memberChatId, "anya_tg", "Аня", now, ct);
		redeemed.Status.ShouldBe(BotInviteRedeemStatus.Success);
		redeemed.Actor.ShouldNotBeNull();
		redeemed.Actor.HasSchedulePermission(schedule.Id, p => p.CanAddPosts && p.RequireModeration).ShouldBeTrue();

		// Повторное использование того же токена должно отклоняться
		var reused = await sut.RedeemInviteAsync(bot.Id, "tok_valid_123", memberChatId + 1, "other", "Other", now, ct);
		reused.Status.ShouldBe(BotInviteRedeemStatus.NotFound);

		// Активный участник резолвится и обновляет профиль
		var resolved = await sut.ResolveChatActorAsync(bot.Id, memberChatId, "anya_new", "Анна", ct);
		resolved.Status.ShouldBe(BotChatAuthStatus.ActiveMember);
		(await sut.IsAuthorizedChatAsync(bot.Id, memberChatId, ct)).ShouldBeTrue();

		// Приостановка переводит в SuspendedMember
		await sut.SetBotMemberActiveAsync(bot.Id, memberId, false, ct);
		var suspended = await sut.ResolveChatActorAsync(bot.Id, memberChatId, null, null, ct);
		suspended.Status.ShouldBe(BotChatAuthStatus.SuspendedMember);
		(await sut.IsAuthorizedChatAsync(bot.Id, memberChatId, ct)).ShouldBeFalse();

		// Просроченный инвайт отклоняется
		await sut.CreateBotMemberAsync(bot.Id, "Просрочка", null, "tok_expired", now.AddMinutes(-1), ct);
		var expired = await sut.RedeemInviteAsync(bot.Id, "tok_expired", memberChatId + 2, null, null, now, ct);
		expired.Status.ShouldBe(BotInviteRedeemStatus.Expired);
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
	public async Task InvalidateTranslationOnlyWhenTextChanges_WhenEditingViaBot()
	{
		var schedule = await new ScheduleBuilder(context).CreateAsync(ct);
		schedule.TranslationLanguage = "ru";
		schedule.TranslationSeparator = "◇";
		await context.SaveChangesAsync(ct);
		var id = await sut.CreateMessageAsync(schedule.Id, "Hello", DateTimeOffset.UtcNow.AddDays(1), [], ct);
		var message = await context.Messages.SingleAsync(m => m.Id == id, ct);
		message.TranslatedText = "Привет";
		message.TranslationStatus = MessageTranslationStatus.Ready;
		await context.SaveChangesAsync(ct);

		await sut.UpdatePostTextAsync(schedule.TelegramBotId, id, "Hello", ct);
		message.TranslatedText.ShouldBe("Привет");
		await sut.UpdatePostTextAsync(schedule.TelegramBotId, id, "Good morning", ct);

		(await sut.NeedsTranslationAsync(schedule.TelegramBotId, id, ct)).ShouldBeTrue();
		(await sut.NeedsTranslationAsync(Guid.NewGuid(), id, ct)).ShouldBeFalse();
		message.TranslatedText.ShouldBeNull();
		message.TranslationSeparator.ShouldBe("◇");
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

	[Fact]
	public async Task GetSchedulePostsPageAsync_ShouldFilterByCategoryOwnerAndPaginate()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var otherBot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var schedule = await new ScheduleBuilder(context).WithTelegramBot(bot).CreateAsync(ct);
		var foreignSchedule = await new ScheduleBuilder(context).WithTelegramBot(otherBot).CreateAsync(ct);

		var now = DateTimeOffset.UtcNow;
		var p1 = await new MessageBuilder(context).WithSchedule(schedule).WithStatus(MessageStatus.Register)
			.WithIsVerified(true).WithTextMessage("Первый").WithTimeMessage(now.AddHours(1)).CreateAsync();
		var p2 = await new MessageBuilder(context).WithSchedule(schedule).WithStatus(MessageStatus.InHandle)
			.WithIsVerified(true).WithTextMessage("Второй").WithTimeMessage(now.AddHours(2)).CreateAsync();
		var p3 = await new MessageBuilder(context).WithSchedule(schedule).WithStatus(MessageStatus.Register)
			.WithIsVerified(true).WithTextMessage("Третий").WithTimeMessage(now.AddHours(3)).CreateAsync();
		var mod = await new MessageBuilder(context).WithSchedule(schedule).WithStatus(MessageStatus.Register)
			.WithIsVerified(false).WithTextMessage("Модерация").WithTimeMessage(now.AddHours(4)).CreateAsync();
		var err = await new MessageBuilder(context).WithSchedule(schedule).WithStatus(MessageStatus.Error)
			.WithTextMessage("Ошибка").WithTimeMessage(now.AddHours(-1)).CreateAsync();
		await new MessageBuilder(context).WithSchedule(foreignSchedule).WithStatus(MessageStatus.Register)
			.WithIsVerified(true).WithTimeMessage(now.AddHours(1)).CreateAsync();

		var page0 = await sut.GetSchedulePostsPageAsync(bot.Id, schedule.Id, BotPostListCategory.Planned, now, 0, 2, ct);
		page0.TotalCount.ShouldBe(3);
		page0.Page.ShouldBe(0);
		page0.Items.Select(x => x.Id).ShouldBe([p1.Id, p2.Id]);
		page0.Items[1].IsInHandle.ShouldBeTrue();

		var page1 = await sut.GetSchedulePostsPageAsync(bot.Id, schedule.Id, BotPostListCategory.Planned, now, 5, 2, ct);
		page1.Page.ShouldBe(1);
		page1.Items.Select(x => x.Id).ShouldBe([p3.Id]);

		var modPage = await sut.GetSchedulePostsPageAsync(bot.Id, schedule.Id, BotPostListCategory.Moderation, now, 0, 10, ct);
		modPage.Items.Select(x => x.Id).ShouldBe([mod.Id]);

		var errPage = await sut.GetSchedulePostsPageAsync(bot.Id, schedule.Id, BotPostListCategory.Error, now, 0, 10, ct);
		errPage.Items.Select(x => x.Id).ShouldBe([err.Id]);

		var foreignPage = await sut.GetSchedulePostsPageAsync(otherBot.Id, schedule.Id, BotPostListCategory.Planned, now, 0, 10, ct);
		foreignPage.TotalCount.ShouldBe(0);
	}

	[Fact]
	public async Task EditAndManagePostLifecycle_InStorage()
	{
		var bot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var otherBot = await new TelegramBotBuilder(context).CreateAsync(ct);
		var schedule = await new ScheduleBuilder(context).WithTelegramBot(bot).WithIsActive(true).CreateAsync(ct);
		var time = DateTimeOffset.UtcNow.AddHours(2);

		var msgId = await sut.CreateMessageAsync(
			schedule.Id,
			"Старт",
			time,
			[new BotInboxMediaItem("photo-1", "image/jpeg", false, null, null)],
			ct);

		// Чужой бот не видит и не редактирует пост
		(await sut.GetPostDetailsAsync(otherBot.Id, msgId, ct)).ShouldBeNull();
		(await sut.UpdatePostTextAsync(otherBot.Id, msgId, "Хак", ct)).ShouldBeFalse();

		var details = await sut.GetPostDetailsAsync(bot.Id, msgId, ct);
		details.ShouldNotBeNull();
		details.State.ShouldBe(BotPostState.Planned);
		details.Media.Count.ShouldBe(1);

		// Очистка текста при наличии медиа разрешена
		(await sut.UpdatePostTextAsync(bot.Id, msgId, null, ct)).ShouldBeTrue();
		// После очистки текста удалить последнее медиа нельзя
		(await sut.ReplacePostMediaAsync(bot.Id, msgId, [], ct)).ShouldBeFalse();

		// Вернуть текст и заменить медиа на видео с превью
		var longText = new string('а', 1100);
		(await sut.UpdatePostTextAsync(bot.Id, msgId, longText, ct)).ShouldBeTrue();
		(await sut.ReplacePostMediaAsync(
			bot.Id,
			msgId,
			[new BotInboxMediaItem("video-1", "video/mp4", true, TimeSpan.FromSeconds(20), "thumb-1")],
			ct)).ShouldBeTrue();

		var reloaded = await context.Messages.AsNoTracking().Include(x => x.MessageFiles)
			.SingleAsync(x => x.Id == msgId, ct);
		reloaded.IsTextMessage.ShouldBeTrue();
		reloaded.MessageFiles.Count(f => f.ParentFileId == null).ShouldBe(1);
		reloaded.MessageFiles.Single(f => f.ParentFileId == null).TgFileId.ShouldBe("video-1");
		reloaded.MessageFiles.Count(f => f.ParentFileId != null).ShouldBe(1);

		// Перевод в InHandle и смена времени возвращает в Register
		var newTime = time.AddHours(3);
		await sut.PrepareMessageForImmediateSendAsync(bot.Id, msgId, DateTimeOffset.UtcNow.AddSeconds(-1), ct);
		(await sut.UpdatePostTimeAsync(bot.Id, msgId, newTime, ct)).ShouldBeTrue();
		var afterTime = await context.Messages.AsNoTracking().SingleAsync(x => x.Id == msgId, ct);
		afterTime.Status.ShouldBe(MessageStatus.Register);
		afterTime.TimePosting.ShouldBe(newTime, TimeSpan.FromMilliseconds(1));

		// Одобрение поста на модерации
		var modMsg = await new MessageBuilder(context).WithSchedule(schedule).WithStatus(MessageStatus.Register)
			.WithIsVerified(false).WithTimeMessage(time).CreateAsync();
		var approvedTime = time.AddDays(1);
		(await sut.ApprovePostAsync(bot.Id, modMsg.Id, approvedTime, ct)).ShouldBeTrue();
		var afterApprove = await context.Messages.AsNoTracking().SingleAsync(x => x.Id == modMsg.Id, ct);
		afterApprove.IsVerified.ShouldBeTrue();
		afterApprove.TimePosting.ShouldBe(approvedTime, TimeSpan.FromMilliseconds(1));

		// Повтор упавшего поста и удаление
		var errMsg = await new MessageBuilder(context).WithSchedule(schedule).WithStatus(MessageStatus.Error)
			.WithTimeMessage(time.AddHours(-2)).CreateAsync();
		(await sut.RetryPostAsync(bot.Id, errMsg.Id, newTime, immediate: false, ct)).ShouldBeTrue();
		var afterRetry = await context.Messages.AsNoTracking().SingleAsync(x => x.Id == errMsg.Id, ct);
		afterRetry.Status.ShouldBe(MessageStatus.Register);
		afterRetry.SendError.ShouldBeNull();

		(await sut.DeleteEditableMessageAsync(bot.Id, errMsg.Id, ct)).ShouldBeTrue();
		(await context.Messages.AnyAsync(x => x.Id == errMsg.Id, ct)).ShouldBeFalse();
	}
}
