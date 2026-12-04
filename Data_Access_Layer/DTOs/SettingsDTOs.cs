namespace Data_Access_Layer.DTOs;

public sealed class ProfileDTO
{
    public int UserId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? PhoneNumber { get; set; }
    public string RoleName { get; set; } = "";
    public int? CenterId { get; set; }
    public string? CenterName { get; set; }
}

public sealed class ProfileUpdateDTO
{
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? PhoneNumber { get; set; }
}

public sealed class ChangePasswordDTO
{
    public string? CurrentPassword { get; set; }
    public string? NewPassword { get; set; }
}

public sealed class CenterSettingsDTO
{
    public int CenterId { get; set; }
    public string CenterName { get; set; } = "";
    public string CenterCode { get; set; } = "";
    /// <summary>true = التسجيل الذاتي للطلاب برمز المركز مفعّل.</summary>
    public bool CodeEnabled { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string DefaultDays { get; set; } = "0,1,2,3,4";
    public string DefaultStartTime { get; set; } = "16:00";
    public string DefaultEndTime { get; set; } = "18:00";
    public int LateAfterMinutes { get; set; } = 10;
    public bool ExcusedCountsAsAttended { get; set; }
    /// <summary>عرض لوحة أفضل خمسة طلاب.</summary>
    public bool LeaderboardEnabled { get; set; } = true;
    /// <summary>اختيار المركز: "gregorian" أو "hijri"، وnull = يتبع المنصّة.</summary>
    public string? Calendar { get; set; }
    /// <summary>تقويم المنصّة، ليُعرض بجانب خيار «تقويم المنصّة».</summary>
    public string PlatformCalendar { get; set; } = "gregorian";
}

public sealed class CenterSettingsUpdateDTO
{
    public string? CenterName { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? DefaultDays { get; set; }
    public string? DefaultStartTime { get; set; }
    public string? DefaultEndTime { get; set; }
    public int LateAfterMinutes { get; set; }
    public bool ExcusedCountsAsAttended { get; set; }
    /// <summary>عرض لوحة أفضل خمسة طلاب.</summary>
    public bool LeaderboardEnabled { get; set; } = true;
    /// <summary>null = بلا تغيير، "platform" = يتبع المنصّة، "gregorian" أو "hijri" = تقويم المركز.</summary>
    public string? Calendar { get; set; }
}

public sealed class SystemStatusDTO
{
    public bool DatabaseOk { get; set; }
    public long? DatabaseSizeBytes { get; set; }
    public string Version { get; set; } = "";
    public string Environment { get; set; } = "";
    public DateTime ServerTimeUtc { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public int Users { get; set; }
    public int ActiveUsers { get; set; }
    public int Centers { get; set; }
    public int ActiveCenters { get; set; }
    public int Teachers { get; set; }
    public int Students { get; set; }
    public int Halaqat { get; set; }
    public int MemorizationRecords { get; set; }
    public int AttendanceRecords { get; set; }
    public int AuditEntries { get; set; }
    public DateTime? LastAuditAt { get; set; }

    // ── صحّة الخادم ──
    // كل حقل قابل لأن يكون null: ما تعذّرت قراءته لا يُخمَّن ولا يُعرض.
    // متوسّط الحمل والذاكرة الكلّية تُقرآن من /proc وهي للمضيف كلّه داخل Docker،
    // أمّا ApiMemoryBytes فلعملية الـ API وحدها.
    public double? LoadAverage1 { get; set; }
    public double? LoadAverage5 { get; set; }
    public double? LoadAverage15 { get; set; }
    public int ProcessorCount { get; set; }
    public long? HostMemoryTotalBytes { get; set; }
    public long? HostMemoryAvailableBytes { get; set; }
    public long? ApiMemoryBytes { get; set; }
    public long? DiskTotalBytes { get; set; }
    public long? DiskFreeBytes { get; set; }
    public int? DatabaseLatencyMs { get; set; }
    public int? DatabaseConnections { get; set; }
    public int? DatabaseMaxConnections { get; set; }

    // سير الطلبات؛ null إن لم يُعبَّأ (يملؤه المتحكّم من عدّاد الذاكرة)
    public RequestMetricsSnapshot? Requests { get; set; }
}

/// <summary>نقطة واحدة في سلسلة الطلبات: MinutesAgo = 0 هي الدقيقة الجارية.</summary>
public sealed class RequestMinutePoint
{
    public int MinutesAgo { get; set; }
    public long Count { get; set; }
    public long Errors { get; set; }
}

public sealed class RequestMetricsSnapshot
{
    public int WindowMinutes { get; set; }
    public long Requests { get; set; }
    public long RequestsLastMinute { get; set; }
    public long ServerErrors { get; set; }
    public long ClientErrors { get; set; }
    public int? AverageLatencyMs { get; set; }
    public List<RequestMinutePoint> PerMinute { get; set; } = new();
}

/// <summary>إعدادات المنصّة التي يضبطها مديرها وتسري على كل المراكز.</summary>
public sealed class PlatformSettingsDTO
{
    /// <summary>"gregorian" أو "hijri".</summary>
    public string Calendar { get; set; } = "gregorian";
}
