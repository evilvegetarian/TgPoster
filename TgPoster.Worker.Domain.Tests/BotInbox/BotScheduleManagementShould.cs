using Amazon.S3;
using Hangfire;
using Microsoft.Extensions.Logging.Abstractions;
using MassTransit;
using Moq;
using Shared.Services;
using ScheduleReactionMode = Shared.Enums.ScheduleReactionMode;
using Shared.Utilities;
using Shouldly;
using Telegram.Bot;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.ConfigModels;
using TgPoster.Worker.Domain.UseCases.BotInbox;
using TgPoster.Worker.Domain.UseCases.BotInbox.Modules;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.Tests.BotInbox;

public sealed class BotScheduleManagementShould
{
	private const long OwnerChatId = 888001;
	private static readonly DateTimeOffset FixedNow = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

	private readonly Guid botId = Guid.NewGuid();
	private readonly Guid scheduleId = Guid.NewGuid();
	private readonly BotPollingTarget bot;
	private readonly Mock<IBotInboxStorage> storage = new();
	private readonly Mock<ITelegramBotClient> botClient = new();
	private readonly BotConversationStateStore stateStore;
	private readonly BotInboxUpdateHandler sut;

	private readonly List<SendMessageRequest> sentMessages = [];
	private readonly List<EditMessageTextRequest> editedMessages = [];
	private readonly List<EditMessageReplyMarkupRequest> clearedMarkups = [];
	private readonly List<AnswerCallbackQueryRequest> answeredCallbacks = [];

	private BotInboxSettingsDto currentSettings;
	private List<BotScheduleDetails> allSchedules;
	private Dictionary<Guid, BotScheduleQueueStats> queueStats = [];
	private Dictionary<DayOfWeek, List<TimeOnly>> utcDays = [];
	private List<Guid> plannedIds = [];
	private List<BotScheduleShuffleSlot> shuffleSlots = [];

	public BotScheduleManagementShould()
	{
		bot = new BotPollingTarget(botId, "encrypted", OwnerChatId, "manage_bot");
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleId };
		allSchedules =
		[
			new(scheduleId, "Основной", "@main_ch", true, null, false, 0, "Europe/Moscow")
		];
		queueStats = new Dictionary<Guid, BotScheduleQueueStats>
		{
			[scheduleId] = new(scheduleId, 5, FixedNow.AddHours(3), FixedNow.AddDays(3), 1, 2)
		};

		var fakeTime = new FakeTimeProvider(FixedNow);
		var timePostingService = new TimePostingService();
		var pendingStore = new PendingBotPostStore(fakeTime);
		stateStore = new BotConversationStateStore(fakeTime);
		var feedStore = new BotFeedMessageStore(fakeTime);

