using System;
using System.Globalization;

namespace MyTools;

public static class Csv
{
    public static string Text(string value)
    {
        value = value ?? "";
        int first = 0;
        bool controlPrefix = false;
        while (first < value.Length && (char.IsWhiteSpace(value[first]) || char.IsControl(value[first]) ||
                                        char.GetUnicodeCategory(value[first]) == UnicodeCategory.Format))
        {
            controlPrefix |= char.IsControl(value[first]);
            first++;
        }

        if (controlPrefix || (first < value.Length && "=+-@\uFF1D\uFF0B\uFF0D\uFF20".IndexOf(value[first]) >= 0))
            value = "'" + value;

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static string Number(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(nameof(value), "A finite number is required.");
        return value.ToString("G17", CultureInfo.InvariantCulture);
    }
}
