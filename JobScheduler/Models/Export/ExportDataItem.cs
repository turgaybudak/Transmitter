namespace JobScheduler.Models.Export
{
    public class ExportDataItem
    {
        public string TableName { get; set; } = string.Empty;
        public Dictionary<string, object?> RowData { get; set; } = new();
        public int RowNumber { get; set; }
        public DateTime ProcessedAt { get; set; } = DateTime.Now;
    }
}
