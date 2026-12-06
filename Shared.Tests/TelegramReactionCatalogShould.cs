using Shared.Enums;
using Shared.Utilities;
using Shouldly;

namespace Shared.Tests;

public sealed class TelegramReactionCatalogShould
{
	[Fact]
	public void Contain73UniqueCanonicalReactions_WithPopularAsPrefix()
	{
		TelegramReactionCatalog.Popular.Count.ShouldBe(16);
		TelegramReactionCatalog.Other.Count.ShouldBe(57);
		TelegramReactionCatalog.All.Count.ShouldBe(73);
		TelegramReactionCatalog.All.Distinct(StringComparer.Ordinal).Count().ShouldBe(73);
		TelegramReactionCatalog.All.ShouldAllBe(x => !x.Contains('\uFE0F'));
		TelegramReactionCatalog.All.Take(16).ShouldBe(TelegramReactionCatalog.Popular);
	}

	[Theory]
	[InlineData("❤️", "❤")]
	[InlineData("⚡️", "⚡")]
	[InlineData("🤷‍♂️", "🤷‍♂")]
	[InlineData("🤷‍♀️", "🤷‍♀")]
	[InlineData(" 👍 ", "👍")]
	[InlineData("❤️‍🔥", "❤‍🔥")]
	public void NormalizeValidEmojiVariants(string raw, string expected)
	{
		var ok = TelegramReactionCatalog.TryNormalize(raw, out var normalized);

		ok.ShouldBeTrue();
		normalized.ShouldBe(expected);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("not-an-emoji")]
	[InlineData("✅")]
	public void RejectUnsupportedEmoji(string? raw)
	{
		var ok = TelegramReactionCatalog.TryNormalize(raw, out var normalized);

		ok.ShouldBeFalse();
		normalized.ShouldBeEmpty();
	}

	[Fact]
	public void DeduplicateAndNormalizeList()
	{
		var ok = TelegramReactionCatalog.TryNormalizeList(["❤️", "❤", " 👍 ", "❤️‍🔥"], out var normalized,
			out var invalid);

		ok.ShouldBeTrue();
		invalid.ShouldBeNull();
		normalized.ShouldBe(["❤", "👍", "❤‍🔥"]);
	}

	[Fact]
	public void ReturnInvalidEmoji_WhenListContainsUnsupportedItem()
	{
		var ok = TelegramReactionCatalog.TryNormalizeList(["👍", "❌"], out var normalized, out var invalid);

		ok.ShouldBeFalse();
		invalid.ShouldBe("❌");
		normalized.ShouldBeEmpty();
	}

	[Fact]
	public void PickExpectedReactionForEachMode()
	{
		TelegramReactionCatalog.PickReaction(ScheduleReactionMode.Off, ["👍"]).ShouldBeNull();
		TelegramReactionCatalog.PickReaction(ScheduleReactionMode.Selected, []).ShouldBeNull();
		TelegramReactionCatalog.PickReaction(ScheduleReactionMode.Selected, null).ShouldBeNull();
		TelegramReactionCatalog.PickReaction(ScheduleReactionMode.Selected, ["👍"]).ShouldBe("👍");

		var selected = TelegramReactionCatalog.PickReaction(ScheduleReactionMode.Selected, ["👍", "🔥"], new Random(1));
		new[] { "👍", "🔥" }.ShouldContain(selected!);

		var rnd = TelegramReactionCatalog.PickReaction(ScheduleReactionMode.Random, null, new Random(1));
		TelegramReactionCatalog.All.ShouldContain(rnd!);
	}

	[Fact]
	public void FormatCanonicalEmojiForDisplayAndRoundTripBack()
	{
		foreach (var canonical in TelegramReactionCatalog.All)
		{
			var display = TelegramReactionCatalog.FormatForDisplay(canonical);
			var ok = TelegramReactionCatalog.TryNormalize(display, out var back);

			ok.ShouldBeTrue();
			back.ShouldBe(canonical);
		}
	}
}
