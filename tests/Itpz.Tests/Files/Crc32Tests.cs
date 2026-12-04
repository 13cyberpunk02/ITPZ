using System.Text;
using Itpz.Application.Common.Files;

namespace Itpz.Tests.Files;

public sealed class Crc32Tests
{
    [Fact]
    public void Matches_standard_check_value() =>
        Assert.Equal("CBF43926", Crc32.Format(Crc32.Append(0, Encoding.ASCII.GetBytes("123456789"))));

    [Fact]
    public void Continuing_from_saved_value_equals_single_pass()
    {
        var data = new byte[100_000];
        Random.Shared.NextBytes(data);

        var whole = Crc32.Append(0, data);
        var parts = Crc32.Append(Crc32.Append(Crc32.Append(0, data.AsSpan(0, 33_333)), data.AsSpan(33_333, 40_000)), data.AsSpan(73_333));

        Assert.Equal(whole, parts);
    }
}
