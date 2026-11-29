namespace Data_Access_Layer.DTOs;

public sealed class LeaderboardEntryDTO
{
    public int Rank { get; set; }
    public int StudentId { get; set; }
    public string Name { get; set; } = "";
    public int AttendedDays { get; set; }
    public int SessionDays { get; set; }
    /// <summary>صفحات مقرَّبة لمنزلة عشرية واحدة.</summary>
    public double Pages { get; set; }
    public int Score { get; set; }
}

public sealed class LeaderboardDTO
{
    public int HalaqaId { get; set; }
    public string HalaqaName { get; set; } = "";
    public string Period { get; set; } = "";
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public int EligibleStudents { get; set; }
    public List<LeaderboardEntryDTO> Top { get; set; } = new();
    /// <summary>سبب عدم عرض القائمة، إن لم تُعرض.</summary>
    public string? Notice { get; set; }
}
