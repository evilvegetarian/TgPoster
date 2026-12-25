using Shared.Enums;
using Shared.Telegram;
using Shouldly;

namespace Shared.Tests.Telegram;

public sealed class BotSchedulePermissionsShould
{
	[Theory]
	[InlineData(BotScheduleRolePreset.Viewer)]
	[InlineData(BotScheduleRolePreset.Contributor)]
	[InlineData(BotScheduleRolePreset.Author)]
	[InlineData(BotScheduleRolePreset.Editor)]
	[InlineData(BotScheduleRolePreset.Manager)]
	public void RoundTripPresetDetection_ForAllBuiltInPresets(BotScheduleRolePreset preset)
	{
		var perms = BotSchedulePermissions.FromPreset(preset);

		perms.DetectPreset().ShouldBe(preset);
	}

	[Fact]
	public void DetectCustomPreset_WhenFlagsDoNotMatchBuiltInPreset()
	{
		var custom = BotSchedulePermissions.Editor with { CanEditPostTime = false };

		custom.DetectPreset().ShouldBe(BotScheduleRolePreset.Custom);
	}

	[Fact]
	public void ClearRequireModeration_WhenCanAddPostsIsFalse()
	{
		var raw = new BotSchedulePermissions { CanAddPosts = false, RequireModeration = true };

		var normalized = raw.Normalize();

		normalized.CanAddPosts.ShouldBeFalse();
		normalized.RequireModeration.ShouldBeFalse();
		normalized.DetectPreset().ShouldBe(BotScheduleRolePreset.Viewer);
	}

	[Fact]
	public void ThrowArgumentOutOfRange_WhenFromPresetCalledWithCustom()
	{
		Should.Throw<ArgumentOutOfRangeException>(() =>
			BotSchedulePermissions.FromPreset(BotScheduleRolePreset.Custom));
	}

	[Fact]
	public void GenerateUrlSafeTokenAndBuildDeepLinkWithinTelegramLimit()
	{
		var token = BotInviteLinkHelper.GenerateToken();
		var url = BotInviteLinkHelper.BuildInviteUrl("@my_poster_bot", token);

		token.Length.ShouldBe(24);
		(BotInviteLinkHelper.StartPrefix.Length + token.Length).ShouldBeLessThanOrEqualTo(64);
		url.ShouldBe($"https://t.me/my_poster_bot?start=inv_{token}");
	}

	[Theory]
	[InlineData("/start inv_AbC123_-xyz", true, "AbC123_-xyz")]
	[InlineData("/start@test_bot inv_TokenCase", true, "TokenCase")]
	[InlineData("/START inv_MixedCaseToken", true, "MixedCaseToken")]
	[InlineData("/start", false, "")]
	[InlineData("/start other_payload", false, "")]
	[InlineData("/start inv_", false, "")]
	[InlineData("/menu inv_abc", false, "")]
	[InlineData("обычный текст", false, "")]
	public void ExtractInviteToken_WhenStartCommandHasValidPrefix(string input, bool expectedOk, string expectedToken)
	{
		var ok = BotInviteLinkHelper.TryExtractInviteToken(input, out var token);

		ok.ShouldBe(expectedOk);
		token.ShouldBe(expectedToken);
	}
}
