using Amazon.S3;
using MediatR;
using Security.IdentityServices;
using TgPoster.API.Domain.Services;
using TgPoster.Exceptions;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Repost.GetRepostPromoFile;

internal sealed class GetRepostPromoFileUseCase(
	IGetRepostPromoFileStorage storage,
	IAmazonS3 s3,
	S3Options s3Options,
	FileAccessTokenService fileAccess,
	IIdentityProvider identity
) : IRequestHandler<GetRepostPromoFileQuery, RepostPromoFileContent>
{
	public async Task<RepostPromoFileContent> Handle(GetRepostPromoFileQuery request, CancellationToken ct)
	{
		var signedAccess = fileAccess.IsValid(request.FileId, request.Token);
		if (!identity.Current.IsAuthenticated && !signedAccess)
		{
			throw new AuthorizationRequiredException();
		}

		var metadata = await storage.GetFileMetadataAsync(request.FileId, ct);
		if (metadata is null || (!signedAccess && metadata.UserId != identity.Current.UserId))
		{
			throw new FileNotExistException();
		}

		using var s3Response = await s3.GetObjectAsync(s3Options.BucketName, metadata.S3Key, ct);
		var memory = new MemoryStream();
		await s3Response.ResponseStream.CopyToAsync(memory, ct);
		memory.Position = 0;

		return new RepostPromoFileContent(memory, metadata.ContentType, metadata.FileName);
	}
}
