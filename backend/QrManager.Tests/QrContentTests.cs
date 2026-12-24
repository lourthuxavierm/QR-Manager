using QrManager.Application.Common.Exceptions;
using QrManager.Application.Services.Analytics;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.QrCodes;
using QrManager.Domain.Enums;

namespace QrManager.Tests;

public sealed class QrContentTests
{
    private static string Build(QrType type, params (string Key, string? Value)[] fields) => QrContent.Build(type, fields.ToDictionary(f => f.Key, f => f.Value));

    [Fact]
    public void Each_type_uses_the_text_scanner_apps_expect()
    {
        Assert.Equal("https://example.com/", Build(QrType.Url, ("url", "example.com")));
        Assert.Equal("tel:+919876543210", Build(QrType.Phone, ("phone", "+91 98765 43210")));
        Assert.Equal("SMSTO:+919876543210:Hello", Build(QrType.Sms, ("phone", "+919876543210"), ("message", "Hello")));
        Assert.Equal("mailto:a@example.com?subject=Hi%20there", Build(QrType.Email, ("email", "a@example.com"), ("subject", "Hi there")));
        Assert.Equal("upi://pay?pa=shop@okbank&pn=Asha%20Stores&am=99.50&cu=INR", Build(QrType.Payment, ("upiId", "shop@okbank"), ("payeeName", "Asha Stores"), ("amount", "99.5")));
    }

    [Fact]
    public void Wifi_escapes_the_characters_that_would_break_the_format()
    {
        Assert.Equal(@"WIFI:T:WPA;S:Cafe\;1;P:a\:b\\c;;", Build(QrType.Wifi, ("ssid", "Cafe;1"), ("password", @"a:b\c")));
        Assert.Equal("WIFI:T:nopass;S:Open;H:true;;", Build(QrType.Wifi, ("ssid", "Open"), ("security", "none"), ("hidden", "true")));
        Assert.Throws<AppException>(() => Build(QrType.Wifi, ("ssid", "Cafe")));
    }

    [Fact]
    public void Contact_card_text_cannot_add_its_own_lines()
    {
        var card = Build(QrType.Vcard, ("name", "Asha\nTEL:999"), ("organization", "Rao, Sons; Co"));
        Assert.DoesNotContain("\nTEL:999", card);
        Assert.Contains(@"ORG:Rao\, Sons\; Co", card);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("ftp://example.com/x")]
    [InlineData("https://user:pw@example.com")]
    [InlineData("http://127.0.0.1/admin")]
    [InlineData("http://192.168.1.1/")]
    [InlineData("http://169.254.169.254/latest")]
    [InlineData("http://[::1]/")]
    [InlineData("http://2130706433/")]
    [InlineData("http://localhost/")]
    [InlineData("")]
    public void Unsafe_destinations_are_refused(string url) => Assert.Throws<AppException>(() => DestinationUrl.Normalize(url));

    [Theory]
    [InlineData("shop.example.com:8080/menu", "https://shop.example.com:8080/menu")]
    [InlineData("HTTP://Example.com/A?b=c#d", "http://example.com/A?b=c#d")]
    public void Ordinary_destinations_are_normalized(string input, string expected) => Assert.Equal(expected, DestinationUrl.Normalize(input));

    [Fact]
    public void Designs_that_cannot_be_scanned_are_refused()
    {
        Assert.Throws<AppException>(() => new QrDesignSpec("#FFFFFF", "#000000").Validated());
        Assert.Throws<AppException>(() => new QrDesignSpec("#AAAAAA").Validated());
        Assert.Throws<AppException>(() => new QrDesignSpec(EyeColor: "#FFEE00").Validated());
        Assert.Throws<AppException>(() => new QrDesignSpec(Logo: "data:image/svg+xml;base64,PHN2Zz4=").Validated());
        Assert.Throws<AppException>(() => new QrDesignSpec(Logo: "data:image/png;base64,PHN2Zz4=").Validated());
        Assert.Equal("#0A3D91", new QrDesignSpec("#0a3d91").Validated().ForegroundColor);
    }

    [Fact]
    public void Svg_escapes_the_frame_text()
    {
        var svg = QrRenderer.ToSvg(new bool[21, 21], new QrDesignSpec(FrameText: "<b>&"));
        Assert.Contains("&lt;b&gt;&amp;", svg);
        Assert.DoesNotContain("<b>", svg);
    }

    [Fact]
    public void Csv_reads_quotes_and_line_breaks_and_disarms_formulas()
    {
        var rows = Csv.Parse("name,url\r\n\"Rao, \"\"Main\"\"\",https://a.com\n\n\"two\nlines\",b.com");
        Assert.Equal(3, rows.Count);
        Assert.Equal("Rao, \"Main\"", rows[1][0]);
        Assert.Equal("two\nlines", rows[2][0]);
        Assert.Equal("'=HYPERLINK(1),5", Csv.Line("=HYPERLINK(1)", 5));
        Assert.Throws<AppException>(() => Csv.Parse("\"open"));
    }

    [Theory]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1", "Mobile", "Safari", "iOS", false)]
    [InlineData("Mozilla/5.0 (Linux; Android 15; SM-S911B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/27.0 Chrome/125.0.0.0 Mobile Safari/537.36", "Mobile", "Samsung Internet", "Android", false)]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0", "Desktop", "Edge", "Windows", false)]
    [InlineData("WhatsApp/2.24.6", "Bot", "Other", "Other", true)]
    [InlineData(null, "Bot", "Other", "Other", true)]
    public void Clients_are_grouped_and_bots_marked(string? agent, string device, string browser, string os, bool bot) =>
        Assert.Equal(new ClientInfo(device, browser, os, bot), ClientInfo.Parse(agent));
}
