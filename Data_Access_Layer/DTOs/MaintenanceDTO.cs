namespace Data_Access_Layer.DTOs;

/// <summary>طلب المحو: عبارة التأكيد وكلمة مرور الفاعل.</summary>
public class WipeRequestDTO
{
    public string? Confirm { get; set; }
    public string? Password { get; set; }
}

/// <summary>ما مُحي، بالأعداد. يُعرض للمستخدم ويُكتب في سجل التدقيق.</summary>
public class WipeResultDTO
{
    public int Centers { get; set; }
    public int Halaqat { get; set; }
    public int Students { get; set; }
    public int Teachers { get; set; }
    public int AttendanceRecords { get; set; }
    public int MemorizationRecords { get; set; }
    public int Plans { get; set; }
    public int UsersDeleted { get; set; }
}
