using System.ComponentModel.DataAnnotations;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TgPoster.API.Common;
using TgPoster.API.Domain.UseCases.TelegramBotMembers;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.CreateTelegramBotMember;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.DeleteTelegramBotMember;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.ListTelegramBotMembers;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.RegenerateTelegramBotMemberInvite;
using TgPoster.API.Domain.UseCases.TelegramBotMembers.UpdateTelegramBotMember;
using TgPoster.API.Models;

namespace TgPoster.API.Controllers;

/// <summary>
/// Управление участниками Telegram-бота и их правами доступа
/// </summary>
[Authorize]
[ApiController]
[Tags("TelegramBotMember")]
public class TelegramBotMemberController(ISender sender) : ControllerBase
{
	/// <summary>
	/// Получение списка участников бота
	/// </summary>
	[HttpGet(Routes.TelegramBotMember.List)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(TelegramBotMemberListResponse))]
	[ProducesResponseType(StatusCodes.Status401Unauthorized, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> List([FromRoute] [Required] Guid botId, CancellationToken ct)
	{
		var response = await sender.Send(new ListTelegramBotMembersQuery(botId), ct);
		return Ok(response);
	}

	/// <summary>
	/// Добавление участника бота по одноразовой инвайт-ссылке или Telegram ID
	/// </summary>
	[HttpPost(Routes.TelegramBotMember.Create)]
	[ProducesResponseType(StatusCodes.Status201Created, Type = typeof(TelegramBotMemberResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status401Unauthorized, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Create(
		[FromRoute] [Required] Guid botId,
		[FromBody] [Required] CreateTelegramBotMemberRequest request,
		CancellationToken ct
	)
	{
		var command = new CreateTelegramBotMemberCommand(
			botId,
			request.DisplayName,
			request.ChatId,
			request.RepostPoolAccess,
			request.Schedules.Select(s => s.ToInput()).ToList());

		var response = await sender.Send(command, ct);
		return Created(Routes.TelegramBotMember.Create, response);
	}

	/// <summary>
	/// Обновление статуса, настроек и прав участника бота
	/// </summary>
	[HttpPut(Routes.TelegramBotMember.Update)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(TelegramBotMemberResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status401Unauthorized, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Update(
		[FromRoute] [Required] Guid botId,
		[FromRoute] [Required] Guid id,
		[FromBody] [Required] UpdateTelegramBotMemberRequest request,
		CancellationToken ct
	)
	{
		var command = new UpdateTelegramBotMemberCommand(
			botId,
			id,
			request.DisplayName,
			request.IsActive,
			request.RepostPoolAccess,
			request.Schedules.Select(s => s.ToInput()).ToList());

		var response = await sender.Send(command, ct);
		return Ok(response);
	}

	/// <summary>
	/// Перевыпуск одноразовой ссылки-приглашения участника
	/// </summary>
	[HttpPost(Routes.TelegramBotMember.RegenerateInvite)]
	[ProducesResponseType(StatusCodes.Status200OK, Type = typeof(TelegramBotMemberResponse))]
	[ProducesResponseType(StatusCodes.Status400BadRequest, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status401Unauthorized, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> RegenerateInvite(
		[FromRoute] [Required] Guid botId,
		[FromRoute] [Required] Guid id,
		[FromBody] RegenerateTelegramBotMemberInviteRequest? request,
		CancellationToken ct
	)
	{
		var command = new RegenerateTelegramBotMemberInviteCommand(
			botId,
			id,
			request?.ResetTelegramBinding ?? false);

		var response = await sender.Send(command, ct);
		return Ok(response);
	}

	/// <summary>
	/// Удаление участника бота
	/// </summary>
	[HttpDelete(Routes.TelegramBotMember.Delete)]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType(StatusCodes.Status401Unauthorized, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status404NotFound, Type = typeof(ProblemDetails))]
	[ProducesResponseType(StatusCodes.Status500InternalServerError, Type = typeof(ProblemDetails))]
	public async Task<IActionResult> Delete(
		[FromRoute] [Required] Guid botId,
		[FromRoute] [Required] Guid id,
		CancellationToken ct
	)
	{
		await sender.Send(new DeleteTelegramBotMemberCommand(botId, id), ct);
		return NoContent();
	}
}
