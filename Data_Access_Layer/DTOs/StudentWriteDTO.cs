namespace Data_Access_Layer.DTOs;

/// <summary>
/// إنشاء طالب من المعلّم أو مسؤول المركز. المركز لا يأتي من العميل بل يُشتقّ
/// من الحلقة بعد التحقّق من أنها ضمن نطاق المنشئ.
/// </summary>
public sealed class StudentWriteDTO
{
    public int HalaqaId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    /// <summary>جهة التواصل: جوّال وليّ الأمر للطفل، أو جوّال الطالب نفسه للكبير.</summary>
    public string? PhoneNumber { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>نتيجة الإنشاء: إمّا طالب وإمّا سبب رفض مفهوم للعرض.</summary>
public sealed class StudentCreateResult
{
    public StudentDTO? Student { get; set; }
    public string? Error { get; set; }

    public static StudentCreateResult Ok(StudentDTO student) => new() { Student = student };
    public static StudentCreateResult Fail(string error) => new() { Error = error };
}
