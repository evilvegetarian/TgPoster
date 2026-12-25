using Moq;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.Enums;
using Shared.Telegram;
using Shouldly;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.TelegramBotMembers;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.CreateTelegramBotMember;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.DeleteTelegramBotMember;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.ListTelegramBotMembers;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.RegenerateTelegramBotMemberInvite;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.UpdateTelegramBotMember;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.Tests.TelegramBots;

public sealed class TelegramBotMembersUseCasesShould
{
	private const long OwnerChatId = 100500;
	private static readonly DateTimeOffset FixedNow = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

	private readonly Guid userId = Guid.NewGuid();
	private readonly Guid botId = Guid.NewGuid();
	private readonly Guid scheduleId = Guid.NewGuid();
	private readonly Mock<ITelegramBotMemberStorage> storage = new();
	private readonly Mock<IIdentityProvider> identity = new();
	private readonly TelegramTokenService tokenService;
	private readonly TelegramBotManager botManager = new();
	private readonly FixedTimeProvider timeProvider = new(FixedNow);

	public TelegramBotMembersUseCasesShould()
	{
		identity.SetupGet(x => x.Current).Returns(new Identity(userId));
		tokenService = new TelegramTokenService(
			new Mock<IGetTelegramBotStorage>().Object,
			identity.Object,
			new Mock<ICryptoAES>().Object,
			new TelegramOptions { SecretKey = "secret" });

		storage.Setup(s => s.GetBotOwnerInfoAsync(botId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new TelegramBotOwnerInfo(botId, OwnerChatId, "my_test_bot"));
	}

	[Fact]
	public async Task CreateMemberWithInviteLink_WhenChatIdIsNull()
	{
		var createdId = Guid.NewGuid();
		CreateTelegramBotMemberData? captured = null;

		storage.Setup(s => s.AllSchedulesBelongToBotAsync(botId, userId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
		storage.Setup(s => s.CreateMemberAsync(It.IsAny<CreateTelegramBotMemberData>(), It.IsAny<CancellationToken>()))
			.Callback<CreateTelegramBotMemberData, CancellationToken>((d, _) => captured = d)
			.ReturnsAsync(createdId);
		storage.Setup(s => s.GetMemberAsync(botId, createdId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => new TelegramBotMemberData(
				createdId,
				captured!.DisplayName,
				true,
				null,
				null,
				null,
				captured.InviteToken,
				captured.InviteExpiresAt,
				null,
				captured.RepostPoolAccess,
				[new TelegramBotMemberScheduleData(scheduleId, "Основной", "@main", captured.Schedules[0].Permissions)]));

		var sut = new CreateTelegramBotMemberUseCase(storage.Object, identity.Object, tokenService, botManager, timeProvider);
		var response = await sut.Handle(new CreateTelegramBotMemberCommand(
			botId,
			"  Аня редактор ",
			null,
			BotRepostPoolAccess.View,
			[new TelegramBotMemberScheduleInput(scheduleId, true, true, false, false, false, false, false, false, false)]),
			CancellationToken.None);

		captured.ShouldNotBeNull();
		captured.DisplayName.ShouldBe("Аня редактор");
		captured.InviteToken.ShouldNotBeNullOrWhiteSpace();
		captured.InviteExpiresAt.ShouldBe(FixedNow.AddDays(7));
		response.Status.ShouldBe(BotMemberStatus.PendingInvite);
		response.InviteUrl.ShouldBe($"https://t.me/my_test_bot?start=inv_{captured.InviteToken}");
		response.Schedules.ShouldHaveSingleItem().Preset.ShouldBe(BotScheduleRolePreset.Contributor);
	}

	[Fact]
	public async Task RejectCreatingMember_WhenChatIdMatchesOwnerOrAlreadyExistsOrScheduleForeign()
	{
		var sut = new CreateTelegramBotMemberUseCase(storage.Object, identity.Object, tokenService, botManager, timeProvider);

		await Should.ThrowAsync<InvalidTelegramBotMemberException>(() =>
			sut.Handle(new CreateTelegramBotMemberCommand(botId, "Owner", OwnerChatId, BotRepostPoolAccess.None, []), CancellationToken.None));

		storage.Setup(s => s.MemberChatExistsAsync(botId, 555001, It.IsAny<CancellationToken>())).ReturnsAsync(true);
		await Should.ThrowAsync<TelegramBotMemberAlreadyExistsException>(() =>
			sut.Handle(new CreateTelegramBotMemberCommand(botId, "Dup", 555001, BotRepostPoolAccess.None, []), CancellationToken.None));

		storage.Setup(s => s.AllSchedulesBelongToBotAsync(botId, userId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);
		await Should.ThrowAsync<InvalidTelegramBotMemberException>(() =>
			sut.Handle(new CreateTelegramBotMemberCommand(
				botId,
				"Guest",
				null,
				BotRepostPoolAccess.None,
				[new TelegramBotMemberScheduleInput(Guid.NewGuid(), false, false, false, false, false, false, false, false, false)]),
				CancellationToken.None));
	}

	[Fact]
	public async Task UpdateMemberStatusAndSchedules_WhenOwnerRequestsUpdate()
	{
		var memberId = Guid.NewGuid();
		var existing = new TelegramBotMemberData(
			memberId, "Старое имя", true, 9001, "user", "Иван", null, null, FixedNow.AddDays(-1),
			BotRepostPoolAccess.None, []);
		UpdateTelegramBotMemberData? captured = null;

		storage.Setup(s => s.AllSchedulesBelongToBotAsync(botId, userId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
		storage.SetupSequence(s => s.GetMemberAsync(botId, memberId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(existing)
			.ReturnsAsync(() => new TelegramBotMemberData(
				memberId,
				captured!.DisplayName,
				captured.IsActive,
				9001,
				"user",
				"Иван",
				null,
				null,
				FixedNow.AddDays(-1),
				captured.RepostPoolAccess,
				[new TelegramBotMemberScheduleData(scheduleId, "Основной", "@main", captured.Schedules[0].Permissions)]));
		storage.Setup(s => s.UpdateMemberAsync(It.IsAny<UpdateTelegramBotMemberData>(), It.IsAny<CancellationToken>()))
			.Callback<UpdateTelegramBotMemberData, CancellationToken>((d, _) => captured = d)
			.Returns(Task.CompletedTask);

		var sut = new UpdateTelegramBotMemberUseCase(storage.Object, identity.Object, timeProvider);
		var response = await sut.Handle(new UpdateTelegramBotMemberCommand(
			botId,
			memberId,
			"Новое имя",
			IsActive: false,
			BotRepostPoolAccess.Contribute,
			[new TelegramBotMemberScheduleInput(scheduleId, false, true, true, false, false, false, false, false, false)]),
			CancellationToken.None);

		response.Status.ShouldBe(BotMemberStatus.Suspended);
		response.IsActive.ShouldBeFalse();
		response.DisplayName.ShouldBe("Новое имя");
		response.RepostPoolAccess.ShouldBe(BotRepostPoolAccess.Contribute);
		// RequireModeration сбрасывается при CanAddPosts = false
		response.Schedules.ShouldHaveSingleItem().RequireModeration.ShouldBeFalse();
		response.Schedules[0].CanEditPostContent.ShouldBeTrue();
		response.Schedules[0].Preset.ShouldBe(BotScheduleRolePreset.Custom);
	}

	[Fact]
	public async Task RequireResetBindingFlag_WhenRegeneratingInviteForBoundMember()
	{
		var memberId = Guid.NewGuid();
		var boundMember = new TelegramBotMemberData(
			memberId, "Аня", true, 9001, "anya", "Аня", null, null, FixedNow.AddDays(-2),
			BotRepostPoolAccess.None, []);
		storage.Setup(s => s.GetMemberAsync(botId, memberId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(boundMember);

		var sut = new RegenerateTelegramBotMemberInviteUseCase(storage.Object, identity.Object, tokenService, botManager, timeProvider);

		await Should.ThrowAsync<InvalidTelegramBotMemberException>(() =>
			sut.Handle(new RegenerateTelegramBotMemberInviteCommand(botId, memberId, ResetTelegramBinding: false), CancellationToken.None));

		string? newToken = null;
		storage.Setup(s => s.RegenerateInviteAsync(memberId, It.IsAny<string>(), FixedNow.AddDays(7), true, It.IsAny<CancellationToken>()))
			.Callback<Guid, string, DateTimeOffset, bool, CancellationToken>((_, t, _, _, _) => newToken = t)
			.Returns(Task.CompletedTask);
		storage.SetupSequence(s => s.GetMemberAsync(botId, memberId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(boundMember)
			.ReturnsAsync(() => boundMember with { ChatId = null, InviteToken = newToken, InviteExpiresAt = FixedNow.AddDays(7) });

		var result = await sut.Handle(new RegenerateTelegramBotMemberInviteCommand(botId, memberId, ResetTelegramBinding: true), CancellationToken.None);

		result.Status.ShouldBe(BotMemberStatus.PendingInvite);
		result.InviteUrl.ShouldBe($"https://t.me/my_test_bot?start=inv_{newToken}");
	}

	[Fact]
	public async Task ListAndDeleteMembers_AndRejectForeignBot()
	{
		var expiredId = Guid.NewGuid();
		var activeId = Guid.NewGuid();
		storage.Setup(s => s.GetMembersAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync([
				new TelegramBotMemberData(expiredId, "Просроченный", true, null, null, null, "oldtok", FixedNow.AddHours(-1), null, BotRepostPoolAccess.None, []),
				new TelegramBotMemberData(activeId, "Активный", true, 777, "act", "Act", null, null, FixedNow.AddDays(-1), BotRepostPoolAccess.Manage, [])
			]);

		var listSut = new ListTelegramBotMembersUseCase(storage.Object, identity.Object, tokenService, botManager, timeProvider);
		var listed = await listSut.Handle(new ListTelegramBotMembersQuery(botId), CancellationToken.None);

		listed.Items.Count.ShouldBe(2);
		listed.Items[0].Status.ShouldBe(BotMemberStatus.InviteExpired);
		listed.Items[0].InviteUrl.ShouldBeNull();
		listed.Items[1].Status.ShouldBe(BotMemberStatus.Active);

		var deleteSut = new DeleteTelegramBotMemberUseCase(storage.Object, identity.Object);
		await Should.ThrowAsync<TelegramBotNotFoundException>(() =>
			deleteSut.Handle(new DeleteTelegramBotMemberCommand(Guid.NewGuid(), activeId), CancellationToken.None));

		await Should.ThrowAsync<TelegramBotMemberNotFoundException>(() =>
			deleteSut.Handle(new DeleteTelegramBotMemberCommand(botId, Guid.NewGuid()), CancellationToken.None));
	}

	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}
}
