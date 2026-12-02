using Shouldly;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.Tests.BotInbox;

public sealed class BotCallbackCodecShould
{
	[Fact]
	public void EncodeAndDecodeGuidAsCompactUrlSafeString()
	{
		var id = Guid.Parse("a1b2c3d4-e5f6-4789-abcd-ef0123456789");

		var encoded = BotCallbackCodec.EncodeGuid(id);

		encoded.Length.ShouldBe(22);
		encoded.ShouldNotContain(":");
		encoded.ShouldNotContain("+");
		encoded.ShouldNotContain("/");
		encoded.ShouldNotContain("=");
		BotCallbackCodec.TryDecodeGuid(encoded, out var decoded).ShouldBeTrue();
		decoded.ShouldBe(id);
	}

	[Fact]
	public void DecodeLegacyHexNFormat_WhenPassedToTryDecodeGuid()
	{
		var id = Guid.NewGuid();
		var hexN = id.ToString("N");

		BotCallbackCodec.TryDecodeGuid(hexN, out var decoded).ShouldBeTrue();
		decoded.ShouldBe(id);
	}

	[Fact]
	public void BuildAndParseWithMultipleArgumentsIncludingTwoGuids()
	{
		var first = Guid.NewGuid();
		var second = Guid.NewGuid();

		var raw = BotCallbackCodec.Build("po", "sel", BotCallbackCodec.EncodeGuid(first), BotCallbackCodec.EncodeGuid(second), "1");

		raw.Length.ShouldBeLessThanOrEqualTo(BotCallbackCodec.MaxBytes);
		BotCallbackCodec.TryParse(raw, out var data).ShouldBeTrue();
		data.Route.ShouldBe("po");
		data.Action.ShouldBe("sel");
		data.TryGetGuidArg(0, out var parsedFirst).ShouldBeTrue();
		data.TryGetGuidArg(1, out var parsedSecond).ShouldBeTrue();
		data.TryGetIntArg(2, out var parsedPage).ShouldBeTrue();
		parsedFirst.ShouldBe(first);
		parsedSecond.ShouldBe(second);
		parsedPage.ShouldBe(1);
	}

	[Fact]
	public void ParseNoopMarker()
	{
		BotCallbackCodec.TryParse(BotCallbackCodec.Noop, out var data).ShouldBeTrue();
		data.Route.ShouldBe(BotCallbackCodec.Noop);
		data.Action.ShouldBeEmpty();
		data.Args.ShouldBeEmpty();
	}

	[Fact]
	public void ThrowInvalidOperationException_WhenBuiltCallbackExceeds64Bytes()
	{
		var tooLongArg = new string('x', 60);

		Should.Throw<InvalidOperationException>(() =>
			BotCallbackCodec.Build("hm", "open", tooLongArg));
	}
}
