using Data_Access_Layer;
using Data_Access_Layer.DTOs;

namespace Business_Layer;

public class MaintenanceBusinessLayer
{
    private readonly MaintenanceData _maintenanceData;

    public MaintenanceBusinessLayer(MaintenanceData maintenanceData)
    {
        _maintenanceData = maintenanceData;
    }

    public Task<bool> VerifyPasswordAsync(int userId, string password) =>
        _maintenanceData.VerifyPasswordAsync(userId, password);

    public Task<WipeResultDTO> WipeAllAsync(int keepUserId) =>
        _maintenanceData.WipeAllAsync(keepUserId);
}
