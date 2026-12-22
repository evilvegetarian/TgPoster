using System.ComponentModel.DataAnnotations;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TgPoster.API.Common;
using TgPoster.API.Domain.UseCases.Messages.ApproveMessages;
using TgPoster.API.Domain.UseCases.Messages.CreateMessage;
using TgPoster.API.Domain.UseCases.Messages.CreateMessagesFromFiles;
using TgPoster.API.Domain.UseCases.Messages.DeleteFileMessage;
using TgPoster.API.Domain.UseCases.Messages.DeleteMessages;
using TgPoster.API.Domain.UseCases.Messages.DeletePublishedMessage;
using TgPoster.API.Domain.UseCases.Messages.EditMessage;
using TgPoster.API.Domain.UseCases.Messages.GenerateAiContent;
using TgPoster.API.Domain.UseCases.Messages.GetMessageById;
using TgPoster.API.Domain.UseCases.Messages.GetTime;
using TgPoster.API.Domain.UseCases.Messages.ListMessage;
using TgPoster.API.Domain.UseCases.Messages.LoadFilesMessage;
using TgPoster.API.Domain.UseCases.Messages.PreviewAiContent;
using TgPoster.API.Domain.UseCases.Messages.RetryCrossPost;
using TgPoster.API.Domain.UseCases.Messages.RetryMessages;
using TgPoster.API.Domain.UseCases.Messages.ShuffleMessages;
using TgPoster.API.Domain.UseCases.Messages.UpdateAllTime;
using TgPoster.API.Mapper;
using TgPoster.API.Models;

namespace TgPoster.API.Controllers;

