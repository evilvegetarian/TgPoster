using Amazon.S3;
using Moq;
using Security.IdentityServices;
using Shouldly;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Repost.DeleteRepostPromoItem;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.Tests.Repost;

public class DeleteRepostPromoItemUseCaseShould
{
	private readonly Guid itemId = Guid.NewGuid();
	private readonly Mock<IAmazonS3> s3 = new();
	private readonly S3Options s3Options = new()
	{
		AccessKey = "test",
		SecretKey = "test",
		ServiceUrl = "http://127.0.0.1:9000",
		BucketName = "bucket"
	};
	private readonly Mock<IDeleteRepostPromoItemStorage> storage = new();
	private readonly DeleteRepostPromoItemUseCase sut;
	private readonly Guid userId = Guid.NewGuid();

	public DeleteRepostPromoItemUseCaseShould()
	{
		var identityProvider = new Mock<IIdentityProvider>();
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));

		sut = new DeleteRepostPromoItemUseCase(storage.Object, s3.Object, s3Options, identityProvider.Object);
	}

	[Fact]
	public async Task DeleteS3ObjectsAndPromoItem_WhenExistsAndOwned()
	{
		storage.Setup(s => s.GetFileS3KeysAsync(itemId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(["repost-media/1", "repost-media/2"]);

		await sut.Handle(new DeleteRepostPromoItemCommand(itemId), CancellationToken.None);

		s3.Verify(x => x.DeleteObjectAsync("bucket", "repost-media/1", It.IsAny<CancellationToken>()), Times.Once);
		s3.Verify(x => x.DeleteObjectAsync("bucket", "repost-media/2", It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.DeleteAsync(itemId, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ThrowRepostPromoItemNotFoundException_WhenKeysAreNull()
	{
		storage.Setup(s => s.GetFileS3KeysAsync(itemId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync((List<string>?)null);

		await Should.ThrowAsync<RepostPromoItemNotFoundException>(() =>
			sut.Handle(new DeleteRepostPromoItemCommand(itemId), CancellationToken.None));

		s3.Verify(x => x.DeleteObjectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
			Times.Never);
		storage.Verify(s => s.DeleteAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
	}
}
