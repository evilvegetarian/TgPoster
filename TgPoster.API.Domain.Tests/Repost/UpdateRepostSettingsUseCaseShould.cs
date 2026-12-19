using Moq;
using Moq.Language.Flow;
using Security.IdentityServices;
using Shared.Enums;
using Shouldly;
using TgPoster.API.Domain.UseCases.Repost.UpdateRepostSettings;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.Tests.Repost;

public class UpdateRepostSettingsUseCaseShould
{
	private readonly ISetup<IUpdateRepostSettingsStorage, Task<bool>> existsSetup;
	private readonly Mock<IUpdateRepostSettingsStorage> storage;
	private readonly UpdateRepostSettingsUseCase sut;
	private readonly Guid userId = Guid.NewGuid();

	public UpdateRepostSettingsUseCaseShould()
	{
		storage = new Mock<IUpdateRepostSettingsStorage>();
		var identityProvider = new Mock<IIdentityProvider>();

		var identity = new Identity(userId);
		identityProvider.Setup(x => x.Current).Returns(identity);

		existsSetup = storage.Setup(s =>
			s.SettingsExistsAsync(It.IsAny<Guid>(), userId, It.IsAny<CancellationToken>()));

		sut = new UpdateRepostSettingsUseCase(storage.Object, identityProvider.Object);
	}

	[Fact]
	public async Task UpdateSettings_WhenExistsAndBelongsToUser()
	{
		var id = Guid.NewGuid();
		var scheduleId = Guid.NewGuid();
		existsSetup.ReturnsAsync(true);
		storage.Setup(s => s.ScheduleExistsAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		await sut.Handle(
			new UpdateRepostSettingsCommand(
				id, false, "Кампания", scheduleId, RepostSourceMode.Mixed,
				20, 60, RepostPoolRepeatMode.CooldownDays, 14, new TimeOnly(9, 0), new TimeOnly(22, 0), "UTC", 15,
				10, 60, 2, 30, 5, true, false, true, true, RepostSourceMode.MediaPoolOnly),
			CancellationToken.None);

		storage.Verify(s => s.UpdateSettingsAsync(
				id, false, "Кампания", scheduleId, RepostSourceMode.Mixed,
				20, 60, RepostPoolRepeatMode.CooldownDays, 14, new TimeOnly(9, 0), new TimeOnly(22, 0), "UTC", 15,
				10, 60, 2, 30, 5, true, false, true, true, RepostSourceMode.MediaPoolOnly,
				It.IsAny<CancellationToken>()),
			Times.Once);
	}

	[Fact]
	public async Task ThrowRepostSettingsNotFoundException_WhenNotExists()
	{
		var id = Guid.NewGuid();
		existsSetup.ReturnsAsync(false);

		await Should.ThrowAsync<RepostSettingsNotFoundException>(async () =>
			await sut.Handle(
				new UpdateRepostSettingsCommand(
					id, true, "Кампания", null, RepostSourceMode.MediaPoolOnly,
					15, 45, RepostPoolRepeatMode.CycleLeastRecent, 7, new TimeOnly(9, 0), new TimeOnly(22, 0), "UTC", null,
					0, 0, 1, 0, null, false, false, false, false, null),
				CancellationToken.None));

		storage.Verify(s => s.UpdateSettingsAsync(
				It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<Guid?>(),
				It.IsAny<RepostSourceMode>(), It.IsAny<int>(), It.IsAny<int>(),
				It.IsAny<RepostPoolRepeatMode>(), It.IsAny<int>(),
				It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), It.IsAny<string>(), It.IsAny<int?>(),
				It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
				It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<bool>(), It.IsAny<bool>(),
				It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<RepostSourceMode?>(),
				It.IsAny<CancellationToken>()),
			Times.Never);
	}

	[Fact]
	public async Task CheckOwnershipWithCurrentUserId()
	{
		var id = Guid.NewGuid();
		existsSetup.ReturnsAsync(true);

		await sut.Handle(
			new UpdateRepostSettingsCommand(
				id, true, "Посев", null, RepostSourceMode.MediaPoolOnly,
				15, 45, RepostPoolRepeatMode.CycleLeastRecent, 7, new TimeOnly(9, 0), new TimeOnly(22, 0), "UTC", null,
				0, 0, 1, 0, null, false, false, false, false, null),
			CancellationToken.None);

		storage.Verify(s => s.SettingsExistsAsync(id, userId, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenScheduleIsNullAndNameIsMissing()
	{
		var id = Guid.NewGuid();
		existsSetup.ReturnsAsync(true);

		await Should.ThrowAsync<InvalidRepostSettingsException>(async () =>
			await sut.Handle(
				new UpdateRepostSettingsCommand(
					id, true, "  ", null, RepostSourceMode.MediaPoolOnly,
					15, 45, RepostPoolRepeatMode.CycleLeastRecent, 7, new TimeOnly(9, 0), new TimeOnly(22, 0), "UTC", null,
					0, 0, 1, 0, null, false, false, false, false, null),
				CancellationToken.None));
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenScheduleIsNullAndModeIsNotMediaPoolOnly()
	{
		var id = Guid.NewGuid();
		existsSetup.ReturnsAsync(true);

		await Should.ThrowAsync<InvalidRepostSettingsException>(async () =>
			await sut.Handle(
				new UpdateRepostSettingsCommand(
					id, true, "Посев", null, RepostSourceMode.Mixed,
					15, 45, RepostPoolRepeatMode.CycleLeastRecent, 7, new TimeOnly(9, 0), new TimeOnly(22, 0), "UTC", null,
					0, 0, 1, 0, null, false, false, false, false, null),
				CancellationToken.None));
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenTimeZoneIsInvalid()
	{
		var id = Guid.NewGuid();
		existsSetup.ReturnsAsync(true);

		await Should.ThrowAsync<InvalidRepostSettingsException>(async () =>
			await sut.Handle(
				new UpdateRepostSettingsCommand(
					id, true, "Посев", null, RepostSourceMode.MediaPoolOnly,
					15, 45, RepostPoolRepeatMode.CycleLeastRecent, 7, new TimeOnly(9, 0), new TimeOnly(22, 0), "Mars/Olympus", null,
					0, 0, 1, 0, null, false, false, false, false, null),
				CancellationToken.None));
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenPoolRepeatCooldownDaysIsInvalid()
	{
		var id = Guid.NewGuid();
		existsSetup.ReturnsAsync(true);

		await Should.ThrowAsync<InvalidRepostSettingsException>(async () =>
			await sut.Handle(
				new UpdateRepostSettingsCommand(
					id, true, "Посев", null, RepostSourceMode.MediaPoolOnly,
					15, 45, RepostPoolRepeatMode.CooldownDays, 0, new TimeOnly(9, 0), new TimeOnly(22, 0), "UTC", null,
					0, 0, 1, 0, null, false, false, false, false, null),
				CancellationToken.None));
	}
}