		storage.Setup(s => s.GetAllBotSchedulesAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => [.. allSchedules]);
		storage.Setup(s => s.GetActiveSchedulesAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => allSchedules
				.Where(x => x.IsActive)
				.Select(x => new BotInboxScheduleItem(x.Id, x.Name, x.ChannelName, x.TimeJitterMinutes, x.TimeZoneId))
				.ToList());
		storage.Setup(s => s.GetScheduleDetailsAsync(botId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, CancellationToken _) => allSchedules.FirstOrDefault(x => x.Id == id));
		storage.Setup(s => s.GetBotQueueStatsAsync(botId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => queueStats);
		storage.Setup(s => s.GetScheduleQueueStatsAsync(botId, It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, DateTimeOffset _, CancellationToken _) =>
				queueStats.GetValueOrDefault(id, BotScheduleQueueStats.Empty(id)));
		storage.Setup(s => s.GetSettingsAsync(botId, It.IsAny<long>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => currentSettings);
		storage.Setup(s => s.SaveSettingsAsync(botId, It.IsAny<long>(), It.IsAny<BotInboxSettingsDto>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, long _, BotInboxSettingsDto dto, CancellationToken _) =>
			{
				currentSettings = dto;
				return dto;
			});
		storage.Setup(s => s.SetScheduleActiveAsync(botId, It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, bool isActive, CancellationToken _) =>
			{
				var idx = allSchedules.FindIndex(x => x.Id == id);
				if (idx < 0)
				{
					return null;
				}

				allSchedules[idx] = allSchedules[idx] with { IsActive = isActive };
				return isActive;
			});
		storage.Setup(s => s.GetScheduleTimeAsync(scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => utcDays);
		storage.Setup(s => s.ReplaceScheduleDaysAsync(
				scheduleId,
				It.IsAny<IReadOnlyDictionary<DayOfWeek, List<TimeOnly>>>(),
				It.IsAny<CancellationToken>()))
			.Callback<Guid, IReadOnlyDictionary<DayOfWeek, List<TimeOnly>>, CancellationToken>((_, d, _) =>
				utcDays = d.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()))
			.Returns(Task.CompletedTask);
		storage.Setup(s => s.UpdateScheduleSignatureAsync(
				botId, scheduleId, It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, Guid, string?, bool, CancellationToken>((_, _, footer, enabled, _) =>
				allSchedules[0] = allSchedules[0] with { SignatureFooter = footer, SignatureEnabled = enabled })
			.Returns(Task.CompletedTask);
		storage.Setup(s => s.UpdateScheduleTimeJitterAsync(
				botId, scheduleId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, Guid, int, CancellationToken>((_, _, minutes, _) =>
				allSchedules[0] = allSchedules[0] with { TimeJitterMinutes = minutes })
			.Returns(Task.CompletedTask);
		storage.Setup(s => s.UpdateScheduleTimeZoneAsync(
				botId, scheduleId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, Guid, string, CancellationToken>((_, _, tz, _) =>
				allSchedules[0] = allSchedules[0] with { TimeZoneId = tz })
			.Returns(Task.CompletedTask);
		storage.Setup(s => s.UpdateScheduleReactionsAsync(
				botId, scheduleId, It.IsAny<ScheduleReactionMode>(), It.IsAny<string[]>(),
				It.IsAny<CancellationToken>()))
			.Callback<Guid, Guid, ScheduleReactionMode, string[], CancellationToken>((_, _, mode, emojis, _) =>
				allSchedules[0] = allSchedules[0] with { ReactionMode = mode, ReactionEmojis = emojis })
			.Returns(Task.CompletedTask);
		storage.Setup(s => s.GetPlannedMessageIdsAsync(scheduleId, It.IsAny<DateTimeOffset>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => plannedIds);
		storage.Setup(s => s.GetPlannedShuffleSlotsAsync(scheduleId, It.IsAny<DateTimeOffset>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => shuffleSlots);
		storage.Setup(s => s.ExecuteInScheduleLockAsync(
				It.IsAny<Guid>(),
				It.IsAny<Func<CancellationToken, Task<It.IsAnyType>>>(),
				It.IsAny<CancellationToken>()))
			.Returns(new InvocationFunc(invocation =>
			{
				var func = invocation.Arguments[1];
				var ct = (CancellationToken)invocation.Arguments[2];
				return ((dynamic)func)(ct);
			}));

		botClient.Setup(c => c.SendRequest(It.IsAny<SendMessageRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => sentMessages.Add((SendMessageRequest)req))
			.ReturnsAsync((IRequest<Message> req, CancellationToken _) => new Message
			{
				Id = 100 + sentMessages.Count,
				Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
				Text = ((SendMessageRequest)req).Text
			});
		botClient.Setup(c => c.SendRequest(It.IsAny<EditMessageTextRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => editedMessages.Add((EditMessageTextRequest)req))
			.ReturnsAsync(new Message { Id = 100 });
		botClient.Setup(c => c.SendRequest(It.IsAny<EditMessageReplyMarkupRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => clearedMarkups.Add((EditMessageReplyMarkupRequest)req))
			.ReturnsAsync(new Message { Id = 100 });
		botClient.Setup(c => c.SendRequest(It.IsAny<AnswerCallbackQueryRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<bool>, CancellationToken>((req, _) =>
				answeredCallbacks.Add((AnswerCallbackQueryRequest)req))
			.ReturnsAsync(true);

		var ui = new BotUiClient(NullLogger<BotUiClient>.Instance);
		var homeModule = new HomeBotModule(storage.Object, ui, fakeTime);
		var repostPoolModule = new RepostPoolBotModule(
			storage.Object,
			stateStore,
			ui,
			new Mock<IAmazonS3>().Object,
			new S3Options { AccessKey = "test", SecretKey = "test", ServiceUrl = "http://127.0.0.1:9000", BucketName = "test" },
			NullLogger<RepostPoolBotModule>.Instance);
		var inboxModule = new InboxBotModule(
			storage.Object, timePostingService, pendingStore, ui, fakeTime, new Mock<IPublishEndpoint>().Object,
			repostPoolModule,
			NullLogger<InboxBotModule>.Instance);
		var postActionsModule = new PostActionsBotModule(
			storage.Object, pendingStore, inboxModule, new Mock<IBackgroundJobClient>().Object, ui, fakeTime);
		var channelModule = new ChannelBotModule(storage.Object, ui, fakeTime);
		var gridModule = new ScheduleGridBotModule(storage.Object, stateStore, ui, fakeTime);
		var queueModule = new ScheduleQueueBotModule(storage.Object, timePostingService, ui, fakeTime);
		var signatureModule = new ScheduleSignatureBotModule(storage.Object, stateStore, ui);
		var reactionsModule = new ScheduleReactionsBotModule(storage.Object, ui);
		var membersModule = new BotMembersModule(storage.Object, stateStore, feedStore, pendingStore, ui, fakeTime);

		sut = new BotInboxUpdateHandler(
			storage.Object,
			stateStore,
			feedStore,
			pendingStore,
			ui,
			homeModule,
			channelModule,
			repostPoolModule,
			inboxModule,
			membersModule,
			fakeTime,
			[homeModule, inboxModule, postActionsModule, channelModule, gridModule, queueModule, signatureModule, reactionsModule, repostPoolModule, membersModule],
			[
				new DayTimesInputHandler(gridModule),
				new JitterInputHandler(gridModule),
				new TimeZoneInputHandler(gridModule),
				signatureModule,
				repostPoolModule,
				new MemberInviteNameInputHandler(membersModule),
				new MemberTelegramIdInputHandler(membersModule),
				new MemberRenameInputHandler(membersModule)
			],
			[repostPoolModule]);
	}

	[Fact]
	public async Task OpenSingleChannelCardWithQueueStats_WhenChannelsButtonPressed()
	{
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate(BotNavigation.ChannelsButtonText, 1),
			CancellationToken.None);

		var msg = sentMessages.ShouldHaveSingleItem();
		msg.ParseMode.ShouldBe(ParseMode.Html);
		msg.Text.ShouldContain("Основной");
		msg.Text.ShouldContain("5 постов");
		msg.Text.ShouldContain("⚠️ 1 с ошибкой");
		msg.Text.ShouldContain("🕒 2 на модерации");
		msg.Text.ShouldContain("Москва (UTC+3)");

		var callbacks = msg.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
		callbacks.ShouldContain(BotNavigation.GridOpen(scheduleId));
		callbacks.ShouldContain(BotNavigation.QueueOpen(scheduleId));
		callbacks.ShouldContain(BotNavigation.SignatureOpen(scheduleId));
		callbacks.ShouldContain(BotNavigation.ReactionsOpen(scheduleId));
	}

	[Fact]
	public async Task PaginateChannelsList_WhenMoreThanEightSchedulesExist()
	{
		allSchedules = Enumerable.Range(1, 10)
			.Select(i => new BotScheduleDetails(Guid.NewGuid(), $"Канал {i}", $"@ch_{i}", true, null, false))
			.ToList();

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate(BotNavigation.ChannelsButtonText, 2),
			CancellationToken.None);

		var page0Markup = sentMessages.ShouldHaveSingleItem().ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>();
		var page0Buttons = page0Markup.InlineKeyboard.SelectMany(r => r).ToList();
		page0Buttons.Count(b => b.CallbackData!.StartsWith("ch:open:")).ShouldBe(8);
		page0Buttons.ShouldContain(b => b.Text == "1/2" && b.CallbackData == BotCallbackCodec.Noop);
		page0Buttons.ShouldContain(b => b.Text == "▶️" && b.CallbackData == BotNavigation.ChannelsList(1));

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(BotNavigation.ChannelsList(1)),
			CancellationToken.None);

		var page1Buttons = editedMessages.ShouldHaveSingleItem().ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).ToList();
		page1Buttons.Count(b => b.CallbackData!.StartsWith("ch:open:")).ShouldBe(2);
		page1Buttons.ShouldContain(b => b.Text == "2/2" && b.CallbackData == BotCallbackCodec.Noop);
		page1Buttons.ShouldContain(b => b.Text == "◀️" && b.CallbackData == BotNavigation.ChannelsList(0));
	}

	[Fact]
	public async Task PauseAndResumeChannelAndResetActiveInboxTargetOnPause()
	{
		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.ChannelRoute, "pause", encodedId)),
			CancellationToken.None);

		allSchedules[0].IsActive.ShouldBeFalse();
		currentSettings.ActiveScheduleId.ShouldBeNull();
		answeredCallbacks.Last().Text.ShouldNotBeNull().ShouldContain("автоприём сброшен");

		// Попытка включить автоприём на запауженный канал должна показать предупреждение
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.ChannelRoute, "inbox", encodedId)),
			CancellationToken.None);

		currentSettings.ActiveScheduleId.ShouldBeNull();
		answeredCallbacks.Last().ShowAlert.ShouldBe(true);

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.ChannelRoute, "resume", encodedId)),
			CancellationToken.None);

		allSchedules[0].IsActive.ShouldBeTrue();
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.ChannelRoute, "inbox", encodedId)),
			CancellationToken.None);

		currentSettings.ActiveScheduleId.ShouldBe(scheduleId);
	}

	[Fact]
	public async Task UpdateDaysInUtc_WhenLocalDayTimesEnteredWithOffset()
	{
		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "day", encodedId, "2")),
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out var state).ShouldBeTrue();
		state!.InputKey.ShouldBe(ScheduleGridBotModule.DayTimesInputKey);
		sentMessages.Last().Text.ShouldContain("<code>10:00 14:00 18:30</code>");

		// Вторник 01:00 по UTC+3 -> Понедельник 22:00 UTC
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate("01:00 12:00", 10),
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		clearedMarkups.ShouldContain(m => m.MessageId == state.PromptMessageId);
		utcDays[DayOfWeek.Monday].ShouldBe([new TimeOnly(22, 0)]);
		utcDays[DayOfWeek.Tuesday].ShouldBe([new TimeOnly(9, 0)]);
		sentMessages.Last().Text.ShouldContain("Вт: 01:00, 12:00");
	}

	[Fact]
	public async Task ClearSingleDayAndRequireConfirmationToClearAllDays()
	{
		utcDays[DayOfWeek.Tuesday] = [new TimeOnly(12, 0)];
		utcDays[DayOfWeek.Wednesday] = [new TimeOnly(12, 0)];
		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "cd", encodedId, "2")),
			CancellationToken.None);

		utcDays.ContainsKey(DayOfWeek.Tuesday).ShouldBeFalse();
		utcDays[DayOfWeek.Wednesday].ShouldBe([new TimeOnly(12, 0)]);

		// Запрос очистки всей сетки не должен удалять данные до подтверждения
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "clra_ask", encodedId)),
			CancellationToken.None);

		utcDays[DayOfWeek.Wednesday].ShouldBe([new TimeOnly(12, 0)]);
		editedMessages.Last().Text.ShouldContain("Подтверждение");

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "clra_ok", encodedId)),
			CancellationToken.None);

		utcDays.ShouldBeEmpty();
		answeredCallbacks.Last().Text.ShouldBe("Вся сетка очищена");
	}

	[Fact]
	public async Task RecalculateQueueTimesAndShowBannerInQueueScreen_WhenRecalculateClicked()
	{
		var targetDate = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(1);
		utcDays[targetDate.DayOfWeek] = [new TimeOnly(12, 0), new TimeOnly(15, 0)];
		var m1 = Guid.NewGuid();
		var m2 = Guid.NewGuid();
		plannedIds = [m1, m2];

		IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)>? captured = null;
		storage.Setup(s => s.UpdateMessageTimesAsync(
				It.IsAny<IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)>>(),
				It.IsAny<CancellationToken>()))
			.Callback<IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)>, CancellationToken>((u, _) => captured = u)
			.Returns(Task.CompletedTask);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(BotNavigation.QueueRecalc(scheduleId)),
			CancellationToken.None);

		captured.ShouldNotBeNull();
		captured.ShouldBe([
			(m1, new DateTimeOffset(targetDate, TimeSpan.Zero).AddHours(12)),
			(m2, new DateTimeOffset(targetDate, TimeSpan.Zero).AddHours(15))
		]);
		editedMessages.ShouldHaveSingleItem().Text.ShouldContain("пересчитано");
		answeredCallbacks.Last().Text.ShouldBe("Очередь пересчитана");
	}

	[Fact]
	public async Task ShuffleQueueKeepingSameTimeSlots_WhenShuffleCallbackClicked()
	{
		var t1 = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
		var t2 = new DateTimeOffset(2026, 11, 30, 15, 0, 0, TimeSpan.Zero);
		var t3 = new DateTimeOffset(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);
		var m1 = Guid.NewGuid();
		var m2 = Guid.NewGuid();
		var m3 = Guid.NewGuid();
		shuffleSlots =
		[
			new(m1, t1, false, true, null),
			new(m2, t2, true, false, null),
			new(m3, t3, false, false, null)
		];

		IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)>? captured = null;
		storage.Setup(s => s.UpdateMessageTimesAsync(
				It.IsAny<IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)>>(),
				It.IsAny<CancellationToken>()))
			.Callback<IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)>, CancellationToken>((u, _) => captured = u)
			.Returns(Task.CompletedTask);

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.QueueRoute, "shuf", encodedId)),
			CancellationToken.None);

		captured.ShouldNotBeNull();
		captured.Select(x => x.Id).Order().ShouldBe([.. new[] { m1, m2, m3 }.Order()]);
		captured.Select(x => x.TimePosting).ShouldBe([t1, t2, t3]);
		editedMessages.ShouldHaveSingleItem().Text.ShouldContain("перемешана");
	}

	[Fact]
	public async Task SaveToggleAndConfirmClearSignature()
	{
		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.SignatureRoute, "tgl", encodedId)),
			CancellationToken.None);

		allSchedules[0].SignatureEnabled.ShouldBeFalse();
		answeredCallbacks.Last().ShowAlert.ShouldBe(true);

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.SignatureRoute, "edit", encodedId)),
			CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out var state).ShouldBeTrue();
		state!.InputKey.ShouldBe("sg:text");

		var msg = CreateTextUpdate("Подпись канала", 11, [
			new MessageEntity { Type = MessageEntityType.Bold, Offset = 0, Length = 7 }
		]);
		await sut.HandleUpdateAsync(botClient.Object, bot, msg, CancellationToken.None);

		allSchedules[0].SignatureFooter.ShouldBe("<b>Подпись</b> канала");
		allSchedules[0].SignatureEnabled.ShouldBeTrue();
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.SignatureRoute, "open", encodedId)),
			CancellationToken.None);
		editedMessages.Last().Text.ShouldContain("<code>&lt;b&gt;Подпись&lt;/b&gt; канала</code>");

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.SignatureRoute, "tgl", encodedId)),
			CancellationToken.None);
		allSchedules[0].SignatureEnabled.ShouldBeFalse();

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.SignatureRoute, "clr_ask", encodedId)),
			CancellationToken.None);
		allSchedules[0].SignatureFooter.ShouldNotBeNull();

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.SignatureRoute, "clr_ok", encodedId)),
			CancellationToken.None);
		allSchedules[0].SignatureFooter.ShouldBeNull();
		allSchedules[0].SignatureEnabled.ShouldBeFalse();
	}

	[Fact]
	public async Task RejectTooLongSignatureAndKeepState()
	{
		stateStore.Set(botId, OwnerChatId, "sg:text", scheduleId, 50, BotNavigation.SignatureOpen(scheduleId));

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate(new string('а', 1025), 12),
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeTrue();
		clearedMarkups.ShouldContain(m => m.MessageId == 50);
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("максимум 1024");
	}

	[Fact]
	public async Task ConfigureJitterViaMenuPresetsAndManualInput()
	{
		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		allSchedules[0] = allSchedules[0] with { TimeJitterMinutes = 10 };

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "jit", encodedId)),
			CancellationToken.None);
		editedMessages.Last().Text.ShouldContain("±10 мин");
		var jitButtons = editedMessages.Last().ReplyMarkup!.InlineKeyboard.SelectMany(r => r).ToList();
		jitButtons.ShouldContain(b => b.Text == "✅ ±10 мин");

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "js", encodedId, "15")),
			CancellationToken.None);
		allSchedules[0].TimeJitterMinutes.ShouldBe(15);
		editedMessages.Last().Text.ShouldContain("±15 мин");

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "jc", encodedId)),
			CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out var state).ShouldBeTrue();
		state!.InputKey.ShouldBe(ScheduleGridBotModule.JitterInputKey);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate("99", 13), CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeTrue();
		sentMessages.Last().Text.ShouldContain("от 0 до 60");

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate("25", 14), CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		allSchedules[0].TimeJitterMinutes.ShouldBe(25);
		sentMessages.Last().Text.ShouldContain("±25 мин");
	}

	[Fact]
	public async Task SelectScheduleTimeZoneByRegionAndCityPresetAndManualInput()
	{
		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "tz", encodedId)),
			CancellationToken.None);

		var regionButtons = editedMessages.Last().ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).ToList();
		regionButtons.ShouldContain(b => b.CallbackData == BotCallbackCodec.Build(BotNavigation.GridRoute, "tzr", encodedId, "ru"));
		regionButtons.ShouldContain(b => b.CallbackData == BotCallbackCodec.Build(BotNavigation.GridRoute, "tzr", encodedId, "eu"));

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "tzr", encodedId, "ru")),
			CancellationToken.None);
		editedMessages.Last().ReplyMarkup!.InlineKeyboard.SelectMany(r => r)
			.ShouldContain(b => b.Text == "✅ Москва (UTC+3)");

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "tzr", encodedId, "eu")),
			CancellationToken.None);
		var berlinButton = editedMessages.Last().ReplyMarkup!.InlineKeyboard.SelectMany(r => r)
			.FirstOrDefault(b => b.Text == "Берлин (UTC+1)");
		berlinButton.ShouldNotBeNull();

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(berlinButton.CallbackData!),
			CancellationToken.None);

		allSchedules[0].TimeZoneId.ShouldBe("Europe/Berlin");
		editedMessages.Last().Text.ShouldContain("Берлин (UTC+1)");

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.GridRoute, "tzc", encodedId)),
			CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeTrue();

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate("неизвестный", 15), CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeTrue();
		sentMessages.Last().Text.ShouldContain("Не удалось распознать");

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate("Екатеринбург", 16), CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		allSchedules[0].TimeZoneId.ShouldBe("Asia/Yekaterinburg");
		sentMessages.Last().Text.ShouldContain("Екатеринбург (UTC+5)");
	}

	[Fact]
	public async Task ManageReactionsInBotMenuAndPicker()
	{
		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotNavigation.ReactionsOpen(scheduleId)),
			CancellationToken.None);
		editedMessages.Last().Text.ShouldContain("Реакции на посты");
		editedMessages.Last().Text.ShouldContain("выкл");

		// Переход в Selected при пустом списке открывает пикер
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "mode", encodedId, "sel")),
			CancellationToken.None);
		editedMessages.Last().Text.ShouldContain("Выбор реакций");
		answeredCallbacks.Last().Text.ShouldBe("Выберите хотя бы одну реакцию");

		// Выбор первой популярной реакции (👍) автоматически включает режим Selected
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "tog", encodedId, "0", "0")),
			CancellationToken.None);
		allSchedules[0].ReactionMode.ShouldBe(ScheduleReactionMode.Selected);
		allSchedules[0].ReactionEmojis.ShouldBe(["👍"]);

		// Пагинация на вторую страницу пикера
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "pick", encodedId, "1")),
			CancellationToken.None);
		editedMessages.Last().Text.ShouldContain("Все стандартные реакции (2/5)");

		// Снятие последней выбранной реакции возвращает режим в Off
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "tog", encodedId, "0", "0")),
			CancellationToken.None);
		allSchedules[0].ReactionMode.ShouldBe(ScheduleReactionMode.Off);
		allSchedules[0].ReactionEmojis.ShouldBeEmpty();

		// Включение случайного режима
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(BotCallbackCodec.Build(BotNavigation.ReactionsRoute, "mode", encodedId, "rnd")),
			CancellationToken.None);
		allSchedules[0].ReactionMode.ShouldBe(ScheduleReactionMode.Random);
	}

	private static Update CreateTextUpdate(string text, int messageId, MessageEntity[]? entities = null) => new()
	{
		Message = new Message
		{
			Id = messageId,
			Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
			Text = text,
			Entities = entities
		}
	};

	private static Update CreateCallbackUpdate(string data) => new()
	{
		CallbackQuery = new CallbackQuery
		{
			Id = $"cb-{Guid.NewGuid():N}",
			From = new User { Id = OwnerChatId, FirstName = "Owner" },
			Message = new Message
			{
				Id = 500,
				Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private }
			},
			Data = data
		}
	};

	private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}
}
