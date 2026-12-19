namespace TgPoster.API.Domain.UseCases.Repost.DeleteRepostPromoItem;

public interface IDeleteRepostPromoItemStorage
{
	/// <summary>
	/// Возвращает S3-ключи файлов креатива, если он принадлежит пользователю (null — не найден)
	/// </summary>
	/// <param name="id"></param>
	/// <param name="userId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<List<string>?> GetFileS3KeysAsync(Guid id, Guid userId, CancellationToken ct);

	/// <summary>
	/// Мягко удаляет креатив пула из БД
	/// </summary>
	/// <param name="id"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task DeleteAsync(Guid id, CancellationToken ct);
}