/// <summary>
///     Контроллер для сообщений
/// </summary>
/// <param name="sender"></param>
[Authorize]
[ApiController]
public class MessageController(ISender sender) : ControllerBase
{
	/// <summary>
	///     Создает сообщения из файлов, один файл = одно сообщение.
	/// </summary>
	/// <param name="request">Данные с идентификатором расписания и списком файлов</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpPost(Routes.Message.CreateMessagesFromFiles)]
	[Consumes("multipart/form-data")]
	[ProducesResponseType(StatusCodes.Status201Created)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> CreateMessagesFromFiles(
		[FromForm] CreateMessagesFromFilesRequest request,
		CancellationToken ct
	)
	{
		await sender.Send(new CreateMessagesFromFilesCommand(request.ScheduleId, request.Files), ct);
		return Created();
	}

	/// <summary>
	///     Получение списка сообщений c пагинацией.
	/// </summary>
	/// <param name="request"></param>
	/// <param name="ct">Токен отмены.</param>
	/// <returns>Пагинированный список сообщений.</returns>
	[HttpGet(Routes.Message.List)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(PagedResponse<MessageResponse>))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> List([FromQuery] ListMessagesRequest request, CancellationToken ct)
	{
		var response = await sender.Send(request.ToDomain(), ct);
		return Ok(response);
	}

	/// <summary>
	///     Получение сообщения по Id
	/// </summary>
	/// <param name="id">Идентификатор сообщения</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Данные сообщения с указанным идентификатором</returns>
	[HttpGet(Routes.Message.Get)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MessageResponse))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Get([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		var response = await sender.Send(new GetMessageQuery(id), ct);
		return Ok(response);
	}

	/// <summary>
	///     Создание сообщения
	/// </summary>
	/// <param name="request">Данные для создания сообщения (расписание, время публикации, текст, файлы)</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Ответ с данными созданного сообщения</returns>
	[HttpPost(Routes.Message.Create)]
	[Consumes("multipart/form-data")]
	[ProducesResponseType(StatusCodes.Status201Created, Type = typeof(CreateMessageResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Create([FromForm] CreateMessageRequest request, CancellationToken ct)
	{
		var response = await sender.Send(new CreateMessageCommand(
				request.ScheduleId,
				request.TimePosting,
				request.TextMessage,
				request.Files,
				request.CrossPostEnabled ?? true,
				request.CrossPostFormat.ToCrossPostFormat()),
			ct);
		return Created(Routes.Message.Create, response);
	}

	/// <summary>
	///     Изменения сообщения
	/// </summary>
	/// <param name="id">Идентификатор сообщения для обновления</param>
	/// <param name="request">Данные для обновления сообщения (расписание, время публикации, текст, файлы)</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpPut(Routes.Message.Update)]
	[Consumes("multipart/form-data")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Update(
		[FromRoute] [Required] Guid id,
		[FromForm] EditMessageRequest request,
		CancellationToken ct
	)
	{
		await sender.Send(new EditMessageCommand(
				id,
				request.ScheduleId,
				request.TimePosting,
				request.TextMessage,
				request.OldFiles,
				request.NewFiles,
				request.CrossPostEnabled,
				request.CrossPostFormat,
				request.TranslatedText),
			ct);
		return NoContent();
	}

	/// <summary>
	///     Удалить файл сообщения
	/// </summary>
	/// <param name="id">Идентификатор сообщения</param>
	/// <param name="fileId">Идентификатор файла для удаления</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpDelete(Routes.Message.DeleteFileMessage)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> DeleteFileMessage(
		[FromRoute] [Required] Guid id,
		[FromRoute] [Required] Guid fileId,
		CancellationToken ct
	)
	{
		await sender.Send(new DeleteFileMessageCommand(id, fileId), ct);
		return NoContent();
	}

	/// <summary>
	///     Загрузить файлы сообщения
	/// </summary>
	/// <param name="id">Идентификатор сообщения</param>
	/// <param name="files">Список файлов для загрузки</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpPatch(Routes.Message.LoadFiles)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> LoadFiles(
		[FromRoute] [Required] Guid id,
		[FromBody] [Required] List<IFormFile> files,
		CancellationToken ct
	)
	{
		await sender.Send(new LoadFilesMessageCommand(id, files), ct);
		return NoContent();
	}

	/// <summary>
	///     Подтверждение сообщений
	/// </summary>
	/// <param name="request">Данные с идентификаторами сообщений для подтверждения</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpPatch(Routes.Message.ApproveMessages)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> ApproveMessages(
		[FromBody] [Required] ApproveMessagesRequest request,
		CancellationToken ct
	)
	{
		await sender.Send(new ApproveMessagesCommand(request.MessagesIds), ct);
		return NoContent();
	}

	/// <summary>
	///     Удалить сообщения
	/// </summary>
	/// <param name="ids">Список идентификаторов сообщений для удаления</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpDelete(Routes.Message.Delete)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> DeleteMessages([FromBody] [Required] List<Guid> ids, CancellationToken ct)
	{
		await sender.Send(new DeleteMessagesCommand(ids), ct);
		return NoContent();
	}

	/// <summary>
	///     Получить ближайшее подходящее время постинга
	/// </summary>
	/// <param name="scheduleId">Идентификатор расписания</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Ответ с ближайшим доступным временем для публикации</returns>
	[HttpGet(Routes.Message.GetTime)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(GetTimeResponse))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> GetTime([FromRoute] [Required] Guid scheduleId, CancellationToken ct)
	{
		var response = await sender.Send(new GetTimeCommand(scheduleId), ct);
		return Ok(response);
	}

	/// <summary>
	///     Создать контент для сообщения
	/// </summary>
	/// <param name="messageId">Идентификатор сообщения</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Ответ с сгенерированным AI контентом для сообщения</returns>
	[HttpGet(Routes.Message.GenerateAiContent)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(GenerateAiContentResponse))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> GenerateAiContent([FromRoute] [Required] Guid messageId, CancellationToken ct)
	{
		var response = await sender.Send(new GenerateAiContentCommand(messageId), ct);
		return Ok(response);
	}

	/// <summary>
	/// Сгенерировать текст или подпись поста по теме, черновику и медиафайлам
	/// </summary>
	/// <param name="request"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPost(Routes.Message.PreviewAiContent)]
	[Consumes("multipart/form-data")]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(GenerateAiContentResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> PreviewAiContent([FromForm] PreviewAiContentRequest request, CancellationToken ct)
	{
		var response = await sender.Send(
			new PreviewAiContentCommand(
				request.ScheduleId,
				request.TextMessage,
				request.Topic,
				request.MessageId,
				request.ExistingFileIds ?? [],
				request.Files ?? []),
			ct);
		return Ok(response);
	}

	/// <summary>
	///     Обновляет время для всех постов.
	///     Использовать при добавлние дат в расписании.
	/// </summary>
	/// <param name="scheduleId">Идентификатор расписания</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpPut(Routes.Message.UpdateAllTime)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> UpdateAllTime([Required] [FromRoute] Guid scheduleId, CancellationToken ct)
	{
		await sender.Send(new UpdateAllTimeCommand(scheduleId), ct);
		return NoContent();
	}

	/// <summary>
	///     Перетасовать сообщения расписания.
	///     Набор времён публикации остаётся прежним, но привязка сообщений к слотам меняется случайно.
	/// </summary>
	/// <param name="scheduleId">Идентификатор расписания</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpPost(Routes.Message.Shuffle)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Shuffle([FromRoute] [Required] Guid scheduleId, CancellationToken ct)
	{
		await sender.Send(new ShuffleMessagesCommand(scheduleId), ct);
		return NoContent();
	}

	/// <summary>
	///     Повторить неудавшийся или пропущенный кросс-пост
	/// </summary>
	/// <param name="id">Идентификатор сообщения</param>
	/// <param name="crossPostId">Идентификатор кросс-поста</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpPost(Routes.Message.RetryCrossPost)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> RetryCrossPost(
		[FromRoute] [Required] Guid id,
		[FromRoute] [Required] Guid crossPostId,
		CancellationToken ct
	)
	{
		await sender.Send(new RetryCrossPostCommand(id, crossPostId), ct);
		return NoContent();
	}

	/// <summary>
	/// Повторить отправку упавших постов: сейчас или в ближайшие свободные слоты расписания
	/// </summary>
	/// <param name="request"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPost(Routes.Message.Retry)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RetryMessagesResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Retry([FromBody] [Required] RetryMessagesRequest request, CancellationToken ct)
	{
		var response = await sender.Send(new RetryMessagesCommand(request.Ids, request.Mode), ct);
		return Ok(response);
	}

	/// <summary>
	/// Удалить опубликованный пост из канала и из списка постов. Telegram даёт это сделать в течение 48 часов
	/// </summary>
	/// <param name="id"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpDelete(Routes.Message.DeleteFromChannel)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> DeleteFromChannel([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		await sender.Send(new DeletePublishedMessageCommand(id), ct);
		return NoContent();
	}
}