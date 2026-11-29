using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Globalization;

namespace PulseGym.src;

public static class DateTimeHelper
{
    public static string ToISOUtcString(this DateTime datetime) 
    {
        return datetime.ToUniversalTime()
            .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }    

    public static DateTime? ToISOUtcDateTime(this string datetime_str)
    {
        bool parsed = DateTime.TryParse(
            datetime_str,
            CultureInfo.InvariantCulture, 
            DateTimeStyles.RoundtripKind,
            out DateTime dt
        );

        if (!parsed) return null;
        return dt;
    }
}