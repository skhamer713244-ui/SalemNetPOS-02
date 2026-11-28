namespace SalemNetPOS_02.Models
{
    public class BankDepositRecord
    {
        public int Id { get; set; }
        public string Reference { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Notes { get; set; } = string.Empty;
        public string? DepositorName { get; set; }
        public string? MatchedIdentifier { get; set; }
        public string Status { get; set; } = "Pending";
        public string? FailureReason { get; set; }
        public int? AutoTransactionId { get; set; }
        public bool IsDryRun { get; set; }
        public DateTime ReceivedAt { get; set; } = DateTime.Now;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? ProcessedAt { get; set; }
    }
}
