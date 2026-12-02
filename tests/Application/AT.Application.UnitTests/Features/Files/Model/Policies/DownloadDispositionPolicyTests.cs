using System.Net.Http.Headers;
using AppTemplate.Application.Features.Files.Model.Policies;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.Files.Model.Policies;

public sealed class DownloadDispositionPolicyTests
{
    [Theory]
    [InlineData("rapport \"final\" été.pdf")]
    [InlineData("報告書; filename=evil.html")]
    [InlineData("it's 100% \\ done.txt")]
    public void TheNameRoundTripsThroughAHeaderParser(string fileName)
    {
        var parsed = ContentDispositionHeaderValue.Parse(DownloadDispositionPolicy.AttachmentFor(fileName));

        parsed.DispositionType.ShouldBe("attachment");
        parsed.FileNameStar.ShouldBe(fileName);
        parsed.FileName!.Trim('"').ShouldAllBe(character => char.IsAscii(character));
    }
}
