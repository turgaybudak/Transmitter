namespace JobScheduler.Models.Export
{
    public class ExportFailedRecord
    {
        public long RowNumber { get; set; }
        public string TableName { get; set; } = string.Empty;
        public Dictionary<string, object?> Data { get; set; } = new();
        public string ErrorReason { get; set; } = string.Empty;
        public DateTime FailureTime { get; set; } = DateTime.UtcNow;
    }
}
