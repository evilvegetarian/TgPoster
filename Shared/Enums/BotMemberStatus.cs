namespace Shared.Enums;

/// <summary>
/// Вычисляемый статус участника Telegram-бота
/// </summary>
public enum BotMemberStatus
{
	Active = 0,
	Suspended = 1,
	PendingInvite = 2,
	InviteExpired = 3
}
