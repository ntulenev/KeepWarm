using KeepWarm.Hosting;
using KeepWarm.Outbound;

using Xunit;

namespace KeepWarm.Tests;

public sealed class ChannelOptionsTests
{
    [Theory]
    [InlineData("https://example.test/", true)]
    [InlineData("http://example.test", true)]
    [InlineData("relative", false)]
    [InlineData("ftp://example.test", false)]
    [InlineData("https://user@example.test", false)]
    [InlineData("https://example.test/path", false)]
    [InlineData("https://example.test?q=test", false)]
    public void OriginsAcceptOnlyAuthoritiesAndValidNetworks(string address, bool valid)
    {
        var origin = new Origin { Address = address, Ranges = ["192.0.2.0/24", "2001:db8::/32"] };
        Assert.Equal(valid, origin.Valid());
        origin.Ranges = ["invalid"];
        Assert.False(origin.Valid());
    }

    [Theory]
    [InlineData("https://example.test/", true, true)]
    [InlineData("https://example.test/hook", true, false)]
    [InlineData("https://example.test/?q=test", true, false)]
    [InlineData("http://example.test/", false, false)]
    [InlineData("https://user@example.test/", false, false)]
    [InlineData("https://example.test/#fragment", false, false)]
    [InlineData("relative", false, false)]
    public void ChannelDestinationsAndHistoryLinksRequireHttps(string address, bool endpoint, bool origin)
    {
        var uri = new Uri(address, UriKind.RelativeOrAbsolute);
        Assert.Equal(endpoint, new HeartbeatOptions { Endpoint = uri }.Valid());
        Assert.Equal(endpoint, new WebhookOptions { Endpoint = uri }.Valid());
        Assert.Equal(origin, new WebhookOptions { ConsoleOrigin = uri }.Valid());
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, true)]
    [InlineData(3600, true)]
    [InlineData(3601, false)]
    public void HeartbeatIntervalHasInclusiveBounds(int seconds, bool valid) =>
        Assert.Equal(valid, new HeartbeatOptions { IntervalSeconds = seconds }.Valid());

    [Fact]
    public void TelegramRequiresAPairAndSafePathCharacters()
    {
        var options = new MessagingOptions { ChatId = "test" };
        Assert.False(options.Valid());
        options.TelegramToken = Guid.NewGuid().ToString("N") + ":_-";
        Assert.True(options.Configured);
        Assert.True(options.Valid());
        options.TelegramToken += "/";
        Assert.False(options.Valid());
        options.ChatId = null;
        Assert.False(options.Valid());
    }

    [Fact]
    public void MailRequiresACompleteRelayAndCredentialPair()
    {
        var options = new MessagingOptions { To = "operator@example.test" };
        Assert.False(options.Valid());
        options.From = "app@example.test";
        options.SmtpHost = "mail.example.test";
        Assert.True(options.Configured);
        Assert.True(options.Valid());
        options.User = "operator";
        Assert.False(options.Valid());
        options.Password = Guid.NewGuid().ToString();
        Assert.True(options.Valid());
        options.User = null;
        Assert.False(options.Valid());
        options.Password = null;
        options.Port = 0;
        Assert.False(options.Valid());
        options.Port = 65536;
        Assert.False(options.Valid());
        options.Port = 587;
        options.To = "invalid";
        Assert.False(options.Valid());
    }
}
