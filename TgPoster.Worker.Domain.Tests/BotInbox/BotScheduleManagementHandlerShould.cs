using Moq;
using Shared.Services;
using Shared.Utilities;
using Shouldly;
using Telegram.Bot;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox;

namespace TgPoster.Worker.Domain.Tests.BotInbox;

public sealed class BotScheduleManagementHandlerShould
{
	private const long OwnerChatId = 888001;
	private static readonly DateTimeOffset FixedNow = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

	private readonly Guid botId = Guid.NewGuid();
	private readonly Guid scheduleId = Guid.NewGuid();
	private readonly BotPollingTarget bot;
	private readonly Mock<IBotInboxStorage> storage = new();
	private readonly Mock<ITelegramBotClient> botClient = new();
	private readonly BotConversationStateStore stateStore;
	private readonly BotScheduleManagementHandler sut;

	private readonly List<SendMessageRequest> sentMessages = [];
	private readonly List<EditMessageTextRequest> editedMessages = [];
	private readonly List<AnswerCallbackQueryRequest> answeredCallbacks = [];

	private BotInboxSettingsDto currentSettings;
	private BotScheduleDetails scheduleDetails;
	private Dictionary<DayOfWeek, List<TimeOnly>> utcDays = [];
	private List<Guid> plannedIds = [];
	private List<BotScheduleShuffleSlot> shuffleSlots = [];

	public BotScheduleManagementHandlerShould()
	{
		bot = new BotPollingTarget(botId, "encrypted", OwnerChatId, "manage_bot");
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleId };
		scheduleDetails = new BotScheduleDetails(scheduleId, "Основной", "@main_ch", true, null, false, 0, "Europe/Moscow");

		var fakeTime = new FakeTimeProvider(FixedNow);
		stateStore = new BotConversationStateStore(fakeTime);

		storage.Setup(s => s.GetAllBotSchedulesAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => [scheduleDetails]);
		storage.Setup(s => s.GetScheduleDetailsAsync(botId, scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => scheduleDetails);
		storage.Setup(s => s.GetSettingsAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => currentSettings);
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
				scheduleDetails = scheduleDetails with { SignatureFooter = footer, SignatureEnabled = enabled })
			.Returns(Task.CompletedTask);
		storage.Setup(s => s.UpdateScheduleTimeJitterAsync(
				botId, scheduleId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, Guid, int, CancellationToken>((_, _, minutes, _) =>
				scheduleDetails = scheduleDetails with { TimeJitterMinutes = minutes })
			.Returns(Task.CompletedTask);
		storage.Setup(s => s.UpdateScheduleTimeZoneAsync(
				botId, scheduleId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, Guid, string, CancellationToken>((_, _, tz, _) =>
				scheduleDetails = scheduleDetails with { TimeZoneId = tz })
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
			.ReturnsAsync(new Message { Id = 100 });
		botClient.Setup(c => c.SendRequest(It.IsAny<EditMessageTextRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => editedMessages.Add((EditMessageTextRequest)req))
			.ReturnsAsync(new Message { Id = 100 });
		botClient.Setup(c => c.SendRequest(It.IsAny<AnswerCallbackQueryRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<bool>, CancellationToken>((req, _) =>
				answeredCallbacks.Add((AnswerCallbackQueryRequest)req))
			.ReturnsAsync(true);

		sut = new BotScheduleManagementHandler(storage.Object, new TimePostingService(), stateStore, fakeTime);
	}

	[Fact]
	public async Task OpenActiveScheduleCard_WhenManageMenuOpened()
	{
		utcDays[DayOfWeek.Monday] = [new TimeOnly(9, 0)];

		await sut.OpenManageMenuAsync(botClient.Object, bot, OwnerChatId, CancellationToken.None);

		var msg = sentMessages.ShouldHaveSingleItem();
		msg.Text.ShouldContain("Основной");
		msg.Text.ShouldContain("UTC+3");
		// 09:00 UTC при UTC+3 должно отображаться как 12:00
		msg.Text.ShouldContain("Пн: 12:00");
		var markup = msg.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>();
		markup.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData)
			.ShouldContain($"mgd:{scheduleId:N}");
	}

	[Fact]
	public async Task UpdateDaysInUtc_WhenLocalDayTimesEnteredWithOffset()
	{
		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mds:{scheduleId:N}:2"),
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out var state).ShouldBeTrue();
		state!.Kind.ShouldBe(BotInputKind.DayTimes);

		// Вторник 01:00 по UTC+3 -> Понедельник 22:00 UTC
		await sut.HandleInputAsync(botClient.Object, bot, CreateTextMessage("01:00 12:00"), state,
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		utcDays[DayOfWeek.Monday].ShouldBe([new TimeOnly(22, 0)]);
		utcDays[DayOfWeek.Tuesday].ShouldBe([new TimeOnly(9, 0)]);
		sentMessages.Last().Text.ShouldContain("Вт: 01:00, 12:00");
	}

	[Fact]
	public async Task ClearTargetDay_WhenClearDayCallbackClicked()
	{
		// Вторник 12:00 UTC = Вторник 15:00 UTC+3
		utcDays[DayOfWeek.Tuesday] = [new TimeOnly(12, 0)];
		utcDays[DayOfWeek.Wednesday] = [new TimeOnly(12, 0)];

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mdd:{scheduleId:N}:2"),
			CancellationToken.None);

		utcDays.ContainsKey(DayOfWeek.Tuesday).ShouldBeFalse();
		utcDays[DayOfWeek.Wednesday].ShouldBe([new TimeOnly(12, 0)]);
	}

	[Fact]
	public async Task RecalculateQueueTimes_WhenRecalculateCallbackClicked()
	{
		utcDays[DayOfWeek.Monday] = [new TimeOnly(12, 0), new TimeOnly(15, 0)];
		var m1 = Guid.NewGuid();
		var m2 = Guid.NewGuid();
		plannedIds = [m1, m2];

		IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)>? captured = null;
		storage.Setup(s => s.UpdateMessageTimesAsync(
				It.IsAny<IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)>>(),
				It.IsAny<CancellationToken>()))
			.Callback<IReadOnlyList<(Guid Id, DateTimeOffset TimePosting)>, CancellationToken>((u, _) => captured = u)
			.Returns(Task.CompletedTask);

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mgr:{scheduleId:N}"),
			CancellationToken.None);

		captured.ShouldNotBeNull();
		captured.ShouldBe([
			(m1, new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero)),
			(m2, new DateTimeOffset(2026, 11, 30, 15, 0, 0, TimeSpan.Zero))
		]);
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("пересчитано");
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

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mgs:{scheduleId:N}"),
			CancellationToken.None);

