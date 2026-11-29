namespace Data_Access_Layer.DTOs;

/// <summary>سطر طالب في تقرير حلقة.</summary>
public sealed class ReportStudentRowDTO
{
    public int StudentId { get; set; }
    public string Name { get; set; } = "";
    public int Present { get; set; }
    public int Late { get; set; }
    public int Absent { get; set; }
    public int Excused { get; set; }
    /// <summary>أيام انعقاد الحلقة في الفترة، وهي مقام النسبة.</summary>
    public int SessionDays { get; set; }
    public int AttendanceRate { get; set; }
    public double MemorizationPages { get; set; }
    public double ReviewPages { get; set; }
    public int Sessions { get; set; }
}

/// <summary>سطر حلقة في تقرير المركز.</summary>
public sealed class ReportHalaqaRowDTO
{
    public int HalaqaId { get; set; }
    public string HalaqaName { get; set; } = "";
    public string? TeacherName { get; set; }
    public int Students { get; set; }
    public int SessionDays { get; set; }
    public int AttendanceRate { get; set; }
    public double MemorizationPages { get; set; }
    public double ReviewPages { get; set; }
}

public sealed class ReportTotalsDTO
{
    public int Students { get; set; }
    public int SessionDays { get; set; }
    public int AttendanceRate { get; set; }
    public double MemorizationPages { get; set; }
    public double ReviewPages { get; set; }
    public int Sessions { get; set; }
}

public sealed class HalaqaReportDTO
{
    public int HalaqaId { get; set; }
    public string HalaqaName { get; set; } = "";
    public string? TeacherName { get; set; }
    public string CenterName { get; set; } = "";
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public List<ReportStudentRowDTO> Rows { get; set; } = new();
    public ReportTotalsDTO Totals { get; set; } = new();
}

public sealed class CenterReportDTO
{
    public string CenterName { get; set; } = "";
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public List<ReportHalaqaRowDTO> Rows { get; set; } = new();
    public ReportTotalsDTO Totals { get; set; } = new();
}
