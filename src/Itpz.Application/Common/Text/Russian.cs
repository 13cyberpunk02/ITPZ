namespace Itpz.Application.Common.Text;

public static class Russian
{
    /// <summary>Число со словом в нужной форме: 1 часть, 2 части, 5 частей, 11 частей, 21 часть.</summary>
    public static string Plural(long count, string one, string few, string many)
    {
        var lastTwo = Math.Abs(count) % 100;
        var last = lastTwo % 10;
        var word = lastTwo is >= 11 and <= 14 ? many : last switch
        {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many,
        };

        return $"{count} {word}";
    }
}
