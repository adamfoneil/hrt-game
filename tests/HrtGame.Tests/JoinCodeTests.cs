using System.Net;
using HrtGame.Net;
using Xunit;

namespace HrtGame.Tests;

public class JoinCodeTests
{
    [Theory]
    [InlineData("192.168.1.20", 9050)]
    [InlineData("203.0.113.77", 65535)]
    [InlineData("10.0.0.1", 1)]
    public void Code_round_trips_address_and_port(string ip, int port)
    {
        var code = JoinCode.Encode(IPAddress.Parse(ip), port);
        Assert.Matches(@"^[0-9A-Z]{4}-[0-9A-Z]{4}-[0-9A-Z]{4}$", code);
        Assert.True(JoinCode.TryDecode(code, out var ep));
        Assert.Equal(IPAddress.Parse(ip), ep.Address);
        Assert.Equal(port, ep.Port);
    }

    [Fact]
    public void Decode_tolerates_case_spacing_and_lookalikes_but_rejects_typos()
    {
        var code = JoinCode.Encode(IPAddress.Parse("192.168.1.20"), 9050);
        Assert.True(JoinCode.TryDecode(" " + code.ToLowerInvariant().Replace('-', ' ') + " ", out _));

        var chars = code.ToCharArray();
        var i = code.IndexOf(code.First(char.IsLetterOrDigit));
        chars[i] = chars[i] == '7' ? '8' : '7';
        Assert.False(JoinCode.TryDecode(new string(chars), out _));
        Assert.False(JoinCode.TryDecode("short", out _));
        Assert.False(JoinCode.TryDecode(null, out _));
    }
}
