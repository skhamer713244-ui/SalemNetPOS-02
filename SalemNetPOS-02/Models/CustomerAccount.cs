namespace SalemNetPOS_02.Models;

public class CustomerAccount
{
    public int Id { get; set; }
    public string AccountSerial { get; set; } = string.Empty;
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public string PosCode { get; set; } = string.Empty;
    public string? MikrotikUserId { get; set; }
    public string? LastProfileName { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
