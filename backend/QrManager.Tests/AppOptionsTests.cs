using QrManager.Application.Common.Models;

namespace QrManager.Tests;

public sealed class AppOptionsTests
{
    [Theory]
    [InlineData("https://qr.antonysoft.com/r", true)]
    [InlineData("http://qr.antonysoft.com/r", false)]
    [InlineData("http://localhost:5280/r", false)]
    [InlineData("https://localhost/r", false)]
    [InlineData("https://192.168.1.20/r", false)]
    [InlineData("qr.antonysoft.com/r", false)]
    [InlineData("", false)]
    public void Only_a_public_https_address_may_be_printed(string address, bool expected) =>
        Assert.Equal(expected, new AppOptions { ShortLinkBaseUrl = address }.HasPublicShortLink);

    [Fact]
    public void Short_links_keep_the_printed_form() =>
        Assert.Equal("https://qr.antonysoft.com/r/AbC123xy", new AppOptions { ShortLinkBaseUrl = "https://qr.antonysoft.com/r/" }.ShortLink("AbC123xy"));
}
