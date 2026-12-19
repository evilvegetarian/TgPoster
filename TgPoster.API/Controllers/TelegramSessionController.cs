using System.ComponentModel.DataAnnotations;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TgPoster.API.Common;
using TgPoster.API.Domain.UseCases.TelegramSessions.CreateTelegramSession;
using TgPoster.API.Domain.UseCases.TelegramSessions.DeleteTelegramAvatar;
using TgPoster.API.Domain.UseCases.TelegramSessions.DeleteTelegramSession;
using TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;
using TgPoster.API.Domain.UseCases.TelegramSessions.ImportTelegramSession;
using TgPoster.API.Domain.UseCases.TelegramSessions.ListTelegramSessions;
using TgPoster.API.Domain.UseCases.TelegramSessions.SendPassword;
using TgPoster.API.Domain.UseCases.TelegramSessions.StartAuth;
using TgPoster.API.Domain.UseCases.TelegramSessions.UpdateTelegramProfile;
using TgPoster.API.Domain.UseCases.TelegramSessions.UpdateTelegramSession;
using TgPoster.API.Domain.UseCases.TelegramSessions.UploadTelegramAvatar;
using TgPoster.API.Domain.UseCases.TelegramSessions.VerifyCode;
using TgPoster.API.Models;

namespace TgPoster.API.Controllers;

