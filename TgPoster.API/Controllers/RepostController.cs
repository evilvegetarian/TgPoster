using System.ComponentModel.DataAnnotations;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TgPoster.API.Common;
using TgPoster.API.Domain.UseCases.Messages.ListMessage;
using TgPoster.API.Domain.UseCases.Repost.AddDestinationsFromDiscover;
using TgPoster.API.Domain.UseCases.Repost.AddRepostDestination;
using TgPoster.API.Domain.UseCases.Repost.CreateRepostPromoItem;
using TgPoster.API.Domain.UseCases.Repost.CreateRepostSettings;
using TgPoster.API.Domain.UseCases.Repost.DeleteRepostDestination;
using TgPoster.API.Domain.UseCases.Repost.DeleteRepostDestinations;
using TgPoster.API.Domain.UseCases.Repost.DeleteRepostPromoItem;
using TgPoster.API.Domain.UseCases.Repost.DeleteRepostSettings;
using TgPoster.API.Domain.UseCases.Repost.GetRepostImportJob;
using TgPoster.API.Domain.UseCases.Repost.GetRepostLogsSummary;
using TgPoster.API.Domain.UseCases.Repost.GetRepostPromoFile;
using TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;
using TgPoster.API.Domain.UseCases.Repost.ListRepostLogs;
using TgPoster.API.Domain.UseCases.Repost.ListRepostSettings;
using TgPoster.API.Domain.UseCases.Repost.PurgeRepostDestinations;
using TgPoster.API.Domain.UseCases.Repost.RefreshDestinationInfo;
using TgPoster.API.Domain.UseCases.Repost.RestoreRepostDestination;
using TgPoster.API.Domain.UseCases.Repost.SetRepostDestinationsActive;
using TgPoster.API.Domain.UseCases.Repost.UpdateRepostDestination;
using TgPoster.API.Domain.UseCases.Repost.UpdateRepostPromoItem;
using TgPoster.API.Domain.UseCases.Repost.UpdateRepostSettings;
using TgPoster.API.Mapper;
using TgPoster.API.Models;

namespace TgPoster.API.Controllers;

