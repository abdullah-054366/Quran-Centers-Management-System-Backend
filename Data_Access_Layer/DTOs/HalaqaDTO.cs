namespace Data_Access_Layer.DTOs;

public sealed class HalaqaDTO
{
    public int HalaqaId { get; set; }
    public int CenterId { get; set; }
    public string CenterName { get; set; } = string.Empty;
    public int? TeacherId { get; set; }
    public string? TeacherName { get; set; }
    public string HalaqaName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int StudentCount { get; set; }
    /// <summary>أيام انعقاد الحلقة: "0,1,2,3,4".</summary>
    public string Days { get; set; } = "0,1,2,3,4";
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}
