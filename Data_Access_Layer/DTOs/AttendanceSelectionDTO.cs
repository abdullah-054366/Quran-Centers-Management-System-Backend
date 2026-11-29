namespace Data_Access_Layer.DTOs
{
    public class AttendanceHalaqaDTO
    {
        public int HalaqaId { get; set; }
        public string HalaqaName { get; set; } = string.Empty;
        public int CenterId { get; set; }
        public string CenterName { get; set; } = string.Empty;
        /// <summary>أيام انعقاد الحلقة؛ الشاشة تمنع التسجيل في غيرها.</summary>
        public string Days { get; set; } = "0,1,2,3,4";
    }

    public class AttendanceStudentDTO
    {
        public int StudentId { get; set; }
        public string StudentName { get; set; } = string.Empty;
    }
}