		captured.ShouldNotBeNull();
		captured.Select(x => x.Id).Order().ShouldBe([.. new[] { m1, m2, m3 }.Order()]);
		captured.Select(x => x.TimePosting).ShouldBe([t1, t2, t3]);
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("перемешана");
	}

	[Fact]
	public async Task SaveAndToggleAndClearSignature()
	{
		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mge:{scheduleId:N}"),
			CancellationToken.None);

		scheduleDetails.SignatureEnabled.ShouldBeFalse();
		answeredCallbacks.Last().ShowAlert.ShouldBe(true);

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mgf:{scheduleId:N}"),
			CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out var state).ShouldBeTrue();
		state!.Kind.ShouldBe(BotInputKind.SignatureText);

		var msg = CreateTextMessage("Подпись канала", [
			new MessageEntity { Type = MessageEntityType.Bold, Offset = 0, Length = 7 }
		]);
		await sut.HandleInputAsync(botClient.Object, bot, msg, state, CancellationToken.None);

		scheduleDetails.SignatureFooter.ShouldBe("<b>Подпись</b> канала");
		scheduleDetails.SignatureEnabled.ShouldBeTrue();
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mge:{scheduleId:N}"),
			CancellationToken.None);
		scheduleDetails.SignatureEnabled.ShouldBeFalse();

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mgx:{scheduleId:N}"),
			CancellationToken.None);
		scheduleDetails.SignatureFooter.ShouldBeNull();
		scheduleDetails.SignatureEnabled.ShouldBeFalse();
	}

	[Fact]
	public async Task RejectTooLongSignatureAndKeepState()
	{
		stateStore.Set(botId, OwnerChatId, BotInputKind.SignatureText, scheduleId);
		stateStore.TryGet(botId, OwnerChatId, out var state).ShouldBeTrue();

		await sut.HandleInputAsync(botClient.Object, bot, CreateTextMessage(new string('а', 1025)), state!,
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeTrue();
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("максимум 1024");
	}

	[Fact]
	public async Task ShowJitterInCardAndConfigureViaMenuPresetsAndManualInput()
	{
		scheduleDetails = scheduleDetails with { TimeJitterMinutes = 10 };

		await sut.OpenManageMenuAsync(botClient.Object, bot, OwnerChatId, CancellationToken.None);
		sentMessages.Last().Text.ShouldContain("Сдвиг: ±10 мин");

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mgj:{scheduleId:N}"),
			CancellationToken.None);
		editedMessages.Last().Text.ShouldContain("Текущее значение: ±10 мин");

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mjs:{scheduleId:N}:15"),
			CancellationToken.None);
		scheduleDetails.TimeJitterMinutes.ShouldBe(15);
		editedMessages.Last().Text.ShouldContain("Текущее значение: ±15 мин");

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mjc:{scheduleId:N}"),
			CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out var state).ShouldBeTrue();
		state!.Kind.ShouldBe(BotInputKind.TimeJitter);

		await sut.HandleInputAsync(botClient.Object, bot, CreateTextMessage("99"), state, CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeTrue();
		sentMessages.Last().Text.ShouldContain("от 0 до 60");

		await sut.HandleInputAsync(botClient.Object, bot, CreateTextMessage("25"), state, CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		scheduleDetails.TimeJitterMinutes.ShouldBe(25);
		sentMessages.Last().Text.ShouldContain("±25 мин");
	}

	[Fact]
	public async Task RecalculateQueueTimesWithJitter_WhenTimeJitterConfigured()
	{
		var targetDate = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(1);
		scheduleDetails = scheduleDetails with { TimeJitterMinutes = 15 };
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

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mgr:{scheduleId:N}"),
			CancellationToken.None);

		captured.ShouldNotBeNull();
		captured.Count.ShouldBe(2);
		var slot1 = new DateTimeOffset(targetDate, TimeSpan.Zero).AddHours(12);
		var slot2 = new DateTimeOffset(targetDate, TimeSpan.Zero).AddHours(15);
		captured[0].TimePosting.ShouldBeInRange(slot1.AddMinutes(-15), slot1.AddMinutes(15));
		captured[1].TimePosting.ShouldBeInRange(slot2.AddMinutes(-15), slot2.AddMinutes(15));
	}

	[Fact]
	public async Task SelectScheduleTimeZoneByRegionAndCityPreset()
	{
		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mgz:{scheduleId:N}"),
			CancellationToken.None);

		var regionMenu = editedMessages.Last();
		var regionButtons = regionMenu.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).ToList();
		regionButtons.ShouldContain(b => b.CallbackData == $"mzr:{scheduleId:N}:ru");
		regionButtons.ShouldContain(b => b.CallbackData == $"mzr:{scheduleId:N}:eu");
		regionButtons.ShouldContain(b => b.CallbackData == $"mzr:{scheduleId:N}:am");
		regionButtons.ShouldContain(b => b.CallbackData == $"mzr:{scheduleId:N}:as");
		regionButtons.ShouldContain(b => b.CallbackData == $"mzs:{scheduleId:N}:utc");
		regionButtons.ShouldContain(b => b.CallbackData == $"mzc:{scheduleId:N}");

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mzr:{scheduleId:N}:ru"),
			CancellationToken.None);
		var ruButtons = editedMessages.Last().ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).ToList();
		ruButtons.ShouldContain(b => b.Text == "✅ Москва (UTC+3)");

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mzr:{scheduleId:N}:eu"),
			CancellationToken.None);
		var euButtons = editedMessages.Last().ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).ToList();
		var berlinButton = euButtons.FirstOrDefault(b => b.Text == "Берлин (UTC+1)");
		berlinButton.ShouldNotBeNull();
		berlinButton.CallbackData.ShouldNotBeNull().ShouldStartWith($"mzs:{scheduleId:N}:");

		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback(berlinButton.CallbackData!),
			CancellationToken.None);

		scheduleDetails.TimeZoneId.ShouldBe("Europe/Berlin");
		editedMessages.Last().Text.ShouldContain("Берлин (UTC+1)");
	}

	[Fact]
	public async Task ValidateAndSaveManualTimeZoneInput_WhenStartedFromScheduleMenu()
	{
		await sut.TryHandleCallbackAsync(botClient.Object, bot, CreateCallback($"mzc:{scheduleId:N}"),
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out var state).ShouldBeTrue();
		state!.Kind.ShouldBe(BotInputKind.TimeZone);

		await sut.HandleInputAsync(botClient.Object, bot, CreateTextMessage("неизвестный"), state, CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeTrue();
		sentMessages.Last().Text.ShouldContain("Не удалось распознать");

		await sut.HandleInputAsync(botClient.Object, bot, CreateTextMessage("Екатеринбург"), state, CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		scheduleDetails.TimeZoneId.ShouldBe("Asia/Yekaterinburg");
		sentMessages.Last().Text.ShouldContain("Екатеринбург (UTC+5)");
	}

	private static CallbackQuery CreateCallback(string data) => new()
	{
		Id = $"cb-{Guid.NewGuid():N}",
		From = new User { Id = OwnerChatId, FirstName = "Owner" },
		Message = new Message
		{
			Id = 500,
			Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private }
		},
		Data = data
	};

	private static Message CreateTextMessage(string text, MessageEntity[]? entities = null) => new()
	{
		Id = 501,
		Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
		Text = text,
		Entities = entities
	};

	private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}
}
