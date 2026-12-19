using Amazon.S3;
using MediatR;
using Security.IdentityServices;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Repost.DeleteRepostPromoItem;

internal sealed class DeleteRepostPromoItemUseCase(
	IDeleteRepostPromoItemStorage storage,
	IAmazonS3 s3,
	S3Options s3Options,
	IIdentityProvider identity
) : IRequestHandler<DeleteRepostPromoItemCommand>
{
	public async Task Handle(DeleteRepostPromoItemCommand request, CancellationToken ct)
	{
		var s3Keys = await storage.GetFileS3KeysAsync(request.Id, identity.Current.UserId, ct);
		if (s3Keys is null)
		{
			throw new RepostPromoItemNotFoundException(request.Id);
		}

		foreach (var key in s3Keys)
		{
			await s3.DeleteObjectAsync(s3Options.BucketName, key, ct);
		}

		await storage.DeleteAsync(request.Id, ct);
	}
}
