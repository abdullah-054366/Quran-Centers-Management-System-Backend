using Data_Access_Layer;
using Data_Access_Layer.DTOs;

namespace Business_Layer;

public class ReportBusinessLayer
{
    private readonly ReportData _data;

    public ReportBusinessLayer(ReportData data)
    {
        _data = data;
    }

    public Task<HalaqaReportDTO?> GetHalaqaReportAsync(int halaqaId, DateOnly from, DateOnly to, int centerId, int? teacherId)
        => _data.GetHalaqaReportAsync(halaqaId, from, to, centerId, teacherId);

    public Task<CenterReportDTO> GetCenterReportAsync(DateOnly from, DateOnly to, int centerId)
        => _data.GetCenterReportAsync(from, to, centerId);
}
