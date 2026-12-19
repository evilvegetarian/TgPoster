using Moq;
using Security.IdentityServices;
using Shouldly;
using TgPoster.API.Domain.UseCases.Repost.UpdateRepostPromoItem;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.Tests.Repost;

public class UpdateRepostPromoItemUseCaseShould
{
	private readonly Guid itemId = Guid.NewGuid();
	private readonly Mock<IUpdateRepostPromoItemStorage> storage = new();
	private readonly UpdateRepostPromoItemUseCase sut;
	private readonly Guid userId = Guid.NewGuid();

	public UpdateRepostPromoItemUseCaseShould()
	{
		var identityProvider = new Mock<IIdentityProvider>();
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));

		sut = new UpdateRepostPromoItemUseCase(storage.Object, identityProvider.Object);
	}

	[Fact]
	public async Task UpdateActiveAndTrimmedCaptions_WhenItemExists()
	{
		storage.Setup(s => s.GetStateAsync(itemId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new RepostPromoItemState(true));

		await sut.Handle(
			new UpdateRepostPromoItemCommand(itemId, false, ["  Вариант 1  ", "", "  Вариант 2"]),
			CancellationToken.None);

		storage.Verify(s => s.UpdateAsync(
			itemId,
			false,
			It.Is<string[]>(c => c.SequenceEqual(new[] { "Вариант 1", "Вариант 2" })),
			false,
			It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ResetRepeatHistoryAutomatically_WhenReenablingExhaustedItem()
	{
		storage.Setup(s => s.GetStateAsync(itemId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new RepostPromoItemState(true, false, true));

		await sut.Handle(new UpdateRepostPromoItemCommand(itemId, true, ["Текст"]), CancellationToken.None);

		storage.Verify(s => s.UpdateAsync(
			itemId,
			true,
			It.Is<string[]>(c => c.SequenceEqual(new[] { "Текст" })),
			true,
			It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ResetRepeatHistory_WhenExplicitFlagSet()
	{
		storage.Setup(s => s.GetStateAsync(itemId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new RepostPromoItemState(true, true, false));

		await sut.Handle(new UpdateRepostPromoItemCommand(itemId, true, ["Текст"], true), CancellationToken.None);

		storage.Verify(s => s.UpdateAsync(
			itemId,
			true,
			It.Is<string[]>(c => c.SequenceEqual(new[] { "Текст" })),
			true,
			It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ThrowRepostPromoItemNotFoundException_WhenNotExistsOrForeign()
	{
		storage.Setup(s => s.GetStateAsync(itemId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync((RepostPromoItemState?)null);

		await Should.ThrowAsync<RepostPromoItemNotFoundException>(() =>
			sut.Handle(new UpdateRepostPromoItemCommand(itemId, true, ["Текст"]), CancellationToken.None));
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenNoFilesAndCaptionsEmpty()
	{
		storage.Setup(s => s.GetStateAsync(itemId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new RepostPromoItemState(false));

		await Should.ThrowAsync<InvalidRepostSettingsException>(() =>
			sut.Handle(new UpdateRepostPromoItemCommand(itemId, true, ["   "]), CancellationToken.None));
		storage.Verify(s => s.UpdateAsync(
			It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<string[]>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
			Times.Never);
	}
}