/// <summary>
///     Управление Telegram сессиями
/// </summary>
[Authorize]
[ApiController]
public class TelegramSessionController(ISender sender) : ControllerBase
{
	/// <summary>
	///     Добавление Telegram сессии
	/// </summary>
	/// <param name="request">Данные для создания сессии (ApiId, ApiHash, PhoneNumber)</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Ответ с данными созданной Telegram сессии</returns>
	[HttpPost(Routes.TelegramSession.Create)]
	[ProducesResponseType(StatusCodes.Status201Created, Type = typeof(CreateTelegramSessionResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Create(
		[FromBody] [Required] CreateTelegramSessionRequest request,
		CancellationToken ct
	)
	{
		var response = await sender.Send(
			new CreateTelegramSessionCommand(request.ApiId, request.ApiHash, request.PhoneNumber, request.Name,
				request.ProxyId, request.NotificationBotId, request.CredentialsSessionId), ct);
		return Created(Routes.TelegramSession.Create, response);
	}

	/// <summary>
	///     Импорт Telegram сессии из файла
	/// </summary>
	/// <param name="request">Данные для импорта (ApiId, ApiHash, файл сессии)</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Ответ с данными импортированной Telegram сессии</returns>
	[HttpPost(Routes.TelegramSession.Import)]
	[ProducesResponseType(StatusCodes.Status201Created, Type = typeof(ImportTelegramSessionResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Import(
		[FromForm] [Required] ImportTelegramSessionRequest request,
		CancellationToken ct
	)
	{
		var response = await sender.Send(
			new ImportTelegramSessionCommand(request.ApiId, request.ApiHash, request.SessionFile, request.Name,
				request.NotificationBotId, request.CredentialsSessionId), ct);
		return Created(Routes.TelegramSession.Import, response);
	}

	/// <summary>
	///     Обновление Telegram сессии
	/// </summary>
	/// <param name="id">Идентификатор сессии для обновления</param>
	/// <param name="request">Данные для обновления сессии (имя и статус активности)</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpPut(Routes.TelegramSession.Update)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Update(
		[FromRoute] [Required] Guid id,
		[FromBody] [Required] UpdateTelegramSessionRequest request,
		CancellationToken ct
	)
	{
		await sender.Send(
			new UpdateTelegramSessionCommand(id, request.Name, request.IsActive, request.ProxyId,
				request.NotificationBotId), ct);
		return NoContent();
	}

	/// <summary>
	///     Получение всех Telegram сессий пользователя
	/// </summary>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Список всех Telegram сессий текущего пользователя</returns>
	[HttpGet(Routes.TelegramSession.List)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(TelegramSessionListResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> List(CancellationToken ct)
	{
		var response = await sender.Send(new ListTelegramSessionsQuery(), ct);
		return Ok(response);
	}

	/// <summary>
	///     Удаление Telegram сессии
	/// </summary>
	/// <param name="id">Идентификатор сессии для удаления</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат выполнения операции</returns>
	[HttpDelete(Routes.TelegramSession.Delete)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Delete([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		await sender.Send(new DeleteTelegramSessionCommand(id), ct);
		return NoContent();
	}

	/// <summary>
	///     Начать авторизацию Telegram сессии (отправка кода)
	/// </summary>
	/// <param name="id">Идентификатор сессии</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Статус отправки кода</returns>
	[HttpPost(Routes.TelegramSession.StartAuth)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(StartAuthResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> StartAuth([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		var response = await sender.Send(new StartAuthCommand(id), ct);
		return Ok(response);
	}

	/// <summary>
	///     Проверка кода верификации
	/// </summary>
	/// <param name="id">Идентификатор сессии</param>
	/// <param name="request">Код верификации из Telegram</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат проверки кода</returns>
	[HttpPost(Routes.TelegramSession.VerifyCode)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(VerifyCodeResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> VerifyCode(
		[FromRoute] [Required] Guid id,
		[FromBody] [Required] VerifyCodeRequest request,
		CancellationToken ct
	)
	{
		var response = await sender.Send(new VerifyCodeCommand(id, request.Code), ct);
		return Ok(response);
	}

	/// <summary>
	///     Отправка пароля двухфакторной аутентификации
	/// </summary>
	/// <param name="id">Идентификатор сессии</param>
	/// <param name="request">Пароль 2FA</param>
	/// <param name="ct">Токен отмены операции</param>
	/// <returns>Результат проверки пароля</returns>
	[HttpPost(Routes.TelegramSession.SendPassword)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(SendPasswordResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> SendPassword(
		[FromRoute] [Required] Guid id,
		[FromBody] [Required] SendPasswordRequest request,
		CancellationToken ct
	)
	{
		var response = await sender.Send(new SendPasswordCommand(id, request.Password), ct);
		return Ok(response);
	}

	/// <summary>
	/// Получение текущего профиля Telegram-аккаунта
	/// </summary>
	/// <param name="id"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpGet(Routes.TelegramSession.Profile)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(TelegramProfileResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> GetProfile([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		var response = await sender.Send(new GetTelegramProfileQuery(id), ct);
		return Ok(response);
	}

	/// <summary>
	/// Обновление имени, фамилии, описания «О себе» и личного канала Telegram-аккаунта
	/// </summary>
	/// <param name="id"></param>
	/// <param name="request"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPut(Routes.TelegramSession.Profile)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(TelegramProfileResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> UpdateProfile(
		[FromRoute] [Required] Guid id,
		[FromBody] [Required] UpdateTelegramProfileRequest request,
		CancellationToken ct
	)
	{
		var response = await sender.Send(
			new UpdateTelegramProfileCommand(
				id,
				request.FirstName,
				request.LastName,
				request.Bio,
				request.PersonalChannelId),
			ct);
		return Ok(response);
	}

	/// <summary>
	/// Загрузка новой аватарки профиля Telegram-аккаунта
	/// </summary>
	/// <param name="id"></param>
	/// <param name="request"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpPost(Routes.TelegramSession.ProfileAvatar)]
	[Consumes("multipart/form-data")]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(TelegramProfileResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> UploadAvatar(
		[FromRoute] [Required] Guid id,
		[FromForm] [Required] UploadTelegramAvatarRequest request,
		CancellationToken ct
	)
	{
		var response = await sender.Send(new UploadTelegramAvatarCommand(id, request.File), ct);
		return Ok(response);
	}

	/// <summary>
	/// Удаление текущей аватарки профиля Telegram-аккаунта
	/// </summary>
	/// <param name="id"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	[HttpDelete(Routes.TelegramSession.ProfileAvatar)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(TelegramProfileResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> DeleteAvatar([FromRoute] [Required] Guid id, CancellationToken ct)
	{
		var response = await sender.Send(new DeleteTelegramAvatarCommand(id), ct);
		return Ok(response);
	}
}