namespace SalemNetPOS_02.Models
{
    public class TransactionRecord
    {
        public int Id { get; set; }
        public string PosCode { get; set; } = string.Empty;
        public string PosName { get; set; } = string.Empty;
        public string AccountSerial { get; set; } = string.Empty;
        public string OperationType { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public double MbAdded { get; set; }
        public string? CustomerPhone { get; set; }
        public string Source { get; set; } = "POS";
        public string? BankDepositReference { get; set; }
        public DateTime Date { get; set; } = DateTime.Now;
    }
}
