namespace Data_Access_Layer.Models;

/// <summary>إعدادات المنصّة: صف واحد (Id = 1) يضبطه مدير المنصّة ويسري على كل المراكز.</summary>
public partial class PlatformSetting
{
    public int PlatformSettingId { get; set; }

    /// <summary>"gregorian" أو "hijri" — تقويم عرض التواريخ والتقارير.</summary>
    public string Calendar { get; set; } = "gregorian";

    public DateTime UpdatedAt { get; set; }
}
