namespace Itpz.Application.Common.Files;

/// <summary>
/// CRC-32 (IEEE 802.3, как в ZIP) с возможностью продолжить подсчёт от сохранённого значения:
/// файл загружается частями, и контрольная сумма считается по ходу загрузки, без повторного чтения.
/// </summary>
public static class Crc32
{
    private static readonly uint[] Table = BuildTable();

    /// <param name="crc">Значение для уже обработанных данных (0 - начало файла).</param>
    public static uint Append(uint crc, ReadOnlySpan<byte> data)
    {
        var value = ~crc;

        foreach (var octet in data)
        {
            value = Table[(value ^ octet) & 0xFF] ^ (value >> 8);
        }

        return ~value;
    }

    /// <summary>Вид, который требует схема: 8 шестнадцатеричных символов.</summary>
    public static string Format(uint crc) => crc.ToString("X8");

    private static uint[] BuildTable()
    {
        var table = new uint[256];

        for (uint index = 0; index < table.Length; index++)
        {
            var value = index;

            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            }

            table[index] = value;
        }

        return table;
    }
}
