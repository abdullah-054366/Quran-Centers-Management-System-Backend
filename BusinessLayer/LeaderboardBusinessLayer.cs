using Data_Access_Layer;
using Data_Access_Layer.DTOs;

namespace Business_Layer;

public class LeaderboardBusinessLayer
{
    private readonly LeaderboardData _data;

    public LeaderboardBusinessLayer(LeaderboardData data)
    {
        _data = data;
    }

    public Task<List<LeaderboardDTO>> GetAsync(string period, int centerId, int? halaqaId, int? teacherId)
        => _data.GetAsync(period, centerId, halaqaId, teacherId);

    public Task<int?> GetStudentHalaqaAsync(int studentId) => _data.GetStudentHalaqaAsync(studentId);
}