/// <summary>
///     Контроллер для управления репостами сообщений.
/// </summary>
[Authorize]
[ApiController]
public sealed class RepostController(ISender sender) : ControllerBase
{
	/// <summary>
	///     Создание настроек репоста для расписания.
	/// </summary>
	/// <param name="request">Данные для создания настроек репоста</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Созданные настройки репоста</returns>
	[HttpPost(Routes.Repost.CreateSettings)]
	[ProducesResponseType(StatusCodes.Status201Created, Type = typeof(CreateRepostSettingsResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> CreateSettings(
		[FromBody] [Required] CreateRepostSettingsRequest request,
		CancellationToken ct
	)
	{
		var command = new CreateRepostSettingsCommand(
			request.ScheduleId,
			request.Name,
			request.TelegramSessionId,
			request.SourceMode,
			request.Destinations);

		var result = await sender.Send(command, ct);

		return CreatedAtAction(
			nameof(ListSettings),
			null,
			result);
	}

	/// <summary>
	///     Получение списка всех настроек репоста пользователя.
	/// </summary>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Список настроек репоста</returns>
	[HttpGet(Routes.Repost.ListSettings)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ListRepostSettingsResponse))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> ListSettings(CancellationToken ct)
	{
		var response = await sender.Send(new ListRepostSettingsQuery(), ct);
		return Ok(response);
	}

	/// <summary>
	///     Получение подробной информации о настройках репоста.
	/// </summary>
	/// <param name="id">ID настроек репоста</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Подробная информация о настройках репоста с каналами</returns>
	[HttpGet(Routes.Repost.GetSettings)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RepostSettingsResponse))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> GetSettings([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		var response = await sender.Send(new GetRepostSettingsQuery(id), ct);
		return Ok(response);
	}

	/// <summary>
	///     Удаление настроек репоста.
	/// </summary>
	/// <param name="id">ID настроек репоста</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>204 No Content при успешном удалении</returns>
	[HttpDelete(Routes.Repost.DeleteSettings)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> DeleteSettings([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		var command = new DeleteRepostSettingsCommand(id);
		await sender.Send(command, ct);

		return NoContent();
	}

	/// <summary>
	///     Обновление настроек репоста (рандомность, активность).
	/// </summary>
	/// <param name="id">ID настроек репоста</param>
	/// <param name="request">Данные для обновления</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>204 No Content при успешном обновлении</returns>
	[HttpPut(Routes.Repost.UpdateSettings)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> UpdateSettings(
		[FromRoute] [Required] Guid id,
		[FromBody] [Required] UpdateRepostSettingsRequest request,
		CancellationToken ct
	)
	{
		var command = new UpdateRepostSettingsCommand(
			id,
			request.IsActive,
			request.Name,
			request.ScheduleId,
			request.SourceMode,
			request.PoolIntervalMinMinutes,
			request.PoolIntervalMaxMinutes,
			request.PoolRepeatMode,
			request.PoolRepeatCooldownDays,
			request.ActiveHoursStart,
			request.ActiveHoursEnd,
			request.TimeZoneId,
			request.MaxSessionPostsPerDay,
			request.DefaultDelayMinSeconds,
			request.DefaultDelayMaxSeconds,
			request.DefaultRepostEveryNth,
			request.DefaultSkipProbability,
			request.DefaultMaxRepostsPerDay,
			request.DefaultDropAuthor,
			request.DefaultDropMediaCaptions,
			request.DefaultRemoveSignature,
			request.DefaultRemoveLinks,
			request.DefaultSourceModeOverride);

		await sender.Send(command, ct);

		return NoContent();
	}

	/// <summary>
	///     Добавление целевого канала для репоста.
	/// </summary>
	/// <param name="settingsId">ID настроек репоста</param>
	/// <param name="request">Данные целевого канала</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Добавленный целевой канал</returns>
	[HttpPost(Routes.Repost.AddDestination)]
	[ProducesResponseType(StatusCodes.Status201Created, Type = typeof(AddRepostDestinationResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> AddDestination(
		[FromRoute] [Required] Guid settingsId,
		[FromBody] [Required] AddRepostDestinationRequest request,
		CancellationToken ct
	)
	{
		var command = new AddRepostDestinationCommand(settingsId, request.ChatIdentifier);
		var result = await sender.Send(command, ct);

		return CreatedAtAction(
			nameof(ListSettings),
			null,
			result);
	}

	/// <summary>
	///     Массовое добавление целевых каналов из Discover. Каналы обрабатываются фоново по одному,
	///     прогресс опрашивается через GetImportJob.
	/// </summary>
	/// <param name="settingsId">ID настроек репоста</param>
	/// <param name="request">Выбранные каналы Discover</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Созданное задание: каналы в очереди и уже отбракованные по данным БД</returns>
	[HttpPost(Routes.Repost.AddDestinationsFromDiscover)]
	[ProducesResponseType(StatusCodes.Status202Accepted, Type = typeof(RepostImportJobResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> AddDestinationsFromDiscover(
		[FromRoute] [Required] Guid settingsId,
		[FromBody] [Required] AddDestinationsFromDiscoverRequest request,
		CancellationToken ct
	)
	{
		var command = new AddDestinationsFromDiscoverCommand(
			settingsId,
			request.DiscoveredChannelIds,
			request.AutoJoin);

		var result = await sender.Send(command, ct);

		return Accepted(result);
	}

	/// <summary>
	///     Массовое добавление в репост всех каналов Discover, подходящих под фильтр. Каналы обрабатываются
	///     фоново по одному, прогресс опрашивается через GetImportJob.
	/// </summary>
	/// <param name="settingsId">ID настроек репоста</param>
	/// <param name="request">Фильтр Discover, по которому отбираются каналы</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Созданное задание: каналы в очереди и уже отбракованные по данным БД</returns>
	[HttpPost(Routes.Repost.AddDestinationsFromDiscoverFilter)]
	[ProducesResponseType(StatusCodes.Status202Accepted, Type = typeof(RepostImportJobResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> AddDestinationsFromDiscoverByFilter(
		[FromRoute] [Required] Guid settingsId,
		[FromBody] [Required] AddDestinationsFromDiscoverFilterRequest request,
		CancellationToken ct
	)
	{
		var result = await sender.Send(request.ToDomain(settingsId), ct);

		return Accepted(result);
	}

	/// <summary>
	///     Состояние задания на массовое добавление целевых каналов.
	/// </summary>
	/// <param name="jobId">ID задания</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Прогресс задания и результат по каждому каналу</returns>
	[HttpGet(Routes.Repost.GetImportJob)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RepostImportJobResponse))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> GetImportJob(
		[FromRoute] [Required] Guid jobId,
		CancellationToken ct
	)
	{
		var result = await sender.Send(new GetRepostImportJobQuery(jobId), ct);

		return Ok(result);
	}

	/// <summary>
	///     Удаление целевого канала.
	/// </summary>
	/// <param name="id">ID целевого канала</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>204 No Content при успешном удалении</returns>
	[HttpDelete(Routes.Repost.DeleteDestination)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> DeleteDestination([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		var command = new DeleteRepostDestinationCommand(id);
		await sender.Send(command, ct);

		return NoContent();
	}

	/// <summary>
	///     Обновление статуса целевого канала (активен/неактивен).
	/// </summary>
	/// <param name="id">ID целевого канала</param>
	/// <param name="request">Данные для обновления</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>204 No Content при успешном обновлении</returns>
	[HttpPut(Routes.Repost.UpdateDestination)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> UpdateDestination(
		[FromRoute] [Required] Guid id,
		[FromBody] [Required] UpdateRepostDestinationRequest request,
		CancellationToken ct
	)
	{
		var command = new UpdateRepostDestinationCommand(
			id,
			request.IsActive,
			request.DelayMinSeconds,
			request.DelayMaxSeconds,
			request.RepostEveryNth,
			request.SkipProbability,
			request.MaxRepostsPerDay,
			request.DropAuthor,
			request.DropMediaCaptions,
			request.RemoveSignature,
			request.RemoveLinks,
			request.SourceModeOverride);
		await sender.Send(command, ct);

		return NoContent();
	}

	/// <summary>
	/// Массовое включение или выключение целевых каналов. При включении аккаунт не вступает в чаты:
	/// включаются только каналы, где он уже состоит и может отправлять сообщения и медиа
	/// </summary>
	/// <param name="settingsId"></param>
	/// <param name="request"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPut(Routes.Repost.SetDestinationsActive)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(SetRepostDestinationsActiveResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> SetDestinationsActive(
		[FromRoute] [Required] Guid settingsId,
		[FromBody] [Required] SetRepostDestinationsActiveRequest request,
		CancellationToken ct
	)
	{
		var command = new SetRepostDestinationsActiveCommand(settingsId, request.DestinationIds, request.IsActive);
		var response = await sender.Send(command, ct);

		return Ok(response);
	}

	/// <summary>
	/// Массовое удаление целевых каналов
	/// </summary>
	/// <param name="settingsId"></param>
	/// <param name="request"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPost(Routes.Repost.DeleteDestinations)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> DeleteDestinations(
		[FromRoute] [Required] Guid settingsId,
		[FromBody] [Required] DeleteRepostDestinationsRequest request,
		CancellationToken ct
	)
	{
		await sender.Send(new DeleteRepostDestinationsCommand(settingsId, request.DestinationIds), ct);

		return NoContent();
	}

	/// <summary>
	/// Удаление каналов насовсем: и из общего списка, и из списка банов и удалённых
	/// </summary>
	/// <param name="settingsId"></param>
	/// <param name="request"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPost(Routes.Repost.PurgeDestinations)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> PurgeDestinations(
		[FromRoute] [Required] Guid settingsId,
		[FromBody] [Required] DeleteRepostDestinationsRequest request,
		CancellationToken ct
	)
	{
		await sender.Send(new PurgeRepostDestinationsCommand(settingsId, request.DestinationIds), ct);

		return NoContent();
	}

	/// <summary>
	/// Возврат удалённого канала в общий список: возвращается выключенным, включение проверит доступ заново
	/// </summary>
	/// <param name="settingsId"></param>
	/// <param name="id"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPost(Routes.Repost.RestoreDestination)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> RestoreDestination(
		[FromRoute] [Required] Guid settingsId,
		[FromRoute] [Required] Guid id,
		CancellationToken ct
	)
	{
		await sender.Send(new RestoreRepostDestinationCommand(settingsId, id), ct);

		return NoContent();
	}

	/// <summary>
	///     Обновление информации о целевом канале из Telegram.
	/// </summary>
	/// <param name="id">ID целевого канала</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>204 No Content при успешном обновлении</returns>
	[HttpPost(Routes.Repost.RefreshDestination)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> RefreshDestination([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		await sender.Send(new RefreshDestinationInfoCommand(id), ct);
		return NoContent();
	}

	/// <summary>
	///     Журнал репостов: куда репостили каждое сообщение и чем это закончилось.
	/// </summary>
	/// <param name="request">Фильтры и параметры пагинации</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Страница записей журнала репостов</returns>
	[HttpGet(Routes.Repost.ListLogs)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(PagedResponse<RepostLogDto>))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> ListLogs([FromQuery] ListRepostLogsRequest request, CancellationToken ct)
	{
		var response = await sender.Send(request.ToDomain(), ct);
		return Ok(response);
	}

	/// <summary>
	///     Сводка по журналу репостов: сколько дошло, сколько пропущено и по каким причинам.
	/// </summary>
	/// <param name="request">Фильтры выборки</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Количество записей по статусам и разбивка по причинам</returns>
	[HttpGet(Routes.Repost.LogsSummary)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RepostLogsSummaryResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> GetLogsSummary([FromQuery] RepostLogsSummaryRequest request, CancellationToken ct)
	{
		var response = await sender.Send(request.ToDomain(), ct);
		return Ok(response);
	}

	/// <summary>
	/// Загрузка нового креатива (фото/видео/альбом и варианты подписи) в пул медиа кампании
	/// </summary>
	/// <param name="settingsId"></param>
	/// <param name="request"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPost(Routes.Repost.CreatePromoItem)]
	[Consumes("multipart/form-data")]
	[ProducesResponseType(StatusCodes.Status201Created, Type = typeof(RepostPromoItemDto))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> CreatePromoItem(
		[FromRoute] [Required] Guid settingsId,
		[FromForm] CreateRepostPromoItemRequest request,
		CancellationToken ct
	)
	{
		var command = new CreateRepostPromoItemCommand(settingsId, request.CaptionVariants, request.Files);
		var response = await sender.Send(command, ct);
		return StatusCode(StatusCodes.Status201Created, response);
	}

	/// <summary>
	/// Обновление активности и вариантов подписи креатива пула медиа
	/// </summary>
	/// <param name="id"></param>
	/// <param name="request"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPut(Routes.Repost.UpdatePromoItem)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> UpdatePromoItem(
		[FromRoute] [Required] Guid id,
		[FromBody] [Required] UpdateRepostPromoItemRequest request,
		CancellationToken ct
	)
	{
		await sender.Send(new UpdateRepostPromoItemCommand(
			id,
			request.IsActive,
			request.CaptionVariants,
			request.ResetRepeatHistory), ct);
		return NoContent();
	}

	/// <summary>
	/// Удаление креатива пула медиа и его файлов из S3
	/// </summary>
	/// <param name="id"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpDelete(Routes.Repost.DeletePromoItem)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> DeletePromoItem([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		await sender.Send(new DeleteRepostPromoItemCommand(id), ct);
		return NoContent();
	}

	/// <summary>
	/// Получение файла креатива из S3 по подписанному токену или авторизации владельца
	/// </summary>
	/// <param name="fileId"></param>
	/// <param name="token"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpGet(Routes.Repost.GetPromoFile)]
	[AllowAnonymous]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FileStreamResult))]
	[ProducesResponseType(StatusCodes.Status401Unauthorized, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> GetPromoFile(
		[FromRoute] [Required] Guid fileId,
		[FromQuery] string? token,
		CancellationToken ct
	)
	{
		var file = await sender.Send(new GetRepostPromoFileQuery(fileId, token), ct);
		return File(file.Stream, file.ContentType, enableRangeProcessing: true);
	}
}
