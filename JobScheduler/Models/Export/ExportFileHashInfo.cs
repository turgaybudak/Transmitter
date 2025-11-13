namespace JobScheduler.Models.Export
{
    public class ExportFileHashInfo
    {
        public string FileName { get; set; } = string.Empty;
        public string Hash { get; set; } = string.Empty;
        public long FileSize { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}