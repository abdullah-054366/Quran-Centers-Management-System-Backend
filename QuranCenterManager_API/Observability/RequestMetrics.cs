
using Data_Access_Layer.DTOs;

namespace QuranCenterManager_API.Observability;

/// <summary>
/// عدّاد طلبات في الذاكرة على نافذة متحركة من 60 دقيقة.
/// حلقة ثابتة الحجم: لا تنمو مع الوقت ولا تحتاج تنظيفاً، وتُصفَّر عند إعادة تشغيل الحاوية.
/// الغرض نبض تشغيلي للوحة، لا قياس محاسبي — فلا تُخزَّن في قاعدة البيانات.
/// </summary>
public sealed class RequestMetrics
{
    private const int Minutes = 60;

    private sealed class Bucket
    {
        public long Minute;          // عدد الدقائق منذ Unix epoch
        public long Count;
        public long ServerErrors;    // 5xx
        public long ClientErrors;    // 4xx
        public long TotalMs;
    }

    private readonly Bucket[] _buckets = new Bucket[Minutes];
    private readonly object _gate = new();

    public RequestMetrics()
    {
        for (var i = 0; i < Minutes; i++) _buckets[i] = new Bucket { Minute = -1 };
    }

    private static long NowMinute() => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;

    public void Record(int statusCode, long elapsedMs)
    {
        var minute = NowMinute();
        var slot = (int)(minute % Minutes);

        lock (_gate)
        {
            var bucket = _buckets[slot];
            // الخانة تخصّ دقيقة أقدم بساعة: أعد استخدامها بدل تنمية المصفوفة.
            if (bucket.Minute != minute)
            {
                bucket.Minute = minute;
                bucket.Count = 0;
                bucket.ServerErrors = 0;
                bucket.ClientErrors = 0;
                bucket.TotalMs = 0;
            }

            bucket.Count++;
            bucket.TotalMs += elapsedMs;
            if (statusCode >= 500) bucket.ServerErrors++;
            else if (statusCode >= 400) bucket.ClientErrors++;
        }
    }

    /// <summary>لقطة لآخر windowMinutes دقيقة، مع سلسلة دقيقة بدقيقة للرسم.</summary>
    public RequestMetricsSnapshot Snapshot(int windowMinutes = 30)
    {
        var span = Math.Clamp(windowMinutes, 1, Minutes);
        var now = NowMinute();
        var series = new List<RequestMinutePoint>(span);

        long total = 0, serverErrors = 0, clientErrors = 0, totalMs = 0, lastMinuteCount = 0;

        lock (_gate)
        {
            // من الأقدم إلى الأحدث؛ الدقائق التي لا طلب فيها تظهر أصفاراً لا فجوات.
            for (var back = span - 1; back >= 0; back--)
            {
                var minute = now - back;
                var bucket = _buckets[(int)(minute % Minutes)];
                var live = bucket.Minute == minute;

                var count = live ? bucket.Count : 0;
                var errors = live ? bucket.ServerErrors : 0;

                series.Add(new RequestMinutePoint { MinutesAgo = (int)back, Count = count, Errors = errors });

                total += count;
                serverErrors += errors;
                clientErrors += live ? bucket.ClientErrors : 0;
                totalMs += live ? bucket.TotalMs : 0;
                if (back == 0) lastMinuteCount = count;
            }
        }

        return new RequestMetricsSnapshot
        {
            WindowMinutes = span,
            Requests = total,
            RequestsLastMinute = lastMinuteCount,
            ServerErrors = serverErrors,
            ClientErrors = clientErrors,
            AverageLatencyMs = total > 0 ? (int)(totalMs / total) : null,
            PerMinute = series
        };
    }
}
